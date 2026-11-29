// Runtime smoke test for the two in-app i18n modules (Node only; skipped elsewhere).
//
//   node scripts/i18n-smoke.mjs
//
// The UI modules are ES modules without a package.json, so they are copied to a temporary folder
// as .mjs (keeping the relative import graph) and then imported for real. It checks that
//   * both i18n runtimes load and switch language,
//   * a Korean key resolves to English, back to Korean, and stays readable when untranslated,
//   * {1} placeholders are filled,
//   * every dictionary entry is non-empty and keeps the placeholders of its key.
// It needs no browser: the few DOM globals the modules touch are stubbed.
import { mkdtempSync, mkdirSync, readFileSync, writeFileSync, cpSync, rmSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { tmpdir } from 'node:os';
import { fileURLToPath, pathToFileURL } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const work = mkdtempSync(join(tmpdir(), 'tray-i18n-'));
const failures = [];

function stage(relDir, files) {
  const dest = join(work, relDir);
  mkdirSync(join(dest, 'i18n'), { recursive: true });
  for (const f of files) {
    const src = readFileSync(join(root, relDir, f), 'utf8').replace(/from '(\.[^']+)\.js'/g, "from '$1.mjs'");
    const out = join(dest, f.replace(/\.js$/, '.mjs'));
    mkdirSync(dirname(out), { recursive: true });
    writeFileSync(out, src);
  }
  return dest;
}

// ── a very small DOM so the modules can be imported outside a webview ──
const store = new Map();
globalThis.localStorage = { getItem: k => store.get(k) ?? null, setItem: (k, v) => store.set(k, String(v)), removeItem: k => store.delete(k) };
globalThis.document = {
  documentElement: { lang: 'ko', dataset: {} },
  querySelectorAll: () => [],
  querySelector: () => null,
  title: '',
};
Object.defineProperty(globalThis, 'navigator', { value: { language: 'en-US', languages: ['en-US'] }, configurable: true });
globalThis.window = globalThis;

function check(label, cond, detail = '') {
  if (!cond) failures.push(`${label}${detail ? ' — ' + detail : ''}`);
}

/** Every dictionary entry must be filled and keep the {n} placeholders of its key. */
function checkDictionary(name, dict) {
  let n = 0;
  for (const [key, value] of Object.entries(dict)) {
    n++;
    if (!value || !value.trim()) failures.push(`${name}: empty translation for ${key.slice(0, 50)}`);
    const want = [...key.matchAll(/\{(\d+)\}/g)].map(m => m[1]).sort().join(',');
    const got = [...value.matchAll(/\{(\d+)\}/g)].map(m => m[1]).sort().join(',');
    if (want !== got) failures.push(`${name}: placeholder mismatch for ${key.slice(0, 50)}`);
  }
  return n;
}

// ── Windows Studio ──
const studio = stage('windows/src/TrayDeck.Studio/ui',
  ['i18n.js', 'i18n/en.common.js', 'i18n/en.views.js', 'i18n/en.editor.js', 'core.js', 'views.js', 'editor.js', 'icons.js',
    'fx/themefx.js', 'fx/builtin-themes.js']);
const S = await import(pathToFileURL(join(studio, 'i18n.mjs')).href);
const studioWords = checkDictionary('studio', S.EN);

S.setLang('en');
check('studio: English applies', S.i18n('설정') === 'Settings', S.i18n('설정'));
check('studio: placeholders filled', S.i18n('타일 {1}개 삭제', { 1: 3 }) === 'Delete 3 tiles', S.i18n('타일 {1}개 삭제', { 1: 3 }));
check('studio: locale follows language', S.locale() === 'en-US', S.locale());
S.setLang('ko');
check('studio: Korean returns the source text', S.i18n('설정') === '설정', S.i18n('설정'));
check('studio: Korean placeholders filled', S.i18n('타일 {1}개 삭제', { 1: 3 }) === '타일 3개 삭제', S.i18n('타일 {1}개 삭제', { 1: 3 }));
S.setLang('en');
check('studio: unknown key falls back to Korean', S.i18n('번역 없는 문구') === '번역 없는 문구');
check('studio: system language detected', ['ko', 'en'].includes(S.detectLang()), S.detectLang());

// ── the Studio view modules really load (no top-level reference errors) ──
const fakeEl = new Proxy({}, {
  get: (t, k) => k === 'style' || k === 'classList' || k === 'dataset' ? {} : (k in t ? t[k] : () => {}),
  set: () => true,
});
Object.assign(globalThis.document, {
  querySelector: () => fakeEl, querySelectorAll: () => [], createElement: () => fakeEl,
  createTextNode: () => ({}), addEventListener: () => {}, body: fakeEl, activeElement: null,
});
globalThis.getComputedStyle = () => ({ position: 'static' });
globalThis.requestAnimationFrame = () => 0;
globalThis.cancelAnimationFrame = () => {};
globalThis.matchMedia = () => ({ matches: false });
globalThis.CSS = { escape: x => x };
globalThis.ResizeObserver = class { observe() {} disconnect() {} };
const core = await import(pathToFileURL(join(studio, 'core.mjs')).href);
const views = await import(pathToFileURL(join(studio, 'views.mjs')).href);
const editor = await import(pathToFileURL(join(studio, 'editor.mjs')).href);
check('studio: 12 views registered', Object.keys(views.VIEWS).length === 12, Object.keys(views.VIEWS).join(','));
check('studio: editor view exported', typeof editor.EditorView === 'function');
check('studio: core exports the document helpers', ['doc', 'mk', 'hhmmss', 'fmtValue', 'statusText'].every(k => k in core));
S.setLang('en');
check('studio: views translate through core', core.i18n('설정') === 'Settings', core.i18n('설정'));

// ── Android player ──
const android = stage('android/app/src/main/assets/ui', ['i18n.js', 'i18n/en.js']);
const A = await import(pathToFileURL(join(android, 'i18n.mjs')).href);
const androidWords = checkDictionary('android', A.EN_MAP);

A.setLang('en');
check('android: English applies', A.i18n('오프라인') === 'Offline', A.i18n('오프라인'));
check('android: placeholders filled', A.i18n('PC를 {1}초 후 재부팅합니다. \'종료 취소\'로 취소할 수 있습니다.', { 1: 10 }).startsWith('The PC restarts in 10 seconds'), A.i18n('PC를 {1}초 후 재부팅합니다.', { 1: 10 }));
A.setLang('ko');
check('android: Korean returns the source text', A.i18n('오프라인') === '오프라인');
check('android: "system" follows the reported OS language', A.resolveLang('system', 'en') === 'en' && A.resolveLang('system', 'ko') === 'ko');
check('android: an explicit choice wins', A.resolveLang('ko', 'en') === 'ko' && A.resolveLang('en', 'ko') === 'en');

rmSync(work, { recursive: true, force: true });

console.log(`studio dictionary: ${studioWords} entries`);
console.log(`android dictionary: ${androidWords} entries`);
if (failures.length) {
  console.error(`\n${failures.length} failure(s):`);
  for (const f of failures) console.error('  FAIL ' + f);
  process.exit(1);
}
console.log('i18n smoke test: all checks passed');
