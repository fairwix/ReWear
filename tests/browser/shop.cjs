const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const output = path.resolve(__dirname, '../../.local-go/screenshots');
fs.mkdirSync(output, { recursive: true });
(async () => {
  const b = await chromium.launch({ channel: 'chrome', headless: true });
  try {
    const p = await b.newPage({ viewport: { width: 1440, height: 900 } });
    const url = process.env.SHOP_URL || 'http://127.0.0.1:8090/';
    const events = [],
      errors = [];
    p.setDefaultTimeout(7500);
    p.on('pageerror', (err) => {
      errors.push(err.message);
      console.log('error', err.message);
    });
    p.on('response', (r) => {
      if (r.status() >= 400) console.log('bad', r.status(), new URL(r.url()).pathname);
    });
    p.on('websocket', (ws) => {
      ws.on('framereceived', (f) => {
        if (f.payload.includes('NotificationCreated'))
          events.push(JSON.parse(f.payload.slice(0, -1)).arguments[0].type);
      });
      ws.on('socketerror', (e) => console.log('ws error'));
    });
    const noArrows = async () => {
      assert.doesNotMatch(
        await p.locator('body').innerText(),
        /[\u2190-\u21ff\u2794-\u27bf\u2039\u203a\u25bc\u25b2]/u,
      );
      for (const select of await p.locator('select:visible').all()) {
        assert.equal(await select.evaluate((el) => getComputedStyle(el).appearance), 'none');
      }
    };
    const snap = async (name) => {
      await noArrows();
      await p.evaluate(async () => {
        await Promise.all(document.getAnimations().map((animation) => animation.finished.catch(() => {})));
      });
      await p.evaluate(async () => {
        await document.fonts.ready;
        const cover = document.querySelector('.cover');
        if (cover) {
          const img = new Image();
          img.src = getComputedStyle(cover).backgroundImage.slice(5, -2);
          await img.decode();
        }
      });
      await p.screenshot({ path: path.join(output, name + '.png') });
      const overflow = await p.evaluate(() => document.documentElement.scrollWidth - innerWidth);
      console.log(name, overflow);
      assert(overflow <= 1);
    };
    await p.goto(url);
    await p.locator('.card').first().waitFor();
    for (const width of [1440, 1024, 768, 390, 320]) {
      await p.setViewportSize({ width, height: width >= 768 ? 900 : 844 });
      await snap('home' + width);
    }
    await p.setViewportSize({ width: 1280, height: 800 });
    await p.locator('.visit').click();
    const ready = () => p.waitForSelector('#shop[aria-busy=false]');
    await ready();
    await snap('shop');

    // Filter controls, ordering, the reader's place and returning from a product.
    await p.selectOption('#sorting', 'price_desc');
    await ready();
    await p.locator('#filters').click();
    await p.locator('.options').getByText('Куртки', { exact: true }).click();
    await p.locator('.options').getByText('M', { exact: true }).click();
    await p.locator('[name=from]').fill('5000');
    await p.locator('[name=to]').fill('2000');
    await p.locator('dialog .action').click();
    await p.locator('dialog [role=alert]').waitFor();
    await p.locator('[name=from]').fill('');
    await p.locator('[name=to]').fill('');
    await p.locator('dialog .action').click();
    await ready();
    assert.equal(await p.locator('#applied button').count(), 2);
    assert.equal(await p.locator('#sorting').inputValue(), 'price_desc');
    await p.locator('#applied button').first().click();
    await ready();
    assert.equal(await p.locator('#applied button').count(), 1);
    await p.setViewportSize({ width: 390, height: 844 });
    const card = p.locator('.card a').nth(3);
    await card.evaluate((el) => el.scrollIntoView({ block: 'center' }));
    const offset = await p.evaluate(() => scrollY);
    await card.click();
    await p.locator('.poster .back').click();
    await ready();
    assert(Math.abs((await p.evaluate(() => scrollY)) - offset) < 2);
    assert.equal(await p.locator('#sorting').inputValue(), 'price_desc');
    await p.goBack();
    await p.locator('.copy').waitFor();
    await p.goForward();
    await ready();
    assert(Math.abs((await p.evaluate(() => scrollY)) - offset) < 2);
    await p.locator('#tabs button').first().click();
    await ready();
    await p.locator('.card a').first().click();
    await p.locator('.copy').waitFor();
    await p.setViewportSize({ width: 320, height: 640 });
    await p.locator('header a').first().click();
    await ready();
    assert(
      Math.abs(
        await p.evaluate(
          () =>
            document.querySelector('#shop').getBoundingClientRect().top -
            document.querySelector('header').offsetHeight,
        ),
      ) < 2,
    );
    await p.setViewportSize({ width: 1280, height: 800 });
    await p.selectOption('#sorting', 'price_asc');
    await ready();
    console.log('filters, validation, history and responsive navigation passed');
    await p.locator('#tabs').getByText('Куртки', { exact: true }).click();
    await p.waitForFunction(
      () =>
        document.querySelector('#tabs [aria-pressed=true]')?.innerText === 'Куртки' &&
        document.querySelector('.card'),
    );
    await p.locator('.card a').first().click();
    await p.waitForSelector('.copy');
    await snap('product');
    await p.locator('.copy button.action').click();
    await noArrows();
    await p.locator('.reveal').click();
    assert.equal(await p.locator('[name=password]').getAttribute('type'), 'text');
    await p.getByText('Создать аккаунт').click();
    const email = 'web' + Date.now() + '@example.test';
    await p.locator('[name=email]').fill(email);
    await p.locator('[name=password]').fill('user-test-password');
    await p.locator('dialog .action').click();
    await p.waitForSelector('.copy a.action');
    await p.locator('.copy a.action').click();
    await p.waitForSelector('.basket .row');
    const cookie = async () => (await p.context().cookies()).find((c) => c.name === 'rewear_refresh');
    const loginCookie = await cookie();
    assert(loginCookie?.httpOnly && loginCookie.sameSite === 'Strict');
    await p.reload();
    await p.waitForSelector('.basket .row');
    const restoredCookie = await cookie();
    assert(restoredCookie && restoredCookie.value !== loginCookie.value);
    await snap('bag');
    await p.locator('.receipt .action').click();
    await noArrows();
    await p.locator('[name=recipient]').fill('Тест');
    await p.locator('[name=address]').fill('Тестовый адрес');
    await p.locator('[name=payment_result]').selectOption('DECLINED');
    await p.locator('dialog .action').click();
    await p.waitForSelector('.order');
    await snap('order');
    await p.locator('.locker nav a').last().click();
    await p.waitForSelector('.event');
    await p.setViewportSize({ width: 390, height: 844 });
    await snap('profile');
    await p.locator('header a[href="cart.html"]').click();
    await p.waitForSelector('.row');
    await snap('mobilebag');
    console.log('events', events);
    assert(events.includes('CartItemAdded') && events.includes('OrderCancelled'));
    assert.deepEqual(errors, []);
    await p.locator('header a[href="profile.html"]').click();
    await p.getByText('Выйти').click();
    await p.waitForSelector('.cover');
    assert.equal(await cookie(), undefined);
    await p.locator('header a[href="profile.html"]').click();
    await p.locator('[name=email]').fill('admin@rewear.test');
    const password = fs
      .readFileSync(path.resolve(__dirname, '../../.local-go/services.env'), 'utf8')
      .match(/^ADMIN_PASSWORD=(.+)$/m)[1];
    await p.locator('[name=password]').fill(password);
    await p.locator('dialog .action').click();
    await p.getByText('Добавить вещь').click();
    await snap('admin');
    const fields = {
      title: 'Рубашка с вышивкой',
      category: 'Рубашки',
      size: 'S',
      price: '9000',
      brand: 'ReWear',
      condition: 'Хорошее',
      description: 'Демо для проверки формы',
    };
    for (const [key, val] of Object.entries(fields)) await p.locator('dialog [name=' + key + ']').fill(val);
    await p.locator('[name=file]').setInputFiles(path.resolve(__dirname, '../../frontend/cover.png'));
    await p.locator('dialog .action').click();
    await p.waitForSelector('.poster img.single');
    await p.locator('.poster img.single').evaluate((img) => img.decode());
    await p.getByText('Изменить', { exact: true }).click();
    await p.locator('[name=price]').fill('8900');
    await p.locator('dialog .action').click();
    await p.waitForFunction(
      () => document.querySelector('.copy .price')?.textContent.replace(/\D/g, '') === '8900',
    );
    assert.deepEqual(errors, []);
    console.log('admin create, upload and edit passed');
  } catch (e) {
    let p = b.contexts()[0].pages()[0];
    await p.screenshot({ path: path.join(output, 'problem.png') });
    console.log((await p.locator('body').innerText()).slice(0, 480));
    throw e;
  } finally {
    await b.close();
  }
})();
