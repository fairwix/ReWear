let checkoutPending = false;
let currentOrder;
async function cart(rev) {
  await refreshCart();
  const snapshot = bag;
  const items = await Promise.all(
    snapshot.items.map(async (item) => {
      let p = products.get(item.product_id);
      if (!p && item.status !== 'NOT_FOUND') p = await request('products/' + item.product_id);
      return { ...p, ...item };
    }),
  );
  if (generation !== rev || snapshot !== bag) return;
  const canBuy = items.length > 0 && items.every((i) => i.status === 'AVAILABLE');
  content.innerHTML = `<section class="cart"><div class="basket"><h1 data-enter>Корзина</h1>
   ${
     items
       .map(
         (
           i,
         ) => `<article class="row"><a href="${itemURL(i.product_id)}">${photo(i)}<div><b>${safe(i.title || 'Нет в продаже')}</b>
   <small>${safe(i.size)} · ${statusText[i.status]}</small></div></a><div><strong>${money(i.price_minor)}</strong>
   <button onclick="removeItem('${i.cart_item_id}')">Убрать</button></div></article>`,
       )
       .join('') || '<h2>Пока <i>пусто!</i></h2><p>Примерим что-нибудь с обложки?</p>'
   }
   <a class="under" href="index.html#shop">← Вернуться в каталог</a></div>
   <aside class="cash"><div class="receipt"><div class="brand">ReWear</div>
   <div class="line"><b>КАССА № 01</b><span>ВЕЩЕЙ · ${items.length} / 10</span></div>
   ${items.map((i) => `<div class="line"><span>${safe(i.title)}</span><strong>${money(i.price_minor)}</strong></div>`).join('')}
   <div class="line bill">Итого <b>${money(snapshot.total_minor)}</b></div>
   ${
     canBuy
       ? '<button class="action" onclick="checkout()">Оформить заказ</button><p>Тестовая оплата. Деньги не спишутся.</p>'
       : items.length
         ? '<p>Уберите недоступные вещи, чтобы оформить заказ.</p>'
         : '<a class="action" href="index.html#shop">В каталог</a>'
   }
   ${barcode(-1)}<i>Merci!</i></div></aside></section>`;
}
async function removeItem(id) {
  try {
    await request('cart/items/' + id, 'DELETE');
    await render(false);
  } catch (e) {
    report(e);
  }
}
function checkout() {
  const initial = bag;
  show(
    'Оформление',
    `<form>
    <label>Получатель<input required maxlength="160" name="recipient" autocomplete="name"></label>
    <label>Адрес<input required maxlength="500" name="address" autocomplete="street-address"></label>
    <label>Тестовая оплата<select name="payment_result"><option value="SUCCESS">Успешная оплата</option><option value="DECLINED">Отказ банка</option></select></label>
    <button class="action">Подтвердить за ${money(initial.total_minor)}</button></form>`,
  );
  let key, previous;
  modal.querySelector('form').onsubmit = (e) => {
    e.preventDefault();
    submit(e.target, async (fields) => {
      const body = { ...fields, expected_total_minor: initial.total_minor };
      const fingerprint = JSON.stringify(body);
      if (fingerprint !== previous) {
        key = crypto.randomUUID();
        previous = fingerprint;
      }
      checkoutPending = true;
      try {
        const result = await request('orders', 'POST', body, { 'Idempotency-Key': key });
        modal.close();
        navigate('order.html?id=' + result.order_id);
        refreshCart().catch(report);
      } finally {
        checkoutPending = false;
      }
    });
  };
}
function orderInfo(o) {
  return `<article class="order">
   <div class="line"><b>№ ${o.order_id.slice(0, 8)}</b><time>${date(o.created_at)}</time></div>
   <h2>${statusText[o.status]}</h2>
   ${o.reason ? `<p>${safe(reason[o.reason])}</p>` : ''}
   ${o.items.map((i) => `<a class="row" href="${itemURL(i.product_id)}"><b>${safe(i.title)}</b><strong>${money(i.price_minor)}</strong></a>`).join('')}
   <h3>Итого ${money(o.total_minor)}</h3>
   ${o.status === 'PROCESSING' ? '<p>Статус обновится автоматически.</p>' : ''}</article>`;
}
async function profile(rev) {
  const single = page === 'order',
    history = location.hash === '#notifications';
  let panel;
  if (single) {
    if (!uuidPattern.test(params.get('id'))) throw new Error('Заказ не найден');
    const order = await request('orders/' + params.get('id'));
    if (generation !== rev) return;
    currentOrder = order;
    panel = orderInfo(order) + '<a href="cart.html" class="under">Перейти в корзину →</a>';
  } else if (history) {
    const n = Math.max(1, Number(params.get('page')) || 1);
    const list = await request('notifications?page=' + n);
    panel =
      list.items
        .map(
          (
            ev,
          ) => `<a class="event" href="${ev.payload.order_id ? 'order.html?id=' + ev.payload.order_id : itemURL(ev.payload.product_id)}">
      <b>${safe(message(ev))}</b><time>${date(ev.created_at)}</time>
      <small>${ev.last_sent_at ? 'Отправлено ' + date(ev.last_sent_at) : 'Без отметки об отправке'}</small></a>`,
        )
        .join('') || '<h2>Пока нет уведомлений</h2>';
    panel += paginate(n, list.total, 20);
  } else {
    const orders = await request('orders');
    panel =
      orders.items
        .map(
          (
            o,
          ) => `<a class="event" href="order.html?id=${o.order_id}"><b>№ ${o.order_id.slice(0, 8)} · ${statusText[o.status]}</b>
     <time>${date(o.created_at)}</time><strong>${money(o.total_minor)} →</strong></a>`,
        )
        .join('') || '<h2>Заказов пока нет</h2><a class="action" href="index.html#shop">В каталог</a>';
  }
  if (generation !== rev) return;
  content.innerHTML = `<section class="account">
    <aside data-enter><h1><i>Мой</i> Профиль</h1>
    <div class="pass"><div class="line"><span class="brand">ReWear</span> CLUB MEMBER</div>
    <div class="identity"><div class="portrait face2"></div><div><small>${session.user.role === 'admin' ? 'АДМИНИСТРАТОР' : 'ПОКУПАТЕЛЬ'}</small><h2>${safe(session.email)}</h2></div></div>
    <div class="line">${barcode(-1)}<button onclick="logout()">Выйти</button></div></div>
    <div class="autograph">Love, ReWear ${icon('heart')}</div>
    ${session.user.role === 'admin' ? '<button class="action" onclick="editProduct()">Добавить вещь</button>' : ''}
    <a href="index.html#shop" class="under">В каталог</a></aside>
    <div class="locker"><nav><a href="profile.html#orders" aria-current="${!history}">Заказы</a><a href="profile.html#notifications" aria-current="${history}">Уведомления</a></nav>${panel}</div></section>`;
}
async function reconcile() {
  if (!session) return;
  if (page === 'cart') return render(false);
  await refreshCart();
  if (['product', 'profile', 'order'].includes(page)) await render(false);
}
async function onEvent(event) {
  if (checkoutPending) return;
  if (event.type.startsWith('Cart') || event.type === 'OrderConfirmed') {
    if (page === 'cart') return render(false);
    await refreshCart();
    if (page === 'product' && params.get('id') === event.payload.product_id) return render(false);
  }
  if (page === 'profile' && (location.hash === '#notifications' || event.payload.order_id))
    return render(false);
  if (
    page === 'order' &&
    params.get('id') === event.payload.order_id &&
    (currentOrder?.status === 'PROCESSING' || !currentOrder)
  )
    return render(false);
}
function navigate(path) {
  const url = new URL(path, location.href);
  if (url.origin !== location.origin) return;
  history.pushState({}, '', url);
  render();
}
async function render(scroll = true) {
  const rev = ++generation;
  page = location.pathname.split('/').pop().split('.')[0] || 'index';
  params = new URLSearchParams(location.search);
  if (page !== 'order' || currentOrder?.order_id !== params.get('id')) currentOrder = null;
  document.title =
    { index: 'Винтажная одежда', cart: 'Корзина', profile: 'Профиль', order: 'Заказ', product: 'Карточка' }[
      page
    ] + ' — ReWear';
  header();
  if (!session && ['profile', 'order', 'cart'].includes(page)) {
    content.innerHTML =
      '<section class="gate"><h1>ReWear</h1><button class="action" onclick="login()">Войти</button><a href="index.html#shop" class="under">В каталог</a></section>';
    return login();
  }
  try {
    await { index: home, product, cart, profile, order: profile }[page](rev);
    if (generation !== rev || !scroll) return;
    if (location.hash === '#shop') $('#shop')?.scrollIntoView();
    else if (
      (page === 'order' || location.hash === '#notifications') &&
      window.matchMedia('(max-width:760px)').matches
    )
      $('.locker')?.scrollIntoView();
    else window.scrollTo(0, 0);
  } catch (e) {
    if (rev !== generation) return;
    content.innerHTML = `<section class="gate"><h2>Не удалось открыть страницу</h2><p>${safe(e.message)}</p>
      <button class="action" onclick="render()">Повторить</button><a class="under" href="/">Вернуться в магазин</a></section>`;
  }
}
document.addEventListener('click', (e) => {
  const a = e.target.closest('a[href]');
  if (
    !a ||
    a.origin !== location.origin ||
    e.ctrlKey ||
    e.metaKey ||
    e.shiftKey ||
    e.altKey ||
    a.hash === '#content'
  )
    return;
  e.preventDefault();
  modal.close();
  $('#notice').hidden = true;
  navigate(a.href);
});
window.addEventListener('popstate', () => {
  modal.close();
  render();
});
window.addEventListener('pageshow', (e) => {
  if (e.persisted) reconcile().catch(report);
});
render();
