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
    const snap = async (name) => {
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
    await p.locator('.card').first().waitFor();
    await snap('shop');
    await p.getByText('Куртки', { exact: true }).click();
    await p.waitForFunction(
      () =>
        document.querySelector('#tabs [aria-pressed=true]')?.innerText === 'Куртки' &&
        document.querySelector('.card'),
    );
    await p.locator('.card a').first().click();
    await p.waitForSelector('.copy');
    await snap('product');
    await p.locator('.copy button.action').click();
    await p.getByText('Создать аккаунт').click();
    const email = 'web' + Date.now() + '@example.test';
    await p.locator('[name=email]').fill(email);
    await p.locator('[name=password]').fill('user-test-password');
    await p.locator('dialog .action').click();
    await p.waitForSelector('.copy a.action');
    await p.locator('.copy a.action').click();
    await p.waitForSelector('.basket .row');
    await snap('bag');
    await p.locator('.receipt .action').click();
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
