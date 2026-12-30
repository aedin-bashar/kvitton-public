const { chromium, webkit } = require(process.env.KVITTON_PLAYWRIGHT || 'playwright');
const fs = require('fs');
const assert = require('assert');
const crypto = require('crypto');
const out =
  process.env.KVITTON_CAPTURE_OUTPUT ||
  require('path').join(require('os').tmpdir(), 'kvitton-document-validation');
fs.mkdirSync(out, { recursive: true });
const fixture = process.env.KVITTON_CAPTURE_FIXTURE;
if (!fixture) throw Error('Set KVITTON_CAPTURE_FIXTURE to a portrait receipt photo.');
async function run(engine, name, viewport) {
  const browser = await engine.launch();
  const context = await browser.newContext({ viewport, hasTouch: viewport.width < 500 });
  const page = await context.newPage();
  try {
    const errors = [];
    page.on('pageerror', (e) => errors.push(e.message));
    const hashes = [];
    await page.addInitScript(() =>
      Object.defineProperty(navigator, 'onLine', { configurable: true, get: () => false }),
    );
    await page.route('**/api/**', async (route) => {
      const url = route.request().url();
      let body = {};
      if (url.includes('/auth/refresh'))
        body = {
          accessToken: 'local-validation',
          expiresAtUtc: '2099-10-04T00:00:00Z',
          userId: 'local-validation',
          email: 'test@example.invalid',
          roles: ['User'],
        };
      else if (url.includes('/check-duplicate')) {
        hashes.push(route.request().postDataJSON());
        body = { match: null };
      } else if (url.includes('/receipts') && route.request().method() === 'POST')
        throw Error('No upload allowed during local UI validation');
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(body),
      });
    });
    await page.goto((process.env.KVITTON_CAPTURE_BASE_URL || 'http://127.0.0.1:4200') + '/capture');
    await page.locator('input[type=file]').last().setInputFiles(fixture);
    await page.getByRole('button', { name: /Fotade kvitton/ }).click();
    await page.getByRole('button', { name: 'Granska och ladda upp', exact: true }).click();
    const edit = page.getByRole('button', { name: 'Beskär / dokumentläge', exact: true });
    await edit.waitFor();
    await edit.click();
    const editor = page.locator('app-document-editor');
    await editor.locator('img').waitFor();
    await page.waitForFunction(
      () => !document.querySelector('app-document-editor [aria-busy=true]'),
    );
    assert.equal(await editor.locator('input[type=number]').count(), 8);
    await editor.getByRole('button', { name: '1. Övre vänster', exact: true }).focus();
    await page.keyboard.press('ArrowRight');
    await page.waitForFunction(
      () => document.querySelector('app-document-editor input').value === '0.5',
    );
    await editor.getByRole('button', { name: 'Återställ original', exact: true }).click();
    await page.waitForFunction(
      () => !document.querySelector('app-document-editor [aria-busy=true]'),
    );
    await editor.getByRole('button', { name: 'Hitta dokumentets kanter', exact: true }).click();
    await page.screenshot({ path: out + '/' + name + '-editor.png', fullPage: true });
    assert(await editor.getByRole('button', { name: 'Använd bilden', exact: true }).isDisabled());
    await editor.getByRole('button', { name: 'Förhandsgranska', exact: true }).click();
    const use = editor.getByRole('button', { name: 'Använd bilden', exact: true });
    await page.waitForFunction(() =>
      [...document.querySelectorAll('app-document-editor button')].some(
        (b) => b.textContent.trim() === 'Använd bilden' && !b.disabled,
      ),
    );
    await page.screenshot({ path: out + '/' + name + '-preview.png', fullPage: true });
    assert.equal(
      await editor.locator('img').evaluate((img) => getComputedStyle(img).objectFit),
      'contain',
    );
    await use.click();
    await page.getByRole('button', { name: 'Återställ original', exact: true }).waitFor();
    async function stored() {
      return await page.evaluate(
        async () =>
          new Promise((resolve) => {
            const req = indexedDB.open('kvitton-capture', 1);
            req.onerror = () => resolve(null);
            req.onsuccess = () => {
              const db = req.result;
              const r = db.transaction('shots').objectStore('shots').getAll();
              r.onsuccess = () => {
                const to64 = (buffer) => {
                  let s = '';
                  const a = new Uint8Array(buffer);
                  for (let i = 0; i < a.length; i += 8192)
                    s += String.fromCharCode(...a.subarray(i, i + 8192));
                  return btoa(s);
                };
                const row = r.result[0];
                if (!row.selected || !row.prepared) {
                  resolve(null);
                  db.close();
                  return;
                }
                resolve({
                  id: row.id,
                  revision: row.revision,
                  sha256: row.sha256,
                  selected: to64(row.selected.buffer),
                  prepared: to64(row.prepared.buffer),
                  originalSize: row.original.buffer.byteLength,
                });
                db.close();
              };
            };
          }),
      );
    }
    let selected = null;
    for (let attempt = 0; attempt < 100 && !selected; attempt++) {
      selected = await stored();
      if (!selected) await page.waitForTimeout(100);
    }
    assert(selected);
    assert.equal(
      crypto.createHash('sha256').update(Buffer.from(selected.prepared, 'base64')).digest('hex'),
      selected.sha256,
    );
    assert(
      hashes.some((row) => row.fileHash === selected.sha256),
      'selected bytes must be duplicate-checked',
    );
    fs.writeFileSync(out + '/' + name + '-selected.png', Buffer.from(selected.selected, 'base64'));
    fs.writeFileSync(out + '/' + name + '-final.jpg', Buffer.from(selected.prepared, 'base64'));
    await page.reload();
    await edit.waitFor();
    await page.getByRole('button', { name: 'Återställ original', exact: true }).waitFor();
    const reloaded = await stored();
    assert.deepEqual(reloaded.prepared, selected.prepared);
    assert.equal(reloaded.sha256, selected.sha256);
    await edit.click();
    await editor.locator('img').waitFor();
    await page.waitForFunction(
      () => !document.querySelector('app-document-editor [aria-busy=true]'),
    );
    await editor.getByRole('button', { name: 'Rotera 90°', exact: true }).click();
    await page.waitForFunction(
      () => !document.querySelector('app-document-editor [aria-busy=true]'),
    );
    const ratio = await editor
      .locator('img')
      .evaluate((img) => img.naturalWidth / img.naturalHeight);
    assert(ratio > 1, 'portrait original must rotate to landscape');
    await editor.getByRole('button', { name: 'Avbryt', exact: true }).click();
    assert.equal((await stored()).sha256, selected.sha256);
    await edit.click();
    await editor.locator('img').waitFor();
    await page.waitForFunction(
      () => !document.querySelector('app-document-editor [aria-busy=true]'),
    );
    const fields = editor.locator('input[type=number]');
    await fields.nth(0).fill('22');
    await fields.nth(1).fill('13');
    await fields.nth(4).fill('79');
    await fields.nth(5).fill('87');
    await editor.getByRole('button', { name: 'Förhandsgranska', exact: true }).click();
    await page.waitForFunction(() =>
      [...document.querySelectorAll('app-document-editor button')].some(
        (b) => b.textContent.trim() === 'Använd bilden' && !b.disabled,
      ),
    );
    await use.click();
    let cropped = null;
    for (let attempt = 0; attempt < 100; attempt++) {
      cropped = await stored();
      if (cropped && cropped.revision > selected.revision) break;
      await page.waitForTimeout(100);
    }
    assert(cropped && cropped.revision > selected.revision);
    assert.notEqual(cropped.sha256, selected.sha256);
    fs.writeFileSync(out + '/' + name + '-cropped.jpg', Buffer.from(cropped.prepared, 'base64'));
    await page.getByRole('button', { name: 'Återställ original', exact: true }).click();
    await page.waitForFunction(
      () => !document.querySelector('app-capture-review button:disabled.btn-primary'),
    );
    await page.waitForTimeout(100);
    const restored = await page.evaluate(
      async () =>
        new Promise((resolve) => {
          let req = indexedDB.open('kvitton-capture');
          req.onsuccess = () => {
            const r = req.result.transaction('shots').objectStore('shots').getAll();
            r.onsuccess = () => resolve(r.result[0].selected === null);
          };
        }),
    );
    assert(restored);
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth > innerWidth);
    assert(!overflow, 'no horizontal page overflow');
    if (errors.length) throw Error(errors.join('\n'));
    console.log(
      JSON.stringify({
        name,
        browser: browser.version(),
        viewport,
        hashMatches: true,
        reloadBytesIdentical: true,
        rotationCancelReset: true,
        requests: hashes.length,
      }),
    );
  } finally {
    await browser.close();
  }
}
(async () => {
  await run(chromium, 'chromium-mobile', { width: 393, height: 852 });
  await run(webkit, 'webkit-mobile', { width: 390, height: 844 });
  await run(chromium, 'chromium-desktop', { width: 1440, height: 1000 });
})().catch((e) => {
  console.error(e);
  process.exit(1);
});
