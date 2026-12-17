const icon = (name) =>
  '<svg aria-hidden="true" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round">' +
  {
    heart: '<path d="M12 21 3 12C-3 5 7-2 12 6 17-2 27 5 21 12Z"/>',
    bag: '<path d="M4 8H20L21 22H3Z M8 10V6a4 4 0 0 1 8 0v4"/>',
    person: '<circle cx="12" cy="7" r="4.5"/><path d="M3 22a9 9 0 0 1 18 0"/>',
    flash:
      '<path stroke="none" fill="currentColor" d="M12 0C13 10 14 11 24 12C14 13 13 14 12 24C11 14 10 13 0 12C10 11 11 10 12 0"/>',
  }[name] +
  '</svg>';
const itemURL = (id) => 'product.html?id=' + id;
const demoId = (i) => '40000000-0000-0000-0000-' + String(i + 1).padStart(12, '0');
const barcode = (i) => `<img class="barcode" src="code${i + 1}.svg" alt="">`;
const uuidPattern = /^[a-f\d]{8}-(?:[a-f\d]{4}-){3}[a-f\d]{12}$/i;
let page,
  params,
  listing = [];
function photo(p) {
  const id = p.id || p.product_id;
  const url = p.image_url;
  if (!url || !/^\/media\/images\/[0-9a-f-]{36}$/.test(url))
    return '<span class="pic no-photo">ReWear</span>';
  // The original design stores the fashion cutouts on three 3×2 sheets.
  if (url.startsWith('/media/images/50000000-0000-0000-0000-')) {
    const n = Number(id.slice(-2)) - 1;
    const i = n < 15 ? n : ([0, 1, 3, 4, 7, 9][n - 15] ?? 0);
    return `<span class="pic" role="img" aria-label="${safe(p.title)}" style="background-image:url(${url});background-position:${(i % 3) * 50}% ${i < 3 || i % 6 < 3 ? 100 : 0}%"></span>`;
  }
  return `<img class="pic single" src="${url}" alt="${safe(p.title)}" onerror="this.outerHTML='<span class=&quot;pic no-photo&quot;>ReWear</span>'">`;
}
const card = (p, i) => `<article class="card"><a href="${itemURL(p.id)}"><div class="frame">${photo(p)}</div>
 ${barcode(i % 15)}<div class="caption"><b>${safe(p.title)}</b><strong>${p.status === 'AVAILABLE' ? money(p.price_minor) : statusText[p.status]}</strong><small>${safe(p.size)}</small></div></a></article>`;
function about() {
  show(
    'О ReWear',
    '<p>Винтажный магазин в формате глянцевого журнала. Нажмите на заголовок с обложки, чтобы рассмотреть вещь.</p><p>Каждая вещь в одном экземпляре. Корзина вмещает до 10 вещей. Резерв появляется при оформлении.</p><p>Оплата тестовая. Деньги не списываются.</p>',
  );
}
function header() {
  $('header').innerHTML =
    `<nav><a href="index.html#shop">Каталог</a><button class="about" onclick="about()">О проекте</button></nav>
 <a class="brand" href="index.html">ReWear</a>
 <nav><a href="profile.html" aria-label="${session ? 'Профиль' : 'Войти'}" class="${page === 'profile' ? 'current' : ''}">${icon('person')}<span>${session ? 'Профиль' : 'Войти'}</span></a>
 <a href="cart.html" aria-label="Корзина (${bag.items.length})" class="${page === 'cart' ? 'current' : ''}">${icon('bag')}<span>Корзина</span> (${bag.items.length})</a></nav>`;
}
function setFilters(values) {
  const query = new URLSearchParams(Object.entries(values).filter(([, v]) => v !== '' && v != null));
  navigate('index.html?' + query + '#shop');
}
function filters() {
  const field = (key, label, type = 'text') =>
    `<label>${label}<input type="${type}" name="${key}" value="${safe(params.get(key))}" min="0" step="0.01"></label>`;
  show(
    'Фильтры',
    `<form>${field('category', 'Категория')}${field('size', 'Размер')}
 <div class="line">${field('from', 'Цена от, ₽', 'number')}${field('to', 'Цена до, ₽', 'number')}</div>
 <button class="action">Показать вещи</button></form>`,
  );
  modal.querySelector('form').onsubmit = (e) => {
    e.preventDefault();
    const values = Object.fromEntries(new FormData(e.target));
    if (values.from && values.to && +values.from > +values.to)
      return report(new Error('Верхняя граница цены меньше нижней.'));
    modal.close();
    setFilters(values);
  };
}
function paginate(n, total, size) {
  return total > size
    ? `<nav class="pagination">${n > 1 ? `<a href="?${safe(new URLSearchParams({ ...Object.fromEntries(params), page: n - 1 }))}${page === 'index' ? '#shop' : '#notifications'}">← Назад</a>` : ''}
 <b>${n} из ${Math.ceil(total / size)}</b>
 ${n * size < total ? `<a href="?${safe(new URLSearchParams({ ...Object.fromEntries(params), page: n + 1 }))}${page === 'index' ? '#shop' : '#notifications'}">Далее →</a>` : ''}</nav>`
    : '';
}
async function catalog(rev) {
  const saved = await request('catalog/pages/home');
  if (generation !== rev) return;
  const preset = saved.presets.find(
    (p) => p.id === params.get('preset') || (params.get('accessories') && p.title === 'Аксессуары'),
  );
  const cover = params.has('cover');
  const manual = ['size', 'category', 'from', 'to'].some((k) => params.has(k));
  const sorting = $('#sorting');
  sorting.value = params.get('sort') || 'price_asc';
  sorting.onchange = () => setFilters({ ...Object.fromEntries(params), sort: sorting.value, page: null });
  $('#tabs').innerHTML =
    `<button aria-pressed="${!preset && !cover && !manual}" onclick="setFilters({})">Все вещи</button>
   ${saved.presets.map((p) => `<button aria-pressed="${preset === p}" onclick="setFilters({preset:'${p.id}'})">${safe(p.title)}</button>`).join('')}
   <button aria-pressed="${cover}" onclick="setFilters({cover:1})">С обложки</button>
   <button aria-pressed="${manual}" onclick="filters()">Фильтры +</button>`;
  const query = new URLSearchParams();
  if (preset) {
    if (sorting.value === preset.sort) {
      query.set('preset_id', preset.id);
      query.set('page_id', saved.page_id);
    } else {
      for (const [key, value] of Object.entries(preset.filters)) if (value != null) query.set(key, value);
      query.set('sort', sorting.value);
    }
  } else {
    for (const name of ['category', 'size', 'sort']) if (params.has(name)) query.set(name, params.get(name));
    for (const [name, key] of [
      ['from', 'min_price_minor'],
      ['to', 'max_price_minor'],
    ])
      if (params.has(name)) query.set(key, Math.round(Number(params.get(name)) * 100));
  }
  if (params.has('page')) query.set('page', params.get('page'));
  let result;
  if (cover) {
    const items = await Promise.all([9, 11, 10, 14, 13, 12].map((i) => request('products/' + demoId(i))));
    result = { items, total: items.length, page: 1 };
  } else result = await request('products?' + query);
  if (generation !== rev) return;
  listing = result.items;
  if (cover && sorting.value === 'price_desc') listing.sort((a, b) => b.price_minor - a.price_minor);
  if (cover && sorting.value === 'price_asc') listing.sort((a, b) => a.price_minor - b.price_minor);
  listing.forEach((p) => products.set(p.id, p));
  $('sup').textContent = '(' + result.total + ')';
  $('#shop .grid').innerHTML = listing.map(card).join('') || '<p>По этим фильтрам вещей нет.</p>';
  $('#shop').insertAdjacentHTML('beforeend', paginate(result.page, result.total, 20));
}
function randomItem() {
  const pool = listing.filter((p) => p.status === 'AVAILABLE');
  if (!pool.length) return toast('Выберите другую подборку');
  navigate(itemURL(pool[Math.floor(Math.random() * pool.length)].id));
}
async function product(rev) {
  const id = params.get('id');
  if (!uuidPattern.test(id)) throw new Error('Вещь не найдена');
  const p = await request('products/' + id);
  if (generation !== rev) return;
  products.set(id, p);
  document.title = p.title + ' — ReWear';
  const pos = listing.findIndex((p) => p.id === id);
  const next = (step) => itemURL(listing[(pos + step + listing.length) % listing.length].id);
  const inCart = bag.items.some((i) => i.product_id === id);
  content.innerHTML = `<section class="spread">
 <div class="poster" data-enter><a class="back" href="index.html#shop">← Каталог</a>
 <button class="zoom" aria-label="Увеличить фото" onclick="enlarge('${id}')">${photo(p)}<span>＋</span></button>
 ${pos < 0 || listing.length < 2 ? '' : `<nav><a href="${next(-1)}" aria-label="Предыдущая вещь">←</a> Листать <a href="${next(1)}" aria-label="Следующая вещь">→</a></nav>`}</div>
 <div class="copy"><div class="line"><b>REWEAR ★ ВИНТАЖ</b>${session?.user.role === 'admin' && p.status === 'AVAILABLE' ? '<button class="under" onclick="editProduct(true)">Изменить</button>' : ''}</div>
 <h1>${safe(p.title)}</h1><strong class="price">${money(p.price_minor)}</strong><p>${safe(p.description)}</p>
 <dl>${[
   ['Размер', p.size],
   ['Бренд', p.brand],
   ['Состояние', p.condition],
   ['Наличие', p.status === 'AVAILABLE' ? '1 экземпляр' : statusText[p.status]],
 ]
   .map(([key, v]) => `<div><dt>${key}</dt><dd>${safe(v)}</dd></div>`)
   .join('')}</dl>
 ${p.status !== 'AVAILABLE' ? '<a class="action" href="index.html#shop">Другие вещи</a>' : inCart ? '<a class="action" href="cart.html">В корзине · Перейти →</a>' : `<button class="action" onclick="add('${id}',this)">Добавить в корзину ${icon('bag')}</button>`}
 <div class="line sku">${barcode(0)}</div></div></section>`;
}
function enlarge(id) {
  modal.className = 'viewer';
  modal.innerHTML = `<button aria-label="Закрыть фото" onclick="modal.close()">${photo(products.get(id))}<b>×</b></button>`;
  modal.showModal();
}
async function add(id, button) {
  if (!session) return login(false, () => add(id, button));
  button.disabled = true;
  try {
    await request('cart/items', 'POST', { product_id: id });
    await refreshCart();
    if (page === 'product') await product(generation);
  } catch (e) {
    button.disabled = false;
    report(e);
  }
}
function editProduct(edit = false) {
  const p = edit ? products.get(params.get('id')) : {};
  const field = (key, name) =>
    `<label>${name}<input required maxlength="160" name="${key}" value="${safe(p[key])}"></label>`;
  show(
    edit ? 'Изменить вещь' : 'Новая вещь',
    `<form>
 ${field('title', 'Название')}<div class="line">${field('category', 'Категория')}${field('size', 'Размер')}</div>
 <div class="line">${field('brand', 'Бренд')}${field('condition', 'Состояние')}</div>
 <label>Описание<textarea required maxlength="4000" name="description">${safe(p.description)}</textarea></label>
 <label>Цена, ₽<input type="number" step="0.01" min="0.01" max="1000000000" required name="price" value="${edit ? p.price_minor / 100 : ''}"></label>
 <label>Фото до 5 МБ<input name="file" type="file" accept="image/jpeg,image/png,image/webp"></label>
 <button class="action">Сохранить</button></form>`,
  );
  let id = p.id;
  modal.querySelector('form').onsubmit = (e) => {
    e.preventDefault();
    submit(e.target, async ({ price, file, ...body }) => {
      body.price_minor = Math.round(Number(price) * 100);
      if (file.size > 5242880) throw new Error('Максимальный размер файла 5 МБ');
      if (file.size) {
        const data = new FormData();
        data.append('file', file);
        body.image_id = (await request('images', 'POST', data)).image_id;
      }
      if (!id) {
        const { image_id, ...fields } = body;
        id = (await request('admin/products', 'POST', fields)).product_id;
        if (image_id) await request('admin/products/' + id, 'PATCH', { image_id });
      } else await request('admin/products/' + id, 'PATCH', body);
      modal.close();
      navigate(itemURL(id));
    });
  };
}
async function home(rev) {
  content.innerHTML = `<section class="cover" data-enter>
 <h1>ReWear</h1><div class="issue">№ 01 / ДЕКАБРЬ<br>МОСКВА ★ L.A.</div>
 <a class="fur" href="${itemURL(demoId(10))}">ШУБА<br><i>на голые плечи!</i></a>
 <a class="glasses" href="${itemURL(demoId(11))}">Вижу мир<br>в розовом<small>ОЧКИ СО СТРАЗАМИ</small></a>
 <a class="shine" href="${itemURL(demoId(9))}">${icon('flash')}Блеск!<small>ТОП В ПАЙЕТКАХ</small></a>
 <a class="night" href="#shop"><i>После</i><br>ПОЛУНОЧИ</a>
 <a class="jeans" href="${itemURL(demoId(13))}">ТАЛИЯ НИЖЕ!<i>Клёш возвращается</i></a>
 <a class="code" href="?cover=1#shop">ВЕЩИ С ОБЛОЖКИ ${barcode(-1)}</a>
 <a class="visit" href="#shop">В каталог ↘</a></section>
 <a class="feature" href="?accessories=1#shop">
 <h2>Что в моей<br><i>сумочке?</i></h2>
 <span>Смотреть аксессуары ↗</span></a>
 <section id="shop"><div class="line"><h2>Каталог <sup></sup></h2>
 <select id="sorting" aria-label="Сортировка"><option value="price_asc">Сначала дешевле</option><option value="price_desc">Сначала дороже</option></select></div>
 <nav id="tabs"></nav><button class="lucky" onclick="randomItem()">Случайная находка ↗</button><div class="grid"></div></section>
 <footer><a class="brand" href="#">ReWear</a><button onclick="about()">О проекте</button><a href="#">Наверх ↑</a></footer>`;
  await catalog(rev);
}
