// Language (ko / en) for the tablet UI.
//
// Same convention as the Studio: the Korean source text is the key, English lives in ./i18n/en.js,
// and a missing key falls back to Korean (readable) instead of blank.
// The choice is a device preference (prefs.lang: "system" | "ko" | "en"); the native side stores it
// and reports the system language in `ready`, so both the WebView and the resources agree.
import EN from './i18n/en.js';

export const EN_MAP = EN;
export const LANG_CHOICES = ['system', 'ko', 'en'];
export const LANG_LABELS = { system: '시스템', ko: '한국어', en: 'English' }; // i18n-raw: language names

let lang = 'ko';
const subs = new Set();

export function fill(s, vars) {
  if (vars == null) return s;
  return String(s).replace(/\{(\d+)\}/g, (m, k) => (vars[k] == null ? '' : String(vars[k])));
}

export function i18n(key, vars) {
  const s = lang === 'ko' ? key : (Object.prototype.hasOwnProperty.call(EN, key) ? EN[key] : key);
  return fill(s, vars);
}

export const locale = () => (lang === 'ko' ? 'ko-KR' : 'en-US');
export const getLang = () => lang;

export function onLang(fn) { subs.add(fn); return () => subs.delete(fn); }

/** "system" follows the language Android reports. */
export function resolveLang(choice, systemLang) {
  if (choice === 'ko' || choice === 'en') return choice;
  return systemLang === 'ko' || systemLang === 'en' ? systemLang : 'en';
}

export function setLang(next, { notify = true } = {}) {
  const v = next === 'en' ? 'en' : 'ko';
  const changed = v !== lang;
  lang = v;
  document.documentElement.lang = lang;
  if (notify) for (const fn of subs) { try { fn(lang, changed); } catch (e) { console.error(e); } }
  return lang;
}
