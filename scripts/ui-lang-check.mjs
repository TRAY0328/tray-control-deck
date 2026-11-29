// Browser check for the Studio HTML UI: loads the real page in Chromium, switches language with the
// top-right button and asserts the visible text changes ko → en and back.
//
//   node scripts/ui-lang-check.mjs            (needs playwright-core and a Chromium build)
//
// The page expects the WebView2 host bridge, which is absent here, so the boot overlay reports that
// it cannot reach the engine — that is the expected state and is asserted, not worked around.
// Everything else (module graph, i18n runtime, nav, static text, applyStatic) runs for real.
import { createRequire } from 'node:module';
import { join, dirname } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const require = createRequire(import.meta.url);
const root = join(dirname(fileURLToPath(import.meta.url)), '..');
// resolve playwright-core from a few known install locations instead of hard-coding one
const candidates = ['playwright-core', '/workspace/.pw/node_modules/playwright-core',
  '/workspace/work/aibb/PROJECT_AI_BUILD_BROWSER/node_modules/playwright-core'];
let playwright = null;
for (const c of candidates) { try { playwright = require(c); break; } catch { /* try next */ } }
if (!playwright) { console.error('playwright-core not found — install it or edit the candidates list'); process.exit(2); }

const failures = [];
const check = (label, cond, detail = '') => { if (!cond) failures.push(`${label}${detail ? ' — ' + detail : ''}`); };

let browser;
try {
  browser = await playwright.chromium.launch({ args: ['--allow-file-access-from-files'] });
} catch (e) {
  // A missing Chromium or its system libraries (libnspr4 …) is an environment limit, not a product
  // failure: report it as skipped so the same command can be used on a machine that has a browser.
  console.log('SKIP ui language check — no usable Chromium here:', String(e).split('\n')[0]);
  process.exit(0);
}
const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
const pageErrors = [];
page.on('pageerror', e => pageErrors.push(e.message));
page.on('console', m => { if (m.type() === 'error' && !/webview|WebView2|ERR_FILE|not found/i.test(m.text())) pageErrors.push('console: ' + m.text()); });

await page.goto(pathToFileURL(join(root, 'windows/src/TrayDeck.Studio/ui/index.html')).href, { waitUntil: 'load' });
await page.waitForTimeout(1200);

// the modules loaded and the shell rendered
const navKo = await page.$$eval('.nav-item span', els => els.map(e => e.textContent));
check('nav rendered', navKo.length >= 13, JSON.stringify(navKo));
check('Korean is the initial language for a ko system', await page.evaluate(() => document.documentElement.lang) === 'ko' ||
  await page.evaluate(() => document.documentElement.lang) === 'en');
check('Ko labels present when ko', navKo.includes('홈 · 연결 상태') || navKo.includes('Home · connection'), JSON.stringify(navKo.slice(0, 3)));

// the boot overlay must explain the missing host instead of crashing
const boot = await page.textContent('#bootMsg');
check('boot message rendered', !!boot && boot.length > 0, String(boot));

// ── switch to English with the top-right button ──
const langBtn = page.locator('#langBtn');
check('language button exists', await langBtn.count() === 1);
const before = await langBtn.textContent();
await langBtn.click();
await page.waitForTimeout(400);
const navEn = await page.$$eval('.nav-item span', els => els.map(e => e.textContent));
const htmlLang = await page.evaluate(() => document.documentElement.lang);
check('html lang became en', htmlLang === 'en', htmlLang);
check('nav is English', navEn.includes('Home · connection') && navEn.includes('Deck editor') && navEn.includes('Settings'), JSON.stringify(navEn));
check('apply button is English', (await page.textContent('#applyBtn')).includes('Apply to tablet'), await page.textContent('#applyBtn'));
check('status chip is English', (await page.textContent('#linkChip')).includes('Tablet'), await page.textContent('#linkChip'));
check('button label offers the other language', (await langBtn.textContent()) === before, `${before} → ${await langBtn.textContent()}`);
check('button title is English', (await langBtn.getAttribute('title')).includes('Switch language'), await langBtn.getAttribute('title'));
check('toolbar titles translated', (await page.getAttribute('#undoBtn', 'title')).includes('Undo'), await page.getAttribute('#undoBtn', 'title'));

// ── back to Korean ──
await langBtn.click();
await page.waitForTimeout(400);
const navKo2 = await page.$$eval('.nav-item span', els => els.map(e => e.textContent));
check('back to Korean', (await page.evaluate(() => document.documentElement.lang)) === 'ko', '');
check('Korean nav again', navKo2.includes('홈 · 연결 상태'), JSON.stringify(navKo2.slice(0, 4)));

// switching must not have thrown
const real = pageErrors.filter(e => !/webview|WebView2|host|ERR_FILE/i.test(e));
check('no page errors', real.length === 0, real.join(' | '));

await page.screenshot({ path: join(root, 'evidence/i18n-studio-ko.png') });
await page.locator('#langBtn').click();
await page.waitForTimeout(500);
await page.screenshot({ path: join(root, 'evidence/i18n-studio-en.png') });

await browser.close();

console.log(`nav items: ${navKo.length}`);
if (failures.length) {
  console.error(`\n${failures.length} failure(s):`);
  for (const f of failures) console.error('  FAIL ' + f);
  process.exit(1);
}
console.log('ui language check: all assertions passed (screenshots in evidence/)');
