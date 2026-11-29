// TRAY Control Deck v2.1.0 — nine new surfaces for the player UI.
//
// Everything here degrades instead of breaking: an older APK that receives this bundle through OTA has no
// TrayNative.voiceStart / motionStart / fileBegin, and an older PC engine has no `files.*` / `obs.*` live ops. Each
// probe returns null in that case and the surface says which piece is missing while its local parts keep working
// (cooldowns run on the device clock, the standby clock is local, the share code is decoded by the engine).
//
//  1 voice commands      · 2 air mouse + laser   · 3 file explorer + PC lock · 4 preset market
//  5 standby dashboard   · 6 cooldown deck       · 7 OBS control center      · 8 span/drag grid editor
//  9 charger / battery / screen rules
//
// Motion: transform/opacity only, spring easing, collapsed under reduce-motion.

const CD_KEY = 'tray.deck.v21';

const norm = s => String(s ?? '').normalize('NFKC').toLowerCase().replace(/[\s.,!?~·…"'`’”()\[\]_-]/g, '');

function lev(a, b) {
  if (!a.length || !b.length) return Math.max(a.length, b.length);
  let prev = Array.from({ length: b.length + 1 }, (_, j) => j);
  for (let i = 1; i <= a.length; i++) {
    const cur = [i];
    for (let j = 1; j <= b.length; j++) cur[j] = Math.min(cur[j - 1] + 1, prev[j] + 1, prev[j - 1] + (a[i - 1] === b[j - 1] ? 0 : 1));
    prev = cur;
  }
  return prev[b.length];
}
function score(spoken, phrase) {
  const a = norm(spoken), b = norm(phrase);
  if (!a || !b) return 0;
  if (a === b) return 1;
  if (a.includes(b) || b.includes(a)) return Math.min(a.length, b.length) / Math.max(a.length, b.length) >= 0.5 ? 0.92 : 0.55;
  return 1 - lev(a, b) / Math.max(a.length, b.length);
}

export function createV21(ctx) {
  const { h, esc, icon, t, sheet, dialog, toast, S, call, callAsync, pages, goTo, goToId, fmt, lang, enterEdit, rebuild, editing } = ctx;
  const reduced = () => document.documentElement.classList.contains('rm');
  const now = () => Date.now();
  const N = window.TrayNative;

  const C = load();
  function load() {
    try { return Object.assign({ cooldowns: {}, custom: [], rules: [], voice: {}, standby: {}, grid: {}, pomo: null, market: { mode: 'merge', category: 'all', query: '' } }, JSON.parse(localStorage.getItem(CD_KEY) || '{}')); }
    catch { return { cooldowns: {}, custom: [], rules: [], voice: {}, standby: {}, grid: {}, pomo: null, market: { mode: 'merge', category: 'all', query: '' } }; }
  }
  function save() { try { localStorage.setItem(CD_KEY, JSON.stringify(C)); } catch { } }

  // ── bridge probes ───────────────────────────────────────────────────────────
  const native = {
    voice: () => { const r = call('voiceAvailable'); return !!(r && r.available); },
    motion: () => { const r = call('motionAvailable'); return !!(r && r.available); },
    files: () => !!(r_call('fileBegin') !== undefined),
    notify: () => !!N,
  };
  function r_call(m, ...a) { const r = call(m, ...a); return r === null ? undefined : r; }

  async function live(op, args = {}, timeout) {
    if (!N) return { ok: false, code: 'OFFLINE', message: t('deck.v21.needsApp') };
    try {
      const r = await callAsync('live', op, args);
      return r || { ok: false, code: 'NO_BRIDGE', message: t('deck.v21.needsApp') };
    } catch (e) { return { ok: false, code: 'ERROR', message: String(e && e.message || e) }; }
  }
  const engineMissing = r => !r || r.code === 'INVALID_MESSAGE' || r.code === 'NO_BRIDGE' || r.code === 'OFFLINE';
  function needEngine(r) { if (engineMissing(r)) { toast(t('deck.v21.needsPc'), 'warn'); return true; } return false; }

  // ── shared motion bits ──────────────────────────────────────────────────────
  const spring = 'cubic-bezier(.22,1.2,.36,1)';
  function seg(items, value, onPick, id) {
    const box = h('div', 'v21seg');
    if (id) box.id = id;
    for (const [v, label] of items) {
      const b = h('button', v === value ? 'on' : '', esc(label));
      b.dataset.v = v;
      b.onclick = () => { [...box.children].forEach(x => x.classList.toggle('on', x === b)); onPick(v); };
      box.append(b);
    }
    return box;
  }
  function field(label, el) { const f = h('label', 'v21f'); f.append(h('span', null, esc(label)), el); return f; }
  function ring(pct, cls = '') {
    const c = 2 * Math.PI * 42;
    return `<svg class="v21ring ${cls}" viewBox="0 0 100 100" aria-hidden="true"><circle cx="50" cy="50" r="42" class="bg"/><circle cx="50" cy="50" r="42" class="fg" stroke-dasharray="${c}" stroke-dashoffset="${c * (1 - pct)}"/></svg>`;
  }
  const mmss = s => { s = Math.max(0, Math.ceil(s)); const m = Math.floor(s / 60); return `${m}:${String(s % 60).padStart(2, '0')}`; };

  // ═══════════════════════════ 1. VOICE ═══════════════════════════
  const V = { on: false, continuous: false, got: '', partial: '', state: 'idle', level: 0, last: null, err: null, webRec: null, fallback: false };
  const localVoice = () => (C.voice.list || []);
  function tilt(s, n) { return 0.5 + Math.sin(s) * (n || 0.5); }

  function drawWave(canvas, level, t0) {
    if (!canvas) return;
    const g = canvas.getContext('2d'); if (!g) return;
    const w = canvas.width, hh = canvas.height;
    g.clearRect(0, 0, w, hh);
    const n = 40;
    for (let i = 0; i < n; i++) {
      const k = i / (n - 1);
      const amp = (0.12 + level * 0.8) * (0.35 + 0.65 * Math.abs(Math.sin(k * 9 + t0 / 240 + i)));
      const x = 6 + k * (w - 12);
      const bh = Math.max(2, amp * hh * 0.46);
      g.fillStyle = V.on ? 'rgba(91,140,255,.9)' : 'rgba(150,165,190,.45)';
      const r = 2.2;
      g.beginPath();
      g.roundRect ? g.roundRect(x - 1.6, hh / 2 - bh, 3.2, bh * 2, r) : g.rect(x - 1.6, hh / 2 - bh, 3.2, bh * 2);
      g.fill();
    }
  }

  function startVoice(continuous) {
    V.continuous = !!continuous;
    if (native.voice()) {
      V.fallback = false;
      call('voiceStart', (S.profile?.voice?.language) || (lang === 'ko' ? 'ko-KR' : lang === 'ja' ? 'ja-JP' : lang === 'zh-CN' ? 'zh-CN' : 'en-US'), V.continuous);
      V.on = true; V.err = null;
      return;
    }
    // WebView fallback: SpeechRecognition is available in the browser preview and some WebView builds.
    const SR = window.SpeechRecognition || window.webkitSpeechRecognition;
    if (!SR) { V.err = 'NO_ENGINE'; toast(t('deck.v21.voice.noEngine'), 'warn'); return; }
    V.fallback = true;
    const r = new SR();
    r.lang = (S.profile?.voice?.language) || (lang === 'ko' ? 'ko-KR' : 'en-US');
    r.continuous = V.continuous; r.interimResults = true; r.maxAlternatives = 3;
    r.onresult = e => {
      let text = '', fin = false;
      for (let i = e.resultIndex; i < e.results.length; i++) { text += e.results[i][0].transcript; fin = e.results[i].isFinal; }
      V.partial = text;
      if (fin) { V.got = text; runVoice(text); }
      paintVoice();
    };
    r.onerror = e => { V.err = e.error === 'not-allowed' ? 'PERMISSION' : e.error; V.on = false; paintVoice(); };
    r.onend = () => { if (V.continuous && V.on) { try { r.start(); } catch { V.on = false; } } else V.on = false; paintVoice(); };
    try { r.start(); V.webRec = r; V.on = true; V.err = null; } catch (e) { V.err = 'START_FAILED'; }
  }
  function stopVoice() {
    V.on = false;
    if (V.webRec) { try { V.webRec.onend = null; V.webRec.stop(); } catch { } V.webRec = null; }
    call('voiceStop');
    paintVoice();
  }

  async function runVoice(text) {
    if (!text) return;
    V.got = text;
    V.state = 'matching';
    const r = await live('voice.run', { text, threshold: S.profile?.voice?.threshold ?? 0.75 });
    if (needEngine(r)) {
      const local = bestLocal(text);
      if (local) return execLocal(local);
      V.state = 'idle'; V.err = 'NO_ENGINE'; paintVoice(); return;
    }
    if (r.matched) {
      V.last = { phrase: r.phrase, label: r.label, score: r.score, ok: r.ok, target: r.target, message: r.message };
      V.state = 'done';
      if (S.profile?.voice?.feedback !== false) { call('haptic', 'success', 0.9); beep(true); }
      if (!r.ok && r.message) toast(r.message, 'warn');
      pulseChip(r.label, r.score);
    } else {
      const local = bestLocal(text);
      if (local) return execLocal(local);
      V.last = { phrase: r.text || text, label: t('deck.v21.voice.noMatch'), score: 0, candidates: r.candidates || [] };
      V.state = 'nomatch';
      if (S.profile?.voice?.feedback !== false) call('haptic', 'warning', 0.7);
    }
    paintVoice();
  }
  function bestLocal(text) {
    let best = null;
    for (const c of localVoice()) {
      if (!c.phrase) continue;
      const s = score(text, c.phrase);
      if (s >= 0.75 && (!best || s > best.score)) best = { cmd: c, score: s };
    }
    return best;
  }
  function execLocal(m) {
    const c = m.cmd;
    V.last = { phrase: c.phrase, label: c.label || c.phrase, score: m.score, ok: true, target: c.actionId ? 'action' : 'page' };
    V.state = 'done';
    if (c.actionId) call('invoke', c.actionId, 'tap', false);
    else if (c.pageId) goToId(c.pageId);
    toast(t('deck.v21.voice.ran', { label: V.last.label }));
    call('haptic', 'success', 0.9);
    paintVoice();
  }
  let ac = null;
  function beep(good) {
    try {
      ac = ac || new (window.AudioContext || window.webkitAudioContext)();
      const o = ac.createOscillator(), g = ac.createGain();
      o.type = 'sine'; o.frequency.value = good ? 880 : 320;
      g.gain.setValueAtTime(0.0001, ac.currentTime);
      g.gain.exponentialRampToValueAtTime(0.12, ac.currentTime + 0.01);
      g.gain.exponentialRampToValueAtTime(0.0001, ac.currentTime + 0.16);
      o.connect(g).connect(ac.destination); o.start(); o.stop(ac.currentTime + 0.18);
    } catch { }
  }
  function pulseChip(label, s) {
    const chip = document.getElementById('tMic');
    if (!chip || reduced()) return;
    chip.classList.remove('heard'); void chip.offsetWidth; chip.classList.add('heard');
    chip.title = `${label} ${Math.round((s || 0) * 100)}%`;
  }

  function openVoice() {
    const close = sheet(t('deck.v21.voice.title'), (() => {
      const box = h('div', 'v21voice');
      box.id = 'v21Voice';
      box.innerHTML = `
        <p class="v21hint">${esc(t('deck.v21.voice.hint'))}</p>
        <div class="v21stage">
          <canvas id="v21Wave" width="620" height="96"></canvas>
          <div class="v21heard" id="v21VoiceText">${esc(t('deck.v21.voice.tapToTalk'))}</div>
          <div class="v21chips" id="v21Chips"></div>
        </div>
        <div class="v21row" id="v21VoiceBtns"></div>
        <div class="v21list" id="v21Cmds"></div>
        <div class="v21add">
          <input id="v21NewPhrase" placeholder="${esc(t('deck.v21.voice.phrasePh'))}" maxlength="40">
          <input id="v21NewTarget" placeholder="${esc(t('deck.v21.voice.targetPh'))}" maxlength="60">
          <button class="btn sm" id="v21AddCmd">${esc(t('deck.v21.add'))}</button>
        </div>`;
      return box;
    })());
    const btnRow = box_of('v21VoiceBtns');
    function box_of(id) { return document.getElementById(id); }
    if (btnRow) {
      btnRow.append(
        (() => { const b = h('button', 'btn primary v21ptt', esc(t('deck.v21.voice.hold'))); b.id = 'v21PTT';
          const down = e => { e.preventDefault(); startVoice(false); };
          const up = () => { if (V.on) stopVoice(); };
          b.addEventListener('pointerdown', down); b.addEventListener('pointerup', up); b.addEventListener('pointerleave', up);
          return b; })(),
        seg([['0', t('deck.v21.voice.push')], ['1', t('deck.v21.voice.continuous')]], V.continuous ? '1' : '0', v => {
          V.continuous = v === '1'; C.voice.continuous = V.continuous; save();
          if (V.on && V.continuous) stopVoice();
        }, 'v21Mode'),
        (() => { const b = h('button', 'btn sm ghost', esc(t('deck.v21.voice.listenOnce'))); b.id = 'v21Once'; b.onclick = () => { if (V.on) stopVoice(); else startVoice(false); }; return b; })(),
        (() => { const b = h('button', 'btn sm ghost', esc(t('deck.v21.voice.test'))); b.id = 'v21VoiceTest'; b.onclick = () => runVoice(box_of('v21NewPhrase')?.value || t('deck.v21.voice.sample')); return b; })(),
      );
    }
    if (native.voice()) box_of('v21Mode')?.prepend(h('span', 'v21tag', esc(t('deck.v21.voice.native'))));
    else box_of('v21Mode')?.prepend(h('span', 'v21tag warn', esc(t('deck.v21.voice.web'))));
    box_of('v21AddCmd').onclick = () => {
      const phrase = box_of('v21NewPhrase').value.trim();
      const target = box_of('v21NewTarget').value.trim();
      if (!phrase) return toast(t('deck.v21.voice.needPhrase'), 'warn');
      C.voice.list = C.voice.list || [];
      C.voice.list.push({ phrase, actionId: target || null, label: target || phrase });
      save(); paintCmdList(); toast(t('deck.v21.voice.added'));
    };
    paintVoice(); paintCmdList();
    if (reduced()) drawWave(box_of('v21Wave'), 0.15, 0);
    const tick = () => { if (!document.body.contains(box_of('v21Voice'))) return; V.level = V.on ? 0.35 + Math.random() * 0.55 : 0.12 + Math.sin(now() / 900) * 0.06; drawWave(box_of('v21Wave'), V.level, now()); requestAnimationFrame(tick); };
    if (!reduced()) requestAnimationFrame(tick);
    return close;
  }

  function paintVoice() {
    const box = document.getElementById('v21Voice'); if (!box) return;
    const txt = box.querySelector('#v21VoiceText');
    if (txt) {
      const label = V.got || V.partial;
      txt.textContent = label || (V.on ? t('deck.v21.voice.listening') : t('deck.v21.voice.tapToTalk'));
      txt.classList.toggle('live', V.on);
    }
    const chips = box.querySelector('#v21Chips');
    if (chips && V.last) {
      chips.innerHTML = `<span class="v21chip ${V.last.ok === false ? 'bad' : 'ok'}">${esc(V.last.label)}${V.last.score ? ` <b>${Math.round(V.last.score * 100)}%</b>` : ''}</span>`;
      [...chips.querySelectorAll('.v21chip')].forEach(c => { c.style.animation = reduced() ? '' : 'v21pop .35s ' + spring; });
    }
    const mic = document.getElementById('tMic'); if (mic) mic.classList.toggle('on', V.on);
  }
  function paintCmdList() {
    const list = document.getElementById('v21Cmds'); if (!list) return;
    const engineCmds = (S.profile?.voice?.commands || []).map(c => ({ ...c, local: false }));
    const mine = localVoice().map(c => ({ ...c, local: true }));
    const rows = [...engineCmds, ...mine];
    if (!rows.length) { list.innerHTML = `<p class="v21empty">${esc(t('deck.v21.voice.empty'))}</p>`; return; }
    list.innerHTML = rows.slice(0, 24).map(c => `
      <div class="v21cmd" data-id="${esc(c.id || '')}">
        <span class="ico">${icon('mic')}</span>
        <span class="ph">${esc(c.phrase)}</span>
        <span class="tg">${esc(c.label || c.actionType || c.pageId || c.tileId || t('deck.v21.voice.notLinked'))}</span>
        <span class="tag ${c.local ? 'me' : ''}">${esc(c.local ? t('deck.v21.voice.local') : t('deck.v21.voice.synced'))}</span>
      </div>`).join('');
  }

  // ═══════════════════════════ 2. AIR MOUSE + LASER ═══════════════════════════
  const A = { on: false, sens: Number(C.air?.sens || 1), gyro: 0, rot: null, laser: false, x: 0.5, y: 0.5, sent: 0, last: 0, drag: false, dead: Number(C.air?.dead ?? 0.04) };
  let airEl = null;
  function onMotion(p) {
    if (!A.on || !p) return;
    if (p.kind === 'gyro') {
      const t0 = now();
      const dt = A.last ? Math.min(0.05, (t0 - A.last) / 1000) : 0.016; A.last = t0;
      let gz = p.gz || 0, gy = p.gy || 0, gx = p.gx || 0;
      if (Math.abs(gz) < A.dead) gz = 0;
      if (Math.abs(gy) < A.dead) gy = 0;
      const k = A.sens * 620;
      const dx = Math.round(-gz * dt * k), dy = Math.round(-gx * dt * k);
      if (dx || dy) sendPointer('move', { dx: clampN(dx, -120, 120), dy: clampN(dy, -120, 120) });
      A.gyro = Math.hypot(gz, gx);
      if (A.laser) moveLaser(-gz * dt * 0.55, -gx * dt * 0.55);
      paintAir();
    } else if (p.kind === 'rotation') { A.rot = p; }
  }
  const clampN = (v, a, b) => Math.max(a, Math.min(b, v));
  function sendPointer(kind, extra = {}) {
    if (!S.link.canControl) return;
    A.sent++;
    live('pointer', { kind, ...extra });
  }
  function moveLaser(dx, dy) {
    A.x = clampN(A.x + dx, 0, 1); A.y = clampN(A.y + dy, 0, 1);
    if (now() - (A.lastLaser || 0) < 40) return;
    A.lastLaser = now();
    live('laser.move', { x: A.x, y: A.y });
  }
  function centerLaser() { A.x = 0.5; A.y = 0.5; live('laser.move', { x: 0.5, y: 0.5 }); }

  function toggleLaser(on) {
    A.laser = on === undefined ? !A.laser : !!on;
    if (A.laser) live('laser.on', { x: A.x, y: A.y, size: 22, color: '#ff2b3a' });
    else live('laser.off', {});
    paintAir();
    toast(A.laser ? t('deck.v21.air.laserOn') : t('deck.v21.air.laserOff'));
  }

  function openAirMouse() {
    if (airEl) return;
    const el = h('div', 'v21air');
    el.id = 'v21Air';
    el.innerHTML = `
      <div class="v21airtop">
        <b>${esc(t('deck.v21.air.title'))}</b>
        <span class="sp"></span>
        <span class="pill" id="v21AirState">${esc(t('deck.v21.air.off'))}</span>
        <button class="ibtn" id="v21AirClose" aria-label="${esc(t('common.close'))}">${icon('close')}</button>
      </div>
      <div class="v21pad" id="v21Pad" role="application" aria-label="${esc(t('deck.v21.air.title'))}">
        <div class="v21dot" id="v21Dot"></div>
        <span class="v21padtip">${esc(t('deck.v21.air.padTip'))}</span>
      </div>
      <div class="v21airside">
        <label class="v21f"><span>${esc(t('deck.v21.air.sens'))} <b id="v21SensV">${A.sens.toFixed(2)}×</b></span>
          <input type="range" id="v21Sens" min="0.2" max="3" step="0.05" value="${A.sens}"></label>
        <label class="v21f"><span>${esc(t('deck.v21.air.dead'))}</span>
          <input type="range" id="v21Dead" min="0" max="0.2" step="0.005" value="${A.dead}"></label>
        <div class="v21airbtns">
          <button class="btn sm" id="v21Gyro">${esc(t('deck.v21.air.gyro'))}</button>
          <button class="btn sm ghost" id="v21Center">${esc(t('deck.v21.air.center'))}</button>
          <button class="btn sm ghost" id="v21Laser">${esc(t('deck.v21.air.laser'))}</button>
        </div>
        <div class="v21clicks">
          <button class="v21click" data-b="left">${esc(t('deck.v21.air.left'))}</button>
          <button class="v21click" data-b="right">${esc(t('deck.v21.air.right'))}</button>
        </div>
        <div class="v21scroll"><button data-s="1">▲</button><button data-s="-1">▼</button></div>
        <p class="v21hint" id="v21AirHint"></p>
      </div>`;
    document.body.append(el);
    setOverlayHack(1);
    const close = () => { stopAir(); el.classList.add('out'); setTimeout(() => el.remove(), 260); airEl = null; setOverlayHack(-1); };
    el.querySelector('#v21AirClose').onclick = close;
    const pad = el.querySelector('#v21Pad');
    let last = null, moved = 0;
    pad.addEventListener('pointerdown', e => { last = { x: e.clientX, y: e.clientY }; moved = 0; pad.setPointerCapture(e.pointerId); pad.classList.add('press'); });
    pad.addEventListener('pointermove', e => {
      if (!last) return;
      const dx = (e.clientX - last.x) * 1.6, dy = (e.clientY - last.y) * 1.6;
      last = { x: e.clientX, y: e.clientY }; moved += Math.abs(dx) + Math.abs(dy);
      if (dx || dy) sendPointer('move', { dx: Math.round(dx), dy: Math.round(dy) });
      paintAir();
    });
    const up = e => { if (!last) return; pad.classList.remove('press'); last = null; if (moved < 12) sendPointer('click'); paintAir(); };
    pad.addEventListener('pointerup', up); pad.addEventListener('pointercancel', () => { last = null; pad.classList.remove('press'); });
    el.querySelectorAll('.v21click').forEach(b => b.onclick = () => { sendPointer(b.dataset.b === 'right' ? 'rightClick' : 'click'); pulse(b); });
    el.querySelectorAll('.v21scroll button').forEach(b => b.onclick = () => sendPointer('scroll', { dy: Number(b.dataset.s) * 120 }));
    el.querySelector('#v21Sens').oninput = e => { A.sens = Number(e.target.value); el.querySelector('#v21SensV').textContent = A.sens.toFixed(2) + '×'; C.air = { sens: A.sens, dead: A.dead }; save(); };
    el.querySelector('#v21Dead').oninput = e => { A.dead = Number(e.target.value); C.air = { sens: A.sens, dead: A.dead }; save(); };
    el.querySelector('#v21Gyro').onclick = () => toggleGyro();
    el.querySelector('#v21Center').onclick = () => { A.rot = null; centerLaser(); toast(t('deck.v21.air.centered')); };
    el.querySelector('#v21Laser').onclick = () => toggleLaser();
    const hint = el.querySelector('#v21AirHint');
    hint.textContent = native.motion() ? t('deck.v21.air.nativeHint') : t('deck.v21.air.webHint');
    airEl = el;
    paintAir();
  }

  function toggleGyro() {
    if (A.on) { A.on = false; call('motionStop'); window.removeEventListener('devicemotion', deviceMotionHandler); paintAir(); return; }
    A.on = true;
    if (native.motion()) call('motionStart');
    else { window.addEventListener('devicemotion', deviceMotionHandler); }
    paintAir();
    toast(t('deck.v21.air.gyroOn'));
  }
  function deviceMotionHandler(e) {
    const r = e.rotationRate; if (!r) return;
    onMotion({ kind: 'gyro', gx: (r.beta || 0) * Math.PI / 180, gy: (r.gamma || 0) * Math.PI / 180, gz: (r.alpha || 0) * Math.PI / 180 });
  }
  function stopAir() {
    A.on = false; call('motionStop');
    window.removeEventListener('devicemotion', deviceMotionHandler);
    if (A.laser) live('laser.off', {});
    A.laser = false;
  }
  function paintAir() {
    if (!airEl) return;
    const st = airEl.querySelector('#v21AirState');
    if (st) { st.textContent = A.on ? t('deck.v21.air.moving', { n: A.sent }) : t('deck.v21.air.off'); st.classList.toggle('on', A.on); }
    const dot = airEl.querySelector('#v21Dot');
    if (dot) { dot.style.opacity = A.on ? String(0.55 + Math.min(0.45, A.gyro)) : '0.2'; dot.style.transform = `translate(${(A.x - 0.5) * 60}px, ${(A.y - 0.5) * 40}px)`; }
    const lz = airEl.querySelector('#v21Laser');
    if (lz) lz.classList.toggle('on', A.laser);
    const g = airEl.querySelector('#v21Gyro');
    if (g) { g.classList.toggle('on', A.on); g.textContent = A.on ? t('deck.v21.air.gyroStop') : t('deck.v21.air.gyro'); }
  }
  function pulse(el) { if (!el || reduced()) return; el.classList.remove('v21pulse'); void el.offsetWidth; el.classList.add('v21pulse'); }

  // ═══════════════════════════ 3. FILE EXPLORER + PC LOCK ═══════════════════════════
  const F = { path: null, roots: [], entries: [], crumb: [], total: 0, busy: false, locked: null };
  function openFiles() {
    const box = h('div', 'v21files');
    box.id = 'v21Files';
    box.innerHTML = `
      <div class="v21fhead">
        <div class="v21crumb" id="v21Crumb"></div>
        <button class="btn sm danger" id="v21Lock">${esc(t('deck.v21.files.lock'))}</button>
      </div>
      <div class="v21roots" id="v21Roots"></div>
      <div class="v21flist" id="v21List"><p class="v21empty">${esc(t('deck.v21.loading'))}</p></div>
      <div class="v21ffoot"><span id="v21FStat"></span><span class="sp"></span><button class="btn sm ghost" id="v21FUp">${esc(t('deck.v21.files.up'))}</button></div>`;
    const close = sheet(t('deck.v21.files.title'), box);
    box.querySelector('#v21Lock').onclick = async () => {
      const ok = await dialog({ title: t('deck.v21.files.lockTitle'), body: t('deck.v21.files.lockBody'), okText: t('deck.v21.files.lock'), danger: true, icon: 'power' });
      if (!ok) return;
      const r = await live('pc.lock', {});
      if (needEngine(r)) return;
      toast(r.ok ? t('deck.v21.files.locked') : (r.message || t('deck.v21.failed')), r.ok ? '' : 'warn');
    };
    box.querySelector('#v21FUp').onclick = () => { const p = F.crumb.length > 1 ? F.crumb[F.crumb.length - 2].path : null; if (p) loadDir(p); };
    loadRoots();
    return close;
  }
  async function loadRoots() {
    const r = await live('files.roots', {});
    if (needEngine(r) || !r.ok) { paintFilesError(r); return; }
    F.roots = r.roots || [];
    const roots = document.getElementById('v21Roots');
    if (roots) {
      roots.innerHTML = '';
      for (const x of F.roots.slice(0, 8)) {
        const b = h('button', 'v21root', `${icon(x.kind === 'drive' ? 'chip' : 'folder')}<span>${esc(x.name)}</span>`);
        b.onclick = () => loadDir(x.path);
        roots.append(b);
      }
    }
    const home = F.roots.find(x => x.id === 'home') || F.roots[0];
    if (home) loadDir(home.path);
  }
  async function loadDir(path) {
    F.busy = true;
    const r = await live('files.list', { path, limit: 120 });
    F.busy = false;
    if (needEngine(r)) { paintFilesError(r); return; }
    if (!r.ok) { toast(r.message || t('deck.v21.failed'), 'warn'); paintFilesError(r); return; }
    F.path = r.path; F.entries = r.entries || []; F.crumb = r.breadcrumb || []; F.total = r.total || F.entries.length;
    paintFiles();
  }
  function paintFilesError(r) {
    const list = document.getElementById('v21List');
    if (list) list.innerHTML = `<p class="v21empty warn">${esc((r && r.message) || t('deck.v21.files.unavailable'))}</p>`;
  }
  function paintFiles() {
    const crumb = document.getElementById('v21Crumb');
    if (crumb) crumb.innerHTML = F.crumb.map((c, i) => `<button data-i="${i}" class="${i === F.crumb.length - 1 ? 'on' : ''}">${esc(c.name)}</button>`).join('<span class="sep">/</span>');
    crumb?.querySelectorAll('button').forEach(b => b.onclick = () => loadDir(F.crumb[Number(b.dataset.i)].path));
    const list = document.getElementById('v21List');
    if (!list) return;
    if (!F.entries.length) { list.innerHTML = `<p class="v21empty">${esc(t('deck.v21.files.empty'))}</p>`; }
    else {
      list.innerHTML = F.entries.map((e, i) => `
        <div class="v21file" data-i="${i}" role="button" tabindex="0">
          <span class="ic">${icon(e.dir ? 'folder' : fileIcon(e.ext))}</span>
          <span class="nm">${esc(e.name)}</span>
          <span class="mt">${e.dir ? '' : sizeOf(e.size)}</span>
          <span class="dt">${e.modified ? new Date(e.modified).toLocaleDateString() : ''}</span>
        </div>`).join('');
      list.querySelectorAll('.v21file').forEach(row => {
        const e = F.entries[Number(row.dataset.i)];
        row.onclick = () => {
          if (e.dir) return loadDir(e.path);
          const ok = dialog({ title: e.name, body: t('deck.v21.files.openBody', { size: sizeOf(e.size) }), okText: t('deck.v21.files.open'), cancelText: t('deck.v21.files.save') });
          ok.then(v => v ? openOnPc(e) : saveToPhone(e));
        };
      });
    }
    const st = document.getElementById('v21FStat');
    if (st) st.textContent = t('deck.v21.files.count', { n: F.total });
    const up = document.getElementById('v21FUp');
    if (up) up.disabled = F.crumb.length < 2;
    const wrap = document.getElementById('v21List');
    if (wrap && !reduced()) { wrap.classList.remove('v21in'); void wrap.offsetWidth; wrap.classList.add('v21in'); }
  }
  function fileIcon(ext) {
    if (!ext) return 'file';
    if (['png', 'jpg', 'jpeg', 'gif', 'webp', 'bmp'].includes(ext)) return 'image';
    if (['mp4', 'mkv', 'mov', 'avi', 'webm'].includes(ext)) return 'video';
    if (['mp3', 'wav', 'flac', 'm4a'].includes(ext)) return 'music';
    if (['zip', 'rar', '7z', 'tar', 'gz'].includes(ext)) return 'archive';
    if (['doc', 'docx', 'txt', 'md', 'pdf'].includes(ext)) return 'note';
    if (['cs', 'js', 'py', 'kt', 'json', 'ts', 'html', 'css'].includes(ext)) return 'code';
    return 'file';
  }
  const sizeOf = n => n == null ? '' : n >= 2 ** 30 ? (n / 2 ** 30).toFixed(1) + ' GB' : n >= 2 ** 20 ? (n / 2 ** 20).toFixed(0) + ' MB' : n >= 1024 ? (n / 1024).toFixed(0) + ' KB' : n + ' B';
  async function openOnPc(e) {
    const r = await live('files.open', { path: e.path });
    if (needEngine(r)) return;
    toast(r.ok ? t('deck.v21.files.opened', { name: e.name }) : (r.message || t('deck.v21.failed')), r.ok ? '' : 'warn');
  }
  async function saveToPhone(e) {
    if (!native.files()) { toast(t('deck.v21.needsApp'), 'warn'); return; }
    if (e.size > 24 * 1024 * 1024) { toast(t('deck.v21.files.tooBig'), 'warn'); return; }
    const beg = call('fileBegin', e.name, e.size);
    if (!beg || !beg.ok) { toast(t('deck.v21.needsApp'), 'warn'); return; }
    let offset = 0, guard = 0;
    const bar = toast(t('deck.v21.files.saving', { percent: 0 }), '');
    while (offset < e.size && guard++ < 400) {
      const r = await live('files.download', { path: e.path, offset, max: 96 * 1024 });
      if (!r.ok || !r.base64) { call('fileCancel', beg.id); toast(r.message || t('deck.v21.failed'), 'warn'); return; }
      const ok = call('fileChunk', beg.id, r.base64);
      if (!ok || !ok.ok) { call('fileCancel', beg.id); toast(t('deck.v21.failed'), 'warn'); return; }
      offset = r.offset + r.bytes;
      bar.textContent = t('deck.v21.files.saving', { percent: Math.round(offset / Math.max(1, e.size) * 100) });
    }
    const fin = call('fileFinish', beg.id);
    if (fin && fin.ok) toast(t('deck.v21.files.saved', { name: e.name }));
    else toast((fin && fin.error) || t('deck.v21.failed'), 'warn');
  }

  // ═══════════════════════════ 4. PRESET MARKET ═══════════════════════════
  const M = { list: [], cat: C.market.category || 'all', q: C.market.query || '', mode: C.market.mode || 'merge', busy: false };
  function openMarket() {
    const box = h('div', 'v21market');
    box.id = 'v21Market';
    box.innerHTML = `
      <div class="v21mrow">
        <input id="v21Search" placeholder="${esc(t('deck.v21.mk.searchPh'))}" value="${esc(M.q)}" maxlength="60">
        <button class="btn sm" id="v21MkRefresh">${esc(t('deck.v21.refresh'))}</button>
      </div>
      <div class="v21cats" id="v21Cats"></div>
      <div class="v21cards" id="v21Cards"><p class="v21empty">${esc(t('deck.v21.loading'))}</p></div>
      <div class="v21share">
        <div class="v21srow" id="v21ModeRow"><b>${esc(t('deck.v21.mk.share'))}</b><span class="sp"></span></div>
        <div class="v21srow">
          <button class="btn sm ghost" id="v21Export">${esc(t('deck.v21.mk.export'))}</button>
          <input id="v21Code" placeholder="${esc(t('deck.v21.mk.codePh'))}" maxlength="2000">
          <button class="btn sm" id="v21ImportCode">${esc(t('deck.v21.mk.importCode'))}</button>
        </div>
        <div class="v21qr" id="v21Qr"></div>
      </div>`;
    const close = sheet(t('deck.v21.mk.title'), box);
    box.querySelector('#v21ModeRow').append(seg([['merge', t('deck.v21.mk.merge')], ['overwrite', t('deck.v21.mk.overwrite')]], M.mode, v => { M.mode = v; C.market.mode = v; save(); }, 'v21ModeSel'));
    const cats = [['all', t('deck.v21.mk.cat.all')], ['game', t('deck.v21.mk.cat.game')], ['stream', t('deck.v21.mk.cat.stream')], ['video', t('deck.v21.mk.cat.video')],
      ['coding', t('deck.v21.mk.cat.coding')], ['present', t('deck.v21.mk.cat.present')], ['study', t('deck.v21.mk.cat.study')], ['music', t('deck.v21.mk.cat.music')], ['home', t('deck.v21.mk.cat.home')]];
    const catBox = box.querySelector('#v21Cats');
    for (const [k, label] of cats) {
      const b = h('button', 'v21cat' + (k === M.cat ? ' on' : ''), esc(label));
      b.dataset.k = k; b.onclick = () => { M.cat = k; C.market.category = k; save(); catBox.querySelectorAll('.v21cat').forEach(x => x.classList.toggle('on', x === b)); loadMarket(); };
      catBox.append(b);
    }
    box.querySelector('#v21Search').oninput = e => { M.q = e.target.value; C.market.query = M.q; save(); clearTimeout(M._t); M._t = setTimeout(loadMarket, 220); };
    box.querySelector('#v21MkRefresh').onclick = () => loadMarket();
    box.querySelector('#v21Export').onclick = async () => {
      const r = await live('preset.share', {});
      if (needEngine(r)) return;
      if (!r.ok) return toast(r.message || t('deck.v21.failed'), 'warn');
      box.querySelector('#v21Code').value = r.code;
      try { await navigator.clipboard.writeText(r.code); } catch { }
      const qr = box.querySelector('#v21Qr');
      qr.innerHTML = r.qr ? `<img id="v21QrImg" alt="QR" src="${r.qr}"><span>${esc(t('deck.v21.mk.scan'))}</span>` : '';
      toast(t('deck.v21.mk.copied', { n: r.chars }));
    };
    box.querySelector('#v21ImportCode').onclick = async () => {
      const code = box.querySelector('#v21Code').value.trim();
      if (!code) return;
      const d = await live('preset.decode', { code });
      if (needEngine(d)) return;
      if (!d.ok) return toast(d.message || t('deck.v21.failed'), 'warn');
      const ok = await dialog({ title: d.name, body: t('deck.v21.mk.importBody', { pages: d.pages, tiles: d.tiles }), okText: t('deck.v21.mk.apply') });
      if (!ok) return;
      applyDeck({ code, mode: M.mode, name: d.name });
    };
    loadMarket();
    return close;
  }
  async function loadMarket() {
    const r = await live('preset.market', { category: M.cat, query: M.q });
    const cards = document.getElementById('v21Cards'); if (!cards) return;
    if (needEngine(r) || !r.ok) { cards.innerHTML = `<p class="v21empty warn">${esc((r && r.message) || t('deck.v21.needsPc'))}</p>`; return; }
    M.list = r.presets || [];
    if (!M.list.length) { cards.innerHTML = `<p class="v21empty">${esc(t('deck.v21.mk.empty'))}</p>`; return; }
    cards.innerHTML = M.list.map((p, i) => `
      <button class="v21card" data-i="${i}">
        <span class="v21prev">${miniPreview(p.preview)}</span>
        <span class="nm">${esc(p.name)}</span>
        <span class="ds">${esc(p.description || '')}</span>
        <span class="mt"><b>${p.pages}</b> ${esc(t('deck.v21.mk.pages'))} · <b>${p.tiles}</b> ${esc(t('deck.v21.mk.tiles'))}</span>
      </button>`).join('');
    cards.querySelectorAll('.v21card').forEach(c => c.onclick = () => confirmApply(M.list[Number(c.dataset.i)]));
  }
  function miniPreview(p) {
    if (!p) return '';
    const cells = (p.tiles || []).slice(0, 24).map(t0 =>
      `<i style="grid-row:${t0.r + 1}/span ${t0.rs || 1};grid-column:${t0.c + 1}/span ${t0.cs || 1};${t0.accent ? `--a:${esc(t0.accent)}` : ''}"></i>`).join('');
    return `<span class="v21pg" style="grid-template-columns:repeat(${p.columns || 5},1fr);grid-template-rows:repeat(${Math.min(3, p.rows || 3)},1fr);--ac:${esc(p.accent || '#5b8cff')}">${cells}</span>`;
  }
  async function confirmApply(p) {
    const ok = await dialog({
      title: p.name, body: t('deck.v21.mk.applyBody', { pages: p.pages, tiles: p.tiles, mode: M.mode === 'overwrite' ? t('deck.v21.mk.overwrite') : t('deck.v21.mk.merge') }),
      okText: t('deck.v21.mk.apply'), danger: M.mode === 'overwrite',
    });
    if (ok) applyDeck({ id: p.id, mode: M.mode, name: p.name });
  }
  async function applyDeck(payload) {
    const r = await live('preset.apply', { ...payload, mode: payload.mode || M.mode });
    if (needEngine(r)) return;
    if (!r.ok) return toast((r.issues && r.issues[0]) || r.message || t('deck.v21.failed'), 'warn');
    toast(t('deck.v21.mk.applied', { name: payload.name || '', pages: r.pages }));
    setTimeout(() => { if (document.body.contains(document.getElementById('v21Market'))) document.getElementById('v21Market')?.closest('.sheet')?._close?.(); try { call('retry'); } catch { } }, 600);
  }

  // ═══════════════════════════ 5. STANDBY ═══════════════════════════
  const SB = { on: false, raf: 0, shift: 0, stats: null, pomo: C.pomo || { running: false, mode: 'focus', left: 1500, at: 0, round: 1 } };
  function standbyCfg() { return Object.assign({ style: 'flip', seconds: true, date: true, weather: true, media: true, gauge: true, focusSec: 1500, breakSec: 300, rounds: 4, shift: 3, dim: 0.25 }, S.profile?.standby || {}, C.standby || {}); }
  function openStandby() {
    if (SB.on) return;
    const cfg = standbyCfg();
    const el = h('div', 'v21standby' + (reduced() ? ' rm' : ''));
    el.id = 'v21Standby';
    el.style.setProperty('--dim', String(cfg.dim));
    el.innerHTML = `
      <div class="v21sbwrap" id="v21SbWrap">
        <div class="v21sbtop">
          <span class="pill" id="v21SbDate"></span><span class="sp"></span>
          <button class="ibtn" id="v21SbClose" aria-label="${esc(t('common.close'))}">${icon('close')}</button>
        </div>
        <div class="v21clock ${esc(cfg.style)}" id="v21Clock">
          <span class="hh" id="v21HH">--</span><span class="colon">:</span><span class="mm" id="v21MM">--</span><span class="ss" id="v21SS">--</span>
        </div>
        <div class="v21sbsub" id="v21SbSub"></div>
        <div class="v21sbgrid">
          <div class="v21panel v21pomo" id="v21Pomo">
            <div class="v21ptop"><b id="v21PomoLabel"></b><span class="sp"></span><span class="tag" id="v21PomoRound"></span></div>
            <div class="v21pclock" id="v21PomoClock">25:00</div>
            <div class="v21pbar"><i id="v21PomoBar"></i></div>
            <div class="v21prow">
              <button class="btn sm primary" id="v21PomoGo">${esc(t('deck.v21.sb.start'))}</button>
              <button class="btn sm ghost" id="v21PomoReset">${esc(t('deck.v21.sb.reset'))}</button>
              <button class="btn sm ghost" id="v21PomoSkip">${esc(t('deck.v21.sb.skip'))}</button>
            </div>
          </div>
          <div class="v21panel v21gauge" id="v21Gauge">
            <div class="v21ptop"><b>${esc(t('deck.v21.sb.pc'))}</b><span class="sp"></span><span class="tag" id="v21PcName"></span></div>
            <div class="v21g"><span>CPU</span><div class="bar"><i id="v21Cpu"></i></div><b id="v21CpuV">—</b></div>
            <div class="v21g"><span>RAM</span><div class="bar"><i id="v21Ram"></i></div><b id="v21RamV">—</b></div>
            <div class="v21media" id="v21Media"></div>
          </div>
        </div>
        <div class="v21sbfoot">
          <div class="v21ticker" id="v21Ticker"></div>
          <span class="sp"></span>
          <button class="ibtn" id="v21SbSettings" aria-label="${esc(t('deck.top.settings'))}">${icon('settings')}</button>
        </div>
      </div>`;
    document.body.append(el);
    setOverlayHack(1);
    call('reportAmbient', 'enter');
    SB.on = true;
    el.querySelector('#v21SbClose').onclick = () => closeStandby();
    el.querySelector('#v21SbSettings').onclick = () => openStandbySettings();
    el.querySelector('#v21PomoGo').onclick = () => togglePomo();
    el.querySelector('#v21PomoReset').onclick = () => { SB.pomo = { running: false, mode: 'focus', left: cfg.focusSec, at: 0, round: 1 }; persistPomo(); paintStandby(); };
    el.querySelector('#v21PomoSkip').onclick = () => nextPomo(true);
    SB.timer = setInterval(() => paintStandby(), 500);
    SB.statsTimer = setInterval(fetchStandbyStats, 5000);
    fetchStandbyStats();
    paintStandby();
  }
  function closeStandby() {
    const el = document.getElementById('v21Standby'); if (!el) return;
    SB.on = false; clearInterval(SB.timer); clearInterval(SB.statsTimer);
    call('reportAmbient', 'exit'); setOverlayHack(-1);
    el.classList.add('out'); setTimeout(() => el.remove(), 300);
  }
  function pomoLeft() {
    const p = SB.pomo, cfg = standbyCfg();
    if (!p.running) return Math.max(0, p.left);
    return Math.max(0, (p.left * 1000 - (now() - p.at)) / 1000);
  }
  function togglePomo() {
    const cfg = standbyCfg(), p = SB.pomo;
    if (p.running) { p.left = pomoLeft(); p.running = false; }
    else { if (!p.left) p.left = p.mode === 'break' ? cfg.breakSec : cfg.focusSec; p.at = now(); p.running = true; }
    persistPomo(); paintStandby();
  }
  function nextPomo(skipped) {
    const cfg = standbyCfg(), p = SB.pomo;
    if (p.mode === 'focus') { p.mode = 'break'; p.left = cfg.breakSec; if (!skipped) notifyDone(t('deck.v21.sb.focusDone')); }
    else { p.mode = 'focus'; p.left = cfg.focusSec; p.round = (p.round || 1) + 1; if (!skipped) notifyDone(t('deck.v21.sb.breakDone')); }
    p.at = now(); p.running = true;
    persistPomo(); paintStandby();
  }
  function persistPomo() { C.pomo = { ...SB.pomo, left: pomoLeft() }; save(); }
  function notifyDone(msg) {
    call('notify', t('deck.v21.sb.title'), msg, 'pomo');
    live('pc.notify', { title: t('deck.v21.sb.title'), body: msg });
    call('haptic', 'success', 1);
    try { beep(true); } catch { }
  }
  function paintStandby() {
    const el = document.getElementById('v21Standby'); if (!el) return;
    const d = new Date(), cfg = standbyCfg();
    const pad = n => String(n).padStart(2, '0');
    el.querySelector('#v21HH').textContent = pad(d.getHours());
    el.querySelector('#v21MM').textContent = pad(d.getMinutes());
    const ss = el.querySelector('#v21SS'); ss.textContent = cfg.seconds ? pad(d.getSeconds()) : '';
    el.querySelector('#v21SbDate').textContent = d.toLocaleDateString(undefined, { weekday: 'long', month: 'long', day: 'numeric' });
    const left = pomoLeft();
    if (SB.pomo.running && left <= 0) nextPomo(false);
    const total = SB.pomo.mode === 'break' ? cfg.breakSec : cfg.focusSec;
    el.querySelector('#v21PomoLabel').textContent = SB.pomo.mode === 'break' ? t('deck.v21.sb.break') : t('deck.v21.sb.focus');
    el.querySelector('#v21PomoClock').textContent = mmss(pomoLeft());
    el.querySelector('#v21PomoBar').style.width = (100 * (1 - pomoLeft() / Math.max(1, total))) + '%';
    el.querySelector('#v21PomoRound').textContent = t('deck.v21.sb.round', { n: Math.min(SB.pomo.round || 1, cfg.rounds), total: cfg.rounds });
    el.querySelector('#v21PomoGo').textContent = SB.pomo.running ? t('deck.v21.sb.pause') : t('deck.v21.sb.start');
    // OLED pixel shift: the whole layout moves a few pixels every minute so a static clock cannot burn in.
    if (cfg.shift > 0 && !reduced()) {
      const minute = Math.floor((d.getHours() * 60 + d.getMinutes()) / 2);
      if (minute !== SB.shift) { SB.shift = minute; const k = cfg.shift; const wrap = el.querySelector('#v21SbWrap');
        wrap.style.setProperty('--sx', ((minute * 7) % (2 * k + 1)) - k + 'px'); wrap.style.setProperty('--sy', ((minute * 3) % (2 * k + 1)) - k + 'px'); }
    }
  }
  async function fetchStandbyStats() {
    const r = await live('standby.stats', {});
    if (!r.ok) return;
    SB.stats = r;
    const el = document.getElementById('v21Standby'); if (!el) return;
    const cpu = r.cpu, ram = r.ram;
    const set = (id, v, unit = '%') => { const n = el.querySelector('#' + id); if (n) n.textContent = v == null ? '—' : Math.round(v) + unit; };
    el.querySelector('#v21Cpu').style.width = (cpu == null ? 0 : Math.min(100, cpu)) + '%';
    el.querySelector('#v21Ram').style.width = (ram == null ? 0 : Math.min(100, ram)) + '%';
    set('v21CpuV', cpu); set('v21RamV', ram);
    el.querySelector('#v21PcName').textContent = r.host || 'PC';
    const m = el.querySelector('#v21Media');
    if (m) m.innerHTML = r.media && r.media.title ? `<span class="ico">${icon('music')}</span><span class="tt">${esc(r.media.title)}</span><span class="ta">${esc(r.media.artist || '')}</span>` : `<span class="v21empty">${esc(t('deck.nothingIsPlaying'))}</span>`;
    const tick = el.querySelector('#v21Ticker');
    if (tick && r.foreground) tick.textContent = `${r.foreground.process || ''} — ${r.foreground.title || ''}`;
  }
  function openStandbySettings() {
    const cfg = standbyCfg();
    const box = h('div', 'v21sbset'); box.id = 'v21SbSet';
    box.innerHTML = `
      <div class="v21f"><span>${esc(t('deck.v21.sb.style'))}</span><div id="v21StyleSel"></div></div>
      <div class="v21f"><span>${esc(t('deck.v21.sb.focusMin'))}</span><input type="number" id="v21FocusMin" min="1" max="120" value="${Math.round(cfg.focusSec / 60)}"></div>
      <div class="v21f"><span>${esc(t('deck.v21.sb.breakMin'))}</span><input type="number" id="v21BreakMin" min="1" max="60" value="${Math.round(cfg.breakSec / 60)}"></div>
      <div class="v21f"><span>${esc(t('deck.v21.sb.shift'))}</span><input type="range" id="v21Shift" min="0" max="8" step="1" value="${cfg.shift}"></div>
      <div class="v21f"><span>${esc(t('deck.v21.sb.dim'))}</span><input type="range" id="v21Dim" min="0" max="0.7" step="0.05" value="${cfg.dim}"></div>`;
    const close = sheet(t('deck.v21.sb.settings'), box);
    box.querySelector('#v21StyleSel').append(seg([['flip', t('deck.v21.sb.flip')], ['modern', t('deck.v21.sb.modern')], ['minimal', t('deck.v21.sb.minimal')]], cfg.style, v => {
      C.standby = { ...(C.standby || {}), style: v }; save();
      const c = document.getElementById('v21Clock'); if (c) c.className = 'v21clock ' + v;
    }));
    const apply = () => {
      C.standby = { ...(C.standby || {}), focusSec: Math.max(60, Number(box.querySelector('#v21FocusMin').value) * 60), breakSec: Math.max(60, Number(box.querySelector('#v21BreakMin').value) * 60), shift: Number(box.querySelector('#v21Shift').value), dim: Number(box.querySelector('#v21Dim').value) };
      save();
      const el = document.getElementById('v21Standby'); if (el) el.style.setProperty('--dim', String(C.standby.dim));
    };
    box.querySelectorAll('input').forEach(i => i.oninput = apply);
  }

  // ═══════════════════════════ 6. COOLDOWNS ═══════════════════════════
  const CD = { defs: [], runs: {}, at: 0, tick: 0, per: {} };
  function builtinCd() { return BUILTIN_CD.map(d => ({ ...d, name: t('deck.v21.cd.builtin.' + d.key) })); }
  function cdDefs() {
    if (CD.defs.length) return CD.defs;
    const p = S.profile?.cooldowns || [];
    return p.length ? p : builtinCd();
  }
  const BUILTIN_CD = [
    { id: 'lol-flash', key: 'flash', seconds: 300, icon: 'flash', accent: '#ffd166', group: 'lol', warnSec: 5 },
    { id: 'lol-teleport', key: 'teleport', seconds: 360, icon: 'teleport', accent: '#5b8cff', group: 'lol', warnSec: 5 },
    { id: 'lol-ignite', key: 'ignite', seconds: 180, icon: 'ignite', accent: '#ff7a45', group: 'lol', warnSec: 5 },
    { id: 'lol-heal', key: 'heal', seconds: 240, icon: 'heal', accent: '#37d58a', group: 'lol', warnSec: 5 },
    { id: 'val-ult', key: 'ult', seconds: 420, icon: 'ult', accent: '#ff5a64', group: 'val', warnSec: 5 },
    { id: 'fps-grenade', key: 'grenade', seconds: 45, icon: 'bomb', accent: '#f5b23c', group: 'fps', warnSec: 3 },
  ];
  function cdRemaining(id) {
    const run = CD.runs[id]; if (!run) return null;
    const r = run.remainingMs != null && CD.at ? run.remainingMs - (now() - CD.at) : run.remainingMs;
    return Math.max(0, r);
  }
  function cdStart(id) {
    const def = cdDefs().find(d => d.id === id); if (!def) return;
    CD.runs[id] = { startedMs: now(), remainingMs: def.seconds * 1000 };
    live('cooldown.start', { id }).then(r => { if (r && r.ok) { CD.runs[id] = { startedMs: r.startedMs, remainingMs: r.remainingMs }; CD.at = now(); } });
    call('haptic', 'tick', 0.6);
    paintCooldowns();
  }
  function cdStop(id) { delete CD.runs[id]; live('cooldown.stop', { id }); paintCooldowns(); }
  function openCooldowns() {
    const box = h('div', 'v21cds'); box.id = 'v21Cooldowns';
    box.innerHTML = `<p class="v21hint">${esc(t('deck.v21.cd.hint'))}</p><div class="v21cdgrid" id="v21CdGrid"></div>
      <div class="v21add"><input id="v21CdName" placeholder="${esc(t('deck.v21.cd.namePh'))}" maxlength="24"><input id="v21CdSec" type="number" min="1" max="7200" placeholder="${esc(t('deck.v21.cd.secPh'))}"><button class="btn sm" id="v21CdAdd">${esc(t('deck.v21.add'))}</button></div>
      <div class="v21row"><button class="btn sm ghost" id="v21CdClear">${esc(t('deck.v21.cd.clear'))}</button></div>`;
    const close = sheet(t('deck.v21.cd.title'), box);
    box.querySelector('#v21CdAdd').onclick = () => {
      const name = box.querySelector('#v21CdName').value.trim() || t('deck.v21.cd.custom');
      const sec = Math.max(1, Math.min(7200, Number(box.querySelector('#v21CdSec').value) || 60));
      C.custom = C.custom || [];
      C.custom.push({ id: 'c' + now().toString(36), name, seconds: sec, group: 'custom', warnSec: 5, accent: '#b26bff' });
      save(); CD.defs = []; paintCooldowns();
    };
    box.querySelector('#v21CdClear').onclick = () => { CD.runs = {}; live('cooldown.stop', { all: true }); paintCooldowns(); };
    live('cooldown.list', {}).then(r => {
      if (r && r.ok) { CD.defs = [...(r.definitions || [])]; CD.runs = {}; (r.runs || []).forEach(x => { CD.runs[x.id] = { startedMs: x.startedMs, remainingMs: x.remainingMs }; }); CD.at = now(); paintCooldowns(); }
      else if (engineMissing(r)) { CD.defs = [...builtinCd(), ...(C.custom || [])]; paintCooldowns(); box.querySelector('.v21hint').textContent = t('deck.v21.cd.local'); }
    });
    clearInterval(CD.tick);
    CD.tick = setInterval(() => { if (!document.body.contains(box)) { clearInterval(CD.tick); return; } paintCooldowns(true); }, 250);
    paintCooldowns();
    return close;
  }
  function paintCooldowns(quiet) {
    const grid = document.getElementById('v21CdGrid'); if (!grid) return;
    const defs = (CD.defs.length ? CD.defs : [...builtinCd(), ...(C.custom || [])]);
    if (!grid.children.length || grid.dataset.sig !== defs.map(d => d.id).join(',')) {
      grid.dataset.sig = defs.map(d => d.id).join(',');
      grid.innerHTML = defs.map(d => `
        <button class="v21cd" data-id="${esc(d.id)}" style="--a:${esc(d.accent || '#5b8cff')}">
          ${ring(0, 'cd')}
          <span class="ic">${icon(d.icon || 'bolt')}</span>
          <span class="nm">${esc(d.name)}</span>
          <span class="tm">${mmss(d.seconds)}</span>
        </button>`).join('');
      grid.querySelectorAll('.v21cd').forEach(b => {
        b.onclick = () => { const id = b.dataset.id; if (cdRemaining(id) > 0) cdStop(id); else cdStart(id); };
      });
    }
    for (const b of grid.querySelectorAll('.v21cd')) {
      const id = b.dataset.id, def = defs.find(d => d.id === id) || {};
      const rem = cdRemaining(id);
      const pct = rem == null ? 0 : 1 - rem / ((def.seconds || 1) * 1000);
      const c = b.querySelector('circle.fg');
      if (c) c.setAttribute('stroke-dashoffset', String(2 * Math.PI * 42 * (1 - Math.max(0, Math.min(1, pct)))));
      b.querySelector('.tm').textContent = rem == null ? mmss(def.seconds || 0) : mmss(rem / 1000);
      b.classList.toggle('run', rem != null);
      const warn = rem != null && rem <= (def.warnSec || 5) * 1000 && rem > 0;
      b.classList.toggle('warn', warn);
      if (warn && !b.dataset.warned) {
        b.dataset.warned = '1';
        call('haptic', 'warning', 0.9); if (def.sound !== false) beep(false);
      }
      if (rem === 0 && b.dataset.running !== 'done') {
        b.dataset.running = 'done';
        call('haptic', 'success', 1); if (def.sound !== false) beep(true);
        toast(t('deck.v21.cd.done', { name: def.name || '' }));
      }
      if (rem == null) delete b.dataset.warned, delete b.dataset.running;
    }
    if (!quiet) grid.classList.add('v21in');
  }
  function paintCooldownTile(reg) {
    const { tile, el } = reg;
    const id = tile.cooldown?.id || tile.tileId;
    const rem = cdRemaining(id);
    const secs = tile.cooldown?.seconds || 300;
    el.classList.add('cdtile');
    el.querySelector('.ico')?.replaceChildren();
    const inner = h('div', 'v21cdtile');
    inner.innerHTML = `${ring(rem == null ? 0 : 1 - rem / (secs * 1000), 'cd')}<span class="tm" id="cdt-${esc(tile.tileId)}">${rem == null ? esc(tile.label || '') : mmss(rem / 1000)}</span>`;
    el.append(inner);
    el.onclick = ev => { ev.preventDefault(); ev.stopPropagation(); const r = cdRemaining(id); r != null ? cdStop(id) : cdStart(id); };
    reg.update = () => {
      const r2 = cdRemaining(id);
      const c = inner.querySelector('circle.fg');
      if (c) c.setAttribute('stroke-dashoffset', String(2 * Math.PI * 42 * (1 - (r2 == null ? 0 : Math.max(0, Math.min(1, 1 - r2 / (secs * 1000)))))));
      inner.querySelector('.tm').textContent = r2 == null ? (tile.label || '') : mmss(r2 / 1000);
      el.classList.toggle('run', r2 != null);
    };
  }

  // ═══════════════════════════ 7. OBS ═══════════════════════════
  const OB = { on: false, snap: null, demo: false, watch: false, tick: 0 };
  function openObs() {
    const box = h('div', 'v21obs'); box.id = 'v21Obs';
    box.innerHTML = `
      <div class="v21obhead">
        <span class="pill" id="v21ObState">${esc(t('deck.v21.obs.connecting'))}</span>
        <span class="badge" id="v21Drop"></span><span class="sp"></span>
        <button class="btn sm ghost" id="v21ObCfg">${esc(t('deck.v21.obs.config'))}</button>
      </div>
      <div class="v21obout">
        <button class="v21big" id="v21Stream"><span class="ic">${icon('bolt')}</span><b>${esc(t('deck.v21.obs.stream'))}</b><small id="v21StreamT">—</small></button>
        <button class="v21big" id="v21Record"><span class="ic">${icon('record')}</span><b>${esc(t('deck.v21.obs.record'))}</b><small id="v21RecordT">—</small></button>
        <button class="v21big ghost" id="v21PauseRec"><span class="ic">${icon('pause')}</span><b>${esc(t('deck.v21.obs.pauseRec'))}</b><small></small></button>
      </div>
      <div class="v21scenes" id="v21Scenes"></div>
      <div class="v21srcs" id="v21Sources"></div>
      <p class="v21hint" id="v21ObHint"></p>`;
    const close = sheet(t('deck.v21.obs.title'), box);
    box.querySelector('#v21Stream').onclick = () => obAct('obs.stream', { mode: 'toggle' });
    box.querySelector('#v21Record').onclick = () => obAct('obs.record', { mode: 'toggle' });
    box.querySelector('#v21PauseRec').onclick = () => obAct('obs.recordPause', {});
    box.querySelector('#v21ObCfg').onclick = () => openObsConfig();
    refreshObs();
    clearInterval(OB.tick);
    OB.tick = setInterval(() => { if (!document.body.contains(box)) { clearInterval(OB.tick); return; } refreshObs(true); }, 2500);
    return close;
  }
  async function refreshObs(quiet) {
    const r = await live('obs.status', {});
    const box = document.getElementById('v21Obs'); if (!box) return;
    if (needEngine(r) || !r.ok) {
      OB.demo = true;
      OB.snap = OB.snap || demoObs();
      box.querySelector('#v21ObHint').textContent = t('deck.v21.obs.offline');
    } else { OB.snap = r.obs; OB.demo = false; }
    paintObs();
  }
  function demoObs() {
    return { connected: false, streaming: false, recording: false, micMuted: false, scene: 'GAME', streamSeconds: 0, recordSeconds: 0,
      scenes: ['STARTING', 'GAME', 'CHAT', 'BRB', 'END'], inputs: [
        { name: 'Mic/Aux', kind: 'wasapi_input_capture', category: 'audio', muted: false, volume: 0.8 },
        { name: 'Desktop Audio', kind: 'wasapi_output_capture', category: 'audio', muted: false, volume: 0.6 },
        { name: 'Camera', kind: 'dshow_input', category: 'video', muted: false, visible: true },
        { name: 'Game Capture', kind: 'game_capture', category: 'video', muted: false, visible: true }], demo: true };
  }
  async function obAct(op, args) {
    if (OB.demo) return toast(t('deck.v21.obs.offline'), 'warn');
    const r = await live(op, args);
    if (needEngine(r)) return;
    if (!r.ok) return toast(r.message || t('deck.v21.failed'), 'warn');
    if (r.obs) OB.snap = r.obs;
    paintObs();
  }
  function paintObs() {
    const box = document.getElementById('v21Obs'); const s = OB.snap; if (!box || !s) return;
    const st = box.querySelector('#v21ObState');
    st.textContent = s.connected ? (s.streaming ? t('deck.v21.obs.live') : t('deck.v21.obs.ready')) : t('deck.v21.obs.off');
    st.classList.toggle('on', !!s.connected);
    const drop = box.querySelector('#v21Drop');
    drop.textContent = s.dropPercent != null ? t('deck.v21.obs.drop', { p: s.dropPercent }) : (s.streamKbps ? t('deck.v21.obs.kbps', { k: Math.round(s.streamKbps) }) : '');
    drop.classList.toggle('bad', (s.dropPercent || 0) > 1);
    box.querySelector('#v21Stream').classList.toggle('on', !!s.streaming);
    box.querySelector('#v21Record').classList.toggle('on', !!s.recording);
    box.querySelector('#v21StreamT').textContent = s.streamSeconds != null ? mmss(s.streamSeconds) : '—';
    box.querySelector('#v21RecordT').textContent = s.recordSeconds != null ? mmss(s.recordSeconds) : '—';
    const sc = box.querySelector('#v21Scenes');
    const scenes = s.scenes || [];
    if (sc.dataset.sig !== scenes.join('|')) {
      sc.dataset.sig = scenes.join('|');
      sc.innerHTML = scenes.map(n => `<button class="v21scene ${n === s.scene ? 'on' : ''}" data-n="${esc(n)}">${esc(n)}</button>`).join('');
      sc.querySelectorAll('.v21scene').forEach(b => b.onclick = () => obAct('obs.scene', { scene: b.dataset.n }));
    } else sc.querySelectorAll('.v21scene').forEach(b => b.classList.toggle('on', b.dataset.n === s.scene));
    const sr = box.querySelector('#v21Sources');
    sr.innerHTML = (s.inputs || []).slice(0, 8).map(i => `
      <div class="v21src ${i.category}" data-n="${esc(i.name)}">
        <span class="ic">${icon(i.category === 'audio' ? (i.muted ? 'mute' : 'volume') : (i.visible === false ? 'eyeoff' : 'video'))}</span>
        <span class="nm">${esc(i.name)}</span>
        <button class="btn sm ${i.muted ? 'danger' : 'ghost'}" data-a="mute">${esc(i.muted ? t('deck.v21.obs.unmute') : t('deck.v21.obs.mute'))}</button>
        <button class="btn sm ${i.visible === false ? 'ghost' : ''}" data-a="vis">${esc(i.visible === false ? t('deck.v21.obs.show') : t('deck.v21.obs.hide'))}</button>
      </div>`).join('');
    sr.querySelectorAll('.v21src').forEach(row => row.querySelectorAll('button').forEach(b => b.onclick = () => {
      const name = row.dataset.n;
      if (b.dataset.a === 'mute') obAct('obs.mute', { input: name });
      else obAct('obs.source', { source: name });
    }));
    if (s.demo) box.querySelector('#v21ObHint').textContent = t('deck.v21.obs.demo');
  }
  function openObsConfig() {
    const box = h('div'); box.id = 'v21ObsCfg';
    const cfg = S.profile?.obs || {};
    box.innerHTML = `<div class="v21f"><span>${esc(t('deck.v21.obs.host'))}</span><input id="v21ObHost" value="${esc(cfg.host || '127.0.0.1')}"></div>
      <div class="v21f"><span>${esc(t('deck.v21.obs.port'))}</span><input id="v21ObPort" type="number" value="${esc(String(cfg.port || 4455))}"></div>
      <div class="v21f"><span>${esc(t('deck.v21.obs.pass'))}</span><input id="v21ObPass" type="password" placeholder="••••"></div>
      <p class="v21hint">${esc(t('deck.v21.obs.cfgHint'))}</p>
      <button class="btn primary" id="v21ObSave">${esc(t('common.save'))}</button>`;
    sheet(t('deck.v21.obs.config'), box);
    box.querySelector('#v21ObSave').onclick = async () => {
      const r = await live('obs.config', { host: box.querySelector('#v21ObHost').value.trim(), port: Number(box.querySelector('#v21ObPort').value) || 4455, password: box.querySelector('#v21ObPass').value || null, enabled: true });
      if (needEngine(r)) return;
      toast(r.ok ? t('deck.v21.obs.saved') : (r.message || t('deck.v21.failed')), r.ok ? '' : 'warn');
      if (r.ok) { OB.snap = r.obs; paintObs(); }
    };
  }

  // ═══════════════════════════ 8. SPAN GRID EDITOR ═══════════════════════════
  const G = { sel: null, drag: null, close: null };
  function openGrid() {
    if (!editing()) {
      dialog({ title: t('deck.v21.grid.title'), body: t('deck.v21.grid.needEdit'), okText: t('deck.edit.enter') }).then(ok => { if (ok) { enterEdit(); setTimeout(openGrid, 350); } });
      return;
    }
    const pg = pages()[S.page]; if (!pg) return;
    const el = h('div', 'v21grid'); el.id = 'v21Grid';
    el.innerHTML = `
      <div class="v21ghead"><b>${esc(t('deck.v21.grid.title'))}</b><span class="tag">${esc(pg.name)}</span><span class="sp"></span>
        <button class="ibtn" id="v21GridClose" aria-label="${esc(t('common.close'))}">${icon('close')}</button></div>
      <div class="v21gwrap"><div class="v21gboard" id="v21Board" style="grid-template-columns:repeat(${pg.grid.columns},1fr);grid-template-rows:repeat(${pg.grid.rows},1fr)"></div></div>
      <div class="v21gbar">
        <span>${esc(t('deck.v21.grid.size'))}</span><div id="v21Sizes"></div><span class="sp"></span>
        <span class="tag" id="v21GSel">${esc(t('deck.v21.grid.none'))}</span>
      </div>
      <p class="v21hint">${esc(t('deck.v21.grid.hint'))}</p>`;
    document.body.append(el);
    setOverlayHack(1);
    const close = () => { el.remove(); setOverlayHack(-1); G.close = null; };
    G.close = close;
    el.querySelector('#v21GridClose').onclick = close;
    const sizes = el.querySelector('#v21Sizes');
    for (const [rs, cs] of [[1, 1], [1, 2], [2, 1], [2, 2]]) {
      const b = h('button', 'v21size', `<i style="grid-row:span ${rs};grid-column:span ${cs}"></i><span>${cs}×${rs}</span>`);
      b.onclick = () => {
        if (!G.sel) return toast(t('deck.v21.grid.pickFirst'), 'warn');
        const tile = pg.tiles.find(x => x.tileId === G.sel); if (!tile) return;
        if (!tryResize(pg, tile, rs, cs)) toast(t('deck.v21.grid.blocked'), 'warn');
        else toast(t('deck.v21.grid.resized', { c: cs, r: rs }));
        paintBoard(); rebuild();
      };
      sizes.append(b);
    }
    paintBoard();
  }
  function tryResize(pg, tile, rs, cs) {
    const other = pg.tiles.filter(x => x.tileId !== tile.tileId);
    const fits = (r, c, rr, cc) => r + rr <= pg.grid.rows && c + cc <= pg.grid.columns && !other.some(o => r < o.row + o.rowSpan && o.row < r + rr && c < o.col + o.colSpan && o.col < c + cc);
    if (fits(tile.row, tile.col, rs, cs)) { tile.rowSpan = rs; tile.colSpan = cs; return true; }
    for (let r = 0; r + rs <= pg.grid.rows; r++) for (let c = 0; c + cs <= pg.grid.columns; c++)
      if (fits(r, c, rs, cs)) { tile.rowSpan = rs; tile.colSpan = cs; tile.row = r; tile.col = c; return true; }
    return false;
  }
  function paintBoard() {
    const board = document.getElementById('v21Board'); if (!board) return;
    const pg = pages()[S.page]; if (!pg) return;
    board.style.gridTemplateColumns = `repeat(${pg.grid.columns},1fr)`;
    board.style.gridTemplateRows = `repeat(${pg.grid.rows},1fr)`;
    board.innerHTML = '';
    for (let r = 0; r < pg.grid.rows; r++) for (let c = 0; c < pg.grid.columns; c++) {
      const cell = h('i', 'v21cell'); cell.style.gridRow = String(r + 1); cell.style.gridColumn = String(c + 1); board.append(cell);
    }
    for (const tile of pg.tiles) {
      const b = h('div', 'v21gt' + (G.sel === tile.tileId ? ' sel' : ''));
      b.dataset.id = tile.tileId;
      b.style.gridRow = `${tile.row + 1} / span ${tile.rowSpan}`;
      b.style.gridColumn = `${tile.col + 1} / span ${tile.colSpan}`;
      b.innerHTML = `<span>${esc(tile.label || tile.kind)}</span><small>${tile.colSpan}×${tile.rowSpan}</small>`;
      b.addEventListener('pointerdown', e => {
        G.sel = tile.tileId;
        document.getElementById('v21GSel').textContent = tile.label || tile.tileId;
        paintBoard();
        startDrag(e, tile, pg);
      });
      board.append(b);
    }
  }
  function startDrag(e, tile, pg) {
    const board = document.getElementById('v21Board'); if (!board) return;
    const rect = board.getBoundingClientRect();
    const cw = rect.width / pg.grid.columns, ch = rect.height / pg.grid.rows;
    const b0 = { row: tile.row, col: tile.col };
    const move = ev => {
      const r = clampInt(Math.floor((ev.clientY - rect.top) / ch), 0, pg.grid.rows - tile.rowSpan);
      const c = clampInt(Math.floor((ev.clientX - rect.left) / cw), 0, pg.grid.columns - tile.colSpan);
      const el = board.querySelector(`.v21gt[data-id="${tile.tileId}"]`);
      if (el) { el.style.gridRow = `${r + 1} / span ${tile.rowSpan}`; el.style.gridColumn = `${c + 1} / span ${tile.colSpan}`; }
      G.drag = { r, c };
    };
    const up = () => {
      window.removeEventListener('pointermove', move); window.removeEventListener('pointerup', up);
      if (!G.drag) return;
      const { r, c } = G.drag; G.drag = null;
      if (r === b0.row && c === b0.col) return;
      if (!tryMove(pg, tile, r, c)) { toast(t('deck.v21.grid.blocked'), 'warn'); }
      else { pulse(board); }
      paintBoard(); rebuild();
    };
    window.addEventListener('pointermove', move); window.addEventListener('pointerup', up);
  }
  const clampInt = (v, a, b) => Math.max(a, Math.min(b, v));
  function tryMove(pg, tile, r, c) {
    const other = pg.tiles.filter(x => x.tileId !== tile.tileId);
    const hits = other.filter(o => r < o.row + o.rowSpan && o.row < r + tile.rowSpan && c < o.col + o.colSpan && o.col < c + tile.colSpan);
    if (!hits.length) { tile.row = r; tile.col = c; return true; }
    if (hits.length === 1) {
      const o = hits[0], back = { row: tile.row, col: tile.col };
      if (o.row === r && o.col === c && o.rowSpan === tile.rowSpan && o.colSpan === tile.colSpan) { o.row = back.row; o.col = back.col; tile.row = r; tile.col = c; return true; }
    }
    return false;
  }

  // ═══════════════════════════ 9. POWER / DEVICE TRIGGERS ═══════════════════════════
  const R = { last: null, fired: {}, lastPower: null };
  const EVENTS = ['charge.connected', 'charge.disconnected', 'battery.below', 'battery.above', 'screen.on', 'screen.off'];
  const ACTIONS = ['standby.enter', 'standby.exit', 'page.open', 'lowpower.on', 'lowpower.off', 'cooldown.start', 'voice.toggle'];
  function rules() { return C.rules || []; }
  function onPower(p) {
    if (!p) return;
    const st = { charging: !!p.charging, battery: p.battery ?? -1, screenOn: p.screenOn !== false };
    const prev = R.lastPower; R.lastPower = st;
    if (p.event) fire(p.event, st);
    else if (prev) {
      if (st.charging !== prev.charging) fire(st.charging ? 'charge.connected' : 'charge.disconnected', st);
      if (st.battery >= 0 && st.battery !== prev.battery) { fire('battery.below', st); fire('battery.above', st); }
      if (st.screenOn !== prev.screenOn) fire(st.screenOn ? 'screen.on' : 'screen.off', st);
    }
    live('device.report', { charging: st.charging, battery: st.battery, screenOn: st.screenOn });
  }
  function fire(kind, st) {
    for (const r of rules()) {
      if (!r.enabled || r.event !== kind) continue;
      if (kind === 'battery.below' && !(st.battery >= 0 && st.battery <= (r.threshold || 20))) continue;
      if (kind === 'battery.above' && !(st.battery >= 0 && st.battery >= (r.threshold || 80))) continue;
      const last = R.fired[r.id] || 0;
      if (now() - last < (r.debounceSec || 20) * 1000) continue;
      R.fired[r.id] = now();
      runRule(r);
    }
  }
  function runRule(r) {
    switch (r.action) {
      case 'standby.enter': if (!SB.on) openStandby(); break;
      case 'standby.exit': if (SB.on) closeStandby(); break;
      case 'page.open': if (r.pageId) goToId(r.pageId); break;
      case 'lowpower.on': document.documentElement.classList.add('lowpower'); call('setPref', 'perf', 'eco'); break;
      case 'lowpower.off': document.documentElement.classList.remove('lowpower'); call('setPref', 'perf', 'auto'); break;
      case 'cooldown.start': if (r.cooldownId) cdStart(r.cooldownId); break;
      case 'voice.toggle': V.on ? stopVoice() : startVoice(true); break;
    }
    toast(t('deck.v21.trig.fired', { name: r.name || r.action }));
  }
  function openTriggers() {
    const box = h('div', 'v21trig'); box.id = 'v21Triggers';
    box.innerHTML = `<p class="v21hint">${esc(t('deck.v21.trig.hint'))}</p><div id="v21RuleList"></div>
      <div class="v21add2">
        <select id="v21REv">${EVENTS.map(e => `<option value="${e}">${esc(t('deck.v21.trig.ev.' + e))}</option>`).join('')}</select>
        <select id="v21RAct">${ACTIONS.map(a => `<option value="${a}">${esc(t('deck.v21.trig.act.' + a))}</option>`).join('')}</select>
        <select id="v21RPage">${pages().map(p => `<option value="${esc(p.pageId)}">${esc(p.name)}</option>`).join('')}</select>
        <button class="btn sm" id="v21RAdd">${esc(t('deck.v21.add'))}</button>
      </div>`;
    const close = sheet(t('deck.v21.trig.title'), box);
    box.querySelector('#v21RAdd').onclick = () => {
      C.rules = rules();
      C.rules.push({ id: 'r' + now().toString(36), name: '', event: box.querySelector('#v21REv').value, action: box.querySelector('#v21RAct').value, pageId: box.querySelector('#v21RPage').value, threshold: 20, debounceSec: 20, enabled: true });
      save(); paintRules();
    };
    paintRules();
    return close;
  }
  function paintRules() {
    const list = document.getElementById('v21RuleList'); if (!list) return;
    const rs = rules();
    if (!rs.length) { list.innerHTML = `<p class="v21empty">${esc(t('deck.v21.trig.empty'))}</p>`; return; }
    list.innerHTML = rs.map(r => `
      <div class="v21rule" data-id="${esc(r.id)}">
        <span class="ic">${icon('bolt')}</span>
        <span class="nm">${esc(t('deck.v21.trig.ev.' + r.event))} → ${esc(t('deck.v21.trig.act.' + r.action))}</span>
        <label class="sw"><input type="checkbox" ${r.enabled ? 'checked' : ''}><i></i></label>
        <button class="btn sm ghost" data-del="1">${esc(t('common.delete'))}</button>
      </div>`).join('');
    list.querySelectorAll('.v21rule').forEach(row => {
      const r = rs.find(x => x.id === row.dataset.id);
      row.querySelector('input').onchange = e => { r.enabled = e.target.checked; save(); };
      row.querySelector('[data-del]').onclick = () => { C.rules = rules().filter(x => x.id !== r.id); save(); paintRules(); };
    });
  }

  // ═══════════════════════════ hooks ═══════════════════════════
  function setOverlayHack(d) { try { call('setBackState', d > 0); } catch { } }

  function init() {
    // Power: ask the bridge for the current snapshot and subscribe to native pushes (fallback: navigator.getBattery).
    const snap = call('powerState');
    if (snap) onPower(snap);
    else if (navigator.getBattery) navigator.getBattery().then(b => {
      const push = () => onPower({ charging: b.charging, battery: Math.round(b.level * 100), screenOn: true });
      push(); b.addEventListener('chargingchange', push); b.addEventListener('levelchange', push);
    }).catch(() => { });
    if (!rules().length) {
      C.rules = [{ id: 'r1', name: t('deck.v21.trig.defaultName'), event: 'charge.connected', action: 'standby.enter', debounceSec: 20, enabled: false }];
      save();
    }
  }

  function onEvent(p) {
    if (!p) return;
    switch (p.kind) {
      case 'voice': if (p.state === 'listening' || p.state === 'ready') { V.on = true; V.state = p.state; } else if (p.state === 'idle') { V.on = false; V.state = 'idle'; }
        if (p.kind === 'voice' && p.rms != null) V.level = Math.max(0, Math.min(1, (Number(p.rms) + 2) / 12));
        if (p.text != null) { if (p.final) { V.got = p.text; V.partial = ''; runVoice(p.text); } else V.partial = p.text; }
        if (p.code) { V.err = p.code; V.on = false; if (p.code === 'PERMISSION') toast(t('deck.v21.voice.perm'), 'warn'); }
        paintVoice(); break;
      case 'motion': onMotion(p); break;
      case 'power': onPower(p); break;
      case 'cooldown': {
        const body = p.body || {};
        CD.at = now(); CD.runs = {};
        for (const r of body.runs || []) CD.runs[r.id] = { startedMs: r.startedMs, remainingMs: r.remainingMs };
        if (body.done && body.done.length) { call('notify', t('deck.v21.cd.title'), t('deck.v21.cd.done', { name: CD.runs[body.done[0]]?.name || body.done[0] }), 'cd'); for (const id of body.done) call('haptic', 'success', 1); }
        paintCooldowns(true); refreshCdTiles(); break;
      }
      case 'obs': OB.snap = p.body; paintObs(); break;
      case 'notifyDenied': /* in-app only */ break;
    }
  }
  function refreshCdTiles() { if (typeof ctx.eachTile === 'function') ctx.eachTile(r => { if (r.tile?.kind === 'cooldown') r.update?.(); }); }

  function afterBuild() { }

  return {
    init, afterBuild, onEvent, onPower, onMotion, paintCooldownTile, openVoice, openAirMouse, openFiles, openMarket, openStandby, openCooldowns, openObs, openGrid, openTriggers,
    isStandby: () => SB.on, isVoice: () => V.on, toggleLaser, startVoice, stopVoice,
  };
}
