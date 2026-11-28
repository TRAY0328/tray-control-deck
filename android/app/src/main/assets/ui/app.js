// TRAY Control Deck — Player UI (runs locally inside the APK's WebView; the network/crypto engine is native Kotlin).
// Rules kept from the native UI: no fake data, offline taps never queued, first touch on ambient only dismisses,
// statuses always shown with icon + text (not color only), reduce-motion honoured.
import { icon } from './icons.js';
import { t, tn, locale, lang, setLang, langChoice, langName, fmtDateTime } from './i18n/i18n.js';
import { createFx, applyTheme, press as fxPress, normalizeTheme, enter as fxEnter } from './fx/themefx.js';
import BUILTIN_THEMES from './fx/builtin-themes.js';
import { showPatchNotes, patchNotesPending, markPatchNotesSeen } from './fx/patch-notes.js';

const $ = (s, r = document) => r.querySelector(s);
const h = (tag, cls, html) => { const e = document.createElement(tag); if (cls) e.className = cls; if (html != null) e.innerHTML = html; return e; };
const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const clamp = (v, a, b) => Math.max(a, Math.min(b, v));

// ───────────────────────── native bridge ─────────────────────────
const N = window.TrayNative;
const pending = new Map(); let pid = 0;
function call(method, ...args) {
  if (!N) return null;
  try { const r = N.call(method, JSON.stringify(args)); return r ? JSON.parse(r) : null; } catch (e) { console.error(method, e); return null; }
}
function callAsync(method, ...args) {
  return new Promise(res => {
    const r = call(method, ...args);
    if (r && r.pending) pending.set(r.pending, res); else res(r);
  });
}

// ───────────────────────── state ─────────────────────────
const S = {
  link: { state: 'OFFLINE', ko: '', canControl: false, error: null, host: 'PC', paired: false },
  profile: null, appState: null, media: null, mediaThumb: null, spectrum: null, fxAudio: null, update: null, pcUpdate: null, runs: {}, readback: {},
  catalog: {}, tele: {}, hist: {}, prefs: { reduceMotion: false, showRtt: true, haptics: true, gfx: 'auto', keepOn: 'charging', loopPages: null, ambientSec: -1, pinned: false, lastPage: null },
  device: {}, sync: null, rtt: null, page: 0, ambient: false, info: {},
};
const listeners = { tele: new Map() }; // sensorId → Set(fn)

window.deck = {
  resolve(id, json) { const f = pending.get(id); pending.delete(id); f && f(json); },
  emit(type, p) {
    switch (type) {
      case 'state': { const was = S.link; S.link = p; onLink(was); break; }
      case 'sync': S.sync = p; drawSync(); break;
      case 'profile': S.profile = p; buildDeck(); break;
      case 'appState': S.appState = p; refreshStateful(); break;
      case 'media': S.media = p; refreshMedia(); if (p && p.thumbHash && p.thumbHash !== S.mediaThumbHash) loadThumb(p.thumbHash); break;
      case 'spectrum': S.spectrum = p; drawSpectrum(); break;
      case 'fxAudio': S.fxAudio = p; pageFx?.setAudio?.(p); ambFx?.setAudio?.(p); break;
      case 'bundleProgress': { const box = document.querySelector('.bupd'); box?._progress?.(p?.percent ?? 0); break; }
      case 'bundleState': S.bundle = p; paintBundleRow(); break;
      case 'update': S.update = p; paintUpdateBanner(); break;
      case 'pcUpdate': S.pcUpdate = p; paintUpdateBanner(); break;
      case 'updateProgress': { const bar = document.querySelector('.uprog i'), lb = document.querySelector('.uprog span'); if (bar) bar.style.width = (p.percent || 0) + '%'; if (lb) lb.textContent = t('deck.update.downloading', { percent: p.percent ?? 0 }); break; }
      case 'runs': S.runs = p || {}; refreshRuns(); break;
      case 'readback': S.readback = p || {}; refreshControls(); break;
      case 'catalog': S.catalog = p || {}; refreshAllSensors(); break;
      case 'tele': for (const [id, v] of Object.entries(p)) { S.tele[id] = v; pushHist(id, v); fire(id); } break;
      case 'teleHist': for (const [id, arr] of Object.entries(p)) { S.hist[id] = arr.slice(-900); fire(id); } break;
      case 'rtt': S.rtt = p; drawTop(); break;
      case 'device': S.device = p; drawTop(); pageFx?.setLowPower(lowPower()); break;
      case 'pairStatus': { const el = $('#pairStatus'); if (el) el.textContent = p.text; break; }
      case 'event': onEvent(p); break;
      case 'back': onBack(); break;
    }
  },
};
function pushHist(id, v) { const a = S.hist[id] || (S.hist[id] = []); a.push([v.ts || Date.now(), v.s ? null : v.v]); if (a.length > 900) a.splice(0, a.length - 900); }
function fire(id) { const set = listeners.tele.get(id); if (set) for (const f of set) f(); }

// ───────────────────────── formatting (units never mixed; null ≠ 0) ─────────────────────────
function fmt(v, unit, dec = 0, status = 'OK') {
  if (status && status !== 'OK' && status !== 'WAITING') return ({ UNSUPPORTED: t('deck.unsupported'), PERMISSION_REQUIRED: t('deck.permissionRequired'), STALE: t('deck.stale'), DISCONNECTED: t('deck.disconnected'), ERROR: t('deck.error'), UNAVAILABLE: 'N/A' })[status] || status;
  if (v == null) return status === 'WAITING' ? '…' : 'N/A';
  const f = (x, d) => x.toFixed(d);
  switch (unit) {
    case 'B': return Math.abs(v) >= 2 ** 30 ? f(v / 2 ** 30, 1) + ' GiB' : Math.abs(v) >= 2 ** 20 ? f(v / 2 ** 20, 0) + ' MiB' : f(v / 1024, 0) + ' KiB';
    case 'B/s': return v >= 1e9 ? f(v / 1e9, 2) + ' GB/s' : v >= 1e6 ? f(v / 1e6, 1) + ' MB/s' : v >= 1e3 ? f(v / 1e3, 0) + ' KB/s' : f(v, 0) + ' B/s';
    case 's': { const s = Math.floor(v); return s >= 86400 ? t('deck.duration.daysHours', { days: Math.floor(s / 86400), hours: Math.floor(s % 86400 / 3600) }) : s >= 3600 ? t('deck.duration.hoursMinutes', { hours: Math.floor(s / 3600), minutes: Math.floor(s % 3600 / 60) }) : t('deck.duration.minutesSeconds', { minutes: Math.floor(s / 60), seconds: s % 60 }); }
    case 'bool': return v ? t('deck.yes') : t('deck.no');
    case '%': return f(v, dec) + '%';
    case '': case 'count': case 'level': case undefined: return f(v, dec);
    default: return f(v, dec) + ' ' + unit;
  }
}
const mmss = s => { s = Math.max(0, Math.floor(s)); return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`; };

// ───────────────────────── toasts / dialogs / sheets ─────────────────────────
function toast(msg, kind = '') {
  const t = h('div', `toast glass ${kind}`, esc(msg));
  $('#toasts').append(t);
  setTimeout(() => { t.classList.add('out'); setTimeout(() => t.remove(), 400); }, 3600);
}
let overlays = 0;
function setOverlay(d) { overlays = Math.max(0, overlays + d); call('setBackState', overlays > 0); }
function closeTop() { const all = $('#overlay').children; if (!all.length) return false; const last = [...all].reverse().find(e => e.dataset.close); if (last) last._close(); return true; }
function onBack() { if (!closeTop() && S.ambient) exitAmbient(); }

function sheet(title, bodyEl) {
  const scrim = h('div', 'scrim'); const sh = h('div', 'sheet glass');
  sh.append(h('h3', null, esc(title)), bodyEl);
  const close = () => { scrim.remove(); sh.style.animation = 'sheetUp .3s reverse both'; setTimeout(() => sh.remove(), 280); setOverlay(-1); };
  scrim.onclick = close; sh.dataset.close = '1'; sh._close = close;
  $('#overlay').append(scrim, sh); setOverlay(1);
  return close;
}
function dialog({ title, body, okText = t('deck.run'), cancelText = t('deck.cancel'), danger = false, countdown = 0, icon: icName = 'warn' }) {
  return new Promise(res => {
    const scrim = h('div', 'scrim'); const d = h('div', 'dialog glass');
    d.innerHTML = `<div class="ic">${icon(icName)}</div><h3>${esc(title)}</h3><p>${esc(body)}</p>` +
      (countdown ? `<div class="countdown" style="--cd:${countdown}s"><span>${t('deck.safetyCheck')}</span><i></i></div>` : '') +
      `<div class="row"><button class="btn ghost" data-v="0">${esc(cancelText)}</button><button class="btn ${danger ? 'danger' : 'primary'}" data-v="1">${esc(okText)}</button></div>`;
    const ok = d.querySelector('[data-v="1"]');
    if (countdown) { ok.disabled = true; ok.style.opacity = .5; setTimeout(() => { ok.disabled = false; ok.style.opacity = 1; }, countdown * 1000); }
    const done = v => { scrim.remove(); d.remove(); setOverlay(-1); res(v); };
    d.querySelectorAll('[data-v]').forEach(b => b.onclick = () => !b.disabled && done(b.dataset.v === '1'));
    scrim.onclick = () => done(false); d.dataset.close = '1'; d._close = () => done(false);
    $('#overlay').append(scrim, d); setOverlay(1);
  });
}
// ripple on all .btn
document.addEventListener('pointerdown', e => {
  const b = e.target.closest('.btn'); if (!b) return;
  const r = b.getBoundingClientRect(), s = Math.max(r.width, r.height) * 2;
  const rp = h('span', 'ripple'); rp.style.cssText = `width:${s}px;height:${s}px;left:${e.clientX - r.left - s / 2}px;top:${e.clientY - r.top - s / 2}px`;
  b.append(rp); setTimeout(() => rp.remove(), 650);
}, true);

// ───────────────────────── screens ─────────────────────────
function show(id) { for (const s of ['pair', 'deck']) $('#' + s).classList.toggle('hidden', s !== id); }
function applyMotion() { document.documentElement.classList.toggle('rm', !!(S.prefs.reduceMotion || S.profile?.settings?.reduceMotion || S.profile?.settings?.animationLevel === 'none')); }

function onLink(was) {
  if (!S.link.paired && !S.profile) { const m = $('#pair').dataset.mode; if (m !== 'working' && m !== 'manual') renderPair(); show('pair'); return; }
  if ($('#pair').dataset.mode === 'working' && S.link.paired) { /* paired → deck */ }
  if (!S.profile) { renderWaiting(); show('pair'); return; }
  show('deck'); drawTop(); drawOffline();
  if (was && was.canControl !== S.link.canControl && richFx()) { const tb = $('#deck .topbar'); if (tb) { tb.classList.remove('linkflash', 'ok', 'bad'); void tb.offsetWidth; tb.classList.add('linkflash', S.link.canControl ? 'ok' : 'bad'); } }
  if (S.link.state === 'REVOKED' && !S.link.paired) dialog({ title: t('deck.thisDeviceWasUnpaired'), body: t('deck.thePCRemovedThisDevicePairIt'), okText: t('deck.pairAgain'), cancelText: t('deck.close') }).then(v => { if (v) { call('unpair'); S.profile = null; renderPair(); show('pair'); } });
  if (was && !was.canControl && S.link.canControl) { refreshAllTiles(); setTimeout(() => checkUpdate(false), 1500); }
  if (was && was.canControl && !S.link.canControl) refreshAllTiles();
}

// ── pairing ──
function renderPair(mode = 'intro', err = null) {
  const el = $('#pair'); el.dataset.mode = mode; el.innerHTML = '';
  const hero = h('div', 'pair-hero', `<div class="logo"><b></b><b></b><b></b><b></b></div><h1>TRAY CONTROL DECK</h1><p>${t('deck.pair.tagline')}</p>
    <div class="chips"><span class="chip">${icon('shield')}${t('deck.pair.tls')}</span><span class="chip">${icon('wifi')}${t('deck.pair.noServer')}</span><span class="chip">${icon('zap')}${t('deck.pair.noSignup')}</span></div>`);
  const card = h('div', 'pair-card glass');
  el.append(hero, card);
  if (mode === 'intro') {
    card.innerHTML = `<h2>${t('deck.pair.introTitle')}</h2><div class="steps">
      <div class="step"><div class="n">1</div><div><b>${t('deck.pair.step1Title')}</b><span>${t('deck.pair.step1Body', { link: `<b style="display:inline">${t('deck.pair.createQr')}</b>` })}</span></div></div>
      <div class="step"><div class="n">2</div><div><b>${t('deck.pair.step2Title')}</b><span>${t('deck.pair.step2Body')}</span></div></div>
      <div class="step"><div class="n">3</div><div><b>${t('deck.pair.step3Title')}</b><span>${t('deck.pair.step3Body')}</span></div></div></div>
      <div class="actions"><button class="btn primary glow-pulse" id="bScan">${icon('qr')}${t('deck.pair.scanButton')}</button><button class="btn ghost" id="bManual">${icon('keyboard')}${t('deck.pair.manualButton')}</button></div>
      <div style="text-align:center;margin-top:12px"><button class="btn link" id="bDiag">${t('deck.pair.diagnose')}</button></div>`;
    $('#bScan').onclick = async () => {
      const r = await callAsync('scanQr');
      if (!r || r.cancelled) return;
      if (r.denied) { renderPair('manual', t('deck.pair.cameraDenied')); return; }
      startPair(() => callAsync('pair', r.text));
    };
    $('#bManual').onclick = () => renderPair('manual');
    $('#bDiag').onclick = openDiagnostics;
  } else if (mode === 'manual') {
    card.innerHTML = `<h2>${t('deck.pair.manualTitle')}</h2><p style="color:var(--dim);font-size:13px;margin:-8px 0 18px;line-height:1.5">${t('deck.pair.manualBody')}</p>
      <label class="field"><span>${t('deck.pair.addressLabel')}</span><input id="mAddr" inputmode="decimal" placeholder="192.168.0.10"></label>
      <label class="field"><span>${t('deck.pair.portLabel')}</span><input id="mPort" inputmode="numeric" value="43728"></label>
      <label class="field"><span>${t('deck.pair.fingerprintLabel')}</span><input id="mFp" autocapitalize="characters" spellcheck="false"></label>
      <label class="field"><span>${t('deck.pair.codeLabel')}</span><input id="mCode" autocapitalize="characters" placeholder="XXXXX-XXXXX" spellcheck="false"></label>
      <div class="actions"><button class="btn primary" id="mGo">${icon('shield')}${t('deck.pair.connectSecurely')}</button><button class="btn ghost" id="mBack">${icon('back')}${t('deck.pair.back')}</button></div>`;
    $('#mBack').onclick = () => renderPair();
    $('#mGo').onclick = () => {
      const a = $('#mAddr').value.trim(), p = parseInt($('#mPort').value) || 43728, f = $('#mFp').value.trim(), c = $('#mCode').value.trim();
      if (!a || f.length < 20 || c.replace(/[^0-9A-Za-z]/g, '').length < 10) { toast(t('deck.pair.manualIncomplete'), 'warn'); return; }
      startPair(() => callAsync('pairManual', a, p, f, c));
    };
  } else if (mode === 'working') {
    card.innerHTML = `<div class="working"><div class="orbit"><i></i><i></i><i></i><b></b></div><p id="pairStatus">${t('deck.pair.connecting')}</p><span style="color:var(--dim);font-size:13px;margin-top:6px">${t('deck.pair.approveHint')}</span></div>`;
  }
  if (err) card.append(h('div', 'banner', esc(err)));
}
async function startPair(fn) {
  renderPair('working');
  const r = await fn();
  if (!r || !r.ok) renderPair('intro', r?.message || r?.code || t('deck.pair.failed'));
  else { toast(t('deck.pair.connectedLoading'), ''); call('haptic', 'confirm'); }
}
function renderWaiting() {
  const el = $('#pair'); el.dataset.mode = 'waiting'; el.innerHTML = '';
  const card = h('div', 'pair-card glass', `<div class="working"><div class="orbit"><i></i><i></i><i></i><b></b></div><p>${esc(linkLabel() || t('deck.pair.connecting'))}</p>
    <span style="color:var(--dim);font-size:13px;margin-top:6px">${esc(S.link.error?.message || (S.sync ? `${S.sync.phase} ${Math.round(S.sync.received / 1024)} / ${Math.round(S.sync.total / 1024)} KiB` : t('deck.pair.receivingDeck')))}</span></div>
    <div class="actions"><button class="btn primary" id="wRetry">${icon('refresh')}${t('deck.pair.reconnect')}</button><button class="btn ghost" id="wDiag">${icon('activity')}${t('deck.pair.diagnoseShort')}</button></div>`);
  el.append(h('div', 'pair-hero', `<div class="logo spin"><b></b><b></b><b></b><b></b></div><h1>${esc(S.link.host || 'TRAY')}</h1>`), card);
  $('#wRetry').onclick = () => call('retry'); $('#wDiag').onclick = openDiagnostics;
}

// ───────────────────────── deck ─────────────────────────
// Themes: built-ins bundled with this APK (themes/builtin) win for known ids; unknown ids use the copy the PC embedded in the profile.
const BUILTIN = Object.fromEntries(BUILTIN_THEMES.map(t => [t.themeId, t]));
function themeOf(id) {
  const raw = BUILTIN[id] || S.profile?.themes?.find(x => x.themeId === id) || BUILTIN.classic;
  const t = normalizeTheme(raw), k = t.tokens;
  return Object.assign(t, { bg: k.background, surface: k.surface, text: k.text, dim: k.textDim, accent: k.accent, r: k.radius, glow: k.glow, rgb: k.rgb, light: k.light,
    tr: t.motion.pageTransition, dur: Math.max(160, t.motion.durationMs + 80), press: t.motion.pressScale });
}
const lowPower = () => !!(S.prefs.reduceMotion || (S.device.thermal ?? 0) >= 3 || (!S.device.charging && (S.device.battery ?? 100) <= 15));
let pageFx = null;
/** Rich motion allowed? (not reduced-motion, not graphics saver, animation level not none/light) */
const richFx = () => !document.documentElement.classList.contains('rm') && !document.documentElement.classList.contains('gfx-saver') && !['none', 'light'].includes(S.profile?.settings?.animationLevel);
// performance guard: the fx controller reports its level; saver/static also turns off blur + CSS loops
function onGfx(level, stats) {
  S.gfx = { level, ...stats };
  document.documentElement.classList.toggle('gfx-saver', level === 'saver' || level === 'static' || S.prefs.gfx === 'saver');
  const el = document.getElementById('gfxNow'); if (el) el.textContent = gfxText();
}

// Link state comes from the native side as a code; the label is translated here so it follows the
// language chosen in the app, not the language the APK was built in.
function linkLabel() {
  const k = { OFFLINE: 'deck.link.offline', CONNECTING: 'deck.link.connecting', SYNCING: 'deck.link.syncing', ONLINE: 'deck.link.online', PAUSED: 'deck.link.paused', REVOKED: 'deck.link.revoked', ERROR: 'deck.link.error' }[S.link.state];
  return k ? t(k) : (S.link.state || '');
}

const GFX_KO = { max: t('deck.gfx.max'), balanced: t('deck.gfx.balanced'), saver: t('deck.gfx.saver'), static: t('deck.gfx.static') };
function gfxText() { const g = S.gfx; return g ? t('deck.gfx.current', { level: GFX_KO[g.level] || g.level, extra: g.fps ? t('deck.gfx.fpsCost', { fps: g.fps, cost: g.cost }) : '' }) : t('deck.gfx.notMeasured'); }
function startPageFx(i) {
  pageFx?.destroy(); pageFx = null;
  const el = track?.children[i]; if (!el || !el._theme) return;
  const t = el._theme;
  if (t.fx.background === 'none' && !t.fx.assetHash && t.fx.overlay === 'none') return;
  pageFx = createFx(el, t, { assetUrl: h => '/files/' + h, isVideo: h => (S.profile?.assetMime?.[h] || '').startsWith('video/'), lowPower: lowPower(), reduced: document.documentElement.classList.contains('rm'),
    quality: S.prefs.gfx || 'auto', onQuality: onGfx });
  (el.querySelector('.scroller') || el.querySelector('.grid'))?.before(pageFx.layer);
  pageFx.start();
}
// gyro parallax: the animated background drifts opposite to the device tilt (rich motion only)
let gyro = { x: 0, y: 0, raf: 0 };
window.addEventListener('deviceorientation', e => {
  if (!richFx() || e.beta == null) return;
  gyro.x = Math.max(-1, Math.min(1, (e.gamma || 0) / 25)); gyro.y = Math.max(-1, Math.min(1, ((e.beta || 0) - 40) / 25));
  if (!gyro.raf) gyro.raf = requestAnimationFrame(() => { gyro.raf = 0; const d = document.getElementById('deck'); d?.style.setProperty('--gx', gyro.x.toFixed(3)); d?.style.setProperty('--gy', gyro.y.toFixed(3)); });
}, { passive: true });
document.addEventListener('visibilitychange', () => { if (document.hidden) pageFx?.stop(); else if (!S.ambient) pageFx?.start(); });
let PHONE = new URLSearchParams(location.search).get('form') === 'phone'; // set from the native build flavour at boot (?form= only for previews)
if (PHONE) document.documentElement.classList.add('phone');
const portrait = () => window.innerHeight > window.innerWidth * 1.1;
let lastPortrait = null;
window.addEventListener('resize', () => { const p = portrait(); if (S.profile && lastPortrait !== null && p !== lastPortrait) buildDeck(); lastPortrait = p; });
const pages = () => (S.profile?.pages || []).slice().sort((a, b) => a.order - b.order);
const action = id => S.profile?.actions?.find(a => a.actionId === id);
const tileRegistry = new Map(); // tileId → {el, tile, update()}
let track, viewport;

function buildDeck() {
  applyMotion(); lastPortrait = portrait();
  const el = $('#deck'); el.innerHTML = '';
  for (const [, set] of listeners.tele) set.clear();
  for (const r of tileRegistry.values()) clearInterval(r.timer); // widget/clock intervals of the previous build
  tileRegistry.clear();
  if (!S.profile) return;
  el.append(h('div', 'topbar glass', ''), h('div', 'updbar hidden', ''), h('div', 'offline hidden', ''), h('div', 'syncbar hidden', '<i></i>'));
  viewport = h('div', 'viewport'); track = h('div', 'track'); viewport.append(track); el.append(viewport, h('div', 'dots'));
  const ps = pages();
  ps.forEach((pg, pi) => track.append(buildPage(pg, pi)));
  const want = S.prefs.lastPage ?? S.profile.homePageId;
  S.page = Math.max(0, ps.findIndex(p => p.pageId === want));
  goTo(S.page, false);
  attachPager();
  drawTop(); drawOffline(); drawSync(); paintUpdateBanner();
  if (EDIT.on) {
    const bar = h('div', 'editbar glass');
    bar.innerHTML = `<b>${esc(t('deck.edit.mode'))}</b><span class="sp"></span><button class="btn sm ghost" id="eAdd">${esc(t('deck.edit.add'))}</button><button class="btn sm ghost" id="eDash">${esc(t('deck.dashboard.add'))}</button><button class="btn sm ghost" id="eCancel">${esc(t('common.cancel'))}</button><button class="btn sm primary" id="eSave">${esc(t('deck.edit.save'))}</button>`;
    el.append(bar);
    bar.querySelector('#eCancel').onclick = () => exitEdit(false);
    bar.querySelector('#eSave').onclick = () => commitEdit();
    bar.querySelector('#eAdd').onclick = () => addTile();
    bar.querySelector('#eDash').onclick = () => addDashboardTile();
    requestAnimationFrame(() => bar.classList.add('in'));
  }
  show('deck');
  resubscribe();
  armIdle();
}

function buildPage(pg, pi) {
  const t = themeOf(pg.themeId);
  const page = h('div', 'page');
  page.dataset.page = pg.pageId;
  page.style.cssText = `--pbg:${t.bg};--surface-solid:${t.surface};--text:${t.text};--dim:${t.dim};--accent:${t.accent};--r:${t.r}px;--press:${t.press}`;
  applyTheme(page, t); page._theme = t;
  if (pg.background?.assetHash) {
    const src = '/files/' + pg.background.assetHash;
    page.append(pg.background.kind === 'video' ? Object.assign(h('video', 'bgimg'), { src, muted: true, loop: true, autoplay: true, playsInline: true }) : Object.assign(h('img', 'bgimg'), { src }));
    page.append(Object.assign(h('div', 'bgdim'), { style: `background:rgba(0,0,0,${pg.background.dim ?? .35})` }));
  } else if (pg.background?.color) page.style.setProperty('--pbg', pg.background.color);
  const grid = h('div', 'grid');
  // portrait reflow: a landscape grid (cols > rows) is transposed so tiles stay usable on a vertical screen; no overlap can occur
  if (PHONE) return buildPhonePage(page, pg, t, grid);
  const flip = portrait() && pg.grid.columns > pg.grid.rows; buildFlip = flip;
  const cols = flip ? pg.grid.rows : pg.grid.columns, rows = flip ? pg.grid.columns : pg.grid.rows;
  grid.style.gridTemplateColumns = `repeat(${cols}, minmax(0,1fr))`;
  grid.style.gridTemplateRows = `repeat(${rows}, minmax(0,1fr))`;
  (pg.tiles || []).forEach((tile, i) => {
    if (tile.row + tile.rowSpan > pg.grid.rows || tile.col + tile.colSpan > pg.grid.columns) return;
    const te = buildTile(tile, i, t);
    const [r, c, rs, cs] = flip ? [tile.col, tile.row, tile.colSpan, tile.rowSpan] : [tile.row, tile.col, tile.rowSpan, tile.colSpan];
    te.style.gridArea = `${r + 1} / ${c + 1} / span ${rs} / span ${cs}`;
    grid.append(te);
  });
  page.append(grid);
  return page;
}

// ── phone-only APK: compact flow layout (reading order, 3 columns portrait / 5 landscape, page scrolls vertically) ──
const PHONE_WIDE = new Set(['sensor', 'nowPlaying', 'visualizer', 'video', 'touchpad', 'joystick', 'clock']);
function buildPhonePage(page, pg, t, grid) {
  buildFlip = false;
  const pc = innerWidth < 340 ? 2 : innerWidth > innerHeight ? 5 : 3;
  grid.classList.add('phone-flow');
  grid.style.gridTemplateColumns = `repeat(${pc}, minmax(0,1fr))`;
  const tiles = (pg.tiles || []).filter(x => x.row + x.rowSpan <= pg.grid.rows && x.col + x.colSpan <= pg.grid.columns).sort((a, b) => a.row - b.row || a.col - b.col);
  tiles.forEach((tile, i) => {
    const te = buildTile(tile, i, t);
    const wide = PHONE_WIDE.has(tile.kind) || tile.colSpan > 1;
    const cs = !wide ? 1 : pc >= 5 ? Math.min(3, Math.max(2, tile.colSpan)) : pc; // portrait: wide tiles take the full width (no holes)
    const rs = tile.kind === 'slider' && !tile.control?.vertical ? 1 : Math.min(2, Math.max(tile.rowSpan, tile.kind === 'slider' || tile.kind === 'touchpad' ? 2 : 1));
    te.style.gridColumn = `span ${cs}`; te.style.gridRow = `span ${rs}`;
    grid.append(te);
  });
  const scroller = h('div', 'scroller'); scroller.append(grid); page.append(scroller);
  return page;
}

/** Success confetti in the theme's colours (DOM particles, auto-removed). */
function confetti(el) {
  const th = el.closest('.page')?._theme, cols = th ? [th.tokens.accent, th.tokens.accent2 || '#fff', th.tokens.accent3 || th.tokens.success, '#ffffff'] : ['#5b8cff', '#3fd6e0', '#b26bff', '#fff'];
  const box = h('div', 'confetti');
  for (let k = 0; k < 22; k++) { const i = h('i'); const a = Math.random() * Math.PI * 2, d = 40 + Math.random() * 90;
    i.style.cssText = `--x:${Math.cos(a) * d}px;--y:${Math.sin(a) * d - 30}px;--r:${Math.random() * 720 - 360}deg;background:${cols[k % cols.length]};animation-delay:${Math.random() * 60}ms;width:${4 + Math.random() * 5}px;height:${6 + Math.random() * 8}px`; box.append(i); }
  el.append(box); setTimeout(() => box.remove(), 1200);
}

/** Advanced per-tile look (v1.3): gradient, border, radius, icon size, label position/weight, badge, idle override. */
function applyTileLook(el, st) {
  const S2 = el.style;
  if (st.background2) S2.setProperty('--tbg', `linear-gradient(${st.gradientAngle ?? 135}deg, ${st.background || 'var(--td-surface, var(--surface-solid))'}, ${st.background2})`);
  if (st.borderColor || (st.borderWidth ?? -1) >= 0) { S2.borderStyle = 'solid'; if (st.borderColor) S2.borderColor = st.borderColor; if ((st.borderWidth ?? -1) >= 0) S2.borderWidth = st.borderWidth + 'px'; }
  if ((st.radius ?? -1) >= 0) S2.borderRadius = st.radius + 'px';
  S2.setProperty('--is', st.iconScale ?? 1); S2.setProperty('--tfw', st.fontWeight ?? 700);
  el.classList.toggle('lp-top', st.labelPos === 'top'); el.classList.toggle('lp-bottom', st.labelPos === 'bottom');
  if (st.idle) el.dataset.idle = st.idle;
  if (st.badge) el.append(Object.assign(h('span', 'tbadge'), { textContent: st.badge.slice(0, 8) }));
}
/** Theme with the tile's press override applied (for press effects). */
function tileTheme(el, tile) { const th = el.closest('.page')?._theme; return th && tile?.style?.press ? { ...th, motion: { ...th.motion, press: tile.style.press } } : th; }

function tileShell(tile, i) {
  const el = h('div', 'tile tdt'); el.style.setProperty('--i', i); fxEnter(el, i);
  el.append(h('span', 'tdidle'));
  if (tile.style?.accent) el.style.setProperty('--ta', tile.style.accent);
  if (tile.style?.background) el.style.setProperty('--tbg', tile.style.background);
  if (tile.style?.foreground) el.style.setProperty('--tfg', tile.style.foreground);
  el.style.setProperty('--tfs', tile.style?.fontScale ?? 1);
  applyTileLook(el, tile.style || {});
  el.setAttribute('aria-label', tile.a11yLabel || tile.label);
  const inn = h('div', 'in'); el.append(inn);
  return { el, inn };
}

function buildTile(tile, i, theme) {
  const { el, inn } = tileShell(tile, i);
  const reg = { el, tile, update: () => {} };
  tileRegistry.set(tile.tileId, reg);
  switch (tile.kind) {
    case 'action': buildAction(reg, inn); break;
    case 'sensor': buildSensor(reg, inn); break;
    case 'slider': buildSlider(reg, inn); break;
    case 'dial': buildDial(reg, inn); break;
    case 'joystick': buildJoystick(reg, inn); break;
    case 'touchpad': buildTouchpad(reg, inn); break;
    case 'video': buildVideo(reg, inn); break;
    case 'image': buildImage(reg, inn); break;
    case 'clock': buildClock(reg, inn); break;
    case 'timer': buildTimer(reg, inn); break;
    case 'note': buildNote(reg, inn); break;
    case 'weather': buildWeather(reg, inn); break;
    case 'calendar': buildCalendar(reg, inn); break;
    case 'slideshow': buildSlideshow(reg, inn); break;
    case 'nowPlaying': buildNowPlaying(reg, inn); break;
    case 'visualizer': buildVisualizer(reg, inn); break;
    case 'dashboard': buildDashboard(reg, inn); break;
    default: inn.innerHTML = `<div class="empty">${esc(tile.label)}</div>`;
  }
  reg.update();
  return el;
}

// ── action tile + gesture classifier ──
function stateActive(key) {
  if (key === 'audio.master.mute') return !!S.appState?.audio?.muted;
  if (key === 'audio.mic.mute') return !!S.appState?.mic?.muted;
  return false;
}
function buildAction(reg, inn) {
  const { tile, el } = reg;
  el.classList.add('act');
  const img = tile.style?.imageHash ? '/files/' + tile.style.imageHash : null;
  const iconRef = tile.iconRef || '';
  if (img && tile.style.imageMode !== 'icon') { el.prepend(Object.assign(h('img', 'cover'), { src: img, style: `opacity:${tile.style.imageOpacity ?? 1}` }), h('div', 'shade')); }
  const ico = iconRef.startsWith('asset:') ? `<img src="/files/${iconRef.slice(6)}">` : (img && tile.style.imageMode === 'icon') ? `<img src="${img}">` : icon(iconRef);
  inn.innerHTML = `<div class="ico tdi">${ico}</div>${tile.style?.showLabel !== false ? `<div class="lbl tdl">${esc(tile.label)}</div>` : ''}<div class="badge-off">${t('deck.offline.badge')}</div>`;
  if (tile.lock) el.append(Object.assign(h('div', 'lockic'), { innerHTML: icon('shield'), title: tile.lock.hint || t('deck.edit.lock') }));
  const status = h('div', 'status'); el.append(status);
  let lastRun = null;
  reg.update = () => {
    const tap = action(tile.bindings?.tap?.actionId);
    const local = tap && ['deck.page', 'deck.ambient', 'pc.wake'].includes(tap.type);
    el.classList.toggle('disabled', !S.link.canControl && !local);
    const act = stateActive(tile.stateKey); el.classList.toggle('active', act);
    const ss = tile.style?.states?.ACTIVE;
    if (ss) { // state-driven look: colour, icon and label swap while ACTIVE (e.g. muted → red mic-off)
      el.style.setProperty('--ta', act && ss.accent ? ss.accent : (tile.style?.accent || ''));
      if (!tile.style?.accent && !(act && ss.accent)) el.style.removeProperty('--ta');
      if (ss.background) el.style.setProperty('--tbg', act ? ss.background : (tile.style?.background || '')), (!act && !tile.style?.background) && el.style.removeProperty('--tbg');
      const ic = el.querySelector('.ico'); if (ic && ss.iconRef && !ic.querySelector('img')) ic.innerHTML = icon(act ? ss.iconRef : (tile.iconRef || ''));
      const lb = el.querySelector('.lbl'); if (lb && ss.label) lb.textContent = act ? ss.label : tile.label;
    }
    const run = S.runs[tile.tileId];
    if (run === lastRun) return; lastRun = run;
    el.classList.remove('running', 'fail'); status.innerHTML = ''; el.querySelector('.err')?.remove();
    if (!run) return;
    if (run.state === 'PENDING') status.innerHTML = '<div class="spin"></div>';
    else if (run.state === 'RUNNING') { el.classList.add('running'); status.innerHTML = '<div class="spin"></div>'; }
    else if (run.state === 'SUCCESS') { status.innerHTML = icon('ok'); const b = h('div', 'burst'); el.append(b); setTimeout(() => b.remove(), 800); call('haptic', tap?.type === 'macro.run' ? 'macro' : 'confirm'); if (richFx()) confetti(el); }
    else if (run.state === 'FAILED' || run.state === 'UNKNOWN') {
      status.innerHTML = icon(run.state === 'FAILED' ? 'fail' : 'unknown');
      void el.offsetWidth; el.classList.add('fail'); if (richFx()) { el.classList.remove('tdp-glitching'); void el.offsetWidth; el.classList.add('tdp-glitching'); setTimeout(() => el.classList.remove('tdp-glitching'), 420); }
      el.append(h('div', `err ${run.state === 'UNKNOWN' ? 'warn' : ''}`, esc((run.message || run.code || '').split('\n')[0])));
      call('haptic', 'reject');
    }
  };
  gestures(el, tile, (g, e) => onGesture(tile, g, e));
}

/** Same rule as the desktop GestureKeys.FromDrag / Android BundleRules.gesture (28 px, 700 ms). */
function classifyGesture(dx, dy, ms) {
  const ax = Math.abs(dx), ay = Math.abs(dy);
  if (Math.max(ax, ay) >= 28 && ms <= 700) return ax >= ay ? (dx > 0 ? 'swipeRight' : 'swipeLeft') : (dy > 0 ? 'swipeDown' : 'swipeUp');
  return 'tap';
}
function gestures(el, tile, cb) {
  const hasLong = !!tile.bindings?.longPress, hasDouble = !!tile.bindings?.doubleTap;
  const swipes = !!(tile.bindings?.swipeUp || tile.bindings?.swipeDown || tile.bindings?.swipeLeft || tile.bindings?.swipeRight);
  const LP = S.profile?.settings?.longPressMs || 500, DT = S.profile?.settings?.doubleTapMs || 280;
  let down = null, lpTimer = null, waitSecond = null, lastTap = 0;
  // Per-button haptics: the tile's pattern when it has one, otherwise the phase default.
  const buzz = kind => call('haptic', tile.haptic?.pattern && tile.haptic.pattern !== 'none' ? tile.haptic.pattern : kind, tile.haptic?.intensity ?? -1);
  const clearRing = () => { el.querySelector('.lpring')?.remove(); };
  const clearTrail = () => { el._trail?.remove(); el._trail = null; };
  el.addEventListener('pointerdown', e => {
    if (pager.swiping) return;
    down = { x: e.clientX, y: e.clientY, id: e.pointerId, fired: false, moved: false, t: performance.now() };
    if (richFx()) { const r = el.getBoundingClientRect(); el.style.setProperty('--rx', (((e.clientY - r.top) / r.height - .5) * -14).toFixed(1) + 'deg'); el.style.setProperty('--ry', (((e.clientX - r.left) / r.width - .5) * 14).toFixed(1) + 'deg'); }
    el.classList.add('pressed');
    if (hasLong && richFx()) { clearRing(); const ring = h('span', 'lpring'); ring.style.setProperty('--lp', LP + 'ms'); el.append(ring); }
    const th = tileTheme(el, tile); if (th) fxPress(el, e.clientX, e.clientY, th); pageFx?.touch(e.clientX, e.clientY);
    if (waitSecond) { clearTimeout(waitSecond); waitSecond = null; down.second = true; }
    if (hasLong) lpTimer = setTimeout(() => { if (down) { down.fired = true; down.moved = true; el.classList.remove('pressed'); el.querySelector('.lpring')?.classList.add('full'); setTimeout(clearRing, 450); buzz('long'); cb('longPress', e); } }, LP);
  });
  const cancel = () => { clearTimeout(lpTimer); el.classList.remove('pressed'); clearRing(); clearTrail(); down = null; };
  el.addEventListener('pointercancel', cancel);
  el.addEventListener('pointerleave', () => { if (down && !down.moved) cancel(); });
  el._cancelPress = cancel;
  el.addEventListener('pointermove', e => {
    if (!down || e.pointerId !== down.id) return;
    const dx = e.clientX - down.x, dy = e.clientY - down.y, dist = Math.hypot(dx, dy);
    if (dist <= 12 || down.fired) return;
    down.moved = true;
    clearTimeout(lpTimer); el.classList.remove('pressed'); clearRing();
    if (swipes && richFx()) {
      // swipe feedback is a single composited layer: translate + scale + opacity, no blur, no layout
      if (!el._trail) { el._trail = h('i', 'swipetrail'); el.append(el._trail); }
      const k = Math.min(1, dist / 110);
      el._trail.style.transform = `translate3d(${(dx * .55).toFixed(1)}px,${(dy * .55).toFixed(1)}px,0) scale(${(0.4 + k * 0.9).toFixed(2)})`;
      el._trail.style.opacity = String(Math.min(.8, dist / 90));
    }
  });
  el.addEventListener('pointerup', e => {
    if (!down || e.pointerId !== down.id) return;
    clearTimeout(lpTimer); el.classList.remove('pressed'); if (!down.fired) clearRing();
    const d = down; down = null; clearTrail();
    if (d.fired) return;
    const dx = e.clientX - d.x, dy = e.clientY - d.y, dur = performance.now() - d.t;
    const g = classifyGesture(dx, dy, dur);
    if (d.second && g === 'tap') { buzz('tap'); cb('doubleTap', e); return; }
    if (g !== 'tap') {
      if (swipes && tile.bindings?.[g]) { buzz('tap'); cb(g, e); return; }
      // a swipe the tile does not map must not fire the tap action by accident
      if (d.moved) return;
    }
    if (d.moved && g === 'tap') return;
    if (hasDouble) { waitSecond = setTimeout(() => { waitSecond = null; buzz('tap'); cb('tap', e); }, DT); return; }
    const now = Date.now(); if (now - lastTap < (tile.debounceMs ?? 250)) return; lastTap = now;
    buzz('tap'); cb('tap', e);
  });
}

async function onGesture(tile, g) {
  // Editing: a tap opens the tile's editor instead of running anything.
  if (EDIT.on) { editTile(tile.tileId); return; }
  // A gesture the tile does not map falls back to its tap action instead of doing nothing.
  let key = g, binding = tile.bindings?.[key];
  if (!binding && key !== 'tap') { key = 'tap'; binding = tile.bindings?.tap; }
  const a = action(binding?.actionId);
  if (!a) return;
  // Locked buttons ask for the PIN / biometric before anything leaves the tablet — including local page moves.
  let confirmed = false;
  if (lockActive(tile)) {
    if (!await passGate(tile)) return;
    confirmed = true;
  }
  if (a.type === 'deck.page') { const t = a.args?.pageId || 'home'; t === 'next' ? goTo(S.page + 1) : t === 'prev' ? goTo(S.page - 1) : goToId(t === 'home' ? S.profile.homePageId : t); return; }
  if (a.type === 'deck.ambient') { enterAmbient(); return; }
  if (a.type === 'pc.wake') { wake(); return; }
  if (!S.link.canControl) { toast(t('deck.action.notConnected'), 'warn'); return; }
  if (a.confirm || a.riskClass === 'high') {
    const secs = Math.max(10, a.countdownSec || 10);
    const msg = { 'pc.shutdown': t('deck.action.shutdown', { seconds: secs }),
      'pc.restart': t('deck.action.restart', { seconds: secs }), 'pc.sleep': t('deck.action.sleep'), 'pc.lock': t('deck.action.lock') }[a.type] || t('deck.action.confirmGeneric');
    if (!await dialog({ title: a.name || a.type, body: msg, danger: a.riskClass === 'high', countdown: a.riskClass === 'high' ? 2 : 0 })) return;
    call('invoke', tile.tileId, key, true); return;
  }
  call('invoke', tile.tileId, key, confirmed);
}

async function wake() {
  if (!await dialog({ title: t('deck.wake.title'), body: t('deck.wake.body'), okText: t('deck.wake.send') })) return;
  const r = await callAsync('wake'); toast(r?.text || t('deck.wake.sent'));
  const o = await callAsync('awaitOnline', 120000);
  toast(o?.online ? t('deck.wake.onlineConfirmed') : t('deck.wake.unconfirmed'), o?.online ? '' : 'warn');
}

// ── sensor tile ──
function svgLine(points, win, min, max, w = 100, hgt = 40) {
  const now = points.length ? points[points.length - 1][0] : 0; if (!now) return { line: '', area: '' };
  const from = now - win * 1000;
  const vals = points.filter(p => p[0] >= from && p[1] != null).map(p => p[1]);
  const lo = min ?? (vals.length ? Math.min(0, Math.min(...vals)) : 0);
  const hi = max ?? (vals.length ? (Math.max(...vals) <= lo ? lo + 1 : Math.max(...vals) * 1.12) : lo + 1);
  let line = '', area = '', open = false, prevT = 0, startX = 0, lastX = 0;
  for (const [t, v] of points) {
    if (t < from) continue;
    const x = (t - from) / (win * 1000) * w;
    if (v == null || (open && t - prevT > 3000)) { if (open) { area += `L${lastX},${hgt}L${startX},${hgt}Z`; open = false; } if (v == null) continue; } // gaps stay gaps
    const y = hgt - clamp((v - lo) / (hi - lo), 0, 1) * hgt;
    if (!open) { line += `M${x.toFixed(1)},${y.toFixed(1)}`; area += `M${x.toFixed(1)},${hgt}L${x.toFixed(1)},${y.toFixed(1)}`; startX = x; open = true; }
    else { line += `L${x.toFixed(1)},${y.toFixed(1)}`; area += `L${x.toFixed(1)},${y.toFixed(1)}`; }
    prevT = t; lastX = x;
  }
  if (open) area += `L${lastX.toFixed(1)},${hgt}L${startX.toFixed(1)},${hgt}Z`;
  return { line, area };
}
let gid = 0, buildFlip = false;
function buildSensor(reg, inn) {
  const { tile } = reg; const c = tile.sensor || {}; const ids = c.sensorIds || []; const id = ids[0];
  const disp = c.display || 'number'; const gradId = 'g' + (++gid);
  inn.innerHTML = `<div class="s-head"><span class="t">${esc(tile.label)}</span><span class="st"></span></div>`;
  const val = h('div', 's-val ' + (['line', 'area', 'bar', 'vbar'].includes(disp) ? 'mid' : 'big'));
  let body = null;
  if (disp === 'line' || disp === 'area' || disp === 'netdual') {
    if (disp === 'netdual') { body = h('div', 'dual', '<span class="rx"></span><span class="tx"></span>'); inn.append(body); } else inn.append(val);
    const sp = h('div', 'spark', `<svg viewBox="0 0 100 40" preserveAspectRatio="none"><defs><linearGradient id="${gradId}" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="var(--ta)" stop-opacity=".45"/><stop offset="1" stop-color="var(--ta)" stop-opacity="0"/></linearGradient></defs><path class="a" fill="url(#${gradId})"/><path class="l"/>${disp === 'netdual' ? '<path class="l2" fill="none" stroke="var(--warn)" stroke-width="2"/>' : ''}</svg>`);
    inn.append(sp);
  } else if (disp === 'gauge' || disp === 'semigauge') {
    const semi = disp === 'semigauge';
    const g = h('div', 'gauge', `<svg viewBox="0 0 100 100"><path class="trk" stroke-width="9" d="${semi ? 'M12,70 A38,38 0 0 1 88,70' : 'M25.1,82.4 A38,38 0 1 1 74.9,82.4'}"/><path class="val" stroke-width="9" d="${semi ? 'M12,70 A38,38 0 0 1 88,70' : 'M25.1,82.4 A38,38 0 1 1 74.9,82.4'}" pathLength="100" stroke-dasharray="100" stroke-dashoffset="100"/></svg>`);
    g.append(val); inn.append(g); body = g;
  } else if (disp === 'bar' || disp === 'vbar') { inn.append(val, h('div', 'bar', '<i style="width:0"></i>')); }
  else if (disp === 'fps') { inn.append(val); body = h('div', 'sub'); inn.append(body); }
  else if (disp === 'topProcesses') { body = h('div', 'procs'); inn.append(body); }
  else inn.append(val);
  const st = inn.querySelector('.st');
  let shown = null;
  reg.update = () => {
    const v = S.tele[id] || { v: null, s: S.catalog[id] ? 'WAITING' : (Object.keys(S.catalog).length ? 'UNSUPPORTED' : 'WAITING') };
    reg.el.classList.toggle('warnhot', tile.sensor?.warn != null && v.v != null && v.v >= tile.sensor.warn);
    const status = v.s || 'OK'; const meta = S.catalog[id] || {}; const unit = c.unit ?? meta.unit ?? '';
    const warn = c.warn != null && status === 'OK' && v.v != null && v.v >= c.warn;
    st.innerHTML = status === 'STALE' || status === 'DISCONNECTED' ? icon('clock') : '';
    st.style.cssText = 'width:13px;height:13px;color:var(--warn)';
    const frac = status === 'OK' && v.v != null && c.max != null ? clamp((v.v - (c.min ?? 0)) / (c.max - (c.min ?? 0)), 0, 1) : null;
    const setVal = txt => { val.textContent = txt; val.classList.toggle('na', status !== 'OK'); val.classList.toggle('warn', warn); };
    // text sensors (OBS scene, song title, artist …) show the text the engine sent, never a fake number
    if (meta.kind === 'text') {
      shown = null;
      setVal(status === 'OK' && v.t ? String(v.t).slice(0, 40) : status === 'OK' ? '—' : fmt(null, unit, c.decimals ?? 0, status));
      const st2 = inn.querySelector('.st'); if (st2) st2.innerHTML = '';
      if (disp === 'gauge' || disp === 'semigauge') body.querySelector('.val').style.strokeDashoffset = 100;
      return;
    }
    // count-up animation of the displayed number (display only; data unchanged)
    if (status === 'OK' && v.v != null && typeof v.v === 'number' && !document.documentElement.classList.contains('rm')) {
      const from = shown ?? v.v, to = v.v, t0 = performance.now();
      shown = to;
      const step = now => { const p = Math.min(1, (now - t0) / 450), e = 1 - Math.pow(1 - p, 3); setVal(fmt(from + (to - from) * e, unit, c.decimals ?? 0, 'OK')); if (p < 1) requestAnimationFrame(step); };
      requestAnimationFrame(step);
    } else { shown = null; setVal(fmt(v.v, unit, c.decimals ?? 0, status)); }
    if (disp === 'gauge' || disp === 'semigauge') body.querySelector('.val').style.strokeDashoffset = frac == null ? 100 : (100 - frac * 100);
    if (disp === 'bar' || disp === 'vbar') {
      const s2 = ids[1] ? S.tele[ids[1]] : null;
      const f = s2?.v > 0 && v.v != null ? v.v / s2.v : frac;
      if (s2?.v != null) setVal(fmt(v.v, unit, c.decimals ?? 0, status) + ' / ' + fmt(s2.v, unit, c.decimals ?? 0));
      inn.querySelector('.bar i').style.width = ((f ?? 0) * 100) + '%';
    }
    if (disp === 'line' || disp === 'area' || disp === 'netdual') {
      const { line, area } = svgLine(S.hist[id] || [], c.windowSec || 60, c.min, c.max);
      inn.querySelector('path.l').setAttribute('d', line); inn.querySelector('path.a').setAttribute('d', area);
      if (disp === 'netdual') {
        const v2 = S.tele[ids[1]] || {}; const u2 = S.catalog[ids[1]]?.unit ?? unit;
        body.querySelector('.rx').textContent = '▼ ' + fmt(v.v, unit, 1, status); body.querySelector('.tx').textContent = '▲ ' + fmt(v2.v, u2, 1, v2.s || (v2.v == null ? 'UNAVAILABLE' : 'OK'));
        inn.querySelector('path.l2').setAttribute('d', svgLine(S.hist[ids[1]] || [], c.windowSec || 60, 0, null).line);
      }
    }
    if (disp === 'fps') { const low = S.tele[ids[1]] || {}; body.textContent = '1% LOW ' + fmt(low.v, '', 0, low.s || (low.v == null ? 'UNAVAILABLE' : 'OK')) + (v.t ? ' · ' + v.t : ''); }
    if (disp === 'topProcesses') { body.textContent = v.t || fmt(null, '', 0, status); }
  };
  for (const sid of ids) { if (!listeners.tele.has(sid)) listeners.tele.set(sid, new Set()); listeners.tele.get(sid).add(reg.update); }
}

// ── continuous controls (pointer captured: page swipe cannot steal them) ──
let seqThrottle = 0;
function controlValue(tile) {
  const c = tile.control;
  if (tile.stateKey === 'audio.master.volume' && S.appState?.audio?.volume != null) return c.min + S.appState.audio.volume / 100 * (c.max - c.min);
  if (tile.stateKey === 'media.position' && S.media?.durationSec > 0 && S.media.positionSec != null) return c.min + S.media.positionSec / S.media.durationSec * (c.max - c.min);
  return S.readback[tile.tileId] ?? null;
}
function captureDrag(el, { start, move, end }) {
  el.addEventListener('pointerdown', e => {
    if (!S.link.canControl) { toast(t('deck.thePCIsNotConnected'), 'warn'); return; }
    e.stopPropagation(); el.setPointerCapture(e.pointerId); el._drag = true; start(e);
  });
  el.addEventListener('pointermove', e => { if (el._drag) { e.stopPropagation(); move(e); } });
  const fin = e => { if (!el._drag) return; el._drag = false; end(e); };
  el.addEventListener('pointerup', fin); el.addEventListener('pointercancel', fin);
}
function buildSlider(reg, inn) {
  const { tile } = reg; const c = tile.control; const vert = !!c.vertical !== buildFlip;
  inn.innerHTML = `<div class="s-head"><span style="width:16px;height:16px;color:var(--ta)">${icon(tile.iconRef)}</span><span class="t">${esc(tile.label)}</span><b class="sv" style="color:var(--text);font-size:15px"></b></div>`;
  const ctl = h('div', `ctl ${vert ? 'v' : 'h'}`, '<div class="fill"></div><div class="knobline"></div>'); inn.append(ctl);
  let local = null, dragging = false;
  const draw = v => {
    const f = v == null ? 0 : clamp((v - c.min) / (c.max - c.min), 0, 1);
    ctl.querySelector('.fill').style[vert ? 'height' : 'width'] = f * 100 + '%';
    const k = ctl.querySelector('.knobline'); k.style[vert ? 'bottom' : 'left'] = `calc(${f * 100}% - 2px)`;
    const svEl = inn.querySelector('.sv'), nv = v == null ? '—' : String(Math.round(v)); if (svEl.textContent !== nv) { svEl.textContent = nv; if (richFx()) { svEl.classList.remove('bump'); void svEl.offsetWidth; svEl.classList.add('bump'); } }
  };
  const valAt = e => { const r = ctl.getBoundingClientRect(); const f = vert ? 1 - (e.clientY - r.top) / r.height : (e.clientX - r.left) / r.width; let v = c.min + clamp(f, 0, 1) * (c.max - c.min); if (c.step > 0) v = c.min + Math.round((v - c.min) / c.step) * c.step; return v; };
  let lastV = null, lastT = 0, vel = 0;
  const buzz = kind => call('haptic', tile.haptic?.pattern && tile.haptic.pattern !== 'none' ? tile.haptic.pattern : kind, tile.haptic?.intensity ?? -1);
  captureDrag(ctl, {
    start: e => { dragging = true; local = valAt(e); lastV = local; lastT = performance.now(); vel = 0; draw(local); call('control', tile.tileId, 'start', { value: local }); },
    move: e => {
      const now = performance.now(); const v = valAt(e);
      if (lastV != null && now > lastT) vel = (v - lastV) / Math.max(1, now - lastT);
      if (Math.abs(v - (lastV ?? v)) >= (c.step || 1)) buzz('tick'); // one tick per step, like a real wheel
      lastV = v; lastT = now; local = v; draw(local);
      if (now - seqThrottle > 33) { seqThrottle = now; call('control', tile.tileId, 'move', { value: local }); }
    },
    end: () => {
      dragging = false;
      const projected = c.step > 0 ? c.min + Math.round((clamp(local + vel * 140, c.min, c.max) - c.min) / c.step) * c.step : clamp(local + vel * 140, c.min, c.max);
      const to = clamp(projected, c.min, c.max);
      if (Math.abs(to - local) < (c.step || 1) / 2) { call('control', tile.tileId, 'end', { value: local }); return; }
      // Momentum: visual glide on transform/width for ~300 ms, then one final value — never a stream of stale values.
      const t0 = performance.now(), from = local, dur = 300;
      const glide = now2 => {
        const k = Math.min(1, (now2 - t0) / dur), e2 = 1 - Math.pow(1 - k, 3);
        local = from + (to - from) * e2; draw(local);
        if (k < 1) { requestAnimationFrame(glide); return; }
        call('control', tile.tileId, 'end', { value: local });
      };
      requestAnimationFrame(glide);
    },
  });
  reg.update = () => { if (!dragging) draw(controlValue(tile)); };
}
function buildDial(reg, inn) {
  const { tile } = reg; const c = tile.control;
  const d = h('div', 'dial', `<svg viewBox="0 0 100 100"><path d="M25.1,82.4 A38,38 0 1 1 74.9,82.4" fill="none" stroke="rgba(255,255,255,.08)" stroke-width="9" stroke-linecap="round"/><path class="dv" d="M25.1,82.4 A38,38 0 1 1 74.9,82.4" fill="none" stroke="var(--ta)" stroke-width="9" stroke-linecap="round" pathLength="100" stroke-dasharray="100" stroke-dashoffset="100" style="filter:drop-shadow(0 0 8px var(--ta))"/></svg><div style="position:relative;text-align:center"><div class="s-val dvv" style="font-size:24px"></div><div class="sub">${esc(tile.label)}</div></div>`);
  inn.append(d);
  let local = null, dragging = false, prevA = 0;
  const draw = v => { const f = v == null ? 0 : clamp((v - c.min) / (c.max - c.min), 0, 1); d.querySelector('.dv').style.strokeDashoffset = 100 - f * 100; d.querySelector('.dvv').textContent = v == null ? '—' : Math.round(v); };
  const ang = e => { const r = d.getBoundingClientRect(); return Math.atan2(e.clientY - (r.top + r.height / 2), e.clientX - (r.left + r.width / 2)) * 180 / Math.PI; };
  let vel = 0, lastT = 0;
  const buzz = kind => call('haptic', tile.haptic?.pattern && tile.haptic.pattern !== 'none' ? tile.haptic.pattern : kind, tile.haptic?.intensity ?? -1);
  captureDrag(d, {
    start: e => { dragging = true; local = controlValue(tile) ?? c.min; prevA = ang(e); vel = 0; lastT = performance.now(); call('control', tile.tileId, 'start', { value: local }); },
    move: e => {
      const a = ang(e), now = performance.now(); let dd = a - prevA; if (dd > 180) dd -= 360; if (dd < -180) dd += 360; prevA = a;
      if (now > lastT) vel = dd / Math.max(1, now - lastT);
      lastT = now;
      const before = local;
      local = clamp(local + dd / 270 * (c.max - c.min), c.min, c.max);
      if (c.step > 0) local = c.min + Math.round((local - c.min) / c.step) * c.step;
      if (Math.abs(local - before) >= (c.step || 1)) buzz('tick');
      draw(local);
      if (now - seqThrottle > 40) { seqThrottle = now; call('control', tile.tileId, 'move', { value: local }); }
    },
    end: () => {
      dragging = false;
      const to = clamp(local + vel * 26, c.min, c.max);
      const target = c.step > 0 ? c.min + Math.round((to - c.min) / c.step) * c.step : to;
      if (Math.abs(target - local) < (c.step || 1) / 2) { call('control', tile.tileId, 'end', { value: local }); return; }
      const t0 = performance.now(), from = local, dur = 260;
      const glide = now => {
        const k = Math.min(1, (now - t0) / dur), e2 = 1 - Math.pow(1 - k, 3);
        local = from + (target - from) * e2; draw(local);
        if (k < 1) { requestAnimationFrame(glide); return; }
        call('control', tile.tileId, 'end', { value: local });
      };
      requestAnimationFrame(glide);
    },
  });
  reg.update = () => { if (!dragging) draw(controlValue(tile)); };
}
function buildJoystick(reg, inn) {
  const { tile } = reg; const c = tile.control;
  inn.innerHTML = `<div class="s-head"><span class="t">${esc(tile.label)} · ${c.target === 'arrows' ? t('deck.control.arrows') : t('deck.control.mouse')}</span></div>`;
  const j = h('div', 'joy', '<div class="base"><div class="knob"></div></div>'); inn.append(j);
  const knob = j.querySelector('.knob'), base = j.querySelector('.base');
  let x = 0, y = 0, beat = null;
  const upd = e => { const r = base.getBoundingClientRect(); let dx = (e.clientX - (r.left + r.width / 2)) / (r.width / 2), dy = (e.clientY - (r.top + r.height / 2)) / (r.height / 2); const m = Math.hypot(dx, dy); if (m > 1) { dx /= m; dy /= m; } x = dx; y = dy; knob.style.transform = `translate(${dx * r.width * .31}px, ${dy * r.height * .31}px)`; };
  captureDrag(j, {
    start: e => { j.classList.add('drag'); upd(e); beat = setInterval(() => call('control', tile.tileId, 'move', { x, y }), 120); call('control', tile.tileId, 'move', { x, y }); },
    move: e => upd(e),
    end: () => { clearInterval(beat); j.classList.remove('drag'); knob.style.transform = ''; x = y = 0; call('control', tile.tileId, 'end', {}); },
  });
}
function buildTouchpad(reg, inn) {
  const { tile } = reg;
  inn.innerHTML = `<div class="s-head"><span class="t">${esc(tile.label)}</span></div>`;
  const pad = h('div', 'pad', t('deck.touchpad.hint')); inn.append(pad);
  const pts = new Map(); let t0 = 0, moved = 0, maxP = 0, acc = { x: 0, y: 0, s: 0 }, last = 0, dot = null;
  pad.addEventListener('pointerdown', e => {
    if (!S.link.canControl) { toast(t('deck.thePCIsNotConnected'), 'warn'); return; }
    e.stopPropagation(); pad.setPointerCapture(e.pointerId);
    if (!pts.size) { t0 = performance.now(); moved = 0; maxP = 0; dot = h('div', 'touchdot'); pad.append(dot); }
    pts.set(e.pointerId, { x: e.clientX, y: e.clientY }); maxP = Math.max(maxP, pts.size);
  });
  pad.addEventListener('pointermove', e => {
    const p = pts.get(e.pointerId); if (!p) return; e.stopPropagation();
    const dx = e.clientX - p.x, dy = e.clientY - p.y; p.x = e.clientX; p.y = e.clientY; moved += Math.abs(dx) + Math.abs(dy);
    const r = pad.getBoundingClientRect(); if (dot) { dot.style.left = (e.clientX - r.left) + 'px'; dot.style.top = (e.clientY - r.top) + 'px'; }
    if (pts.size >= 2) acc.s += dy / 2; else { acc.x += dx; acc.y += dy; }
    const n = performance.now(); if (n - last > 16) { last = n; if (acc.x || acc.y) { call('control', tile.tileId, 'move', { dx: acc.x, dy: acc.y }); acc.x = acc.y = 0; } if (Math.abs(acc.s) >= 8) { call('control', tile.tileId, 'scroll', { dy: -acc.s * 6 }); acc.s = 0; } }
  });
  const up = e => { if (!pts.delete(e.pointerId) || pts.size) return; dot?.remove(); if (performance.now() - t0 < 250 && moved < 24) call('control', tile.tileId, maxP >= 2 ? 'tap2' : 'tap', {}); call('control', tile.tileId, 'end', {}); };
  pad.addEventListener('pointerup', up); pad.addEventListener('pointercancel', up);
}

// ── media tiles ──
function buildVideo(reg, inn) {
  const { tile, el } = reg; const m = tile.media || {};
  if (!m.assetHash) { inn.innerHTML = `<div class="empty">${t('deck.video.needsSync')}</div>`; return; }
  const v = Object.assign(h('video'), { src: '/files/' + m.assetHash, muted: m.muted !== false, loop: m.loop !== false && m.mode === 'tileLoop', playsInline: true, preload: 'metadata' });
  if (m.posterHash) v.poster = '/files/' + m.posterHash;
  v.onerror = () => { v.remove(); inn.innerHTML = `<div class="empty">${icon('warn')}<br>${t('deck.video.unsupported')}<br>${t('deck.video.codecHint')}</div>`; };
  el.prepend(v);
  if (m.mode !== 'tileLoop') {
    inn.innerHTML = `<div style="margin:auto;width:56px;height:56px;color:#fff;filter:drop-shadow(0 4px 20px var(--ta))">${icon('play')}</div><div class="lbl" style="text-align:center">${esc(tile.label)}</div>`;
    el.onclick = () => { if (m.mode === 'player') { v.muted = false; v.controls = true; v.requestFullscreen?.(); } inn.style.display = 'none'; v.play().catch(() => {}); };
    v.onended = () => { inn.style.display = ''; };
  }
  reg.video = v;
}
function buildImage(reg, inn) {
  const { tile, el } = reg;
  if (!tile.style?.imageHash) { inn.innerHTML = `<div class="empty">${esc(tile.label || t('deck.image.none'))}</div>`; return; }
  el.prepend(Object.assign(h('img', 'cover'), { src: '/files/' + tile.style.imageHash, style: `object-fit:${tile.style.imageMode === 'fit' ? 'contain' : 'cover'};opacity:${tile.style.imageOpacity ?? 1}` }));
  if (tile.style.showLabel !== false && tile.label) inn.innerHTML = `<div class="lbl" style="margin-top:auto;color:#fff;text-shadow:0 2px 8px #000">${esc(tile.label)}</div>`;
}
function digits(str, prev) { return [...str].map((ch, i) => (prev && prev[i] === ch) ? ch : `<span class="digit">${ch}</span>`).join(''); }
function buildClock(reg, inn) {
  reg.el.classList.add('clock');
  inn.innerHTML = '<div class="hm"></div><div class="dt"></div>';
  let prev = '';
  const tick = () => { const d = new Date(); const s = d.toTimeString().slice(0, 5); if (s !== prev) { inn.querySelector('.hm').innerHTML = digits(s, prev); prev = s; } inn.querySelector('.dt').textContent = d.toLocaleDateString(locale(), { month: 'long', day: 'numeric', weekday: 'long' }); };
  tick(); reg.timer = setInterval(tick, 1000);
}
// ───────────────────────── widgets (run on the tablet; work while the PC is offline) ─────────────────────────
// Timer state survives page rebuilds (profile sync) but not an app restart — it is a local convenience, not PC state.
const TIMERS = new Map();
function buildTimer(reg, inn) {
  const { tile, el } = reg, w = tile.widget || {}, mode = w.timerMode || 'countdown';
  el.classList.add('widget', 'timer');
  const work = (w.workMin || 25) * 60, brk = (w.breakMin || 5) * 60, lbrk = (w.longBreakMin || 15) * 60, rounds = w.rounds || 4;
  const st = TIMERS.get(tile.tileId) || { running: false, base: 0, at: 0, phase: 'work', round: 1 };
  TIMERS.set(tile.tileId, st);
  const total = () => mode === 'stopwatch' ? 0 : mode === 'pomodoro' ? (st.phase === 'work' ? work : st.phase === 'long' ? lbrk : brk) : (w.durationSec || 300);
  const elapsed = () => st.base + (st.running ? (Date.now() - st.at) / 1000 : 0);
  const R = 46, C = 2 * Math.PI * R;
  inn.innerHTML = `<div class="tm-ring"><svg viewBox="0 0 100 100"><circle class="bg" cx="50" cy="50" r="${R}"/><circle class="fg" cx="50" cy="50" r="${R}" stroke-dasharray="${C}"/></svg>
    <div class="tm-mid"><div class="tm-time"></div><div class="tm-sub"></div></div></div>
    <div class="tm-btns"><button class="ctl tm-go"></button><button class="ctl tm-reset">${icon('refresh')}</button></div>`;
  const $t = inn.querySelector('.tm-time'), $s = inn.querySelector('.tm-sub'), $fg = inn.querySelector('.fg'), $go = inn.querySelector('.tm-go');
  const fmtT = sec => { sec = Math.max(0, Math.round(sec)); const h = Math.floor(sec / 3600), m = Math.floor(sec % 3600 / 60), x = sec % 60; return (h ? h + ':' + String(m).padStart(2, '0') : String(m).padStart(2, '0')) + ':' + String(x).padStart(2, '0'); };
  const draw = () => {
    const T = total(), e = elapsed();
    if (T && e >= T && st.running) finish();
    const left = T ? Math.max(0, T - elapsed()) : elapsed();
    $t.textContent = fmtT(left);
    $s.textContent = mode === 'stopwatch' ? t('deck.timer.title') : mode === 'pomodoro' ? `${st.phase === 'work' ? t('deck.timer.focus') : st.phase === 'long' ? t('deck.timer.longBreak') : t('deck.timer.break')} · ${st.round}/${rounds}` : t('deck.timer');
    $fg.style.strokeDashoffset = T ? C * (elapsed() / T) : C * (1 - (elapsed() % 60) / 60);
    $go.innerHTML = icon(st.running ? 'pause' : 'play');
    el.classList.toggle('running-timer', st.running); el.classList.toggle('brk', mode === 'pomodoro' && st.phase !== 'work');
  };
  function finish() {
    st.running = false; st.base = total();
    el.classList.remove('tm-done'); void el.offsetWidth; el.classList.add('tm-done'); setTimeout(() => el.classList.remove('tm-done'), 3200);
    call('haptic', 'confirm'); setTimeout(() => call('haptic', 'confirm'), 350); setTimeout(() => call('haptic', 'confirm'), 700);
    const th = el.closest('.page')?._theme; if (th) fxPress(el, null, null, th);
    if (mode === 'pomodoro') {
      const next = st.phase === 'work' ? (st.round % rounds === 0 ? 'long' : 'break') : 'work';
      if (next === 'work') st.round = st.round % rounds + 1;
      toast(next === 'work' ? t('deck.timer.breakOver') : next === 'long' ? t('deck.timer.roundsDone', { rounds }) : t('deck.timer.focusOver'));
      st.phase = next; st.base = 0; st.running = true; st.at = Date.now(); // phases chain automatically
    } else toast(t('deck.timer.done', { label: tile.label || t('deck.timer.title') }));
    if (w.onFinishActionId && S.link.canControl) call('invoke', tile.tileId, 'timerEnd', false);
  }
  $go.onclick = e => { e.stopPropagation(); if (st.running) { st.base = elapsed(); st.running = false; } else { if (total() && st.base >= total()) st.base = 0; st.at = Date.now(); st.running = true; } call('haptic', 'tick'); draw(); };
  inn.querySelector('.tm-reset').onclick = e => { e.stopPropagation(); Object.assign(st, { running: false, base: 0, phase: 'work', round: 1 }); call('haptic', 'tick'); draw(); };
  for (const b of inn.querySelectorAll('.tm-btns button')) b.addEventListener('pointerdown', e => e.stopPropagation());
  draw(); reg.timer = setInterval(draw, 250);
}
function buildNote(reg, inn) {
  const w = reg.tile.widget || {};
  reg.el.classList.add('widget', 'note');
  // tiny, safe markdown: # heading, - bullet, [ ] / [x] checklist, **bold** (text is escaped first)
  const html = esc(w.text || '').split('\n').map(l => {
    l = l.replace(/\*\*(.+?)\*\*/g, '<b>$1</b>');
    if (/^#\s/.test(l)) return `<h4>${l.slice(2)}</h4>`;
    if (/^- \[( |x)\]\s/.test(l)) return `<div class="ck ${l[3] === 'x' ? 'on' : ''}"><i></i><span>${l.slice(6)}</span></div>`;
    if (/^-\s/.test(l)) return `<div class="li">${l.slice(2)}</div>`;
    return l ? `<p>${l}</p>` : '<br>';
  }).join('');
  inn.innerHTML = `${reg.tile.label ? `<div class="nt-title">${icon('paste')}<span>${esc(reg.tile.label)}</span></div>` : ''}<div class="nt-body" style="text-align:${w.align === 'center' ? 'center' : 'left'}">${html || t('deck.note.empty')}</div>`;
}
const WEATHER_IDS = ['weather.temp', 'weather.feels', 'weather.humidity', 'weather.wind', 'weather.code', 'weather.isDay', 'weather.max', 'weather.min'];
function wxIcon(code, day) {
  if (code == null) return 'cloudoff';
  if (code === 0 || code === 1) return day ? 'sun' : 'moon';
  if (code === 2 || code === 3 || code === 45 || code === 48) return 'wxcloud';
  if (code >= 95) return 'bolt';
  if ((code >= 71 && code <= 77) || code === 85 || code === 86) return 'wxsnow';
  return 'wxrain';
}
function buildWeather(reg, inn) {
  const { el, tile } = reg, compact = tile.widget?.weatherStyle === 'compact';
  el.classList.add('widget', 'weather');
  reg.update = () => {
    const g = id => S.tele[id] || {}, temp = g('weather.temp'), code = g('weather.code');
    const ok = temp.s === 'OK' || (temp.v != null && !temp.s);
    if (!ok) { inn.innerHTML = `<div class="wx-off">${icon('cloudoff')}<b>${t('deck.weather.off')}</b><span>${S.link.canControl ? t('deck.weather.enableHint') : t('deck.weather.connectHint')}</span></div>`; return; }
    const day = g('weather.isDay').v !== 0, c = code.v, kind = wxIcon(c, day);
    el.dataset.wx = kind;
    inn.innerHTML = `<div class="wx-sky"></div><div class="wx-main"><span class="wx-ic">${icon(kind)}</span><div><div class="wx-t">${Math.round(temp.v)}°</div><div class="wx-d">${esc(code.t || '')}</div></div></div>` +
      (compact ? '' : `<div class="wx-row"><span>${esc(temp.t || '')}</span><span>${t('deck.weather.highLow', { high: fmtNum(g('weather.max').v), low: fmtNum(g('weather.min').v) })}</span><span>${t('deck.weather.feelsHumidityWind', { feels: fmtNum(g('weather.feels').v), humidity: fmtNum(g('weather.humidity').v), wind: fmtNum(g('weather.wind').v) })}</span></div><div class="wx-src">Open‑Meteo</div>`);
  };
  for (const sid of WEATHER_IDS) { if (!listeners.tele.has(sid)) listeners.tele.set(sid, new Set()); listeners.tele.get(sid).add(reg.update); }
}
const fmtNum = v => v == null ? '—' : Math.round(v);
function buildCalendar(reg, inn) {
  const { el, tile } = reg, first = tile.widget?.firstDay === 1 ? 1 : 0;
  el.classList.add('widget', 'cal');
  let shown = '';
  const draw = () => {
    const now = new Date(), key = now.toDateString(); if (key === shown) return; shown = key;
    const y = now.getFullYear(), m = now.getMonth(), start = (new Date(y, m, 1).getDay() - first + 7) % 7, days = new Date(y, m + 1, 0).getDate();
    const names = Array.from({ length: 7 }, (_, i) => fmtDateTime(new Date(2024, 0, 7 + i), { weekday: 'short' })); const head = [...names.slice(first), ...names.slice(0, first)];
    let cells = '';
    for (let i = 0; i < start; i++) cells += '<i></i>';
    for (let d = 1; d <= days; d++) { const wd = (start + d - 1) % 7, real = (wd + first) % 7; cells += `<i class="${d === now.getDate() ? 'today' : ''} ${real === 0 ? 'sun' : real === 6 ? 'sat' : ''}" style="--i:${d}">${d}</i>`; }
    inn.innerHTML = `<div class="cal-h"><b>${t('deck.cal.monthTitle', { month: fmtDateTime(new Date(y, m, 1), { month: 'long' }) })}</b><span>${y}</span></div><div class="cal-g">${head.map((n, i) => `<u class="${(i + first) % 7 === 0 ? 'sun' : (i + first) % 7 === 6 ? 'sat' : ''}">${n}</u>`).join('')}${cells}</div>`;
  };
  draw(); reg.timer = setInterval(draw, 30000);
}
function buildSlideshow(reg, inn) {
  const { el, tile } = reg, w = tile.widget || {}, list = (w.assetHashes || []).filter(Boolean);
  el.classList.add('widget', 'slides', 'tr-' + (w.transition || 'kenburns'));
  if (!list.length) { inn.innerHTML = `<div class="empty">${icon('image')}<span>${t('deck.photos.none')}</span></div>`; return; }
  let i = 0;
  const show = () => {
    const img = h('img', 'sl'); img.src = '/files/' + list[i % list.length]; img.style.objectFit = w.fit === 'contain' ? 'contain' : 'cover';
    img.onload = () => { el.querySelectorAll('img.sl.on').forEach(o => { o.classList.remove('on'); o.classList.add('off'); setTimeout(() => o.remove(), 1400); }); requestAnimationFrame(() => img.classList.add('on')); };
    el.prepend(img); i++;
  };
  show();
  if (list.length > 1) reg.timer = setInterval(() => { if (!document.hidden && el.isConnected) show(); }, Math.max(2, w.intervalSec || 8) * 1000);
  if (tile.label && tile.style?.showLabel !== false) inn.innerHTML = `<div class="lbl tdl" style="margin-top:auto;color:#fff;text-shadow:0 2px 8px #000">${esc(tile.label)}</div>`;
}

function buildNowPlaying(reg, inn) {
  inn.classList.add('np');
  inn.innerHTML = `<div class="art"></div><div class="meta"><div class="title"></div><div class="artist"></div><div class="prog"><i></i></div><div class="time"></div></div>`;
  reg.update = () => {
    const m = S.media; const playing = m?.status === 'Playing';
    inn.querySelector('.title').textContent = m?.title || (S.link.canControl ? t('deck.nothingIsPlaying') : t('deck.pcConnectionRequired'));
    inn.querySelector('.artist').textContent = m?.artist || '';
    const art = inn.querySelector('.art');
    art.innerHTML = S.mediaThumb && m?.thumbHash === S.mediaThumbHash ? `<img src="${S.mediaThumb}">` : `<span style="width:40%;color:var(--dim)">${icon('music')}</span>`;
    art.classList.toggle('spin', playing && !!S.mediaThumb);
    reg.progress = () => {
      const m2 = S.media; if (!m2?.durationSec) { inn.querySelector('.prog').style.display = 'none'; inn.querySelector('.time').textContent = m2?.status && m2.status !== 'None' ? (m2.status === 'Playing' ? t('deck.playing') : m2.status === 'Paused' ? t('deck.paused') : m2.status) : ''; return; }
      inn.querySelector('.prog').style.display = '';
      const at = m2.positionAt ? Date.parse(m2.positionAt) : Date.now();
      const pos = m2.positionSec + (m2.status === 'Playing' ? (Date.now() - at) / 1000 * (m2.rate || 1) : 0); // extrapolated only while PC reports Playing
      inn.querySelector('.prog i').style.width = clamp(pos / m2.durationSec, 0, 1) * 100 + '%';
      inn.querySelector('.time').textContent = `${mmss(pos)} / ${mmss(m2.durationSec)} · ${m2.status === 'Playing' ? t('deck.playing') : t('deck.paused')}`;
    };
    reg.progress();
  };
  reg.timer = setInterval(() => reg.progress?.(), 500);
}
function buildVisualizer(reg, inn) {
  inn.innerHTML = `<div class="s-head"><span class="t">${esc(reg.tile.label || t('deck.pcAudio'))}</span></div><div class="eq"></div><div class="empty vz-empty"></div>`;
  const eq = inn.querySelector('.eq'); for (let i = 0; i < 32; i++) eq.append(h('i'));
  reg.update = () => {
    const b = S.spectrum; const bars = eq.children;
    inn.querySelector('.vz-empty').textContent = b ? '' : (S.link.canControl ? t('deck.noSoundVisualizerOffShownWhenAllowed') : t('deck.pcConnectionRequired'));
    eq.style.display = b ? '' : 'none';
    if (b) for (let i = 0; i < bars.length; i++) bars[i].style.height = clamp(b[i] ?? 0, 0, 1) * 100 + '%'; // real band levels only
  };
}

// ───────────────────────── refreshers ─────────────────────────
function refreshAllTiles() { for (const r of tileRegistry.values()) r.update(); }
function refreshRuns() { for (const r of tileRegistry.values()) if (r.tile.kind === 'action') r.update(); }
function refreshStateful() { for (const r of tileRegistry.values()) if (r.tile.stateKey || r.tile.kind === 'action') r.update(); drawTop(); }
function refreshControls() { for (const r of tileRegistry.values()) if (['slider', 'dial'].includes(r.tile.kind)) r.update(); }
function refreshMedia() { for (const r of tileRegistry.values()) if (r.tile.kind === 'nowPlaying' || r.tile.stateKey === 'media.position') r.update(); if (S.ambient) drawAmbient(); }
function refreshAllSensors() { for (const r of tileRegistry.values()) if (r.tile.kind === 'sensor') r.update(); }
function drawSpectrum() { for (const r of tileRegistry.values()) if (r.tile.kind === 'visualizer') r.update(); if (S.ambient) drawAmbientEq(); }
async function loadThumb(hash) { S.mediaThumbHash = hash; const r = await callAsync('thumb', hash); if (r?.dataUrl && S.mediaThumbHash === hash) { S.mediaThumb = r.dataUrl; refreshMedia(); } }

// ───────────────────────── top bar / offline / sync ─────────────────────────
function drawTop() {
  const bar = $('#deck .topbar'); if (!bar || !S.profile) return;
  if (S.profile.settings?.showStatusBar === false) { bar.classList.add('hidden'); return; }
  const ps = pages(); const pg = ps[S.page];
  const col = S.link.state === 'ONLINE' ? 'var(--ok)' : ['DEGRADED', 'SYNCING', 'CONNECTING', 'AUTHENTICATING', 'DISCOVERING', 'RECONNECTING'].includes(S.link.state) ? 'var(--warn)' : 'var(--bad)';
  const rtt = S.prefs.showRtt && S.profile.settings?.showRtt !== false && S.rtt?.median != null ? `<span class="rtt">${Math.round(S.rtt.median)} ms</span>` : '';
  const bat = S.device?.battery != null ? `<span class="rtt">${S.device.charging ? '⚡' : ''}${S.device.battery}%</span>` : '';
  bar.innerHTML = `<span class="pill"><span class="dot" style="--c:${col}"></span>${esc(S.link.host || 'PC')} · ${esc(linkLabel())}</span>${rtt}<span class="sp"></span>
    <button class="pagename" id="tPages">${esc(pg?.name || '')} <span style="color:var(--dim);font-weight:500;margin-left:6px">${S.page + 1}/${ps.length}</span></button>${bat}
    <button class="ibtn" id="tHome" aria-label="${t('deck.top.home')}">${icon('home')}</button>
    <button class="ibtn ${S.prefs.pinned ? 'on' : ''}" id="tPin" aria-label="${S.prefs.pinned ? t('deck.top.unpin') : t('deck.top.pin')}">${icon('pin')}</button>
    <button class="ibtn" id="tSet" aria-label="${t('deck.top.settings')}">${icon('settings')}</button>`;
  $('#tPages').onclick = openPages; $('#tHome').onclick = () => goToId(S.profile.homePageId);
  $('#tPin').onclick = () => { S.prefs.pinned = !S.prefs.pinned; call('setPref', 'pinned', S.prefs.pinned); call('setPinned', S.prefs.pinned); toast(S.prefs.pinned ? t('deck.pagePinnedPCAutomationWillNotChange') : t('deck.unpinPage')); drawTop(); };
  $('#tSet').onclick = openSettings;
  const dots = $('#deck .dots'); if (dots) dots.innerHTML = ps.length > 12 ? `<span>${S.page + 1} / ${ps.length}</span>` : ps.map((_, i) => `<i class="${i === S.page ? 'on' : ''}"></i>`).join('');
}
function drawOffline() {
  const o = $('#deck .offline'); if (!o) return;
  if (S.link.canControl) { o.classList.add('hidden'); return; }
  o.classList.remove('hidden');
  const terminal = ['REVOKED', 'HOST_KEY_CHANGED', 'VERSION_MISMATCH'].includes(S.link.state);
  o.innerHTML = `<span style="width:18px;height:18px;color:var(--bad)">${icon('cloudoff')}</span><span class="msg">${esc(linkLabel())} — ${t('deck.offline.disabled')} ${esc(S.link.error?.message || '')}</span>${terminal ? '' : `<button class="btn link" id="oRetry">${t('deck.offline.retry')}</button>`}<button class="btn link" id="oDiag">${t('deck.offline.diagnostics')}</button>`;
  $('#oRetry') && ($('#oRetry').onclick = () => call('retry')); $('#oDiag').onclick = openDiagnostics;
}
function drawSync() {
  const s = $('#deck .syncbar'); if (!s) { if (!S.profile && S.link.paired) renderWaiting(); return; }
  s.classList.toggle('hidden', !S.sync); if (S.sync) s.firstChild.style.width = (S.sync.total > 0 ? S.sync.received / S.sync.total * 100 : 0) + '%';
}

// ───────────────────────── pager ─────────────────────────
const pager = { swiping: false };
function loop() { return S.prefs.loopPages ?? !!S.profile?.loopPages; }
function goTo(i, anim = true) {
  const n = pages().length; if (!n) return;
  if (loop()) i = (i + n) % n; else i = clamp(i, 0, n - 1);
  const changed = i !== S.page; S.page = i;
  if (changed && anim && richFx()) pageSplash(pages()[i]?.name, themeOf(pages()[i].themeId));
  const t = themeOf(pages()[i].themeId);
  track.style.setProperty('--dur', (t.dur || 300) + 'ms');
  track.classList.toggle('anim', anim);
  track.style.transform = `translateX(${-i * 100}%)`;
  track.style.transitionTimingFunction = t.tr === 'spring' ? 'cubic-bezier(.2,1.35,.35,1)' : '';
  [...track.children].forEach((p, k) => {
    const off = k - i, side = Math.sign(off);
    const tf = off === 0 ? '' : { parallax: 'scale(.92)', zoom: 'scale(.78)', cube: `perspective(1400px) rotateY(${-side * 38}deg) scale(.9)`, flip: `perspective(1400px) rotateY(${-side * 80}deg)`, glitch: 'scale(.97)' }[t.tr] || '';
    p.style.opacity = (t.tr === 'fade' || t.tr === 'zoom' || t.tr === 'flip') && off !== 0 ? 0 : 1;
    p.style.transform = tf; p.style.transformOrigin = side > 0 ? 'left center' : 'right center';
    p.style.transition = `opacity ${t.dur}ms, transform ${t.dur}ms var(--out)`;
    // only the visible page (±1) plays media; others release decoders
    p.querySelectorAll('video').forEach(v => { if (Math.abs(off) === 0 && v.closest('.tile') && (v.loop || v.classList.contains('bgimg'))) v.play().catch(() => {}); else if (Math.abs(off) > 0) v.pause(); });
  });
  if (changed && anim) {
    // replay entrance animation on the newly shown page
    track.children[i].querySelectorAll('.tile').forEach((el, k) => fxEnter(el, k));
    if (t.tr === 'glitch') { const pe = track.children[i]; pe.classList.remove('tdp-glitching'); void pe.offsetWidth; pe.classList.add('tdp-glitching'); setTimeout(() => pe.classList.remove('tdp-glitching'), 420); }
  }
  if (changed || !pageFx) startPageFx(i);
  const pg = pages()[i]; S.prefs.lastPage = pg.pageId; call('setPref', 'lastPage', pg.pageId); call('pageSelected', pg.pageId, true);
  drawTop(); resubscribe();
}
function pageSplash(name, t) {
  if (!name) return;
  $('#deck .pgsplash')?.remove();
  const sp = h('div', 'pgsplash'); sp.textContent = name; sp.style.setProperty('--sa', t.accent);
  $('#deck').append(sp); setTimeout(() => sp.remove(), 1300);
}
function goToId(id) { const i = pages().findIndex(p => p.pageId === id); if (i >= 0) goTo(i); }
function attachPager() {
  let sx = 0, sy = 0, active = false, decided = false, w = 1, pointer = null;
  viewport.addEventListener('pointerdown', e => { if (e.target.closest('.ctl,.dial,.joy,.pad')) return; active = true; decided = false; pager.swiping = false; sx = e.clientX; sy = e.clientY; w = viewport.clientWidth; pointer = e.pointerId; });
  viewport.addEventListener('pointermove', e => {
    if (!active || e.pointerId !== pointer) return;
    const dx = e.clientX - sx, dy = e.clientY - sy;
    if (!decided) { if (Math.abs(dx) > 14 && Math.abs(dx) > Math.abs(dy) * 1.2) { decided = true; pager.swiping = true; track.classList.remove('anim'); viewport.setPointerCapture(pointer); document.querySelectorAll('.tile.pressed').forEach(t => t._cancelPress?.()); } else if (Math.abs(dy) > 20) active = false; return; }
    const n = pages().length; let off = dx; if (!loop() && ((S.page === 0 && dx > 0) || (S.page === n - 1 && dx < 0))) off = dx * .3; // rubber band
    track.style.transform = `translateX(calc(${-S.page * 100}% + ${off}px))`;
  });
  const up = e => {
    if (!active || e.pointerId !== pointer) return; active = false;
    if (!decided) return;
    const dx = e.clientX - sx; setTimeout(() => pager.swiping = false, 50);
    if (Math.abs(dx) > w * .18) { call('haptic', 'tick'); goTo(S.page + (dx < 0 ? 1 : -1)); } else goTo(S.page);
  };
  viewport.addEventListener('pointerup', up); viewport.addEventListener('pointercancel', up);
}

// ───────────────────────── subscriptions & idle ─────────────────────────
function resubscribe() {
  const ps = pages(); const ids = new Set(); let spectrum = false;
  for (const k of [S.page - 1, S.page, S.page + 1]) { const pg = ps[k]; if (!pg) continue; for (const t of pg.tiles) { (t.sensor?.sensorIds || []).forEach(x => ids.add(x)); if (t.kind === 'weather') WEATHER_IDS.forEach(x => ids.add(x)); if (t.kind === 'dashboard') ((t.dashboard?.items?.length ? t.dashboard.items : DASH_DEFAULT.items) || []).forEach(it => { const id2 = dashResolve(it.sensorId); if (id2) ids.add(id2); }); if (t.kind === 'visualizer' && k === S.page) spectrum = true; } }
  if (S.ambient) { (S.profile?.ambient?.sensorIds || []).forEach(x => ids.add(x)); if (S.profile?.ambient?.mode === 'media') spectrum = true; }
  const fxAudio = audioThemeOn();
  call('subscribe', [...ids], spectrum, fxAudio);
}
/** True when the page or ambient theme asks for sound reaction (theme JSON: fx.audio.on). */
function audioThemeOn() {
  try {
    const ids = [pages()[S.page]?.themeId, S.profile?.ambient?.themeId].filter(Boolean);
    return ids.some(id => themeOf(id)?.fx?.audio?.on === true);
  } catch { return false; }
}
let idleTimer = null;
function armIdle() {
  clearTimeout(idleTimer);
  const sec = S.prefs.ambientSec >= 0 ? S.prefs.ambientSec : (S.profile?.ambient?.enabled ? S.profile.ambient.timeoutSec : 0);
  if (sec > 0 && !S.ambient) idleTimer = setTimeout(enterAmbient, sec * 1000);
}
document.addEventListener('pointerdown', () => { if (!S.ambient) armIdle(); }, true);

// ───────────────────────── ambient (LIVING DECK) ─────────────────────────
let ambTimer = null, shiftTimer = null, slideTimer = null, ambFx = null;
function isNight(a) { try { const n = new Date(); const m = n.getHours() * 60 + n.getMinutes(); const [sh, sm] = a.nightStart.split(':').map(Number), [eh, em] = a.nightEnd.split(':').map(Number); const s = sh * 60 + sm, e = eh * 60 + em; return s <= e ? m >= s && m < e : m >= s || m < e; } catch { return false; } }
function enterAmbient() {
  if (S.ambient || !S.profile) return;
  S.ambient = true; call('reportAmbient', 'enter'); resubscribe();
  const el = $('#ambient'); el.classList.remove('hidden'); el.innerHTML = ''; if (richFx()) { el.style.animation = 'ambIn 1.1s cubic-bezier(.16,1,.3,1) both'; setTimeout(() => el.style.animation = '', 1150); }
  el.append(h('div', 'aurora', '<i></i><i></i><i></i>'), h('div', 'content'), h('div', 'amb-status'));
  pageFx?.stop();
  const at = themeOf(S.profile.ambient.themeId); applyTheme(el, at);
  if (at.fx.background !== 'none') { ambFx = createFx(el, at, { assetUrl: h => '/files/' + h, lowPower: true, maxFps: 30, reduced: document.documentElement.classList.contains('rm') }); el.querySelector('.aurora').classList.add('hidden'); ambFx.start(); }
  // the first touch only dismisses — the whole gesture is swallowed
  el.onpointerdown = e => { e.stopPropagation(); e.preventDefault(); el.onpointerup = ev => { ev.stopPropagation(); exitAmbient(); }; };
  drawAmbient();
  ambTimer = setInterval(drawAmbientClock, 1000);
  const a = S.profile.ambient;
  if (a.burnInShift) { let k = 0; shiftTimer = setInterval(() => { const s = [[0, 0], [8, 5], [-6, 7], [5, -6], [-7, -4]][++k % 5]; $('#ambient .content').style.transform = `translate(${s[0]}px, ${s[1]}px)`; }, 60000); }
  setOverlay(1);
}
function exitAmbient() {
  if (!S.ambient) return;
  S.ambient = false; clearInterval(ambTimer); clearInterval(shiftTimer); clearInterval(slideTimer);
  ambFx?.destroy(); ambFx = null; pageFx?.start();
  const el = $('#ambient'); el.style.animation = richFx() ? 'ambOut .45s cubic-bezier(.16,1,.3,1) both' : 'fade .25s reverse both'; setTimeout(() => { el.classList.add('hidden'); el.style.animation = ''; el.innerHTML = ''; }, richFx() ? 440 : 240);
  call('setScreen', false, -1); call('reportAmbient', 'exit'); resubscribe(); armIdle(); setOverlay(-1);
}
function drawAmbient() {
  const a = S.profile.ambient; const c = $('#ambient .content'); if (!c) return;
  const night = isNight(a); const lowBat = !S.device.charging && (S.device.battery ?? 100) <= a.lowBatteryPercent; const hot = (S.device.thermal ?? 0) >= 3;
  call('setScreen', true, night ? a.nightBrightness : (lowBat || hot) ? Math.min(a.brightness, .25) : a.brightness);
  $('#ambient').classList.toggle('night', night);
  $('#ambient .aurora').classList.toggle('hidden', night || hot || lowBat || !!ambFx);
  if (ambFx) (night || hot || lowBat) ? ambFx.stop() : ambFx.start();
  $('#ambient .amb-status').textContent = (S.link.canControl ? t('deck.pcConnected') : t('deck.pcOfflineShowingTheLastValues')) + (hot ? t('deck.effectsReducedDeviceIsHot') : '') + (lowBat ? t('deck.lowBattery') : '') + t('deck.touchTheScreenToGoBack');
  c.innerHTML = '';
  const mode = a.mode;
  if (mode === 'media') {
    const m = S.media;
    c.innerHTML = `<div class="amb-media"><div class="art">${S.mediaThumb && m?.thumbHash === S.mediaThumbHash ? `<img src="${S.mediaThumb}">` : '♪'}</div><div style="flex:1;min-width:0"><div class="amb-clk" style="font-size:28px;color:var(--dim)"></div><div style="font-size:min(6vw,44px);font-weight:800;margin:8px 0">${esc(m?.title || t('deck.nothingIsPlaying'))}</div><div style="color:var(--accent2);font-size:22px">${esc(m?.artist || '')}</div><div class="eq" style="height:22vh;margin-top:4vh"></div></div></div>`;
    const eq = c.querySelector('.eq'); for (let i = 0; i < 32; i++) eq.append(h('i')); drawAmbientEq();
  } else if (mode === 'sensor') {
    c.innerHTML = `<div class="amb-time" style="font-size:min(14vw,16vh)"></div><div class="amb-cards"></div>`;
    for (const id of (a.sensorIds || []).slice(0, 4)) {
      const card = h('div', 'glass'); const fake = { tileId: 'amb-' + id, kind: 'sensor', label: S.catalog[id]?.name || id, sensor: { sensorIds: [id], display: 'area', windowSec: 300 } };
      const reg = { el: card, tile: fake, update: () => {} }; const inn = h('div', 'in'); inn.style.cssText = 'position:relative;display:flex;flex-direction:column;flex:1;padding:0'; card.append(inn); card.style.setProperty('--ta', 'var(--accent2)');
      buildSensor(reg, inn); reg.update(); c.querySelector('.amb-cards').append(card);
    }
  } else if (mode === 'slideshow' && a.photoHashes?.length) {
    c.innerHTML = '<div class="slides" style="position:absolute;inset:0"></div><div class="amb-time" style="position:absolute;right:5vw;bottom:6vh;font-size:min(12vw,14vh);text-shadow:0 4px 30px #000"></div>';
    const sl = c.querySelector('.slides'); a.photoHashes.forEach((hsh, i) => sl.append(Object.assign(h('img'), { src: '/files/' + hsh, style: `opacity:${i ? 0 : 1}` })));
    let k = 0; slideTimer = setInterval(() => { const imgs = sl.children; imgs[k].style.opacity = 0; k = (k + 1) % imgs.length; imgs[k].style.opacity = 1; }, clamp(a.slideSec || 10, 3, 600) * 1000);
  } else if (mode === 'video' && a.videoHash && !(S.device.thermal >= 3)) {
    c.innerHTML = `<div class="slides" style="position:absolute;inset:0"><video src="/files/${a.videoHash}" autoplay muted loop playsinline></video></div><div class="amb-time" style="position:absolute;right:5vw;bottom:6vh;font-size:min(10vw,12vh)"></div>`;
  } else {
    c.innerHTML = `<div class="amb-time"></div><div class="amb-date"></div>`;
  }
  drawAmbientClock(true);
}
let ambPrev = '';
function drawAmbientClock(force) {
  const d = new Date(); const s = d.toTimeString().slice(0, 5);
  const t = $('#ambient .amb-time'); if (t && (force || s !== ambPrev)) t.innerHTML = digits(s, force ? '' : ambPrev).replace(':', '<span class="colon">:</span>');
  ambPrev = s;
  const dt = $('#ambient .amb-date'); if (dt) dt.textContent = d.toLocaleDateString(locale(), { year: 'numeric', month: 'long', day: 'numeric', weekday: 'long' });
  const clk = $('#ambient .amb-clk'); if (clk) clk.textContent = s;
}
function drawAmbientEq() { const eq = $('#ambient .eq'); if (!eq) return; const b = S.spectrum; [...eq.children].forEach((bar, i) => bar.style.height = (b ? clamp(b[i] ?? 0, 0, 1) * 100 : 0) + '%'); }

// ───────────────────────── what's new (v1.5.0) ─────────────────────────
// After an update the first launch of the new version shows the animated patch notes once; the settings row
// re-opens them at any time. The flag lives in localStorage, so a reinstall shows them again (honest by design).
const SEEN_KEY = 'tray.deck.seenVersion';
function maybePatchNotes(force) {
  const v = S.version || '';
  if (!v) return;
  // Preview harness: keep the screenshots clean unless ?pn is given.
  if (window.__TRAY_DEV__ && !/[?&]pn=/.test(location.search) && !force) return;
  if (!force && !patchNotesPending(localStorage, SEEN_KEY, v)) return;
  markPatchNotesSeen(localStorage, SEEN_KEY, v);
  setTimeout(() => showPatchNotes({ t, version: v }), force ? 60 : 700);
}

// ───────────────────────── in-app update (v1.5.0) ─────────────────────────
// The native side reads https://tray-control-deck.pages.dev/api/version, downloads the right edition and checks the
// SHA-256 before the Android installer ever sees the file. The page only shows what came back.
let updateChecked = 0;
async function checkUpdate(force) {
  if (!force && Date.now() - updateChecked < 6 * 3600 * 1000) return S.update;
  updateChecked = Date.now();
  try { const r = await callAsync('updateCheck'); if (r?.ok) { S.update = r; paintUpdateBanner(); } return r; } catch { return null; }
}
function paintUpdateBanner() {
  const el = $('#deck .updbar'); if (!el) return;
  const u = S.update, pc = S.pcUpdate;
  const hasNet = u?.ok && u.available;
  const hasPc = pc && pc.version && pc.fileName;
  if (!hasNet && !hasPc) { el.classList.add('hidden'); el.innerHTML = ''; return; }
  el.classList.remove('hidden');
  const version = hasNet ? (u.latest || '') : (pc.version || '');
  const sub = hasNet ? t('deck.update.current', { current: u.current || '' }) : t('deck.update.fromPc', { host: S.link.host || 'PC' });
  el.innerHTML = `<span class="ub-ic">${icon('download')}</span><div class="ub-tx"><b>${esc(t('deck.update.available', { version }))}</b><small>${esc(sub)}</small></div><button class="btn sm primary" id="ubGo">${esc(t('deck.update.now'))}</button><button class="btn sm ghost icon" id="ubX" aria-label="${esc(t('deck.update.later'))}">${icon('x')}</button>`;
  $('#ubGo').onclick = () => (hasPc && !hasNet ? openPcUpdate() : openUpdate());
  $('#ubX').onclick = () => { el.classList.add('hidden'); };
}
/** Update handed over by the PC over the LAN: same verification, no internet needed on the tablet. */
function openPcUpdate() {
  const pc = S.pcUpdate; if (!pc) return;
  let close = null;
  const box = h('div');
  const bar = h('div', 'uprog', '<i></i><span></span>');
  const go = h('button', 'btn primary', esc(t('deck.update.download')));
  go.onclick = async () => {
    go.disabled = true; go.style.opacity = .5;
    bar.querySelector('span').textContent = t('deck.update.downloading', { percent: 0 });
    const r = await callAsync('updateFromPc', pc.fileName, pc.sha256);
    if (!r?.ok) { toast(t('deck.update.failed', { error: r?.error || '' }), 'warn'); go.disabled = false; go.style.opacity = 1; return; }
    bar.querySelector('i').style.width = '100%'; bar.querySelector('span').textContent = t('deck.update.verified');
    const ok = await dialog({ title: t('deck.update.verifiedTitle'), body: t('deck.update.verifiedBody', { name: pc.fileName || '' }), okText: t('deck.update.install') });
    if (ok) { const ins = await callAsync('updateInstall', r.path); if (!ins?.ok) toast(t('deck.update.failed', { error: ins?.error || '' }), 'warn'); }
    close();
  };
  box.append(h('p', null, esc(t('deck.update.fromPcBody', { host: S.link.host || 'PC' }))),
    h('dl', 'kv', `<dt>${esc(t('deck.update.latest'))}</dt><dd>${esc(pc.version || '')}</dd><dt>${esc(t('deck.update.file'))}</dt><dd>${esc(pc.fileName || '')}</dd><dt>${esc(t('deck.update.sha'))}</dt><dd class="mono" style="word-break:break-all;font-size:11px">${esc(pc.sha256 || '')}</dd>`),
    bar, h('div', { class: 'row', style: { marginTop: '12px' } }, go));
  close = sheet(t('deck.update.fromPcTitle', { version: pc.version || '' }), box);
}
function openUpdate() {
  const u = S.update; if (!u?.ok) return;
  let close = null;
  const ed = { on: u.target ? (/_EN\./.test(u.target.fileName || '') ? 'en' : 'ko') : 'ko' };
  const pick = () => (ed.on === 'en' ? (u.target && /_EN\./.test(u.target.fileName || '') ? u.target : u.otherEdition) : (u.target && !/_EN\./.test(u.target.fileName || '') ? u.target : null)) || u.target;
  const body = h('div');
  const fill = () => {
    body.innerHTML = '';
    const g = pick();
    body.append(h('dl', 'kv',
      `<dt>${esc(t('deck.update.installed'))}</dt><dd>${esc(u.current || '')}</dd><dt>${esc(t('deck.update.latest'))}</dt><dd>${esc(u.latest || '')}</dd>` +
      (g ? `<dt>${esc(t('deck.update.file'))}</dt><dd>${esc(g.fileName || '')}</dd><dt>${esc(t('deck.update.sha'))}</dt><dd class="mono" style="word-break:break-all;font-size:11px">${esc(g.sha256 || '')}</dd>` : '') +
      `<div class="dim small" style="margin-top:8px">${esc(t('deck.update.verifyHint'))}</div>`));
    const bar = h('div', 'uprog', '<i></i><span></span>'); body.append(bar);
    const go = h('button', 'btn primary', esc(t('deck.update.download')));
    go.onclick = async () => {
      if (!g) return;
      go.disabled = true; go.style.opacity = .5;
      const r = await callAsync('updateDownload', g.downloadUrl, g.sha256, g.fileName);
      if (!r?.ok) { toast(t('deck.update.failed', { error: r?.error || '' }), 'warn'); go.disabled = false; go.style.opacity = 1; return; }
      bar.querySelector('i').style.width = '100%'; bar.querySelector('span').textContent = t('deck.update.verified');
      const ok = await dialog({ title: t('deck.update.verifiedTitle'), body: t('deck.update.verifiedBody', { name: g.fileName || '' }), okText: t('deck.update.install') });
      if (ok) { const ins = await callAsync('updateInstall', r.path); if (!ins?.ok) toast(t('deck.update.failed', { error: ins?.error || '' }), 'warn'); }
      close();
    };
    body.append(h('div', { class: 'row', style: { marginTop: '12px', gap: '8px' } }, go,
      u.releaseNotesUrl ? (() => { const x = h('button', 'btn ghost', esc(t('deck.update.notes'))); x.onclick = () => call('openUrl', u.releaseNotesUrl); return x; })() : null));
  };
  fill();
  const box = h('div');
  box.append(h('p', null, esc(t('deck.update.body'))), seg([['ko', t('deck.update.editionKo')], ['en', t('deck.update.editionEn')]], ed.on, v => { ed.on = v; fill(); }), body);
  close = sheet(t('deck.update.title', { version: u.latest || '' }), box);
}

// ───────────────────────── sheets: pages / settings / diagnostics ─────────────────────────
function openPages() {
  const g = h('div', 'pagegrid');
  pages().forEach((p, i) => { const b = h('button', `pg ${i === S.page ? 'on' : ''}`, `<b>${esc(p.name)}</b><span>${p.grid.columns}×${p.grid.rows} · ${t('deck.pages.tiles', { count: p.tiles.length })}</span>`); b.style.animationDelay = i * 30 + 'ms'; b.onclick = () => { close(); goTo(i); }; g.append(b); });
  const close = sheet(t('deck.page'), g);
}
function seg(opts, cur, onPick) { const s = h('div', 'seg'); opts.forEach(([v, l]) => { const b = h('button', v === cur ? 'on' : '', esc(l)); b.onclick = () => { s.querySelectorAll('button').forEach(x => x.classList.remove('on')); b.classList.add('on'); onPick(v); }; s.append(b); }); return s; }
function sw(on, onChange) { const s = h('button', `switch ${on ? 'on' : ''}`); s.onclick = () => { s.classList.toggle('on'); onChange(s.classList.contains('on')); }; return s; }
function row(title, sub, ctl) { const r = h('div', 'setrow', `<div>${esc(title)}${sub ? `<small>${esc(sub)}</small>` : ''}</div>`); r.append(ctl); return r; }
function openSettings() {
  const info = call('info') || {}; const b = h('div');
  const set = (k, v) => { S.prefs[k] = v; call('setPref', k, v); };
  b.append(
    row(t('deck.settings.keepOn'), t('deck.settings.keepOnHint'), seg([['always', t('deck.settings.always')], ['charging', t('deck.settings.charging')], ['never', t('deck.settings.system')]], S.prefs.keepOn, v => set('keepOn', v))),
    row(t('deck.settings.reduceMotion'), t('deck.settings.reduceMotionHint'), sw(S.prefs.reduceMotion, v => { set('reduceMotion', v); applyMotion(); })),
    (() => { const r = row(t('deck.settings.gfx'), t('deck.settings.gfxHint'),
      seg([['auto', t('deck.settings.auto')], ['max', t('deck.gfx.max')], ['balanced', t('deck.gfx.balanced')], ['saver', t('deck.gfx.saver')]], S.prefs.gfx || 'auto', v => { set('gfx', v); startPageFx(S.page); onGfx(pageFx?.level?.() || v, pageFx?.stats?.() || {}); }));
      const now = h('span'); now.id = 'gfxNow'; now.textContent = gfxText(); r.querySelector('small').prepend(now, h('br')); return r; })(),
    row(t('deck.settings.perf'), t('deck.settings.perfHint'), seg([['auto', t('deck.settings.auto')], ['quality', t('deck.settings.perfQuality')], ['eco', t('deck.settings.perfEco')]], perfMode(), v => setPerf(v))),
    row(t('deck.settings.mic'), t('deck.settings.micHint'), sw(!!S.prefs.mic, v => setMic(v))),
    row(t('deck.settings.editor'), t('deck.settings.editorHint'), (() => { const b2 = h('button', 'btn sm', esc(t('deck.edit.enter'))); b2.id = 'edOpen'; b2.onclick = () => { close(); enterEdit(); }; return b2; })()),
    row(t('deck.settings.presets'), t('deck.settings.presetsHint'), (() => { const b2 = h('button', 'btn sm', esc(t('deck.presets.open'))); b2.id = 'psOpen'; b2.onclick = () => { close(); openPresets(true); }; return b2; })()),
    row(t('deck.settings.backup'), t('deck.settings.backupHint'), (() => {
      const ex = h('button', 'btn sm ghost', esc(t('deck.backup.export'))); ex.id = 'bkEx';
      ex.onclick = () => { close(); exportDeck(); };
      const im = h('button', 'btn sm ghost', esc(t('deck.backup.import'))); im.id = 'bkIm';
      im.onclick = () => { close(); importDeck(); };
      const wrap = h('div', 'row'); wrap.style.cssText = 'gap:8px;flex-wrap:nowrap'; wrap.append(ex, im); return wrap;
    })()),
    row(t('deck.settings.bundle'), (() => { const s2 = h('span'); s2.id = 'bundleNow'; s2.textContent = t('deck.bundle.builtin'); return s2; })(),
      (() => { const b2 = h('button', 'btn sm', esc(t('deck.bundle.open'))); b2.id = 'bOpen'; b2.onclick = () => openBundleUpdate(); return b2; })()),
    row(t('deck.settings.rtt'), t('deck.settings.rttHint'), sw(S.prefs.showRtt, v => { set('showRtt', v); drawTop(); })),
    row(t('deck.settings.haptics'), t('deck.settings.hapticsHint'), h('div', { class: 'row', style: { gap: '10px', flexWrap: 'nowrap' } }, sw(S.prefs.haptics, v => { set('haptics', v); if (v) call('haptic', 'tap'); }),
      (() => { const r = h('input', { type: 'range', min: 0, max: 100, step: 5, value: Math.round((S.prefs.hapticStrength ?? .8) * 100), class: 'hstr', style: 'width:110px' }); r.oninput = () => { S.prefs.hapticStrength = r.value / 100; }; r.onchange = () => { set('hapticStrength', r.value / 100); call('haptic', 'tap'); }; return r; })())),
    row(t('deck.settings.pageLoop'), t('deck.settings.pageLoopHint'), sw(!!loop(), v => set('loopPages', v))),
    row(t('deck.settings.ambient'), null, seg([[-1, 'PC'], [60, t('deck.settings.min1')], [300, t('deck.settings.min5')], [600, t('deck.settings.min10')], [0, t('deck.settings.off')]], S.prefs.ambientSec, v => { set('ambientSec', v); armIdle(); })),
    row(t('deck.settings.language'), null, seg([['ko', langName('ko')], ['en', langName('en')], ['ja', langName('ja')], ['zh-CN', langName('zh-CN')]], lang, v => setLang(v))),
    row(t('patchnotes.open'), S.version || '', (() => { const b = h('button', 'btn sm', esc(t('patchnotes.open'))); b.onclick = () => maybePatchNotes(true); return b; })()),
    row(t('deck.update.settingsRow'), `${info.app || ''}${S.update?.available ? ' → ' + (S.update.latest || '') : ''}`,
      (() => { const b = h('button', 'btn sm', esc(t('deck.update.check'))); b.onclick = async () => { b.disabled = true; const r = await checkUpdate(true); b.disabled = false; if (!r?.ok) toast(t('deck.update.checkFailed'), 'warn'); else if (r.available) openUpdate(); else toast(t('deck.update.upToDate')); }; return b; })()),
  );
  const kv = h('dl', 'kv', `<dt>PC</dt><dd>${esc(info.hostName || '-')}</dd><dt>${t('deck.settings.kvAddress')}</dt><dd>${esc(info.addresses || '-')}</dd><dt>${t('deck.settings.kvFingerprint')}</dt><dd>${esc(info.fingerprint || '-')}</dd><dt>Wake‑on‑LAN</dt><dd>${esc(info.wol || t('deck.settings.kvNoInfo'))}</dd><dt>${t('deck.settings.kvApp')}</dt><dd>${esc(info.app || '')}</dd><dt>${t('deck.settings.kvDevice')}</dt><dd>${esc(info.device || '')}</dd><dt>${t('deck.settings.kvDisplay')}</dt><dd>${esc(info.display || '')}</dd><dt>${t('deck.settings.kvCache')}</dt><dd>${esc(info.cache || '')}</dd>`);
  kv.style.margin = '18px 4px';
  const acts = h('div', 'actions');
  const d = h('button', 'btn ghost', icon('activity') + t('deck.settings.diagnostics')); d.onclick = () => { close(); openDiagnostics(); };
  const u = h('button', 'btn danger', icon('x') + t('deck.settings.unpair'));
  u.onclick = async () => { if (await dialog({ title: t('deck.settings.unpairTitle'), body: t('deck.settings.unpairBody'), okText: t('deck.settings.unpairOk'), danger: true })) { close(); call('unpair'); S.profile = null; renderPair(); show('pair'); } };
  acts.append(d, u); b.append(kv, acts);
  const close = sheet(t('deck.settings.title'), b);
  paintBundleRow();
}
async function openDiagnostics() {
  const list = h('ul', 'diag', t('deck.diag.intro'));
  sheet(t('deck.connectionDiagnostics'), list);
  const r = await callAsync('diagnostics');
  list.innerHTML = '';
  (r?.rows || []).forEach(([a, b], i) => { const li = h('li', null, `<b>${esc(a)}</b>${esc(b)}`); li.style.animationDelay = i * 60 + 'ms'; list.append(li); });
  if (r?.logs?.length) list.append(h('li', null, `<b>${t('deck.diag.recentLogs')}</b><div class="procs" style="white-space:pre-wrap">${esc(r.logs.slice(-30).join('\n'))}</div>`));
}

// ───────────────────────── events ─────────────────────────
async function onEvent(e) {
  switch (e.kind) {
    case 'toast': toast(e.message, 'warn'); break;
    case 'alert': toast((e.state === 'RECOVERED' ? t('deck.event.recovered') : '⚠ ') + e.message, e.state === 'RECOVERED' ? '' : 'warn'); break;
    case 'pageSuggest': if (!S.prefs.pinned) { if (e.relative === 'next') goTo(S.page + 1); else if (e.relative === 'prev') goTo(S.page - 1); else if (e.pageId) goToId(e.pageId === 'home' ? S.profile.homePageId : e.pageId); } break;
    case 'ambient': enterAmbient(); break;
    case 'confirm': { const ok = await dialog({ title: t('deck.event.macroConfirm'), body: e.message, okText: t('deck.event.continue'), cancelText: t('deck.event.stop') }); call('answerConfirm', e.confirmId, ok); break; }
  }
}

// ═══════════════════════════════════════════════════════════════════════════════════════════════
// v1.6.0 — OTA web bundle, 60 fps budget, in-app editor, gestures, dashboard, lock gate,
//          sound-reactive theme, backup/restore, preset store.
//
// Animation rule for everything below: only `transform`, `opacity` and `clip-path` are animated, so the compositor
// does the work and the S23 Ultra keeps 60 fps. Blur (`backdrop-filter`) and particle counts are the *only* things
// "eco" mode removes — the movement itself stays, it just stops sampling the backdrop.
// ═══════════════════════════════════════════════════════════════════════════════════════════════

// ───────────────────────── 1. performance budget (60 fps on the phone) ─────────────────────────
const PERF = { mode: 'auto', level: 'hi', avg: 0, slow: 0, fast: 0, frames: 0, last: 0, watch: 0 };
function perfMode() { return S.prefs?.perf || S.profile?.settings?.performance || 'auto'; }
function applyPerf() {
  const eco = PERF.level === 'eco';
  document.documentElement.classList.toggle('perf-eco', eco);
  document.documentElement.classList.toggle('perf-hi', !eco);
  document.documentElement.dataset.perf = PERF.level;
}
/** Auto: measures real frame time for a second at a time; two slow windows in a row → eco, two fast → back to hi. */
function startPerfWatch() {
  if (PERF.watch) return;
  const tick = ts => requestAnimationFrame(tick);
  requestAnimationFrame(tick);
  const iv = setInterval(() => {
    const m = perfMode();
    if (m === 'eco') { if (PERF.level !== 'eco') { PERF.level = 'eco'; applyPerf(); } return; }
    if (m === 'quality') { if (PERF.level !== 'hi') { PERF.level = 'hi'; applyPerf(); } return; }
    const f = perfFrames();
    if (!f.n) return;
    PERF.avg = f.sum / f.n;
    if (PERF.avg > 21) { PERF.slow++; PERF.fast = 0; } else if (PERF.avg < 15) { PERF.fast++; PERF.slow = 0; } else { PERF.slow = PERF.fast = 0; }
    const next = PERF.slow >= 2 ? 'eco' : PERF.fast >= 3 ? 'hi' : PERF.level;
    if (next !== PERF.level) { PERF.level = next; applyPerf(); }
  }, 1200);
  PERF.watch = iv;
}
let _perfFrames = { n: 0, sum: 0, last: 0 };
function perfFrames() { const r = { n: _perfFrames.n, sum: _perfFrames.sum }; _perfFrames = { n: 0, sum: 0, last: 0 }; return r; }
(function perfSampler() {
  const step = ts => {
    if (_perfFrames.last) {
      const dt = ts - _perfFrames.last;
      if (dt > 0 && dt < 400 && document.visibilityState === 'visible') { _perfFrames.n++; _perfFrames.sum += dt; }
    }
    _perfFrames.last = ts;
    requestAnimationFrame(step);
  };
  requestAnimationFrame(step);
})();
function setPerf(mode) {
  S.prefs.perf = mode; call('setPref', 'perf', mode);
  PERF.slow = PERF.fast = 0;
  if (mode === 'eco') PERF.level = 'eco'; else if (mode === 'quality') PERF.level = 'hi';
  applyPerf();
  startPageFx(S.page);
}

// ───────────────────────── 2. OTA web bundle (update centre) ─────────────────────────
const BUNDLE_STEPS = ['download', 'verify', 'activate'];
function bundleVersion() { return S.bundle?.activeVersion || ''; }
function openBundleUpdate() {
  let close = null;
  const box = h('div', 'bupd');
  const head = h('div', 'bupd-head');
  const nowV = bundleVersion() || t('deck.bundle.builtin');
  head.innerHTML = `<div class="bupd-ring"><svg viewBox="0 0 44 44"><circle cx="22" cy="22" r="19" class="tr"/><circle cx="22" cy="22" r="19" class="fl"/></svg><b class="tick">${icon('ok')}</b></div>
    <div><b>${esc(t('deck.bundle.installed', { version: nowV }))}</b><small>${esc(t('deck.bundle.native', { version: S.version || '' }))}</small></div>`;
  const bar = h('div', 'bupd-bar', '<i></i>');
  const steps = h('div', 'bupd-steps');
  const stepKey = k => ({ download: 'deck.bundle.step.download', verify: 'deck.bundle.step.verify', activate: 'deck.bundle.step.activate' }[k]);
  BUNDLE_STEPS.forEach((k, i) => { const r = h('div', 'bupd-step', `<span class="si">${i + 1}</span><span class="st">${esc(t(stepKey(k)))}</span><span class="sd"></span>`); r.dataset.step = k; steps.append(r); });
  const notes = h('div', 'bupd-notes');
  const noteLines = ['deck.bundle.note.1', 'deck.bundle.note.2', 'deck.bundle.note.3', 'deck.bundle.note.4', 'deck.bundle.note.5'];
  noteLines.forEach((k, i) => { const c = h('div', 'bupd-note', esc(t(k))); c.style.setProperty('--d', i * 90 + 'ms'); notes.append(c); });
  const row2 = h('div', 'row');
  const go = h('button', 'btn primary', esc(t('deck.bundle.apply')));
  const check = h('button', 'btn ghost', esc(t('deck.bundle.check')));
  row2.append(go, check);
  box.append(head, bar, steps, notes, row2);
  const mark = (k, state, sub) => { const r = steps.querySelector(`[data-step="${k}"]`); if (!r) return; r.classList.remove('on', 'done', 'fail'); if (state) r.classList.add(state); if (sub) r.querySelector('.sd').textContent = sub; };
  const setBar = pct => { bar.firstChild.style.transform = `scaleX(${Math.max(0, Math.min(100, pct)) / 100})`; };
  box._progress = pct => { setBar(pct); mark('download', 'on', pct + '%'); };

  check.onclick = async () => {
    check.disabled = true; check.style.opacity = .5;
    const r = await callAsync('bundleCheck');
    check.disabled = false; check.style.opacity = 1;
    if (!r?.ok) { toast(t('deck.bundle.failed', { error: r?.error || '' }), 'warn'); return; }
    if (r.requiresNativeUpdate) { await dialog({ title: t('deck.bundle.needsApp'), body: t('deck.bundle.needsAppBody', { version: r.minNativeVersion || '' }), okText: t('common.confirm') }); return; }
    if (!r.available) { toast(t('deck.bundle.upToDate')); return; }
    toast(t('deck.bundle.available', { version: r.version || '' }));
  };
  go.onclick = async () => {
    const info = await callAsync('bundleCheck');
    if (!info?.ok) { toast(t('deck.bundle.failed', { error: info?.error || '' }), 'warn'); return; }
    if (info.requiresNativeUpdate) { await dialog({ title: t('deck.bundle.needsApp'), body: t('deck.bundle.needsAppBody', { version: info.minNativeVersion || '' }), okText: t('common.confirm') }); return; }
    go.disabled = true; go.style.opacity = .5;
    mark('download', 'on', '0%'); mark('verify', '', ''); mark('activate', '', '');
    const r = await callAsync('bundleApply');
    if (!r?.ok) {
      mark('download', 'fail', r?.error || '');
      go.disabled = false; go.style.opacity = 1;
      toast(t('deck.bundle.failed', { error: r?.error || '' }), 'warn'); return;
    }
    setBar(100); mark('download', 'done', '100%');
    mark('verify', 'done', r.sha256 ? r.sha256.slice(0, 10) + '…' : '');
    mark('activate', 'done', 'v' + (r.version || ''));
    S.bundle = r.state || S.bundle;
    box.classList.add('done');
    paintBundleRow();
    const ok = await dialog({ title: t('deck.bundle.ready', { version: r.version || '' }), body: t('deck.bundle.readyBody'), okText: t('deck.bundle.reload'), icon: 'refresh' });
    if (ok) location.reload();
  };
  const box2 = h('div');
  box2.append(h('p', null, esc(t('deck.bundle.body'))), box);
  close = sheet(t('deck.bundle.title'), box2);
}
function paintBundleRow() {
  const el = $('#bundleNow'); if (!el) return;
  const v = bundleVersion();
  el.textContent = v ? t('deck.bundle.installed', { version: v }) : t('deck.bundle.builtin');
}

// ───────────────────────── 3. PIN / biometric gate ─────────────────────────
const LOCK = { fails: 0, until: 0 };
const b64ToBuf = s => Uint8Array.from(atob(s), c => c.charCodeAt(0));
const bufToB64 = b => btoa(String.fromCharCode(...new Uint8Array(b)));
async function pbkdf2(pin, saltB64, iterations) {
  const key = await crypto.subtle.importKey('raw', new TextEncoder().encode(pin), 'PBKDF2', false, ['deriveBits']);
  const bits = await crypto.subtle.deriveBits({ name: 'PBKDF2', salt: b64ToBuf(saltB64), iterations, hash: 'SHA-256' }, key, 256);
  return bufToB64(bits);
}
async function hashPin(pin) {
  const salt = crypto.getRandomValues(new Uint8Array(16));
  const saltB64 = btoa(String.fromCharCode(...salt));
  const h = await pbkdf2(pin, saltB64, 120000);
  return `pbkdf2-sha256$120000$${saltB64}$${h}`;
}
async function verifyPin(pin, stored) {
  try {
    const [algo, iter, salt, hash] = String(stored).split('$');
    if (algo !== 'pbkdf2-sha256' || !salt || !hash) return false;
    const got = await pbkdf2(pin, salt, Math.max(1000, Math.min(1000000, parseInt(iter, 10) || 120000)));
    return got.length === hash.length && got === hash;
  } catch { return false; }
}
function lockActive(tile) {
  const lk = tile?.lock;
  return !!lk && ['pin', 'biometric', 'both'].includes(lk.mode) && (!!lk.pinHash || lk.mode !== 'pin');
}
/** Returns true when the gate was passed. Never unlocks because it failed — only an explicit success does. */
async function passGate(tile) {
  const lk = tile.lock || {};
  const hint = lk.hint ? `\n${lk.hint}` : '';
  if (Date.now() < LOCK.until) {
    toast(t('deck.lock.wait', { seconds: Math.ceil((LOCK.until - Date.now()) / 1000) }), 'warn');
    return false;
  }
  if (lk.mode === 'biometric' || lk.mode === 'both') {
    const st = await callAsync('bioStatus');
    if (st?.available) {
      const r = await callAsync('bioPrompt', tile.tileId, tile.label || t('deck.lock.title'), t('deck.lock.reason'));
      if (r?.ok) return true;
      if (r?.error && r.error !== 'cancelled') toast(t('deck.lock.bioFailed'), 'warn');
      if (lk.mode === 'biometric') return false;
    } else if (lk.mode === 'biometric') {
      toast(t('deck.lock.noBiometric'), 'warn');
      if (!lk.pinHash) return false;
    }
  }
  if (!lk.pinHash) return false;
  const pin = await askPin(t('deck.lock.title'), t('deck.lock.pinBody') + hint);
  if (pin == null) return false;
  if (await verifyPin(pin, lk.pinHash)) { LOCK.fails = 0; return true; }
  LOCK.fails++;
  if (LOCK.fails >= 5) { LOCK.until = Date.now() + (lk.lockoutSec || 60) * 1000; LOCK.fails = 0; }
  call('haptic', 'reject');
  toast(t('deck.lock.wrong'), 'warn');
  return false;
}
function askPin(title, body) {
  return new Promise(res => {
    const scrim = h('div', 'scrim');
    const d = h('div', 'dialog glass pinpad');
    d.innerHTML = `<div class="ic">${icon('lock')}</div><h3>${esc(title)}</h3><p>${esc(body)}</p><div class="pindots"></div><div class="pinkeys">${[1, 2, 3, 4, 5, 6, 7, 8, 9, '', 0, 'del'].map(k => k === '' ? '<i></i>' : `<button class="pk" data-k="${k}">${k === 'del' ? icon('x') : k}</button>`).join('')}</div>`;
    let pin = '';
    const dots = d.querySelector('.pindots');
    const draw = () => { dots.innerHTML = pin.split('').map(() => '<i></i>').join('') + Array.from({ length: Math.max(0, 4 - pin.length) }, () => '<i class="e"></i>').join(''); };
    draw();
    const done = v => { clearTimeout(t); scrim.remove(); d.remove(); setOverlay(-1); res(v); };
    d.querySelectorAll('.pk').forEach(b => b.onclick = () => {
      const k = b.dataset.k;
      if (k === 'del') pin = pin.slice(0, -1); else if (pin.length < 12) pin += k;
      call('haptic', 'tick'); draw();
      if (pin.length >= 4) { clearTimeout(t); t = setTimeout(() => done(pin), 420); }
    });
    let t = setTimeout(() => done(null), 45000);
    scrim.onclick = () => done(null); d.dataset.close = '1'; d._close = () => done(null);
    $('#overlay').append(scrim, d); setOverlay(1);
  });
}

// ───────────────────────── 4. live PC dashboard tile ─────────────────────────
const DASH_DEFAULT = { windowSec: 60, items: [
  { sensorId: 'cpu.usage.total', label: 'CPU', unit: '%', style: 'line', min: 0, max: 100 },
  { sensorId: 'gpu.nv.0.load', label: 'GPU', unit: '%', style: 'line', min: 0, max: 100 },
  { sensorId: 'gpu.nv.0.temp', label: 'GPU', unit: '°C', style: 'gauge' },
  { sensorId: 'mem.load', label: 'RAM', unit: '%', style: 'bar', min: 0, max: 100 },
  { sensorId: 'net.total.rx', label: 'NET', unit: 'B/s', style: 'line' },
  { sensorId: 'game.fps', label: 'FPS', unit: '', style: 'line' },
] };
const DASH_ALIASES = {
  cpu: ['cpu.usage.total', 'cpu.usage', 'cpu.load'], gpu: ['gpu.nv.0.load', 'gpu.load', 'gpu.amd.0.load'],
  gpuTemp: ['gpu.nv.0.temp', 'gpu.temp', 'gpu.amd.0.temp'], ram: ['mem.load', 'mem.percent'], ramUsed: ['mem.used'],
  netRx: ['net.total.rx', 'net.rx'], netTx: ['net.total.tx', 'net.tx'], fps: ['game.fps', 'presentmon.fps'],
};
function dashResolve(id) {
  const list = DASH_ALIASES[id];
  if (list) { for (const x of list) if (x in S.catalog) return x; }
  return (id in S.catalog) ? id : null;
}
function dashSeries(id, win) {
  const hist = S.hist[id] || [];
  const now = hist.length ? hist[hist.length - 1][0] : Date.now();
  return hist.filter(p => p[0] >= now - win * 1000 && p[1] != null);
}
function buildDashboard(reg, inn) {
  const { tile } = reg;
  const cfg = (tile.dashboard?.items?.length ? tile.dashboard : DASH_DEFAULT);
  const win = cfg.windowSec || tile.dashboard?.windowSec || 60;
  inn.innerHTML = `<div class="dash"></div>`;
  const box = inn.querySelector('.dash');
  const rows = [];
  for (const item of cfg.items.slice(0, 8)) {
    const id = dashResolve(item.sensorId) || item.sensorId;
    const row = h('div', `drow ${item.style || 'line'}`);
    row.innerHTML = `<div class="dh"><span class="dl">${esc(item.label || id)}</span><b class="dv">—</b></div>
      <div class="dg"><svg viewBox="0 0 100 26" preserveAspectRatio="none"><path class="a" d=""></path><path class="l" d=""></path></svg><i class="fill"></i></div>`;
    box.append(row);
    rows.push({ item, id, el: row, val: row.querySelector('.dv'), line: row.querySelector('path.l'), area: row.querySelector('path.a'), fill: row.querySelector('.fill'), shown: null, target: null, anim: 0 });
  }
  const unitOf = id => S.catalog[id]?.unit ?? '';
  const tones = ['var(--accent)', 'var(--accent2)', 'var(--accent3)', 'var(--ok)', 'var(--warn)', 'var(--accent)'];
  rows.forEach((r, i) => r.el.style.setProperty('--dc', tones[i % tones.length]));
  const draw = () => {
    rows.forEach(r => {
      const v = S.tele[r.id] || {};
      const status = v.s || 'OK';
      const unit = r.item.unit ?? unitOf(r.id);
      const num = status === 'OK' ? (typeof v.v === 'number' ? v.v : null) : null;
      // count-up: animate the shown number toward the target instead of snapping
      if (num != null) {
        if (r.shown == null || cfg.countUp === false) r.shown = num;
        r.target = num;
        if (!r.anim) {
          const step = () => {
            if (!r.el.isConnected) { r.anim = 0; return; }
            if (r.target == null || r.shown == null) { r.anim = 0; return; }
            const d = r.target - r.shown;
            if (Math.abs(d) < (Math.abs(r.target) > 100 ? 1 : 0.02)) { r.shown = r.target; r.anim = 0; r.val.textContent = fmt(r.shown, unit, unit === '%' ? 0 : 1); return; }
            r.shown += d * 0.22; r.val.textContent = fmt(r.shown, unit, unit === '%' ? 0 : 1);
            r.anim = requestAnimationFrame(step);
          };
          r.anim = requestAnimationFrame(step);
        }
      } else {
        r.shown = null; r.val.textContent = fmt(v.v, unit, 0, status);
      }
      const pts = dashSeries(r.id, win);
      const { line, area } = svgLine(pts, win, r.item.min, r.item.max, 100, 26);
      r.line.setAttribute('d', line); r.area.setAttribute('d', area);
      const lo = r.item.min ?? 0, hi = r.item.max ?? Math.max(1, ...pts.map(p => p[1] || 0));
      const f = num == null ? 0 : clamp((num - lo) / (hi - lo || 1), 0, 1);
      r.fill.style.transform = `scaleX(${f})`;
      r.el.classList.toggle('is-off', status !== 'OK');
    });
  };
  reg.update = draw;
  for (const r of rows) { if (!listeners.tele.has(r.id)) listeners.tele.set(r.id, new Set()); listeners.tele.get(r.id).add(draw); }
  draw();
}

// ───────────────────────── 5. deck editor (no PC Studio needed) ─────────────────────────
// The editor edits a *copy* of the profile (S.profile is swapped while editing), so nothing changes on the PC until
// the user saves. Saving goes through profile.edit: the PC validates it, makes a revision and broadcasts it to every deck.
const EDIT = { on: false, real: null, tileId: null };
const EDIT_ICONS = ['power', 'volume', 'mute', 'mic', 'play', 'next', 'prev', 'app', 'folder', 'keyboard', 'mouse', 'monitor', 'camera', 'record', 'bolt', 'wifi', 'clock', 'timer', 'note', 'calendar', 'grid', 'music', 'gamepad', 'video', 'globe', 'star', 'lock', 'shield', 'home', 'settings', 'activity'];
function enterEdit() {
  if (!S.profile || S._real) return;
  EDIT.real = S.profile;
  EDIT.on = true;
  S.profile = JSON.parse(JSON.stringify(S.profile));
  document.documentElement.classList.add('editing');
  buildDeck();
  toast(t('deck.edit.hint'), '');
}
function exitEdit(save) {
  if (!EDIT.on) return;
  EDIT.on = false; EDIT.tileId = null;
  document.documentElement.classList.remove('editing');
  if (!save && EDIT.real) S.profile = EDIT.real;
  EDIT.real = null;
  buildDeck();
}
async function commitEdit() {
  const d = S.profile;
  if (!d) return;
  const close = sheet(t('deck.edit.saving'), h('div', 'dim small', esc(t('deck.edit.savingBody'))));
  const r = await callAsync('profileEdit', d, d.revision ?? -1, t('deck.edit.note'));
  close();
  if (r?.ok) {
    d.revision = r.revision;
    const real = EDIT.real; EDIT.real = null; EDIT.on = false;
    document.documentElement.classList.remove('editing');
    S.profile = d;
    toast(t('deck.edit.saved', { revision: r.revision }));
    buildDeck();
    return;
  }
  const issues = (r?.issues || []).map(i => `• ${i.message || i}`).slice(0, 6).join('\n');
  const stale = r?.error === 'revision';
  await dialog({ title: t('deck.edit.failed'), body: (stale ? t('deck.edit.stale') + '\n' : '') + (issues || r?.error || ''), okText: t('common.confirm') });
}
function editTile(tileId) {
  const pg = pages()[S.page];
  const tile = pg?.tiles.find(x => x.tileId === tileId);
  if (!tile) return;
  EDIT.tileId = tileId;
  const b = h('div', 'ed');
  const field = (label, ctl) => { const r = h('label', 'edf'); r.append(h('span', null, esc(label)), ctl); return r; };
  const input = (v, on, ph) => { const i = h('input', 'edin'); i.value = v ?? ''; if (ph) i.placeholder = ph; i.oninput = () => on(i.value); return i; };
  const sel = (opts, cur, on) => { const s = h('select', 'eds'); opts.forEach(([v, l]) => { const o = h('option', null, esc(l)); o.value = v; if (v === cur) o.selected = true; s.append(o); }); s.onchange = () => on(s.value); return s; };
  const label = field(t('deck.edit.label'), input(tile.label, v => { tile.label = v; }));
  const iconGrid = h('div', 'edicons');
  EDIT_ICONS.forEach(n => { const c = h('button', `ic ${tile.iconRef === n ? 'on' : ''}`, icon(n)); c.title = n; c.onclick = () => { tile.iconRef = n; iconGrid.querySelectorAll('button').forEach(x => x.classList.remove('on')); c.classList.add('on'); }; iconGrid.append(c); });
  const colors = ['', '#5b8cff', '#3fd6e0', '#b26bff', '#37d58a', '#f5b23c', '#ff5a64', '#ffffff'];
  const swatches = h('div', 'edcolors');
  colors.forEach(c => {
    const s = h('button', 'sw' + (((tile.style?.accent || '') === c) ? ' on' : ''));
    s.style.background = c || 'var(--surface2)'; if (!c) s.textContent = '×';
    s.onclick = () => { tile.style = { ...(tile.style || {}), accent: c || null }; swatches.querySelectorAll('.sw').forEach(x => x.classList.remove('on')); s.classList.add('on'); };
    swatches.append(s);
  });
  const actOpts = [['', t('deck.edit.none')], ...(S.profile.actions || []).map(a => [a.actionId, a.name || a.type])];
  const gestureRow = (key, labelKey) => field(t(labelKey), sel(actOpts, tile.bindings?.[key]?.actionId || '', v => {
    tile.bindings = { ...(tile.bindings || {}) };
    if (v) tile.bindings[key] = { actionId: v }; else delete tile.bindings[key];
  }));
  const haptics = ['light', 'short', 'double', 'heavy', 'tick', 'success', 'warning', 'none'];
  const hapName = k => ({ light: 'deck.haptic.light', short: 'deck.haptic.short', double: 'deck.haptic.double', heavy: 'deck.haptic.heavy', tick: 'deck.haptic.tick', success: 'deck.haptic.success', warning: 'deck.haptic.warning', none: 'deck.haptic.none' }[k]);
  const hap = field(t('deck.edit.haptic'), seg(haptics.map(k => [k, t(hapName(k))]), tile.haptic?.pattern || 'light', v => { tile.haptic = { pattern: v, intensity: tile.haptic?.intensity ?? 0.8 }; call('haptic', v, tile.haptic.intensity); }));
  const hapI = Object.assign(h('input', 'edrange'), { type: 'range', min: 0, max: 100, step: 5, value: Math.round((tile.haptic?.intensity ?? 0.8) * 100) });
  hapI.onchange = () => { tile.haptic = { pattern: tile.haptic?.pattern || 'light', intensity: hapI.value / 100 }; call('haptic', tile.haptic?.pattern === 'none' ? 'tick' : (tile.haptic?.pattern || 'tick'), tile.haptic.intensity); };
  const lockSw = sw(!!tile.lock, v => { tile.lock = v ? { mode: 'both', pinHash: '', lockoutSec: 60 } : null; renderLock(); });
  const lockBox = h('div', 'edlock');
  const renderLock = () => {
    lockBox.innerHTML = '';
    if (!tile.lock) return;
    lockBox.append(field(t('deck.edit.lockMode'), seg([['pin', t('deck.lock.modePin')], ['biometric', t('deck.lock.modeBio')], ['both', t('deck.lock.modeBoth')]], tile.lock.mode, v => { tile.lock.mode = v; })),
      field(t('deck.edit.pin'), (() => {
        const b2 = h('button', 'btn sm ghost', esc(tile.lock.pinHash ? t('deck.edit.pinChange') : t('deck.edit.pinSet')));
        b2.onclick = async () => {
          const p1 = await askPin(t('deck.edit.pinSet'), t('deck.edit.pinRule'));
          if (!p1) return;
          const p2 = await askPin(t('deck.edit.pinSet'), t('deck.edit.pinAgain'));
          if (p1 !== p2) { toast(t('deck.edit.pinMismatch'), 'warn'); return; }
          tile.lock.pinHash = await hashPin(p1);
          toast(t('deck.edit.pinSaved')); renderLock();
        };
        return b2;
      })()),
      field(t('deck.edit.lockHint'), input(tile.lock.hint || '', v => { tile.lock.hint = v || null; })));
  };
  renderLock();
  const pad = h('div', 'edpad');
  const move = (dr, dc) => {
    const g = pg.grid, nx = tile.col + dc, ny = tile.row + dr;
    if (nx < 0 || ny < 0 || nx + tile.colSpan > g.columns || ny + tile.rowSpan > g.rows) return;
    const clash = pg.tiles.some(o => o !== tile && o.row < ny + tile.rowSpan && o.row + o.rowSpan > ny && o.col < nx + tile.colSpan && o.col + o.colSpan > nx);
    if (clash) { toast(t('deck.edit.occupied'), 'warn'); return; }
    tile.row = ny; tile.col = nx; buildDeck(); close();
  };
  [['left', 0, -1], ['up', -1, 0], ['down', 1, 0], ['right', 0, 1]].forEach(([k, dr, dc]) => {
    const bt = h('button', 'btn sm ghost', esc(t({ up: 'deck.edit.move.up', left: 'deck.edit.move.left', right: 'deck.edit.move.right', down: 'deck.edit.move.down' }[k]))); bt.onclick = () => move(dr, dc); pad.append(bt);
  });
  const del = h('button', 'btn danger', esc(t('deck.edit.delete')));
  del.onclick = async () => {
    if (!await dialog({ title: t('deck.edit.deleteTitle'), body: t('deck.edit.deleteBody', { label: tile.label || tile.kind }), okText: t('deck.edit.delete'), danger: true })) return;
    pg.tiles = pg.tiles.filter(x => x !== tile); buildDeck(); close();
  };
  b.append(label, field(t('deck.edit.icon'), iconGrid), field(t('deck.edit.accent'), swatches),
    gestureRow('tap', 'deck.edit.tap'), gestureRow('longPress', 'deck.edit.long'), gestureRow('doubleTap', 'deck.edit.double'),
    gestureRow('swipeUp', 'deck.edit.swipeUp'), gestureRow('swipeDown', 'deck.edit.swipeDown'), gestureRow('swipeLeft', 'deck.edit.swipeLeft'), gestureRow('swipeRight', 'deck.edit.swipeRight'),
    hap, field(t('deck.edit.hapticStrength'), hapI), field(t('deck.edit.lock'), lockSw), lockBox, field(t('deck.edit.position'), pad), del);
  if (tile.kind === 'dashboard') {
    const items = h('div', 'eddash');
    const cfg = tile.dashboard?.items?.length ? tile.dashboard : DASH_DEFAULT;
    cfg.items.forEach((it, i) => {
      const rowEl = h('div', 'eddrow', `<span>${esc(it.label || it.sensorId)}</span>`);
      const chip = h('button', 'btn sm ghost', esc(t('deck.edit.remove')));
      chip.onclick = () => { tile.dashboard = { windowSec: cfg.windowSec, countUp: true, items: cfg.items.filter((_, k) => k !== i) }; rowEl.remove(); };
      rowEl.append(chip); items.append(rowEl);
    });
    b.append(field(t('deck.edit.dashboard'), items));
  }
  const close = sheet(`${t('deck.edit.tile')} · ${tile.kind}`, b);
}
function addTile() {
  const pg = pages()[S.page]; if (!pg) return;
  const g = pg.grid;
  let spot = null;
  for (let r = 0; r < g.rows && !spot; r++) for (let c = 0; c < g.columns; c++) {
    if (pg.tiles.some(t2 => t2.row <= r && t2.row + t2.rowSpan > r && t2.col <= c && t2.col + t2.colSpan > c)) continue;
    spot = { r, c }; break;
  }
  if (!spot) { toast(t('deck.edit.full'), 'warn'); return; }
  if (!EDIT.on) enterEdit();
  const pg2 = pages()[S.page];
  const tile = { tileId: 't' + Math.random().toString(16).slice(2, 10), kind: 'action', row: spot.r, col: spot.c, rowSpan: 1, colSpan: 1, label: t('deck.edit.newTile'), iconRef: 'star', style: {}, bindings: {} };
  pg2.tiles.push(tile);
  buildDeck();
  setTimeout(() => editTile(tile.tileId), 80);
}
function addDashboardTile() {
  if (!EDIT.on) enterEdit();
  const pg = pages()[S.page]; if (!pg) return;
  const g = pg.grid;
  const tile = { tileId: 'd' + Math.random().toString(16).slice(2, 10), kind: 'dashboard', row: 0, col: 0, rowSpan: Math.min(2, g.rows), colSpan: Math.min(2, g.columns), label: t('deck.dashboard.title'), iconRef: 'activity', style: {}, bindings: {}, dashboard: JSON.parse(JSON.stringify(DASH_DEFAULT)) };
  let placed = false;
  for (let r = 0; r + tile.rowSpan <= g.rows && !placed; r++) for (let c = 0; c + tile.colSpan <= g.columns; c++) {
    if (pg.tiles.some(o => o.row < r + tile.rowSpan && o.row + o.rowSpan > r && o.col < c + tile.colSpan && o.col + o.colSpan > c)) continue;
    tile.row = r; tile.col = c; placed = true; break;
  }
  if (!placed) { toast(t('deck.edit.full'), 'warn'); return; }
  pg.tiles.push(tile); buildDeck();
}

// ───────────────────────── 6. backup / restore ─────────────────────────
function deckDoc() {
  return { kind: 'traydeck.deck', schemaVersion: 1, appVersion: S.version || '', exportedAt: new Date().toISOString(), device: navigator.userAgent, profile: S.profile };
}
async function exportDeck() {
  if (!S.profile) return;
  const name = `tray-deck-backup-${new Date().toISOString().slice(0, 19).replace(/[:T]/g, '')}.json`;
  const r = await callAsync('backupSave', JSON.stringify(deckDoc()), name);
  if (r?.ok) toast(t('deck.backup.saved', { name: r.name || name })); else toast(t('deck.backup.failed', { error: r?.error || '' }), 'warn');
}
async function importDeck() {
  const r = await callAsync('backupOpen');
  if (r?.cancelled) return;
  if (!r?.ok) { toast(t('deck.backup.openFailed', { error: r?.error || '' }), 'warn'); return; }
  let doc;
  try { doc = JSON.parse(r.text); } catch { toast(t('deck.backup.invalid'), 'warn'); return; }
  if (doc?.kind !== 'traydeck.deck' || !doc.profile || !Array.isArray(doc.profile.pages)) { toast(t('deck.backup.invalid'), 'warn'); return; }
  const tiles = (doc.profile.pages || []).reduce((n, p) => n + (p.tiles?.length || 0), 0);
  if (!await dialog({ title: t('deck.backup.confirmTitle'), body: t('deck.backup.confirmBody', { name: doc.profile.name || r.name || '', pages: doc.profile.pages.length, tiles }), okText: t('deck.backup.restore') })) return;
  const res = await callAsync('deckRestore', doc.profile, doc.profile.name || t('deck.backup.imported'));
  if (res?.ok) { toast(t('deck.backup.restored', { name: doc.profile.name || '' })); if (res.issues?.length) toast(t('deck.backup.missing', { count: res.issues.length }), 'warn'); }
  else toast(t('deck.backup.failed', { error: res?.error || (res?.issues || []).join(', ') }), 'warn');
}

// ───────────────────────── 7. community preset store ─────────────────────────
function openPresets(force = false) {
  const b = h('div', 'pres');
  const list = h('div', 'preslist', `<div class="dim small">${esc(t('deck.presets.loading'))}</div>`);
  b.append(list);
  const close = sheet(t('deck.presets.title'), b);
  const draw = (presets, error) => {
    list.innerHTML = '';
    if (error) list.append(h('div', 'dim small', esc(t('deck.presets.offline', { error }))));
    if (!presets.length) { list.append(h('div', 'dim small', esc(t('deck.presets.empty')))); return; }
    presets.forEach((p, i) => {
      const lang2 = lang;
      const name = p.names?.[lang2] || p.name;
      const desc = p.descriptions?.[lang2] || p.description || '';
      const card = h('div', 'pcard');
      card.style.setProperty('--d', i * 60 + 'ms');
      card.innerHTML = `<div class="pc-h"><b>${esc(name)}</b><span class="pc-cat">${esc(t({ game: 'deck.presets.cat.game', stream: 'deck.presets.cat.stream', coding: 'deck.presets.cat.coding', general: 'deck.presets.cat.general' }[p.category] || 'deck.presets.cat.general'))}</span></div>
        <div class="pc-m">${esc(p.author || t('deck.presets.community'))} · ${esc(t('deck.presets.size', { pages: p.pages || 0 }))}</div>
        ${desc ? `<p class="pc-d">${esc(desc)}</p>` : ''}
        <div class="pc-tags">${(p.tags || []).slice(0, 4).map(x => `<span>${esc(x)}</span>`).join('')}</div>`;
      const go = h('button', 'btn sm primary', esc(t('deck.presets.import')));
      go.onclick = async () => {
        go.disabled = true; go.style.opacity = .5;
        const ok = await dialog({ title: t('deck.presets.importTitle', { name }), body: t('deck.presets.importBody'), okText: t('deck.presets.import') });
        if (!ok) { go.disabled = false; go.style.opacity = 1; return; }
        const r = await callAsync('presetImport', p.id);
        if (r?.ok) {
          toast(t('deck.presets.imported', { name: r.name || name }));
          if (r.warnings?.length) toast(t('deck.presets.warnings', { count: r.warnings.length }), 'warn');
          close(); setTimeout(() => { S.prefs.lastPage = r.profileId; }, 10);
        } else { toast(t('deck.backup.failed', { error: (r?.issues || [r?.error]).filter(Boolean).join(', ') }), 'warn'); go.disabled = false; go.style.opacity = 1; }
      };
      card.append(go); list.append(card);
    });
  };
  callAsync('presetsList', force).then(r => draw(r?.presets || [], r?.error)).catch(() => draw([], 'error'));
}

// ───────────────────────── 8. sound-reactive theme (device microphone) ─────────────────────────
async function setMic(on) {
  if (on) {
    let r = await callAsync('fxMic', true);
    if (r?.error === 'permission') {
      const p = await callAsync('micPermission');
      if (!p?.ok) { toast(t('deck.settings.micHint'), 'warn'); S.prefs.mic = false; call('setPref', 'mic', false); return; }
      r = await callAsync('fxMic', true);
    }
    if (!r?.ok) { toast(t('deck.settings.micHint'), 'warn'); S.prefs.mic = false; call('setPref', 'mic', false); return; }
  } else {
    call('fxMic', false);
  }
  S.prefs.mic = on; call('setPref', 'mic', on);
  toast(on ? t('deck.mic.on') : t('deck.mic.off'));
}

// ───────────────────────── boot ─────────────────────────
// First run: no stored choice and no ?lang override → ask for the language before anything else.
// setLang() stores the choice and reloads, so the whole UI comes up in the picked language.
function firstRunLanguage() {
  const forced = (() => { try { return new URLSearchParams(location.search).get('lang'); } catch { return null; } })();
  if (langChoice() || forced) return false;
  const ov = h('div', 'scrim lang-onboard');
  ov.style.zIndex = '60'; // above the splash (z-index 50): the picker is the very first thing shown
  const box = h('div', 'dialog glass');
  box.innerHTML = `<h3>${t('deck.lang.title')}</h3><p>${t('deck.lang.body')}</p>`;
  const list = h('div');
  list.style.cssText = 'display:grid;gap:10px;margin-top:6px';
  for (const l of ['ko', 'en', 'ja', 'zh-CN']) {
    const b = h('button', 'btn' + (l === lang ? ' primary' : ''), langName(l));
    b.onclick = () => {
      try { localStorage.setItem('tray.deck.lang', l); } catch {}
      try { call('setPref', 'lang', l); } catch {}
      ov.remove();
      if (l === lang) { bootAfterLanguage(); return; }
      setLang(l);
    };
    list.append(b);
  }
  box.append(list); ov.append(box); document.body.append(ov);
  return true;
}

function boot() {
  if (firstRunLanguage()) return; // the reload after a pick starts the app normally
  bootAfterLanguage();
}

function bootAfterLanguage() {
  const init = call('ready');
  S.version = init?.version || '';
  S.bundle = init?.bundle || null;
  S.nativeVersion = S.version;
  if (init?.formFactor === 'phone') { PHONE = true; document.documentElement.classList.add('phone'); }
  if (init) {
    Object.assign(S.prefs, init.prefs || {});
    S.link = init.link || S.link; S.catalog = init.catalog || {}; S.appState = init.appState; S.media = init.media; S.device = init.device || {};
    S.profile = init.profile || null;
  }
  applyMotion();
  // 60 fps budget: the saved choice first, then real measurements decide between quality and eco.
  PERF.mode = S.prefs.perf || S.profile?.settings?.performance || 'auto';
  PERF.level = PERF.mode === 'eco' ? 'eco' : 'hi';
  applyPerf(); startPerfWatch();
  setTimeout(() => {
    $('#splash').classList.add('out'); setTimeout(() => $('#splash').remove(), 700);
    if (S.profile) buildDeck(); else onLink(null);
    maybePatchNotes();
    // The bundle the page was loaded from reports health only after the deck actually painted — that is what makes
    // the OTA switch permanent instead of the next start rolling it back.
    const bv = (() => { try { return new URLSearchParams(location.search).get('bundle') || ''; } catch { return ''; } })();
    if (bv) call('bundleHealthy', bv);
  }, document.documentElement.classList.contains('rm') ? 150 : 1500);
}
boot();
