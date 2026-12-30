import assert from 'node:assert/strict';
import { execFileSync, spawn } from 'node:child_process';
import { once } from 'node:events';
import { mkdtemp, rm } from 'node:fs/promises';
import { join } from 'node:path';
import { createInterface } from 'node:readline';
import { chromium } from 'playwright-core';

const folder = await mkdtemp(join(process.cwd(), '.topaz-'));
const path = name => join(folder, name + '.xlsx');
const errors = [];

async function run(browser, secondRun) {
  const app = spawn('dotnet', ['bin/Release/net10.0/Topaz.Demo.dll', '--DemoPort', '0'], {
    cwd: '../../Demo', stdio: ['ignore', 'pipe', 'inherit']
  });
  const lines = createInterface({ input: app.stdout });
  const context = await browser.newContext({ locale: 'ru-RU' });
  try {
    const url = await new Promise((resolve, reject) => {
      const timer = setTimeout(() => reject(Error('Kestrel startup timeout')), 30000);
      app.once('exit', code => { clearTimeout(timer); reject(Error('Kestrel exit ' + code)); });
      lines.on('line', line => {
        const match = line.match(/Now listening on: (http:\/\/127\.0\.0\.1:\d+)/);
        if (match) { clearTimeout(timer); resolve(match[1]); }
        if (/fail:|Exception/.test(line)) console.error(line);
      });
    });
    await context.route('**/*', route => {
      if (new URL(route.request().url()).origin === url) return route.continue();
      errors.push('External request blocked');
      return route.abort();
    });
    const page = await context.newPage();
    page.setDefaultTimeout(12000);
    page.on('console', m => { if (m.type() === 'error') console.error(m.text().slice(0,200)); });
    page.on('pageerror', e => errors.push(e.message));
    page.on('response', r => { if (r.status() >= 400) errors.push(r.status() + ' ' + new URL(r.url()).pathname); });
    const text = value => page.getByText(value, { exact: true }).first().waitFor();
    const rows = page.locator('tbody tr');
    const file = page.getByLabel('Импорт XLSX');
    const upload = name => file.setInputFiles(path(name));
    async function download(label, name) {
      const completed = page.waitForEvent('download');
      await page.getByRole('link', { name: label }).click();
      await (await completed).saveAs(path(name));
    }

    await page.goto(url);
    await page.locator('input[type=file]:enabled').waitFor({ state: 'attached' });
    assert.equal(await rows.count(), 0);
    if (secondRun) {
      await page.getByRole('button', { name: /Открыть пример/ }).click();
      await text('Объектов в выборке — 6 из 6');
      assert.equal(await rows.count(), 6);
      console.log('PASS restart with a clean database and one-click example');
      return;
    }

    await download('Скачать пример XLSX', 'example');
    execFileSync('python3', ['fixtures.py', folder, 'prepare']);
    await file.setInputFiles({ name: 'BAD.XLSX', mimeType: 'application/octet-stream', buffer: Buffer.from('not a zip') });
    await page.getByRole('alert').filter({ hasText: 'Не удалось открыть' }).waitFor();
    assert.equal(await rows.count(), 0);
    await file.setInputFiles({ name: 'large.xlsx', mimeType: 'application/octet-stream', buffer: Buffer.alloc(1048577) });
    await page.getByRole('alert').filter({ hasText: 'до 1 МиБ' }).waitFor();
    await upload('example');
    await text('Объектов в выборке — 6 из 6');
    assert.equal(await rows.count(), 6);
    assert.equal(await page.locator('.plot').count(), 6);
    await text('40,0 Мбит/с');
    await text('1900');

    const other = await context.newPage();
    await other.goto(url);
    await other.locator('input[type=file]:enabled').waitFor({ state: 'attached' });
    assert.equal(await other.locator('tbody tr').count(), 0);
    await other.close();
    console.log('PASS bad ZIP, XLSX download/upload, blank column, aggregate, isolated tab');

    await page.getByRole('searchbox').fill('север');
    await text('Объектов в выборке — 2 из 6');
    await page.getByRole('combobox').selectOption('low');
    await text('Объектов в выборке — 1 из 6');
    assert.equal(await rows.count(), 1);
    assert.match(await rows.innerText(), /Север · Парк/);
    await text('32,0 Мбит/с');
    assert.equal(await page.locator('.plot').count(), 1);
    await download('Скачать отчёт XLSX', 'report');
    execFileSync('python3', ['fixtures.py', folder, 'verify']);
    console.log('PASS filters, chart and independent report contents');

    for (const [name, message] of [
      ['broken', 'показатели в столбце 5'], ['orphan', 'объект измерения в столбце 5'],
      ['empty', 'отсутствуют группы'], ['report', 'строке 13'], ['missing', /листом измерений|Не удалось открыть XLSX/]
    ]) {
      await upload(name);
      await page.getByRole('alert').filter({hasText: message}).waitFor();
      assert.match(await rows.innerText(), /Север · Парк/);
    }
    await page.getByRole('searchbox').fill('нет совпадений');
    await text('Совпадений нет');
    assert.equal(await page.locator('a[download="topaz-report.xlsx"]').count(), 0);
    await page.getByRole('button', { name: 'Сбросить' }).click();
    await text('Объектов в выборке — 6 из 6');
    await upload('changed');
    await text('49,0');
    await text('40,2 Мбит/с');
    await upload('example');
    await text('48,0');
    assert.equal(await rows.count(), 6);
    assert.equal(await page.getByRole('alert').count(), 0);
    await page.setViewportSize({width: 390, height: 844});
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
    assert.ok(await page.locator('.scroll').evaluate(el => el.scrollWidth > el.clientWidth));
    assert.ok(await page.locator('thead').evaluate(el => el.offsetHeight < 90));
    console.log('PASS invalid XLSX variants, empty results, replacement and mobile layout');
  } finally {
    if (errors.length) console.log(errors);
    await context.close();
    if (app.exitCode === null && app.signalCode === null) {
      const stopped = once(app, 'exit');
      app.kill('SIGTERM');
      await stopped;
    }
  }
}

let browser;
try {
  browser = await chromium.launch({ channel: 'chrome', headless: true, chromiumSandbox: true });
  await run(browser, false);
  await run(browser, true);
  assert.deepEqual(errors, []);
} finally {
  await browser?.close();
  await rm(folder, { recursive: true, force: true });
}
