"""Local smoke benchmark with ten clients and a full cart. Uses simulated declines."""
from concurrent.futures import ThreadPoolExecutor
from math import ceil
from time import perf_counter
from uuid import uuid4

from shop import api, add, buy, login


def measure(name, operation, rounds=5):
    def one(i):
        start = perf_counter()
        result = operation(i)
        return (perf_counter()-start)*1000, result
    timings = []
    with ThreadPoolExecutor(10) as pool:
        for _ in range(rounds):
            batch = list(pool.map(one,range(10)))
            timings.extend(ms for ms,_ in batch)
    print(f'{name:16} {len(timings):4} requests  p95 = {sorted(timings)[ceil(.95*len(timings))-1]:.1f} ms',flush=True)
    return [result for _,result in batch]


password=uuid4().hex
emails=[str(uuid4())+'@example.test' for _ in range(10)]
products=[i for i in api('/api/products')['items'] if i['status']=='AVAILABLE'][:10]
measure('register',lambda i: api('/api/auth/register',body=dict(email=emails[i],password=password),status=201),1)
tokens=measure('login',lambda i: login(emails[i],password),2)
measure('catalog',lambda i:api('/api/products'))
measure('detail',lambda i:api('/api/products/'+products[i]['id']))
measure('add',lambda i:add(tokens[i],products[i]['id']),1)

def checkout(i):
    order=buy(tokens[i],products[i]['price_minor'],'DECLINED',status=201)
    assert order['reason']=='PAYMENT_DECLINED'
    return order['order_id']

orders=measure('checkout',checkout,3)
measure('order',lambda i:api('/api/orders/'+orders[i],tokens[i]))
measure('notifications',lambda i:api('/api/notifications',tokens[i]))
for offset in range(1,10):
    with ThreadPoolExecutor(10) as pool:
        list(pool.map(lambda i:add(tokens[i],products[(i+offset)%10]['id']), range(10)))
measure('cart (10)',lambda i:api('/api/cart',tokens[i]))
