// Language (ko / en) for the Studio UI.
//
// The Korean source text is the translation key: every user-visible string is written as
//   i18n('데이터 · 백업')            → "Data & backup" in English builds
//   i18n('{1}개 표시 · {2}개 선택', { 1: shown, 2: picked })   → "{1} shown · {2} selected"
// English text lives in ./i18n/en.*.js as `key → English`. A missing key falls back to the Korean
// string, so an untranslated line is readable rather than blank. `scripts/verify-i18n.py` checks
// that every key used in the sources has an English entry and that no entry is orphaned.
import EN_COMMON from './i18n/en.common.js';
import EN_VIEWS from './i18n/en.views.js';
import EN_EDITOR from './i18n/en.editor.js';

export const EN = { ...EN_COMMON, ...EN_VIEWS, ...EN_EDITOR };
export const LANGS = ['ko', 'en'];
export const LANG_NAMES = { ko: '한국어', en: 'English' }; // i18n-raw: endonyms, shown as they are
const STORE = 'tray.studio.lang';

let lang = 'ko';
const subs = new Set();

/** Fills {1}, {2}… placeholders. Unknown placeholders become empty strings. */
export function fill(s, vars) {
  if (vars == null) return s;
  return String(s).replace(/\{(\d+)\}/g, (m, k) => (vars[k] == null ? '' : String(vars[k])));
}

/** Translate a Korean source string (the key) into the active language. */
export function i18n(key, vars) {
  const s = lang === 'ko' ? key : (Object.prototype.hasOwnProperty.call(EN, key) ? EN[key] : key);
  return fill(s, vars);
}

/** BCP-47 tag for toLocaleString / toLocaleDateString. */
export const locale = () => (lang === 'ko' ? 'ko-KR' : 'en-US');
export const getLang = () => lang;
export const isKo = () => lang === 'ko';

/** Subscribe to language changes; returns an unsubscribe function. */
export function onLang(fn) { subs.add(fn); return () => subs.delete(fn); }

/** System language → 'ko' | 'en' (only these two are shipped). */
export function detectLang() {
  const list = (navigator.languages && navigator.languages.length ? navigator.languages : [navigator.language || 'ko']).map(String);
  return list.some(l => l.toLowerCase().startsWith('ko')) ? 'ko' : 'en';
}

/** Applies data-i18n* attributes to a subtree of the static document. */
export function applyStatic(root = document) {
  for (const el of root.querySelectorAll('[data-i18n]')) el.textContent = i18n(el.dataset.i18n);
  for (const el of root.querySelectorAll('[data-i18n-title]')) el.title = i18n(el.dataset.i18nTitle);
  for (const el of root.querySelectorAll('[data-i18n-aria]')) el.setAttribute('aria-label', i18n(el.dataset.i18nAria));
  for (const el of root.querySelectorAll('[data-i18n-ph]')) el.placeholder = i18n(el.dataset.i18nPh);
}

/**
 * Switches language immediately: static markup, <html lang>, the locale used for dates and
 * every subscribed view re-render. With persist, the choice is remembered for the next launch.
 */
export function setLang(next, { persist = true, notify = true } = {}) {
  if (!LANGS.includes(next)) return lang;
  const changed = next !== lang;
  lang = next;
  if (persist) { try { localStorage.setItem(STORE, next); } catch { /* private mode */ } }
  document.documentElement.lang = lang;
  applyStatic();
  if (notify) for (const fn of subs) { try { fn(lang, changed); } catch (e) { console.error(e); } }
  return lang;
}

/** Toggles ko ↔ en. */
export const toggleLang = (opts) => setLang(lang === 'ko' ? 'en' : 'ko', opts);

// Initial value: the last choice on this machine, else the system language.
export function bootstrapLang() {
  let saved = null;
  try { saved = localStorage.getItem(STORE); } catch { /* ignore */ }
  return setLang(LANGS.includes(saved) ? saved : detectLang(), { persist: false, notify: false });
}
bootstrapLang();
