import http from 'k6/http';
import ws from 'k6/ws';
import { check, sleep } from 'k6';
import { SharedArray } from 'k6/data';
import exec from 'k6/execution';
import { Counter, Rate, Trend } from 'k6/metrics';

// Only the isolated Compose gateway. No production URL or admin credentials.
const api = 'http://gateway/api/';
const profile = __ENV.PROFILE;
const vus = Number(__ENV.VUS);
const seconds = Number(__ENV.SECONDS_TO_RUN);
const customers = new SharedArray('customers', () => JSON.parse(open('/fixtures/clients.json')));
const once = profile === 'race' || profile === 'ws';
const latency = new Trend('rewear_latency'); // numeric milliseconds
const requests = new Counter('rewear_requests');
const errors = new Counter('rewear_errors');
const failures = new Rate('rewear_failures');
const deliveries = new Counter('rewear_deliveries');
const pushDelay = new Trend('rewear_push_delay');
const winners = new Counter('rewear_confirmed');
const losers = new Counter('rewear_unavailable');
const completed = new Counter('rewear_completed');
const thresholds = {
  checks: ['rate>0.99'],
  http_req_failed: ['rate<0.01'],
  rewear_failures: ['rate<0.01'],
  rewear_completed: [once ? `count==${vus}` : `count>=${vus}`],
};
const budgets = {
  shop: { catalog: 100, detail: 100, cart: 300, add: 300, notifications: 100 },
  auth: { login: 1000 },
  refresh: { refresh: 1000 },
  checkout: { checkout: 1000 },
  race: { checkout: 3000 },
  ws: {},
};
if (
  !Object.hasOwn(budgets, profile) ||
  customers.length !== vus ||
  ![10, 50, 100, 500, 1000].includes(vus) ||
  !Number.isInteger(seconds) ||
  seconds < 10 ||
  seconds > 600
)
  throw new Error('Invalid load profile or fixture count');
for (const [operation, ms] of Object.entries(budgets[profile])) {
  thresholds[`rewear_latency{operation:${operation}}`] = [`p(95)<${ms}`];
}
if (profile === 'race') {
  thresholds.rewear_confirmed = ['count==1'];
  thresholds.rewear_unavailable = [`count==${vus - 1}`];
  thresholds.checks = ['rate==1'];
}
if (profile === 'ws') {
  thresholds.rewear_deliveries = [`count==${vus}`];
  thresholds.rewear_push_delay = ['p(95)<=5000'];
}
export const options = {
  scenarios: {
    [profile]: once
      ? { executor: 'per-vu-iterations', vus, iterations: 1, maxDuration: `${seconds + 90}s` }
      : { executor: 'constant-vus', vus, duration: `${seconds}s`, gracefulStop: '50s' },
  },
  // UUIDs, JWTs and raw URLs must not become labels.
  systemTags: ['scenario', 'method', 'name', 'status', 'check', 'expected_response'],
  summaryTrendStats: ['avg', 'min', 'med', 'p(95)', 'p(99)', 'max'],
  thresholds,
};

function send(
  operation,
  path,
  { method = 'GET', body, token, status = [200], headers = {}, cookies, binary = false } = {},
) {
  if (token) headers.Authorization = 'Bearer ' + token;
  if (body) headers['Content-Type'] = 'application/json';
  const res = http.request(
    method,
    path.startsWith('/media/') ? 'http://gateway' + path : api + path,
    body ? JSON.stringify(body) : null,
    {
      headers,
      cookies: cookies || {},
      timeout: '10s',
      redirects: 0,
      tags: { name: operation },
      responseType: binary ? 'none' : 'text',
    },
  );
  const ok = check(res, { [operation + ' status']: (r) => status.includes(r.status) });
  requests.add(1);
  failures.add(!ok);
  errors.add(ok ? 0 : 1);
  latency.add(res.timings.duration, { operation });
  if (!ok) return null;
  if (binary || res.status === 204) return { res };
  try {
    return { res, data: res.json() };
  } catch {
    check(false, { 'valid JSON': Boolean });
    return null;
  }
}

function addItem(user) {
  return send('add', 'cart/items', {
    method: 'POST',
    token: user.token,
    body: { product_id: user.product },
    status: [200, 201],
  })?.data;
}

function shop(user) {
  const token = user.token;
  const items = send('catalog', 'products')?.data?.items;
  if (!check(items, { 'catalog populated': (a) => a?.length > 0 })) return false;
  sleep(0.3 + Math.random());
  const detail = send('detail', 'products/' + user.product)?.data;
  if (!check(detail, { 'correct product': (d) => d?.id === user.product })) return false;
  // Fetch a few actual image sheets without retaining the binary response per VU.
  if (
    __ITER === 0 &&
    __VU % 10 === 1 &&
    detail.image_url &&
    !send('image', detail.image_url, { binary: true })
  )
    return false;
  sleep(0.3 + Math.random());
  const item = addItem(user);
  if (!item?.cart_item_id) return false;
  const cart = send('cart', 'cart', { token })?.data;
  const own = check(cart, {
    'cart contains selected item': (c) => c?.items?.some((i) => i.product_id === user.product),
  });
  const history = send('notifications', 'notifications', { token });
  const orders = send('orders', 'orders', { token });
  const removed = send('remove', 'cart/items/' + item.cart_item_id, {
    method: 'DELETE',
    token,
    status: [204],
  });
  return Boolean(own && history && orders && removed);
}

// Per-VU state. The Compose gateway is HTTP inside the load network, so pass
// the previous cookie explicitly. Browser Secure flags remain unchanged.
let refreshToken;
function auth(user) {
  const login = profile === 'auth';
  const result = send(login ? 'login' : 'refresh', login ? 'auth/login' : 'auth/refresh', {
    method: 'POST',
    body: login ? user : undefined,
    cookies:
      refreshToken || user.refresh
        ? { rewear_refresh: { value: refreshToken || user.refresh, replace: true } }
        : {},
  });
  if (!result) return false;
  const next = result.res.cookies.rewear_refresh?.[0]?.value;
  const previous = refreshToken || user.refresh;
  if (next) refreshToken = next;
  return check(result.data, {
    'session belongs to customer': (d) => (login ? d?.user?.email === user.email : d?.user?.id === user.id),
    'access token issued for 900s': (d) => Boolean(d?.access_token) && d.expires_in === 900,
    'refresh cookie rotated': () => Boolean(next) && next !== previous,
  });
}

function checkout(user) {
  const race = profile === 'race';
  const body = {
    recipient: 'Нагрузочный тест',
    address: 'Тестовый адрес',
    expected_total_minor: user.price,
    payment_result: race ? 'SUCCESS' : 'DECLINED',
  };
  const submission = send('checkout', 'orders', {
    method: 'POST',
    token: user.token,
    body,
    status: [201, 202],
    headers: { 'Idempotency-Key': `${__ENV.RUN_ID}-${__VU}-${__ITER}` },
  });
  let order = submission?.data;
  if (!order?.order_id) return false;
  // Resolve accepted operations for the test verdict, outside checkout latency.
  const path = 'orders/' + order.order_id;
  const until = Date.now() + 35000;
  while (order?.status === 'PROCESSING' && Date.now() < until) {
    sleep(1);
    order = send('status', path, { token: user.token })?.data;
  }
  if (!race)
    return check(order, {
      'simulated decline': (o) => o?.status === 'CANCELLED' && o.reason === 'PAYMENT_DECLINED',
    });
  const won =
    order?.status === 'CONFIRMED' && order.items?.length === 1 && order.items[0].product_id === user.product;
  const lost = order?.status === 'CANCELLED' && order.reason === 'PRODUCT_UNAVAILABLE';
  winners.add(won ? 1 : 0);
  losers.add(lost ? 1 : 0);
  return check(order, { 'terminal result for the contested item': () => won || lost });
}

function notifications(user) {
  let acked = false,
    started = 0,
    opened = 0;
  const response = ws.connect(
    'ws://gateway/hubs/notifications',
    {
      headers: { Authorization: 'Bearer ' + user.token },
      tags: { name: 'notifications hub' },
    },
    (socket) => {
      const sendFrame = (packet) => socket.send(JSON.stringify(packet) + '\x1e');
      const invoke = (target, sequence, id) =>
        sendFrame({ type: 1, target, arguments: [sequence], invocationId: id });
      socket.on('open', () => {
        opened = Date.now();
        sendFrame({ protocol: 'json', version: 1 });
      });
      let handshake = false;
      socket.on('message', (data) => {
        for (const frame of data.split('\x1e').filter(Boolean)) {
          const packet = JSON.parse(frame);
          if (!handshake) {
            if (packet.error) {
              socket.close();
              return;
            }
            handshake = true;
            invoke('Resume', 0, 'resume');
          } else if (packet.type === 3 && packet.invocationId === 'resume' && !packet.error) {
            started = Date.now();
            if (!addItem(user)) socket.close();
          } else if (packet.target === 'NotificationCreated') {
            const n = packet.arguments[0];
            if (
              n.type === 'CartItemAdded' &&
              n.payload.product_id === user.product &&
              n.sequence === 1 &&
              started
            ) {
              pushDelay.add(Date.now() - started);
              invoke('Ack', n.sequence, 'ack');
            }
          } else if (packet.type === 3 && packet.invocationId === 'ack' && !packet.error && !acked) {
            acked = true;
            deliveries.add(1);
          }
        }
      });
      socket.setTimeout(() => socket.close(), seconds * 1000);
    },
  );
  return check(response, {
    'WebSocket upgraded': (r) => r?.status === 101,
    'push received and acknowledged': () => acked,
    'connection held': () => opened > 0 && Date.now() - opened >= seconds * 1000 - 250,
  });
}

export default function () {
  const user = customers[exec.vu.idInTest - 1];
  const operation = { shop, auth, refresh: auth, checkout, race: checkout, ws: notifications }[profile];
  const ok = operation(user);
  completed.add(ok ? 1 : 0);
  check(ok, { 'scenario completed': Boolean });
  if (!once) sleep(1 + Math.random() * 2);
}

export function teardown() {
  if (profile === 'race') {
    const item = send('final_product', 'products/' + customers[0].product)?.data;
    check(item, { 'contested product sold': (p) => p?.status === 'SOLD' });
  }
}
