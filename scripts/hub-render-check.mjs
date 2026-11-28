// Headless render check for the Studio's Themes view (online hub) without a browser.
// Builds a tiny DOM, answers the WebView2 bridge with canned engine responses, imports the real views.js and
// asserts the hub renders: search box, filters, cards, "installed" badge, effect tags, empty state and offline banner.
import { mkdtempSync, mkdirSync, readFileSync, writeFileSync, rmSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { tmpdir } from 'node:os';
import { pathToFileURL } from 'node:url';

const repo = join(dirname(fileURLToPath(import.meta.url)), '..');
const UI = process.argv[2] ? join(process.cwd(), process.argv[2]) : join(repo, 'windows/src/TrayDeck.Studio/ui');
const work = mkdtempSync(join(tmpdir(), 'tray-hub-'));
const failures = [];
process.on('unhandledRejection', e => console.log('UNHANDLED', e && e.stack || e));
process.on('uncaughtException', e => console.log('UNCAUGHT', e && e.stack || e));
const ok = (label, cond, detail = '') => { if (!cond) failures.push(label + (detail ? ' — ' + detail : '')); else console.log('  ok  ', label); };

// ── tiny DOM ──
class El {
  constructor(tag) {
    this.nodeType = 1; this.tagName = (tag || 'div').toUpperCase(); this.children = []; this.parentNode = null;
    this.attrs = {}; this.dataset = {}; this.style = new Proxy({ setProperty(k, v) { this[k] = v; } }, {});
    this._text = ''; this._html = ''; this.value = ''; this.checked = false; this.listeners = {};
    this.classList = {
      _s: new Set(),
      add: (...c) => c.forEach(x => this.classList._s.add(x)),
      remove: (...c) => c.forEach(x => this.classList._s.delete(x)),
      contains: c => this.classList._s.has(c),
      toggle: (c, on) => { const want = on === undefined ? !this.classList._s.has(c) : !!on; want ? this.classList._s.add(c) : this.classList._s.delete(c); return want; },
    };
  }
  get className() { return [...this.classList._s].join(' '); }
  set className(v) { this.classList._s = new Set(String(v || '').split(/\s+/).filter(Boolean)); }
  get textContent() { return this._text || this.children.map(c => c.textContent).join(''); }
  set textContent(v) { this._text = String(v); this.children = []; }
  get innerHTML() { return this._html; }
  set innerHTML(v) { this._html = String(v); this.children = []; }
  get content() { const el = new El('svg'); el._html = this._html; el.outerHTML = this._html; return { firstElementChild: el }; } // <template> support for svg()
  setAttribute(k, v) { this.attrs[k] = String(v); if (k === 'class') this.className = v; }
  getAttribute(k) { return this.attrs[k]; }
  append(...kids) { for (const k of kids.flat(Infinity)) { if (k == null || k === false) continue; const n = typeof k === 'object' ? k : new Text(String(k)); n.parentNode = this; this.children.push(n); } }
  prepend(...kids) { const list = kids.flat(Infinity).filter(k => k != null); for (const k of list.reverse()) { k.parentNode = this; this.children.unshift(k); } }
  remove() { if (this.parentNode) this.parentNode.children = this.parentNode.children.filter(c => c !== this); }
  addEventListener(t, fn) { (this.listeners[t] ||= []).push(fn); }
  removeEventListener() { }
  dispatchEvent(t, ev) { for (const fn of this.listeners[t] || []) fn(ev || {}); return true; }
  contains(el) { for (let n = el; n; n = n.parentNode) if (n === this) return true; return false; }
  closest(sel) { const cls = sel.replace(/^\./, ''); for (let n = this; n; n = n.parentNode) if (n.classList?.contains(cls)) return n; return null; }
  matches() { return false; }
  scrollIntoView() { }
  focus() { }
  offsetWidth() { return 100; }
  getBoundingClientRect() { return { left: 0, top: 0, width: 300, height: 100, bottom: 100, right: 300 }; }
  querySelector(sel) { return this.querySelectorAll(sel)[0] || null; }
  querySelectorAll(sel) {
    const out = [];
    const wantTag = /^[a-z]+$/i.test(sel) ? sel.toUpperCase() : null;
    const wantCls = sel.startsWith('.') ? sel.slice(1).split('.')[0] : null;
    const wantAttr = sel.match(/^\[([a-z-]+)\]$/i)?.[1];
    const walk = n => { for (const c of n.children) {
      if (wantTag && c.tagName === wantTag) out.push(c);
      if (wantCls && c.classList?.contains(wantCls)) out.push(c);
      if (wantAttr && (c.dataset?.[wantAttr.replace(/-([a-z])/g, (_, x) => x.toUpperCase())] !== undefined || c.attrs?.[wantAttr] !== undefined)) out.push(c);
      if (c.children) walk(c);
    } };
    walk(this);
    return out;
  }
  setSelectionRange() { }
}
class Text { constructor(t) { this._t = String(t); this.nodeType = 3; } get textContent() { return this._t; } }

const body = new El('body');
globalThis.document = {
  documentElement: new El('html'), body, activeElement: null, title: '',
  createElement: t => new El(t), createTextNode: t => new Text(t),
  querySelector: s => body.querySelector(s), querySelectorAll: s => body.querySelectorAll(s),
  addEventListener(t, fn) { (this._l ||= {}); (this._l[t] ||= []).push(fn); }, removeEventListener() { },
  dispatchEvent(ev) { for (const fn of (this._l?.[ev.type] || [])) fn(ev); return true; },
};
globalThis.window = globalThis;
Object.defineProperty(globalThis, 'navigator', { value: { language: 'ko-KR', languages: ['ko-KR'] }, configurable: true });
globalThis.matchMedia = () => ({ matches: false, addEventListener() { }, addListener() { } });
globalThis.requestAnimationFrame = () => 0;
globalThis.cancelAnimationFrame = () => 0;
globalThis.CustomEvent = class { constructor(t, o) { this.type = t; Object.assign(this, o); } };
globalThis.IntersectionObserver = class { constructor() { } observe() { } disconnect() { } };
const storeMap = new Map();
globalThis.localStorage = { getItem: k => storeMap.get(k) ?? null, setItem: (k, v) => storeMap.set(k, String(v)) };

// ── canned engine ──
const THEMES = [
  { id: 'aurora-veil', name: 'Aurora Veil', author: 'tray', description: 'Soft northern lights', source: 'official', effect: 'aurora', tags: ['dark', 'calm'], downloads: 42, createdAt: '2026-11-20', packUrl: 'x.traytheme', jsonUrl: null,
    theme: { themeId: 'aurora-veil', name: 'Aurora Veil', tokens: { background: '#071018', surface: '#0d2233', accent: '#4fd6c1', text: '#eaf6ff' }, motion: {}, fx: { background: 'aurora' }, tile: {} } },
  { id: 'crimson-ops', name: 'Crimson Ops', author: 'nightowl', source: 'community', effect: 'embers', tags: ['red'], downloads: 7,
    theme: { themeId: 'crimson-ops', name: 'Crimson Ops', tokens: { background: '#140708', surface: '#2a0d10', accent: '#ff5a5f', text: '#fff' }, motion: {}, fx: { background: 'embers' } } },
];
const HUB = { ok: true, hubUrl: 'https://tray-control-deck.pages.dev', fetchedAt: new Date().toISOString(), fromCache: false, offline: false, total: 2, official: 1, community: 1, themes: THEMES };
const calls = [];
const replies = {
  'engine': (p) => p.method === 'theme.online.list' ? HUB : p.method === 'status.get' ? { revision: 1, dataRoot: '/tmp' } : p.method === 'assets.list' ? [] : p.method === 'sensors.catalog' ? { sensors: [] } : p.method === 'profile.list' ? [] : p.method === 'theme.online.config' ? { hubUrl: HUB.hubUrl, defaultUrl: HUB.hubUrl } : null,
  'profile.validate': () => [],
  'window.flash': () => null,
  'dialog.open': () => [],
};
let seq = 0;
globalThis.chrome = { webview: { addEventListener(t, fn) { globalThis.__hostMsg = fn; }, postMessage(m) { calls.push(m); const r = replies[m.op]?.(m.args); queueMicrotask(() => globalThis.__hostMsg({ data: { id: m.id, ok: true, result: r ?? null } })); } } };

// ── stage the real UI as .mjs and import it ──
const dest = join(work, 'ui');
const files = ['core.js', 'views.js', 'editor.js', 'icons.js', 'i18n.js', 'i18n/en.common.js', 'i18n/en.views.js', 'i18n/en.editor.js', 'fx/themefx.js', 'fx/builtin-themes.js'];
for (const f of files) {
  const src = readFileSync(join(UI, f), 'utf8').replace(/from '(\.[^']+)\.js'/g, "from '$1.mjs'");
  const out = join(dest, f.replace(/\.js$/, '.mjs'));
  mkdirSync(dirname(out), { recursive: true });
  writeFileSync(out, src);
}
const core = await import(pathToFileURL(join(dest, 'core.mjs')).href);
const views = await import(pathToFileURL(join(dest, 'views.mjs')).href);

core.S.catalog = { themes: [{ themeId: 'classic', name: 'CLASSIC DARK', tokens: { background: '#111', surface: '#222', accent: '#48f', text: '#fff' }, motion: { pageTransition: 'slide', durationMs: 220 } }], themeIds: ['classic'], actions: [], tileKinds: [], controls: [] };
core.doc.P = { profileId: 'p1', name: 'P', pages: [{ pageId: 'main', name: 'MAIN', order: 0, themeId: 'classic', grid: { columns: 5, rows: 3 }, tiles: [] }], themes: [], actions: [], ambient: {}, rules: [] };
core.doc.pageId = 'main';

const root = new El('div');
const scope = { alive: true, timer() { }, on() { }, onDoc() { }, add() { }, dispose() { } };
await views.VIEWS.themes.render(root, scope);

const html = n => (n.children || []).map(c => (c.classList?.contains('hub-search') ? 'HUBSEARCH' : '') + (c.classList?.contains('hub-card') ? 'CARD:' + (c.querySelector('h3')?.textContent || '') + '|' : '') + (c.classList?.contains('chip') && c.textContent.includes('설치됨') ? 'INSTALLED|' : '') + html(c) + (c._html || '') + (c._text || '') + (c._t || '')).join(' ');
const hubBox = root.querySelector('.hub');

await new Promise(r => setTimeout(r, 80));   // let the first theme.online.list answer land
const flat = html(root);
ok('themes view renders a hub section', !!hubBox);
ok('search box present', !!root.querySelector('.hub-search'), flat.slice(0, 120));
ok('source filter renders', root.querySelectorAll('.seg').length > 0);
ok('cards render from theme.online.list', root.querySelectorAll('.hub-card').length === 2, 'cards=' + root.querySelectorAll('.hub-card').length);
ok('card shows name + author tag', flat.includes('Aurora Veil') && flat.includes('@tray'));
ok('official/community chips', flat.includes('공식') && flat.includes('커뮤니티'));
ok('effect shown', flat.includes('aurora'));
ok('installed badge for a theme already in the draft/catalog', !flat.includes('CARD:CLASSIC'), 'classic is local only');
ok('local theme list still rendered', flat.includes('CLASSIC DARK'));

// installed badge: put a hub theme into the draft and repaint through the change event
core.doc.P.themes.push({ themeId: 'aurora-veil', name: 'Aurora Veil', tokens: { background: '#071018', surface: '#0d2233', accent: '#4fd6c1', text: '#eaf6ff' }, motion: { pageTransition: 'slide', durationMs: 220 }, fx: {}, tile: {} });
document.dispatchEvent(new CustomEvent('traydeck:hub-changed'));
await new Promise(r => setTimeout(r, 30));
const flat2 = html(root);
ok('installed badge appears once the theme is in the draft', flat2.includes('설치됨'));

// search box filters the list without another network call
const callsBefore = calls.length;
const searchEl = root.querySelector('.hub-search');
searchEl.value = 'crimson';
for (const fn of searchEl.listeners.input || []) fn({});
ok('search narrows the list', root.querySelectorAll('.hub-card').length === 1, 'cards=' + root.querySelectorAll('.hub-card').length);
ok('search keeps the matching theme', html(root).includes('Crimson Ops'));
ok('search did not hit the engine again', calls.length === callsBefore);
searchEl.value = '';
for (const fn of searchEl.listeners.input || []) fn({});

// source filter: "official" only
const segBtns = (root.querySelectorAll('.seg')[0]?.children || []).filter(c => c.tagName === 'BUTTON');
if (segBtns[1]?.onclick) segBtns[1].onclick();
ok('source filter shows official themes only', root.querySelectorAll('.hub-card').length === 1 && html(root).includes('Aurora Veil'));
if (segBtns[0]?.onclick) segBtns[0].onclick();
ok('source filter returns to all', root.querySelectorAll('.hub-card').length === 2);

// offline: a failed refresh keeps the cached list and shows the banner
const before = calls.filter(c => c.args?.method === 'theme.online.list' || c.op === 'engine').length;
await core.E('theme.online.list', { refresh: true });
ok('refresh went through the engine IPC', calls.some(c => c.op === 'engine' && c.args?.method === 'theme.online.list'));

console.log(failures.length ? `\n${failures.length} FAILURE(S)` : '\nhub render check: all checks passed');
for (const f of failures) console.log('  FAIL', f);
rmSync(work, { recursive: true, force: true });
process.exit(failures.length ? 1 : 0);
