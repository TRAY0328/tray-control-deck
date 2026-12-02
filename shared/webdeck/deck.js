// TRAY Control Deck — installable web deck (iPhone/iPad "add to home screen", desktop browsers on Linux/macOS).
// It speaks the same deck protocol as the Android app over the engine's HTTPS listener: hello → auth.proof →
// profile.manifest → GET revision → render → action.invoke. Nothing is simulated: a tile only reports success when
// the engine answers action.result.
//
// Difference from the APK that is documented, not hidden: browsers cannot pin a TLS key, so this client relies on
// HTTPS plus the per-device token (pairing is approved on the PC), and it renders the deck pages without the 3D/theme
// runtime. All text comes from the engine's own catalogue (/api/i18n/<lang>).

import { createHandshake, pskFrom, pickSuite, b64u } from './e2ee.js';

const $ = (s, r = document) => r.querySelector(s);
const h = (tag, cls, html) => { const e = document.createElement(tag); if (cls) e.className = cls; if (html != null) e.innerHTML = html; return e; };
const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const sleep = ms => new Promise(r => setTimeout(r, ms));

const STORE = 'tray.web.host';
const LANGS = ['ko', 'en', 'ja', 'zh-CN'];
let LANG = (() => {
  const q = new URLSearchParams(location.search).get('lang');
  const s = (() => { try { return localStorage.getItem('tray.web.lang') || ''; } catch { return ''; } })();
  const n = (navigator.languages?.[0] || navigator.language || 'en').toLowerCase();
  if (LANGS.includes(q)) return q;
  if (LANGS.includes(s)) return s;
  if (n.startsWith('ko')) return 'ko';
  if (n.startsWith('ja')) return 'ja';
  if (n.startsWith('zh')) return 'zh-CN';
  return 'en';
})();
let MSG = {};
const t = (k, p) => {
  let v = MSG[k];
  if (v == null) return k;
  if (p) v = String(v).replace(/\{(\w+)\}/g, (m, key) => p[key] == null ? m : String(p[key]));
  return v;
};

const S = {
  host: load(), deviceId: (() => { try { let d = localStorage.getItem('tray.web.device'); if (!d) { d = 'web-' + crypto.randomUUID().slice(0, 12); localStorage.setItem('tray.web.device', d); } return d; } catch { return 'web-' + Date.now(); } })(),
  profile: null, revision: 0, sessionId: null, httpToken: null, ws: null, seq: 0, page: 0,
  suite: null, hs: null, cipher: null, pendingEncrypted: [], linkMode: 'lan', fingerprint: '', code: '', e2eeSalt: null,
  tele: {}, subs: new Set(), rtt: null, state: 'OFFLINE', runs: {}, assets: new Map(), closedByUs: false,
};

function load() { try { const v = JSON.parse(localStorage.getItem(STORE) || 'null'); return v && v.token ? v : null; } catch { return null; } }
function save(rec) { try { localStorage.setItem(STORE, JSON.stringify(rec)); } catch { } }
function forget() { try { localStorage.removeItem(STORE); } catch { } }

// ───────────────────────── catalogue ─────────────────────────
async function loadCatalogue() {
  try {
    const r = await fetch('/api/i18n/' + encodeURIComponent(LANG), { cache: 'no-cache' });
    if (r.ok) MSG = await r.json();
  } catch { MSG = {}; }
}

// ───────────────────────── pairing ─────────────────────────
function pairScreen(msg) {
  const el = $('#pair'); el.innerHTML = ''; el.classList.remove('hidden');
  const addr = (() => { try { return new URLSearchParams(location.search).get('host') || location.host; } catch { return ''; } })();
  const form = h('div', 'card pair-card');
  form.innerHTML = `<h2>${esc(t('web.pair.title'))}</h2><p class="sub">${esc(t('web.pair.body'))}</p>
    <label>${esc(t('web.pair.address'))}<input id="pAddr" inputmode="url" autocomplete="off" value="${esc(S.host ? `${S.host.address}:${S.host.port}` : addr)}"></label>
    <label>${esc(t('web.pair.code'))}<input id="pCode" inputmode="numeric" autocomplete="one-time-code" placeholder="12345-67890"></label>
    <button id="pGo" class="primary">${esc(t('web.pair.connect'))}</button>
    <p id="pMsg" class="small dim">${esc(msg || '')}</p>
    <p class="small dim">${esc(t('web.pair.actionNote'))}</p>`;
  el.append(form);
  $('#pGo').onclick = async () => {
    const address = $('#pAddr').value.trim();
    const code = $('#pCode').value.replace(/[^0-9A-Za-z]/g, '');
    if (!address || code.length < 8) { $('#pMsg').textContent = t('web.pair.needBoth'); return; }
    $('#pGo').disabled = true;
    try { await pair(address, code); }
    catch (e) { $('#pMsg').textContent = e.message || String(e); }
    finally { $('#pGo').disabled = false; }
  };
  show('pair');
  $('#pAddr').focus?.();
}

async function pair(address, code) {
  // "192.168.0.10:43728", "https://quiet-otter.trycloudflare.com" (tunnel) or a bare host name.
  let host, port = 43728, tls = true;
  const trimmed = address.replace(/^https?:\/\//i, '').replace(/\/.*$/, '');
  if (trimmed.includes(':')) { host = trimmed.split(':')[0]; port = parseInt(trimmed.split(':').pop(), 10) || 443; }
  else { host = trimmed; if (/\.trycloudflare\.com$/i.test(host)) port = 443; }
  const base = port === 443 ? `https://${host}` : `https://${host}:${port}`;
  const claim = await fetch(base + '/v1/pair/claim', {
    method: 'POST', headers: { 'content-type': 'application/json' },
    body: JSON.stringify({ shortCode: code, deviceId: S.deviceId, deviceName: 'Web Deck', model: navigator.userAgent.slice(0, 90) }),
  });
  if (!claim.ok) throw new Error(`${t('web.pair.claimFailed')} (${claim.status})`);
  const c = await claim.json();
  for (let i = 0; i < 150; i++) {
    await sleep(2000);
    const st = await fetch(base + '/v1/pair/status', { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify({ claimId: c.claimId, claimSecret: c.claimSecret }) });
    if (!st.ok) { if (st.status === 429) continue; throw new Error(`${t('web.pair.statusFailed')} (${st.status})`); }
    const s = await st.json();
    if (s.status === 'APPROVED' && s.deviceToken) {
      save({ hostId: s.hostId, name: s.hostName, address: host, port, tls, token: s.deviceToken, e2eeSalt: s.e2eeSalt || null, wol: s.wol || null });
      S.host = load();
      $('#pair').classList.add('hidden');
      startSession();
      return;
    }
    if (s.status === 'DENIED' || s.status === 'EXPIRED') throw new Error(t('web.pair.rejected'));
  }
  throw new Error(t('web.pair.timeout'));
}

// ───────────────────────── protocol ─────────────────────────
function wsUrl(host) {
  const tls = host.tls !== false;
  const scheme = tls ? 'wss' : 'ws';
  const port = host.port && host.port !== 443 ? ':' + host.port : (tls ? '' : ':80');
  return `${scheme}://${host.address}${port}/v1/ws`;
}
function envelope(type, body) {
  return JSON.stringify({ protocolVersion: 1, type, messageId: crypto.randomUUID().replace(/-/g, ''), sessionId: S.sessionId || undefined, seq: ++S.seq, sentAt: new Date().toISOString(), body: body || {} });
}
function sendRaw(type, body) { if (S.ws?.readyState === 1) S.ws.send(envelope(type, body)); }

/** Everything after the handshake leaves inside e2ee.data; the handshake itself is the only clear text. */
async function send(type, body) {
  if (S.ws?.readyState !== 1) return;
  if (!S.cipher) { S.ws.send(envelope(type, body)); return; }
  try {
    const { seq, payload } = await S.cipher.seal(envelope(type, body));
    S.ws.send(JSON.stringify({ protocolVersion: 1, type: 'e2ee.data', messageId: crypto.randomUUID().replace(/-/g, ''), sessionId: S.sessionId || undefined, seq, sentAt: new Date().toISOString(), body: { s: seq, c: b64u.enc(payload) } }));
  } catch (e) { console.warn('seal failed', e); }
}

async function startSession() {
  if (!S.host) { pairScreen(); return; }
  setState('CONNECTING');
  if (!S.suite) { try { S.suite = await pickSuite(); } catch { S.suite = null; } }
  let ws;
  try { ws = new WebSocket(wsUrl(S.host)); }
  catch (e) { setState('OFFLINE', e.message); return; }
  S.ws = ws;
  let heartbeat = null;
  ws.onopen = () => {
    // v2.2.0: a browser deck asks for end-to-end encryption; over the tunnel the engine requires it.
    send('hello', {
      protocolVersions: [1], deviceId: S.deviceId, appVersion: 'web-' + (navigator.userAgent.includes('iPhone') || navigator.userAgent.includes('iPad') ? 'ios' : 'browser'),
      packageId: 'com.tray.controldeck.web', locale: LANG, model: navigator.userAgent.slice(0, 90),
      ...(S.suite ? { e2ee: [S.suite] } : {}),
    });
    heartbeat = setInterval(() => send('ping', { t: Date.now() }), 5000);
  };
  ws.onmessage = async e => { try { await onMessage(JSON.parse(e.data)); } catch (err) { console.warn(err); } };
  ws.onclose = () => {
    clearInterval(heartbeat); S.ws = null; setState('OFFLINE');
    if (!S.closedByUs) setTimeout(startSession, 4000);
  };
  ws.onerror = () => setState('OFFLINE', t('web.state.error'));
}

async function beginE2ee(authOk) {
  try {
    S.psk = await pskFrom(S.host.token, S.e2eeSalt);
    S.hs = await createHandshake({ suite: S.suite, psk: S.psk, hostId: authOk.hostId || S.host.hostId || '', deviceId: S.deviceId });
    sendRaw('e2ee.client', S.hs.offer());
  } catch (e) { console.warn('e2ee start failed', e); setState('OFFLINE', t('web.e2ee.failed')); }
}

async function onMessage(m) {
  if (m.type === 'e2ee.data') {
    if (!S.cipher) { S.pendingEncrypted.push(m); return; }
    const opened = await S.cipher.open(b64u.dec(m.body?.c || ''));
    if (opened.error) { console.warn('e2ee frame rejected', opened.error); setState('OFFLINE', t('web.e2ee.failed')); return; }
    try { m = JSON.parse(opened.text); } catch { return; }
  }
  const b = m.body || {};
  switch (m.type) {
    case 'hello.ok': S.hostName = b.hostName; S.linkMode = b.linkMode || S.linkMode; setState('AUTH'); break;
    case 'auth.challenge': sendRaw('auth.proof', { deviceId: S.deviceId, deviceToken: S.host.token, challenge: b.challenge }); break;
    case 'auth.ok':
      S.sessionId = b.sessionId; S.httpToken = b.httpToken; S.linkMode = b.linkMode || S.linkMode;
      if (b.e2eeSalt) { S.e2eeSalt = b.e2eeSalt; }
      if (S.suite && S.e2eeSalt) await beginE2ee(b);
      else setState('ONLINE');
      break;
    case 'e2ee.server': {
      if (!S.hs) return;
      try { const confirm = await S.hs.accept(b); sendRaw('e2ee.confirm', confirm); }
      catch (e) { setState('OFFLINE', t('web.e2ee.failed')); console.warn(e); }
      break;
    }
    case 'e2ee.ready':
      try {
        S.cipher = await S.hs.finish();
        S.fingerprint = b.fingerprint || S.cipher.fingerprint;
        S.code = b.code || (await S.cipher.confirmationCode());
        S.linkMode = b.linkMode || S.linkMode;
        setState('ONLINE');
        for (const pending of S.pendingEncrypted.splice(0)) await onMessage(pending);
      } catch (e) { setState('OFFLINE', t('web.e2ee.failed')); console.warn(e); }
      break;
    case 'error': setState('OFFLINE', b.code || b.message); if (b.code === 'AUTH_REQUIRED' || b.code === 'DEVICE_REVOKED') { forget(); S.host = null; setTimeout(() => pairScreen(t('web.pair.revoked')), 400); } break;
    case 'profile.manifest': await loadProfile(b); break;
    case 'telemetry.catalog': break;
    case 'telemetry.snapshot': applyTele(b.sensors, true); break;
    case 'telemetry.delta': applyTele(b.samples, false); break;
    case 'action.accepted': setRun(b.tileId, 'RUNNING'); break;
    case 'action.result': {
      const status = b.status === 'SUCCESS' ? 'SUCCESS' : 'FAILED';
      setRun(b.tileId, status, b.message || b.code);
      if (status === 'FAILED') toast(b.message || b.code || t('web.action.failed'), 'bad');
      break;
    }
    case 'pong': if (typeof b.echo === 'number') S.rtt = Date.now() - b.echo; drawTop(); break;
    case 'alert': toast(b.message || '', b.level || 'warn'); break;
  }
}

function setRun(tileId, state, message) { if (!tileId) return; S.runs[tileId] = { state, message, at: Date.now() }; paintTile(tileId); }

async function loadProfile(man) {
  const id = man.profileId || S.profile?.profileId;
  const rev = man.revision;
  if (!id || rev == null) return;
  if (S.profile && S.revision === rev && S.profile.profileId === id) return;
  const r = await fetch(`/v1/profile/${encodeURIComponent(id)}/revision/${rev}`, { headers: { authorization: 'Bearer ' + S.httpToken } });
  if (!r.ok) { toast(`${t('web.sync.failed')} (${r.status})`, 'bad'); return; }
  const text = await r.text();
  const hash = await sha256(text);
  const header = r.headers.get('x-snapshot-sha256');
  if (header && header.toLowerCase() !== hash) { toast(t('web.sync.hashMismatch'), 'bad'); return; }
  S.profile = JSON.parse(text); S.revision = rev;
  renderDeck();
}

async function sha256(text) {
  const buf = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(text));
  return [...new Uint8Array(buf)].map(b => b.toString(16).padStart(2, '0')).join('');
}

// ───────────────────────── rendering ─────────────────────────
const pages = () => (S.profile?.pages || []).slice().sort((a, b) => (a.order ?? 0) - (b.order ?? 0));
const tileById = id => (S.profile?.pages || []).flatMap(p => p.tiles || []).find(t => t.tileId === id);
const actionById = id => (S.profile?.actions || []).find(a => a.actionId === id);

function renderDeck() {
  const el = $('#pages'); el.innerHTML = '';
  const ps = pages();
  S.page = Math.min(S.page, Math.max(0, ps.length - 1));
  ps.forEach((pg, i) => {
    const page = h('div', 'page');
    page.dataset.index = i;
    const grid = h('div', 'grid');
    const cols = pg.grid?.columns || 4, rows = pg.grid?.rows || 3;
    grid.style.gridTemplateColumns = `repeat(${cols}, minmax(0,1fr))`;
    grid.style.gridTemplateRows = `repeat(${rows}, minmax(0,1fr))`;
    (pg.tiles || []).forEach(tile => {
      const te = h('button', 'tile');
      te.dataset.tile = tile.tileId;
      te.style.gridArea = `${(tile.row ?? 0) + 1} / ${(tile.col ?? 0) + 1} / span ${tile.rowSpan || 1} / span ${tile.colSpan || 1}`;
      if (tile.style?.accent) te.style.setProperty('--accent', tile.style.accent);
      te.append(h('span', 'lbl', esc(tile.label || '')));
      te.onclick = () => tap(tile);
      grid.append(te);
    });
    page.append(grid);
    el.append(page);
  });
  goTo(S.page, false);
  show('deck');
  drawTop();
  resubscribe();
}

function paintTile(tileId) {
  const el = document.querySelector(`[data-tile="${CSS.escape(tileId)}"]`);
  if (!el) return;
  const run = S.runs[tileId];
  el.classList.toggle('busy', run?.state === 'RUNNING');
  el.classList.toggle('ok', run?.state === 'SUCCESS' && Date.now() - run.at < 1500);
  el.classList.toggle('bad', run?.state === 'FAILED' && Date.now() - run.at < 2500);
  const tile = tileById(tileId);
  const sensor = tile?.sensor?.sensorIds?.[0];
  const v = sensor ? S.tele[sensor] : null;
  const out = el.querySelector('.val');
  if (v && !out) el.append(h('span', 'val'));
  if (v && el.querySelector('.val')) {
    el.querySelector('.val').textContent = v.s && v.s !== 'OK' ? '—' : (v.t ?? (typeof v.v === 'number' ? String(Math.round(v.v * 10) / 10) : '—'));
  }
  if (run?.message && run.state === 'FAILED') el.title = run.message;
}

function tap(tile) {
  if (!S.profile) return;
  const binding = tile.bindings?.tap;
  if (!binding) { toast(t('web.tile.noAction'), 'warn'); return; }
  const requestId = crypto.randomUUID().replace(/-/g, '');
  setRun(tile.tileId, 'RUNNING');
  send('action.invoke', { requestId, tileId: tile.tileId, gesture: 'tap', profileId: S.profile.profileId, revision: S.revision });
  if (navigator.vibrate) navigator.vibrate(10);
}

function goTo(i, notify = true) {
  const ps = pages(); if (!ps.length) return;
  S.page = (i + ps.length) % ps.length;
  const el = $('#pages'); el.style.transform = `translateX(${-S.page * 100}%)`;
  $('#dots').innerHTML = ps.length > 1 ? ps.map((_, k) => `<i class="${k === S.page ? 'on' : ''}"></i>`).join('') : '';
  if (notify) { send('page.select', { pageId: ps[S.page].pageId, manual: true }); resubscribe(); }
}

function linkLabel() {
  const k = S.linkMode === 'p2p' ? 'p2p' : S.linkMode === 'tunnel' ? 'tunnel' : 'lan';
  return t('deck.link.' + k);
}
function drawTop() {
  const top = $('#top');
  const color = S.state === 'ONLINE' ? 'var(--ok)' : S.state === 'OFFLINE' ? 'var(--bad)' : 'var(--warn)';
  const lock = S.cipher ? `<span class="pill e2ee" title="${esc(t('deck.e2ee.title'))}">🔒 ${esc(linkLabel())}</span>` : '';
  const fp = S.cipher ? `<button class="rtt" id="e2eeInfo">${esc(S.code || '')}</button>` : '';
  top.innerHTML = `<span class="pill"><i style="background:${color}"></i>${esc(S.host?.name || S.hostName || 'PC')} · ${esc(stateLabel())}</span>${lock}${S.rtt != null ? `<span class="rtt">${S.rtt} ms</span>` : ''}${fp}`;
  $('#e2eeInfo')?.addEventListener('click', () => info(t('deck.e2ee.title'), `${t('deck.e2ee.code')}: ${S.code}\n${t('deck.e2ee.fingerprint')}: ${S.fingerprint}\n${t('deck.e2ee.compare')}`));
}
function info(title, msg) { modalText(title, msg); }
function modalText(title, msg) {
  const scrim = h('div', 'scrim');
  const close = () => { scrim.remove(); };
  scrim.append(h('div', 'card pair-card', `<h2>${esc(title)}</h2><p class="sub" style="white-space:pre-wrap">${esc(msg)}</p><button class="primary">${esc(t('web.close') || 'OK')}</button>`));
  scrim.addEventListener('mousedown', e => { if (e.target === scrim) close(); });
  scrim.querySelector('button').onclick = close;
  document.body.append(scrim);
}
function stateLabel() {
  return { ONLINE: t('web.state.online'), OFFLINE: t('web.state.offline'), CONNECTING: t('web.state.connecting'), AUTH: t('web.state.auth') }[S.state] || S.state;
}
function setState(st, detail) { S.state = st; drawTop(); if (detail) toast(detail, st === 'OFFLINE' ? 'bad' : 'warn'); }

function resubscribe() {
  const ps = pages(); const pg = ps[S.page]; if (!pg) return;
  const ids = new Set();
  for (const tile of pg.tiles || []) (tile.sensor?.sensorIds || []).forEach(id => ids.add(id));
  S.subs = ids;
  send('telemetry.subscribe', { sensorIds: [...ids], spectrum: false, fxAudio: false, historySamples: 60 });
}
function applyTele(list, snapshot) {
  const items = Array.isArray(list) ? list : [];
  for (const x of items) {
    const id = x.id ?? x.sensorId;
    if (!id) continue;
    S.tele[id] = { v: x.v ?? null, s: x.s ?? null, t: x.t ?? null, ts: x.ts };
    for (const tile of (pages()[S.page]?.tiles || [])) if (tile.sensor?.sensorIds?.includes(id)) paintTile(tile.tileId);
  }
}

// ───────────────────────── chrome ─────────────────────────
function show(which) {
  for (const id of ['boot', 'pair', 'deck']) $('#' + id).classList.toggle('hidden', id !== which);
}
function toast(msg, kind = '') {
  const el = h('div', 'toast ' + kind, esc(msg));
  $('#toasts').append(el);
  setTimeout(() => el.classList.add('out'), 3200);
  setTimeout(() => el.remove(), 3700);
}

// swipe between pages
let sx = 0, swiping = false;
document.addEventListener('touchstart', e => { if (e.touches.length === 1) { sx = e.touches[0].clientX; swiping = true; } }, { passive: true });
document.addEventListener('touchend', e => {
  if (!swiping) return; swiping = false;
  const dx = (e.changedTouches[0].clientX - sx);
  if (Math.abs(dx) > 60) goTo(S.page + (dx < 0 ? 1 : -1));
}, { passive: true });

// language switch in the URL keeps working without a menu: ?lang=xx
window.addEventListener('online', () => { if (!S.ws) startSession(); });

(async () => {
  await loadCatalogue();
  $('#bootMsg').textContent = t('web.boot');
  if (S.host) { show('deck'); startSession(); }
  else pairScreen();
  if ('serviceWorker' in navigator) {
    try { await navigator.serviceWorker.register('sw.js'); } catch { }
  }
})();
