"""Failure injection for an isolated local ReWear Compose project."""
import json
import subprocess
import time
import uuid
from contextlib import contextmanager
from shop import api, add, buy, credentials, customer, root, url, login

assert url == 'http://127.0.0.1:8090'


def compose(*args, stdin=None):
    return subprocess.check_output(['./scripts/stack',*args], cwd=root, input=stdin,
                                   text=True, stderr=subprocess.DEVNULL).strip()


@contextmanager
def offline(service, pause=False):
    compose('pause' if pause else 'stop',service)
    try:
        yield
    finally:
        compose('unpause' if pause else 'start',service)


def internal(method,path,body=None,status=200,caller='ORDER'):
    args = ['exec','-T','gateway','curl','-sS','-K','-','-X',method,'-w','\\n%{http_code}',
            'http://catalog:8080/internal/reservations'+path]
    if body is not None:
        args += ['-H','Content-Type: application/json','-d',json.dumps(body)]
    secret=credentials[caller+'_SERVICE_KEY']
    raw,code=compose(*args,stdin=f'header = "X-Service-Key: {secret}"\n').rsplit('\n',1)
    assert int(code)==status,(code,raw)
    return json.loads(raw)


def until(test,seconds=45):
    start=time.monotonic()
    while not test():
        assert time.monotonic()-start<seconds, 'recovery timeout'
        time.sleep(0.5)
    print('recovered in',round(time.monotonic()-start,2),'s',flush=True)


def after_sale(admin):
    # Reject only the final local write for this one test order, after Catalog committed SOLD.
    key=uuid.uuid4().hex
    customer_token=customer()
    product=dict(title='Проверка восстановления',category='Куртки',size='S',brand='ReWear',
                 condition='Хорошее',description='Тест',price_minor=9999999)
    p=api('/api/admin/products',admin,product,status=201)['product_id']
    add(customer_token,p)
    def sql(statement):
        return compose('exec','-T','order-db','psql','-v','ON_ERROR_STOP=1','-U','order','-d','order_db','-At',stdin=statement)
    sql(f"""
        BEGIN;
        CREATE FUNCTION test_{key}() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN RAISE EXCEPTION 'injected commit failure'; END $$;
        CREATE TRIGGER test_{key} BEFORE UPDATE ON orders FOR EACH ROW
        WHEN (NEW.idempotency_key='{key}' AND NEW.status='CONFIRMED') EXECUTE FUNCTION test_{key}();
        COMMIT;
    """)
    try:
        order=buy(customer_token,total=product['price_minor'],key=key,status=202)
        assert api('/api/products/'+p)['status']=='SOLD'
        assert sql(f"SELECT phase FROM checkouts WHERE order_id='{order['order_id']}'")=='FINALIZING'
    finally:
        sql(f'DROP TRIGGER test_{key} ON orders; DROP FUNCTION test_{key}();')
    until(lambda: api('/api/orders/'+order['order_id'],customer_token)['status']=='CONFIRMED')
    until(lambda: not api('/api/cart',customer_token)['items'])
    assert buy(customer_token,total=product['price_minor'],key=key,status=200)['order_id']==order['order_id']
    print('post-SOLD recovery passed',flush=True)


def run():
    buyer = customer()
    admin = login('admin@rewear.test',credentials['ADMIN_PASSWORD'])
    items = [i for i in api('/api/products')['items'] if i['status']=='AVAILABLE']
    p,q = items[0]['id'],items[1]['id']
    first,second,late = [str(uuid.uuid4()) for _ in range(3)]
    def reserve(order,ids,expected,caller='ORDER'):
        return internal('POST','',dict(order_id=order,product_ids=ids),expected,caller)

    reserve(first,[p],401,'CART')
    reserve(first,[p,p],422)
    saved=reserve(first,[p],201)
    assert saved==reserve(first,[p],200)
    reserve(first,[p,q],409)
    reserve(second,[q,p],409)
    assert api('/api/products/'+q)['status']=='AVAILABLE'
    api('/api/admin/products/'+p,admin,dict(price_minor=20),method='PATCH',status=409)
    internal('DELETE','/'+first)
    internal('DELETE','/'+first)
    internal('POST','/'+first+'/complete',{},409)
    internal('DELETE','/'+late)
    reserve(late,[p],409)
    print('atomic set, repeat, access checks and release tombstone passed',flush=True)
    with offline('redis',pause=True):
        assert len(api('/api/products')['items'])==20
    print('Redis fallback passed',flush=True)
    with offline('rabbitmq'):
        add(buyer,p)
        assert not api('/api/notifications',buyer)['items']
    until(lambda: api('/api/notifications',buyer)['total']>=1)
    key=uuid.uuid4().hex
    with offline('catalog',pause=True):
        result=buy(buyer,items[0]['price_minor'],'DECLINED',key,status=202)
        assert result['status']=='PROCESSING'
        assert buy(buyer,items[0]['price_minor'],'DECLINED',key,status=202)['order_id']==result['order_id']
    until(lambda: api('/api/orders/'+result['order_id'],buyer)['status']=='CANCELLED')
    assert api('/api/products/'+p)['status']=='AVAILABLE'
    print('outbox and checkout recovery passed')
    after_sale(admin)


if __name__=='__main__':
    run()
