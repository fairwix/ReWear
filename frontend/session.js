const $ = (selector) => document.querySelector(selector);
const content = $('main');
const modal = $('dialog');
const money = (v) => (v == null ? '—' : (v / 100).toLocaleString('ru-RU') + ' ₽');
const safe = (value) =>
  String(value ?? '')
    .replaceAll('&', '&amp;')
    .replaceAll('<', '&lt;')
    .replaceAll('>', '&gt;')
    .replaceAll('"', '&quot;');
const date = (value) => new Date(value).toLocaleString('ru-RU', { dateStyle: 'short', timeStyle: 'short' });
const reason = {
  PRICE_CHANGED: 'Цена изменилась. Проверьте сумму в корзине.',
  PAYMENT_DECLINED: 'Оплата отклонена. Вещи остались в корзине.',
  PRODUCT_UNAVAILABLE: 'Одну из вещей уже забрали.',
};
const statusText = {
  AVAILABLE: 'В наличии',
  RESERVED: 'В резерве',
  SOLD: 'Продано',
  NOT_FOUND: 'Нет в продаже',
  PROCESSING: 'В обработке',
  CONFIRMED: 'Заказ подтверждён',
  CANCELLED: 'Заказ отменён',
};
const message = (n) =>
  ({
    CartItemAdded: 'Товар добавлен в корзину',
    CartItemAvailabilityChanged: {
      AVAILABLE: 'Вещь снова доступна',
      RESERVED: 'Вещь в резерве',
      SOLD: 'Вещь продана',
    }[n.payload.status],
    OrderReserved: 'Вещи в резерве на сумму ' + money(n.payload.total_minor),
    OrderConfirmed: 'Заказ подтверждён · ' + money(n.payload.total_minor),
    OrderCancelled: 'Заказ отменён. ' + (reason[n.payload.reason] || ''),
  })[n.type];
let session, socket, expiry, retry, toastTimer;
let bag = { items: [], total_minor: 0 };
let generation = 0;
const products = new Map();

// Close on a backdrop tap. A drag that starts inside an input keeps the form open.
let backdropPress = false;
function outsideDialog(event) {
  const box = modal.getBoundingClientRect();
  return (
    event.clientX < box.left ||
    event.clientX > box.right ||
    event.clientY < box.top ||
    event.clientY > box.bottom
  );
}
modal.addEventListener('pointerdown', (e) => {
  backdropPress = outsideDialog(e);
});
modal.addEventListener('click', (e) => {
  if (backdropPress && e.target === modal && outsideDialog(e)) modal.close();
  backdropPress = false;
});
function show(title, html) {
  modal.className = '';
  modal.innerHTML = `<div class="folio"><span class="brand">ReWear</span> <span>№ 01 ★ Декабрь</span></div>
  <div class="line dialog-head"><h2 id="modalTitle">${safe(title)}</h2><button aria-label="Закрыть" onclick="modal.close()">×</button></div>${html}<p role="alert"></p>`;
  if (!modal.open) modal.showModal();
  modal.scrollTop = 0;
  if (matchMedia('(pointer:fine)').matches) modal.querySelector('input')?.focus({ preventScroll: true });
}
function toast(text, href) {
  clearTimeout(toastTimer);
  const el = $('#notice');
  el.innerHTML = href ? `<a href="${safe(href)}">${safe(text)}</a>` : safe(text);
  el.hidden = false;
  toastTimer = setTimeout(() => {
    el.hidden = true;
  }, 4000);
}
function report(error) {
  if (error.name === 'AbortError') return;
  const text =
    error instanceof TypeError ? 'Не удалось связаться с магазином. Попробуйте ещё раз.' : error.message;
  const alert = modal.querySelector('[role=alert]');
  if (modal.open && alert) {
    alert.textContent = text;
    alert.scrollIntoView({ block: 'nearest' });
  } else toast(text);
}
async function request(path, method = 'GET', body, headers = {}) {
  const current = session;
  if (current) headers.Authorization = 'Bearer ' + current.access_token;
  if (body && !(body instanceof FormData)) {
    headers['Content-Type'] = 'application/json';
    body = JSON.stringify(body);
  }
  const response = await fetch('/api/' + path, { method, headers, body });
  if (current !== session) throw new DOMException('Session changed', 'AbortError');
  if (response.status === 204) return;
  const data = await response.json().catch(() => ({}));
  if (!response.ok) {
    if (response.status === 401 && current) logout();
    throw new Error(data.error?.message || 'Сервис временно недоступен. Повторите попытку.');
  }
  return data;
}
async function submit(form, action) {
  const button = form.querySelector('button.action');
  if (button.disabled) return;
  button.disabled = true;
  const error = form.parentElement.querySelector('[role=alert]');
  if (error) error.textContent = '';
  try {
    await action(Object.fromEntries(new FormData(form)));
  } catch (e) {
    report(e);
  } finally {
    button.disabled = false;
  }
}
function login(register = false, after = render) {
  const email = modal.open ? modal.querySelector('[name=email]')?.value : '';
  show(
    register ? 'Регистрация' : 'Вход',
    `<form>
    <label>Почта<input required name="email" type="email" placeholder="name@example.com" value="${safe(email)}" autocomplete="email"></label>
    <div class="password"><label>Пароль<input required name="password" type="password" minlength="8" maxlength="72" autocomplete="${register ? 'new' : 'current'}-password"></label><button type="button" class="reveal" aria-label="Показать пароль" aria-pressed="false">${icon('eye')}</button></div>
    ${register ? '<p class="hint">От 8 до 72 байт. Буквы кириллицы занимают по два байта.</p>' : ''}
    <button class="action">${register ? 'Зарегистрироваться' : 'Войти'}</button>
    <button type="button" class="under">${register ? 'Уже есть аккаунт' : 'Создать аккаунт'}</button>
  </form>`,
  );
  modal.querySelector('.reveal').onclick = (e) => {
    const input = modal.querySelector('[name=password]');
    input.type = input.type === 'password' ? 'text' : 'password';
    e.currentTarget.setAttribute('aria-pressed', input.type === 'text');
  };
  modal.querySelector('.under').onclick = () => login(!register, after);
  modal.querySelector('form').onsubmit = (e) => {
    e.preventDefault();
    submit(e.target, async (fields) => {
      if (register) await request('auth/register', 'POST', fields);
      const result = await request('auth/login', 'POST', fields);
      session = { ...result, email: fields.email };
      expiry = setTimeout(() => {
        logout();
        toast('Войдите снова, чтобы продолжить');
      }, result.expires_in * 1000);
      modal.close();
      header();
      connect();
      await refreshCart();
      await after();
    });
  };
}
function logout() {
  clearTimeout(expiry);
  clearTimeout(retry);
  session = null;
  socket?.close();
  socket = null;
  bag = { items: [], total_minor: 0 };
  $('#notice').hidden = true;
  modal.close();
  navigate('/');
}
let cartRevision = 0;
async function refreshCart() {
  if (!session) return;
  const rev = ++cartRevision;
  const result = await request('cart');
  if (rev !== cartRevision) return;
  bag = result;
  header();
}
function connect(attempt = 0) {
  if (!session) return;
  const current = session;
  const url = new URL('/hubs/notifications', location.origin);
  url.protocol = location.protocol === 'https:' ? 'wss:' : 'ws:';
  url.searchParams.set('access_token', session.access_token);
  const ws = (socket = new WebSocket(url));
  const key = 'rewear.cursor.' + session.user.id;
  let cursor = Number(sessionStorage.getItem(key)) || 0;
  let ready = false;
  let queue = Promise.resolve();
  const seen = new Set();
  const send = (message) => ws.send(JSON.stringify(message) + '\x1e');
  const call = (target, n) => send({ type: 1, target, arguments: [n] });
  ws.onopen = () => send({ protocol: 'json', version: 1 });
  // Process frames in sequence. Never acknowledge a later item while an earlier
  // one still needs its cart/order refresh.
  ws.onmessage = (e) => {
    queue = queue
      .then(() => receive(e))
      .catch((error) => {
        if (socket === ws) {
          report(error);
          ws.close();
        }
      });
  };
  async function receive(e) {
    if (socket !== ws || current !== session || ws.readyState !== WebSocket.OPEN) return;
    for (const frame of e.data.split('\x1e').filter(Boolean)) {
      const packet = JSON.parse(frame);
      if (!ready) {
        if (packet.error) {
          ws.close();
          return;
        }
        ready = true;
        call('Resume', cursor);
        if (attempt) await reconcile();
        continue;
      }
      if (packet.type === 6) {
        send({ type: 6 });
        continue;
      }
      if (packet.target !== 'NotificationCreated') continue;
      const n = packet.arguments[0];
      if (n.sequence <= cursor) continue;
      if (n.sequence !== cursor + 1) {
        ws.close();
        return;
      }
      if (!seen.has(n.id)) {
        await onEvent(n);
        if (socket !== ws || current !== session) return;
        seen.add(n.id);
        const path = n.payload.order_id ? 'order.html?id=' + n.payload.order_id : 'cart.html';
        if (n.type !== 'CartItemAvailabilityChanged' || n.payload.status !== 'SOLD') toast(message(n), path);
      }
      attempt = 0;
      cursor = n.sequence;
      sessionStorage.setItem(key, String(cursor));
      call('Ack', cursor);
    }
  }
  ws.onclose = () => {
    if (socket === ws && current === session)
      retry = setTimeout(() => connect(attempt + 1), Math.min(30000, 500 * 2 ** attempt));
  };
}
