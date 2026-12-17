"""Black-box acceptance against a running demonstration stack. Creates test users and products."""
import concurrent.futures
import json
import os
import pathlib
import time
import urllib.error
import urllib.request
import uuid

root = pathlib.Path(__file__).resolve().parents[1]
url = os.getenv('SHOP_URL', 'http://127.0.0.1:8090')
credentials = dict(row.split('=', 1) for row in (root/'.local-go/services.env').read_text().splitlines())


def api(path, user='', body=None, method=None, status=200, key=None, content=None):
    headers = {'Content-Type': content or 'application/json'}
    if user:
        headers['Authorization'] = 'Bearer ' + user
    if key:
        headers['Idempotency-Key'] = key
    data = None if body is None else body if content else json.dumps(body).encode()
    req = urllib.request.Request(url + path, data=data, headers=headers, method=method)
    try:
        rsp = urllib.request.urlopen(req, timeout=10)
    except urllib.error.HTTPError as error:
        rsp = error
    with rsp:
        raw = rsp.read()
        assert rsp.status in (status if isinstance(status, tuple) else (status,)), (path, rsp.status, raw[:320])
        if 'json' in rsp.headers.get('Content-Type',''):
            return json.loads(raw)
        return raw


def login(email, password):
    return api('/api/auth/login', body=dict(email=email,password=password))['access_token']


def customer():
    email = str(uuid.uuid4())+'@example.test'
    password = uuid.uuid4().hex
    assert api('/api/auth/register', body=dict(email=email,password=password), status=201)['role']=='customer'
    return login(email,password)


def upload(content, expected=201):
    part = b'--photo\r\nContent-Disposition: form-data; name="file"; filename="real.png"\r\nContent-Type: image/png\r\n\r\n'
    return api('/api/images',admin,part+content+b'\r\n--photo--\r\n',status=expected,
               content='multipart/form-data; boundary=photo')


def add(user, product, status=201):
    return api('/api/cart/items', user, dict(product_id=product),status=status)


def buy(user,total=123400,payment='SUCCESS',key=None,status=(201,202)):
    body = dict(recipient='Проверка',address='Тест',expected_total_minor=total,payment_result=payment)
    return api('/api/orders',user,body,status=status,key=key or uuid.uuid4().hex)


def run():
    global admin
    api('/internal/products',status=404)
    api('/api/cart',status=401)
    products=api('/api/products')
    assert len(products['items'])==20 and products['total']>=20
    preset=api('/api/catalog/pages/home')['presets'][0]
    api('/api/products?preset_id='+preset['id']+'&category=wrong',status=422)
    a,b=customer(),customer()
    admin=login('admin@rewear.test',credentials['ADMIN_PASSWORD'])
    product=dict(title='Тестовая блузка',category='Рубашки',size='S',brand='ReWear',
                 condition='Хорошее',description='Тест',price_minor=123400)
    api('/api/admin/products',a,product,status=403)
    p=api('/api/admin/products',admin,product,status=201)['product_id']
    assert p in [i['id'] for i in api('/api/products')['items']]
    upload(b'not an image',415)
    upload(bytes(5242881),413)
    png=(root/'frontend/cursor.png').read_bytes()
    photo=upload(png)
    assert api(photo['url'])==png
    api('/api/admin/products/'+p,admin,dict(image_id=photo['image_id']),method='PATCH')
    assert api('/api/products/'+p)['image_url']==photo['url']
    print('gateway, catalog, cache invalidation, roles and S3 passed',flush=True)
    buy(a,status=422)
    item=add(a,p)
    assert add(a,p,200)==item
    api('/api/cart/items/'+item['cart_item_id'],b,method='DELETE',status=204)
    add(b,p)
    assert api('/api/cart',a)['total_minor']==123400
    declined=buy(a,payment='DECLINED')
    print('declined',declined,flush=True)
    assert declined['reason']=='PAYMENT_DECLINED' and declined['status']=='CANCELLED'
    assert buy(a,total=123)['reason']=='PRICE_CHANGED'
    assert api('/api/products/'+p)['status']=='AVAILABLE'
    keys=[uuid.uuid4().hex for _ in range(2)]
    users=[a,b]
    with concurrent.futures.ThreadPoolExecutor(2) as pool:
        results=list(pool.map(lambda i:buy(users[i],key=keys[i]),range(2)))
    print('concurrent orders',results,flush=True)
    assert sorted(o['status'] for o in results)==['CANCELLED','CONFIRMED']
    winner=next(i for i,o in enumerate(results) if o['status']=='CONFIRMED')
    assert results[1-winner]['reason']=='PRODUCT_UNAVAILABLE'
    order_id=results[winner]['order_id']
    assert buy(users[winner],key=keys[winner],status=200)['order_id']==order_id
    buy(users[winner],total=42,key=keys[winner],status=409)
    api('/api/orders/'+order_id,users[1-winner],status=404)
    assert not api('/api/cart',users[winner])['items']
    assert api('/api/cart',users[1-winner])['items'][0]['status']=='SOLD'
    api('/api/admin/products/'+p,admin,dict(price_minor=20),method='PATCH',status=409)
    ids=[i['id'] for i in products['items'] if i['status']=='AVAILABLE']
    for id in ids[:10]:
        add(users[winner],id)
    add(users[winner],ids[10],422)
    time.sleep(2)
    for i,user in enumerate(users):
        events=api('/api/notifications?page_size=100',user)['items']
        kinds={ev['type'] for ev in events}
        print('notification types',kinds)
        assert {'CartItemAdded','CartItemAvailabilityChanged'} <= kinds
        assert ('OrderConfirmed' if i==winner else 'OrderCancelled') in kinds
        assert len([e for e in events if e['type']=='CartItemAdded' and e['payload']['product_id']==p])==1
    print('shop acceptance passed')


if __name__=='__main__':
    run()
