// App shell: boot/connect, navigation with animated pill, top bar (draft/applied/ACK state), device approvals, shortcuts.
import { host, onHost, onEngine, E, T, S, doc, h, ic, $, btn, toast, modal, ask, info, refreshCache,
  t, tn, locale, lang, langChoice, setLang, onLang } from './core.js';
import { VIEWS } from './views.js';
import { EditorView } from './editor.js';
import { ThemeStudio } from './themestudio.js';
import { MacroFlow } from './macroflow.js';
import { initUpdate } from './update.js';
import { showPatchNotes, patchNotesPending, markPatchNotesSeen } from './patch-notes.js';

/** Static markup in index.html carries data-i18n / data-i18n-title keys. */
function applyStaticI18n() {
  for (const el of document.querySelectorAll('[data-i18n]')) el.textContent = t(el.dataset.i18n);
  for (const el of document.querySelectorAll('[data-i18n-title]')) el.title = t(el.dataset.i18nTitle);
  for (const el of document.querySelectorAll('[data-i18n-aria]')) el.setAttribute('aria-label', t(el.dataset.i18nAria));
  document.documentElement.removeAttribute('data-i18n-pending');
}
applyStaticI18n();

VIEWS.editor = { titleKey: 'studio.nav.editor', icon: 'grid', render: EditorView };
VIEWS.themes = { titleKey: 'studio.nav.themes', icon: 'palette', render: ThemeStudio };
VIEWS.macros = { titleKey: 'studio.nav.macros', icon: 'zap', render: MacroFlow };
const NAV = [
  ['home', 'studio.nav.home', 'home'], ['editor', 'studio.nav.editor', 'grid'], ['library', 'studio.nav.library', 'layers'], ['sensors', 'studio.nav.sensors', 'chip'],
  ['media', 'studio.nav.media', 'image'], ['macros', 'studio.nav.macros', 'zap'], ['automation', 'studio.nav.automation', 'refresh'], ['themes', 'studio.nav.themes', 'palette'], ['ambient', 'studio.nav.ambient', 'moon'],
  '-', ['connect', 'studio.nav.connect', 'link'], ['data', 'studio.nav.data', 'database'], ['logs', 'studio.nav.logs', 'list'], ['settings', 'studio.nav.settings', 'settings'],
];
let current = null, scope = null;
const SEEN_KEY = 'tray.studio.seenVersion';

// ───────────────────────── theme (per-viewer convenience) ─────────────────────────
const themeKey = 'tray.studio.theme';
function setTheme(t) { document.documentElement.dataset.theme = t; try { localStorage.setItem(themeKey, t); } catch { } $('#themeBtn').innerHTML = ''; $('#themeBtn').append(ic(t === 'dark' ? 'sun' : 'moon')); }
try { setTheme(localStorage.getItem(themeKey) || 'dark'); } catch { setTheme('dark'); }
$('#themeBtn').onclick = () => setTheme(document.documentElement.dataset.theme === 'dark' ? 'light' : 'dark');

// ───────────────────────── nav ─────────────────────────
const nav = $('#nav'), pill = $('.nav-pill');
function buildNav() {
  nav.innerHTML = '';
  for (const n of NAV) {
    if (n === '-') { nav.append(h('div', { class: 'nav-sep' })); continue; }
    const [key, labelKey, iconName] = n;
    nav.append(h('button', { class: 'nav-item' + (key === current ? ' on' : ''), dataset: { key }, onclick: () => navigate(key) }, ic(iconName), h('span', null, t(labelKey))));
  }
  movePill(nav.querySelector('.nav-item.on'));
}
function movePill(el) { if (!el) return; pill.style.transform = `translateY(${el.offsetTop}px)`; pill.style.height = el.offsetHeight + 'px'; }
addEventListener('resize', () => movePill(nav.querySelector('.nav-item.on')));

/** View scope: timers/subscriptions created by a view are disposed when leaving it. */
function makeScope() {
  const disposers = [];
  return {
    alive: true,
    timer(fn, ms, now = true) { let busy = false; const tick = async () => { if (busy || !this.alive) return; busy = true; try { await fn(); } catch (e) { console.warn(e); } busy = false; }; if (now) tick(); const id = setInterval(tick, ms); disposers.push(() => clearInterval(id)); },
    on(type, fn) { disposers.push(onEngine(type, fn)); },
    onDoc(fn) { disposers.push(doc.onChange(fn)); },
    add(fn) { disposers.push(fn); },
    dispose() { this.alive = false; disposers.forEach(d => { try { d(); } catch { } }); },
  };
}

export async function navigate(key) {
  if (!VIEWS[key]) key = 'home';
  if (!doc.P) return;
  current = key;
  nav.querySelectorAll('.nav-item').forEach(b => b.classList.toggle('on', b.dataset.key === key));
  movePill(nav.querySelector('.nav-item.on'));
  scope?.dispose(); scope = makeScope();
  const root = $('#view'); root.innerHTML = '';
  const page = h('div', { class: 'page' + (key === 'editor' ? ' split' : '') });
  root.append(page);
  try { await VIEWS[key].render(page, scope); }
  catch (e) { console.error(e); page.innerHTML = ''; page.append(h('div', { class: 'page-head' }, h('div', null, h('h1', null, t('common.error')), h('p', null, e.message)))); }
}
window.studioNavigate = navigate;
onHost('navigate', ({ page }) => navigate(page));

// Language change from the settings screen re-renders the shell and the current view immediately.
onLang(() => { buildNav(); applyStaticI18n(); refreshTop(); if (doc.P && current) navigate(current); });

// ───────────────────────── top bar ─────────────────────────
$('#undoBtn').append(ic('undo')); $('#redoBtn').append(ic('redo'));
$('#undoBtn').onclick = () => doc.undo(); $('#redoBtn').onclick = () => doc.redo();
const applyBtn = $('#applyBtn');
applyBtn.prepend(ic('upload'));
applyBtn.onclick = async () => {
  if (applyBtn.classList.contains('busy')) return;
  applyBtn.classList.add('busy');
  try {
    const { ok, msg } = await doc.apply();
    setStatus(msg);
    if (ok) { applyBtn.classList.remove('done'); void applyBtn.offsetWidth; applyBtn.classList.add('done'); toast(msg, 'ok'); }
    else await info(t('studio.apply.failedTitle'), msg, { danger: true, icon: 'warn' });
  } catch (e) { await info(t('studio.apply.failedTitle'), e.message, { danger: true, icon: 'warn' }); }
  finally { applyBtn.classList.remove('busy'); }
};
$('#issueChip').onclick = () => { navigate('editor'); setTimeout(() => window.editorShowIssues?.(), 80); };

function setStatus(s) { const el = $('#statusText'); el.textContent = s; el.classList.remove('flash'); void el.offsetWidth; el.classList.add('flash'); }
doc.statusSubs.add(setStatus);
function refreshTop() {
  const P = doc.P;
  $('#profileName').textContent = P?.name || '—';
  const sc = $('#saveChip');
  sc.className = 'chip' + (doc.saving ? ' saving' : doc.dirty ? ' warn' : ' ok');
  sc.textContent = doc.saving ? t('studio.shell.saving') : doc.dirty ? t('studio.shell.draftNotApplied', { revision: doc.applied }) : t('studio.shell.applied', { revision: doc.applied });
  const lc = $('#linkChip');
  if (doc.ack > 0) { lc.className = 'chip ' + (doc.ack === doc.applied ? 'ok' : 'warn'); lc.textContent = t('studio.shell.tabletAck', { revision: doc.ack }) + (doc.ack === doc.applied ? ' ✓' : ' ' + t('studio.shell.ackPending')); }
  else { lc.className = 'chip accent'; lc.textContent = t('studio.shell.tabletUnlinked'); }
  const errs = doc.issues.filter(i => i.severity === 'error').length;
  const chip = $('#issueChip'); chip.classList.toggle('hidden', errs === 0); chip.innerHTML = ''; chip.append(ic('warn'), tn('studio.shell.validationErrors', errs));
  $('#undoBtn').disabled = !doc.canUndo; $('#redoBtn').disabled = !doc.canRedo;
  applyBtn.classList.toggle('dirty', doc.dirty);
}
doc.onChange(refreshTop);

setInterval(() => { $('#clockText').textContent = new Date().toLocaleString(locale(), { hour12: false }); }, 1000);

// ───────────────────────── keyboard ─────────────────────────
document.addEventListener('keydown', e => {
  const inField = /^(INPUT|TEXTAREA|SELECT)$/.test(e.target.tagName);
  if (e.ctrlKey && !e.shiftKey && !e.altKey) {
    const k = e.key.toLowerCase();
    if (k === 's') { e.preventDefault(); applyBtn.click(); }
    else if (k === 'z' && !inField) { e.preventDefault(); doc.undo(); }
    else if (k === 'y' && !inField) { e.preventDefault(); doc.redo(); }
  }
});

// ───────────────────────── engine events ─────────────────────────
onEngine('profile.ack', b => { doc.ack = b.revision || 0; setStatus(t('studio.status.ackReceived', { revision: doc.ack })); refreshTop(); });
onEngine('profile.nack', b => setStatus(t('studio.status.nack', { revision: b.revision, code: b.code, reason: b.reason })));
onEngine('device.connected', b => { setStatus(t('studio.status.deviceConnected', { name: b.name, address: b.address })); toast(t('studio.status.deviceConnectedToast', { name: b.name }), 'ok'); });
onEngine('device.disconnected', b => { setStatus(t('studio.status.deviceDisconnected', { name: b.name })); doc.ack = 0; refreshTop(); });
onEngine('action.result', b => setStatus(`[${b.device}] ${b.actionType} → ${b.status} ${b.code ?? ''} ${b.message ?? ''}`));
onEngine('confirm.request', async b => {
  const ok = await ask(t('studio.confirm.macroTitle'), b.message || '', { ok: t('studio.confirm.continue'), cancel: t('studio.confirm.abort'), icon: 'zap' });
  await T('confirm.answer', { confirmId: b.confirmId, accept: ok });
});
onEngine('pairing.request', b => askApprove(b));

const asked = new Set();
async function askApprove(req) {
  const id = req.claimId; if (!id || asked.has(id)) return; asked.add(id);
  host('window.flash').catch(() => { });
  const body = h('div', { class: 'device-ask' }, h('div', { class: 'tab' }), h('dl', { class: 'kv' },
    h('dt', null, t('studio.pairing.name')), h('dd', null, req.deviceName ?? ''), h('dt', null, t('studio.pairing.model')), h('dd', null, req.model ?? ''), h('dt', null, t('studio.pairing.address')), h('dd', null, req.address ?? '')));
  const approve = await modal({ title: t('studio.pairing.requestTitle'), icon: 'tablet', body, msg: t('studio.pairing.requestBody'), cancelValue: false,
    buttons: [{ label: t('studio.pairing.reject'), value: false, cls: 'danger' }, { label: t('studio.pairing.approve'), value: true, cls: 'primary' }] });
  const res = await T('pairing.decide', { claimId: id, approve });
  const m = res === true ? (approve ? t('studio.pairing.approved') : t('studio.pairing.rejected')) : t('studio.pairing.expired');
  setStatus(m); toast(m, res === true && approve ? 'ok' : 'info');
}

// ───────────────────────── boot / connection ─────────────────────────
const boot = $('#boot');
let wasConnected = true;
function engineCard(state, title, sub) {
  const dot = $('#engineCard .dot'); dot.className = 'dot ' + state;
  $('#engineTitle').textContent = title; $('#engineSub').textContent = sub || '';
}
async function connect() {
  $('#bootRetry').classList.add('hidden');
  $('#bootMsg').textContent = t('studio.shell.connectingEngine');
  $('#bootSub').textContent = t('studio.shell.connectAutoStart');
  wasConnected = true; // the connected event that ConnectAsync raises is handled here, not by the reconnect path
  const ok = await host('engine.connect').catch(() => false);
  if (!ok) {
    $('#bootMsg').textContent = t('studio.shell.connectFailed');
    $('#bootSub').textContent = t('studio.shell.connectFailedHint');
    $('#bootRetry').classList.remove('hidden');
    engineCard('bad', t('studio.shell.engineFailed'), t('studio.shell.retryHint'));
    return;
  }
  await afterConnect(true);
}
async function afterConnect(first) {
  await doc.load();
  await refreshCache().catch(() => { });
  const st = S.status;
  engineCard('ok', t('studio.shell.engineVersionPort', { version: st?.version ?? '?', port: st?.port ?? '?' }), st?.hostName || '');
  boot.classList.add('out');
  if (first) navigate(S.info?.startPage || 'home'); else if (current) navigate(current);
  for (const p of (await E('pairing.pending').catch(() => [])) || []) askApprove(p);
}
$('#bootRetry').onclick = connect;
onHost('engine.state', async ({ connected }) => {
  if (!connected) {
    wasConnected = false;
    engineCard('bad', t('studio.shell.engineDisconnected'), t('studio.shell.reconnecting'));
    boot.classList.remove('out'); $('#bootMsg').textContent = t('studio.shell.disconnectedReconnecting'); $('#bootSub').textContent = t('studio.shell.disconnectedHint');
    $('#bootRetry').classList.remove('hidden');
  } else if (!wasConnected) { wasConnected = true; await afterConnect(false); }
});

// flush the debounced draft before the window closes
window.studioBeforeClose = async () => { try { if (doc.saving) await doc.save(); } finally { host('flush.done').catch(() => { }); } };

// ───────────────────────── first run: language onboarding ─────────────────────────
// Shown once, before anything else, when the user has never chosen a language (no stored choice and
// no ?lang override). Picking a language applies immediately and is remembered.
const ONBOARD_KEY = 'tray.studio.langChosen';
async function firstRunLanguage() {
  let chosen = false;
  try { chosen = localStorage.getItem(ONBOARD_KEY) === '1'; } catch { }
  if (chosen || urlLangOverride()) return;
  const items = [['ko', t('studio.settings.langKo')], ['en', t('studio.settings.langEn')], ['ja', t('studio.settings.langJa')], ['zh-CN', t('studio.settings.langZh')]];
  const picked = await modal({
    title: t('studio.onboarding.title'), msg: t('studio.onboarding.body'), icon: 'globe', cancelValue: lang,
    buttons: items.map(([v, label]) => ({ label, value: v, cls: v === lang ? 'primary' : '' })),
  });
  try { localStorage.setItem(ONBOARD_KEY, '1'); } catch { }
  setLang(picked);
}
function urlLangOverride() { try { return !!new URLSearchParams(location.search).get('lang'); } catch { return false; } }

(async () => {
  try { S.info = await host('init'); S.catalog = S.info.catalog; } catch (e) { $('#bootMsg').textContent = e.message; return; }
  buildNav();
  refreshTop();
  await firstRunLanguage();
  initUpdate();
  // After an update: the first launch of a new version opens the animated patch notes once (never in a loop).
  const ver = String(S.info?.studioVersion || '');
  // Preview harness: never cover the screenshots, unless ?pn is given (then it is the thing being checked).
  const pnAllowed = !window.__TRAY_DEV__ || new URLSearchParams(location.search).has('pn');
  if (pnAllowed && ver && patchNotesPending(localStorage, SEEN_KEY, ver)) {
    markPatchNotesSeen(localStorage, SEEN_KEY, ver);
    window.showPatchNotesAgain = () => showPatchNotes({ t, version: ver });
    setTimeout(() => showPatchNotes({ t, version: ver }), 900);
  } else window.showPatchNotesAgain = () => showPatchNotes({ t, version: ver });
  setTimeout(connect, 600); // let the logo animation land
})();
