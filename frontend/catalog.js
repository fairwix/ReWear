const icon = (name) =>
  '<svg aria-hidden="true" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round">' +
  {
    heart: '<path d="M12 21 3 12C-3 5 7-2 12 6 17-2 27 5 21 12Z"/>',
    bag: '<path d="M4 8H20L21 22H3Z M8 10V6a4 4 0 0 1 8 0v4"/>',
    person: '<circle cx="12" cy="7" r="4.5"/><path d="M3 22a9 9 0 0 1 18 0"/>',
    grid: '<path d="M3 3h7v7H3z M14 3h7v7h-7z M3 14h7v7H3z M14 14h7v7h-7z"/>',
    filters:
      '<path d="M2 7h3m6 0h11M2 17h11m6 0h3"/><circle cx="8" cy="7" r="3"/><circle cx="16" cy="17" r="3"/>',
    sort: '<path d="M2 5h20M2 12h14M2 19h8"/>',
    dice: '<rect x="3" y="3" width="18" height="18" rx="4"/><path stroke-width="3" stroke-linecap="round" d="M8 8h.01M16 8h.01M12 12h.01M8 16h.01M16 16h.01"/>',
    eye: '<path d="M2 12Q12 -3 22 12Q12 27 2 12Z"/><circle cx="12" cy="12" r="3"/>',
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
  listing = [],
  presets = [],
  activePreset;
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
const card = (p, i) => `<article class="card"><a href="${itemURL(p.id)}">
 <div class="frame">${photo(p)}
 ${p.status === 'AVAILABLE' ? '' : `<span class="stamp">${statusText[p.status]}</span>`}</div>
 <div class="caption"><b>${safe(p.title)}</b><strong>${money(p.price_minor)}</strong>
 <small>${safe(p.size)}</small>${barcode(i % 15)}</div></a></article>`;
function about() {
  show(
    'О ReWear',
    '<p>Винтажный магазин в формате глянцевого журнала. Нажмите на заголовок с обложки, чтобы рассмотреть вещь.</p><p>Каждая вещь в одном экземпляре. Корзина вмещает до 10 вещей. Резерв появляется при оформлении.</p><p>Оплата тестовая. Деньги не списываются.</p>',
  );
}
function header() {
  $('header').innerHTML =
    `<nav aria-label="Магазин"><a ${page === 'index' ? '' : 'data-return'} href="${page === 'index' ? 'index.html#shop' : catalogURL()}">${icon('grid')}Каталог</a><button class="about" onclick="about()">О проекте</button></nav>
 <a class="brand" href="index.html">ReWear${icon('flash')}</a>
 <nav aria-label="Личный кабинет"><a href="profile.html" aria-label="${session ? 'Профиль' : 'Войти'}" class="${page === 'profile' ? 'current' : ''}">${icon('person')}<span>${session ? 'Профиль' : 'Войти'}</span></a>
 <a href="cart.html" aria-label="Корзина (${bag.items.length})" class="${page === 'cart' ? 'current' : ''}">${icon('bag')}<span>Корзина</span><b class="count">${bag.items.length}</b></a></nav>`;
}
function setFilters(values) {
  const query = new URLSearchParams(
    Object.entries({ sort: params.get('sort'), ...values }).filter(([, v]) => v !== '' && v != null),
  );
  navigate('index.html?' + query + '#shop');
}
function filters() {
  const preset = activePreset?.filters || {};
  const initial = {
    category: params.get('category') ?? preset.category,
    size: params.get('size') ?? preset.size,
    from: params.get('from') ?? (preset.min_price_minor == null ? '' : preset.min_price_minor / 100),
    to: params.get('to') ?? (preset.max_price_minor == null ? '' : preset.max_price_minor / 100),
  };
  const choices = (name, label, placeholder, options) => {
    const values = [...new Set(options.filter(Boolean))];
    return `<div><label>${label}<input name="${name}" placeholder="${placeholder}" value="${safe(initial[name])}"></label>
      <div class="options" data-field="${name}">${values
        .map((v) => `<button type="button" aria-pressed="${v === initial[name]}">${safe(v)}</button>`)
        .join('')}</div></div>`;
  };
  const seen = [...products.values()];
  const categories = [...presets.map((p) => p.filters.category), ...seen.map((p) => p.category)];
  const order = ['XXS', 'XS', 'S', 'S–M', 'M', 'M–L', 'L', 'XL', 'XXL'];
  const rank = (v) => (order.includes(v) ? order.indexOf(v) : order.length);
  const sizes = [...presets.map((p) => p.filters.size), ...seen.map((p) => p.size)]
    .filter(Boolean)
    .sort((a, b) => rank(a) - rank(b) || a.localeCompare(b, 'ru', { numeric: true }));
  const field = (key, label) =>
    `<label>${label}<input type="number" inputmode="decimal" name="${key}" value="${safe(initial[key])}" min="0" step="0.01"></label>`;
  show(
    'Фильтры',
    `<form>
    ${choices('category', 'Категория', 'Все категории', categories)}
    ${choices('size', 'Размер', 'Любой', sizes)}
    <div class="line">${field('from', 'Цена от, ₽')}${field('to', 'Цена до, ₽')}</div>
    <button class="action">Показать вещи</button>
    <button class="under" type="button" onclick="modal.close();setFilters({})">Сбросить фильтры</button></form>`,
  );
  for (const group of modal.querySelectorAll('.options')) {
    const field = modal.querySelector('form').elements[group.dataset.field];
    field.oninput = () => {
      for (const button of group.children)
        button.setAttribute('aria-pressed', button.textContent === field.value);
    };
    group.onclick = (e) => {
      const button = e.target.closest('button');
      if (!button) return;
      field.value = field.value === button.textContent ? '' : button.textContent;
      field.oninput();
    };
  }
  modal.querySelector('form').onsubmit = (e) => {
    e.preventDefault();
    const values = Object.fromEntries(new FormData(e.target));
    values.category = values.category.trim();
    values.size = values.size.trim();
    if (values.from && values.to && +values.from > +values.to)
      return report(new Error('Верхняя граница цены меньше нижней.'));
    modal.close();
    setFilters(values);
  };
}
function paginate(n, total, size) {
  return total > size
    ? `<nav class="pagination">${n > 1 ? `<a href="?${safe(new URLSearchParams({ ...Object.fromEntries(params), page: n - 1 }))}${page === 'index' ? '#shop' : '#notifications'}">Назад</a>` : ''}
 <b>${n} из ${Math.ceil(total / size)}</b>
 ${n * size < total ? `<a href="?${safe(new URLSearchParams({ ...Object.fromEntries(params), page: n + 1 }))}${page === 'index' ? '#shop' : '#notifications'}">Далее</a>` : ''}</nav>`
    : '';
}
function clearFilter(key) {
  const values = Object.fromEntries(params);
  delete values[key];
  setFilters({ ...values, page: null });
}
async function catalog(rev) {
  $('#shop').setAttribute('aria-busy', 'true');
  $('.lucky').disabled = true;
  const saved = await request('catalog/pages/home');
  if (generation !== rev) return;
  presets = saved.presets;
  const preset = presets.find(
    (p) => p.id === params.get('preset') || (params.get('accessories') && p.title === 'Аксессуары'),
  );
  activePreset = preset;
  const cover = params.has('cover');
  const manual = ['size', 'category', 'from', 'to'].some((k) => params.has(k));
  const sorting = $('#sorting');
  sorting.value = params.get('sort') || 'price_asc';
  sorting.onchange = () => setFilters({ ...Object.fromEntries(params), sort: sorting.value, page: null });
  $('#tabs').innerHTML =
    `<button aria-pressed="${!preset && !cover && !manual}" onclick="setFilters({})">Все вещи</button>
   ${presets.map((p) => `<button aria-pressed="${preset === p}" onclick="setFilters({preset:'${p.id}'})">${safe(p.title)}</button>`).join('')}
   <button aria-pressed="${cover}" onclick="setFilters({cover:1})">С обложки</button>`;
  $('#filters').setAttribute('aria-pressed', manual);
  const fields = { category: 'Категория', size: 'Размер', from: 'От', to: 'До' };
  $('#applied').innerHTML = Object.entries(fields)
    .filter(([key]) => params.has(key))
    .map(
      ([key, title]) =>
        `<button onclick="clearFilter('${key}')">${title} ${safe(params.get(key))}${['from', 'to'].includes(key) ? ' ₽' : ''} <span aria-hidden="true">×</span></button>`,
    )
    .join('');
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
  $('#total').textContent = result.total;
  $('.lucky').disabled = !listing.some((p) => p.status === 'AVAILABLE');
  $('#shop .grid').innerHTML =
    listing.map(card).join('') ||
    '<div class="empty"><h3>Ничего не нашлось</h3><button class="under" onclick="setFilters({})">Показать все вещи</button></div>';
  $('#shop .pagination')?.remove();
  $('#shop').insertAdjacentHTML('beforeend', paginate(result.page, result.total, 20));
  $('#shop').setAttribute('aria-busy', 'false');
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
 <div class="poster" data-enter><a class="back" data-return href="${catalogURL()}">${history.state?.catalog?.url?.includes('?') ? 'К подборке' : 'К каталогу'}</a>
 <button class="zoom" aria-label="Увеличить фото" onclick="enlarge('${id}')">${photo(p)}<span>＋</span></button>
 ${pos < 0 || listing.length < 2 ? '' : `<nav aria-label="Вещи в подборке"><a href="${next(-1)}" aria-label="Предыдущая вещь">Назад</a> <b>${pos + 1} / ${listing.length}</b> <a href="${next(1)}" aria-label="Следующая вещь">Далее</a></nav>`}</div>
 <div class="copy"><div class="line byline"><b>REWEAR ★ ${safe(p.category || 'Винтаж')}</b>${session?.user.role === 'admin' && p.status === 'AVAILABLE' ? '<button class="under" onclick="editProduct(true)">Изменить</button>' : ''}</div>
 <h1>${safe(p.title)}</h1><strong class="price">${money(p.price_minor)}</strong><p>${safe(p.description)}</p>
 <dl>${[
   ['Размер', p.size],
   ['Бренд', p.brand],
   ['Состояние', p.condition],
   ['Наличие', p.status === 'AVAILABLE' ? '1 экземпляр' : statusText[p.status]],
 ]
   .map(([key, v]) => `<div><dt>${key}</dt><dd>${safe(v)}</dd></div>`)
   .join('')}</dl>
 ${p.status !== 'AVAILABLE' ? '<a class="action" href="index.html#shop">Другие вещи</a>' : inCart ? '<a class="action" href="cart.html">Перейти в корзину</a>' : `<button class="action" onclick="add('${id}',this)">Добавить в корзину ${icon('bag')}</button>`}
 <div class="line sku">${barcode(0)}<i>Love, ReWear ${icon('heart')}</i></div></div></section>`;
}
function enlarge(id) {
  modal.className = 'viewer';
  modal.innerHTML = `<button id="modalTitle" aria-label="Закрыть фото" onclick="modal.close()">${photo(products.get(id))}<b>×</b></button>`;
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
  // Reuse the cover and masthead while the user sorts or changes a selection.
  if ($('#shop')) return catalog(rev);
  content.innerHTML = `<section class="cover" data-enter>
 <h1>ReWear${icon('flash')}</h1>
 <div class="issue"><b>№ 01</b><span>Декабрь<br>Москва ★ L.A.</span></div>
 <a class="fur" href="${itemURL(demoId(10))}">ШУБА<br><i>на голые плечи!</i>
 <svg class="stroke" viewBox="0 0 220 16" aria-hidden="true"><path d="M2 14Q96 -1 218 6Q149 7 110 13" fill="none" stroke="currentColor" stroke-width="3" stroke-linecap="round"/></svg></a>
 <a class="glasses" href="${itemURL(demoId(11))}">Вижу мир<br>в розовом<small>ОЧКИ СО СТРАЗАМИ</small></a>
 <a class="shine" href="${itemURL(demoId(9))}">${icon('flash')}<i>Блеск!</i><small>ТОП В ПАЙЕТКАХ</small>${icon('flash')}</a>
 <a class="night" href="#shop"><i>После</i><svg viewBox="0 0 74 64" aria-hidden="true"><path fill="none" stroke="currentColor" stroke-width="4" stroke-linecap="round" d="M36 58C26 46 -6 21 5 10Q15 -1 29 24C35 4 54 -4 57 9S44 44 31 58M59 37l10 -6M62 43l9 -1"/></svg><br>ПОЛУНОЧИ</a>
 <a class="jeans" href="${itemURL(demoId(13))}">ТАЛИЯ НИЖЕ!<i>Клёш возвращается</i></a>
 <a class="code" href="?cover=1#shop">ВЕЩИ С ОБЛОЖКИ ${barcode(-1)}</a>
 <a class="visit" href="#shop">В каталог</a></section>
 <a class="feature" href="?accessories=1#shop">
 <h2>Что в моей<br><i>сумочке?</i></h2>
 <span>Смотреть аксессуары</span></a>
 <section id="shop" aria-label="Каталог">
 <div class="shop-head"><h2>Каталог <sup id="total" aria-live="polite"></sup></h2>
 <button class="lucky" onclick="randomItem()">${icon('dice')}Случайная находка</button>
 <div class="tools">
 <label class="sorting">${icon('sort')}<select id="sorting" aria-label="Сортировка"><option value="price_asc">Сначала дешевле</option><option value="price_desc">Сначала дороже</option></select></label>
 <button id="filters" onclick="filters()">${icon('filters')}Фильтры</button></div></div>
 <nav id="tabs" aria-label="Подборки"></nav><div id="applied"></div><div class="grid"></div></section>
 <footer><a class="brand" href="index.html">ReWear</a><button onclick="about()">О проекте</button><a href="#content">Наверх</a></footer>`;
  await catalog(rev);
}
