// In-app update (v1.5.0): banner + modal + settings card.
// The page cannot reach the network (CSP connect-src 'none'), so the engine fetches the manifest
// (GET https://tray-control-deck.pages.dev/api/version), downloads the file and checks its SHA-256.
// This module only shows what the engine reports back — nothing here invents a version or a hash.
import { E, S, h, ic, btn, field, toggle, seg, toast, modal, info, ask, bytes, dim, host, onEngine, t, tn } from './core.js';

const DISMISS_KEY = 'tray.studio.updateDismissed';
let last = null;          // UpdateCheckResult from the engine
let progress = null;      // { percent, fileName }
let dismissed = (() => { try { return localStorage.getItem(DISMISS_KEY) || ''; } catch { return ''; } })();

const target = () => last?.target || null;
const other = () => last?.otherEdition || null;
const edLabel = e => (e && (e.edition === 'en' || /_EN\./.test(e.fileName) || /_EN$/.test((e.fileName || '').replace(/\.[a-z]+$/i, ''))))
  ? t('studio.update.editionEn') : t('studio.update.editionKo');

/** Which edition this Studio build should offer by default (Korean unless the UI language is English). */
function preferredEdition() { return (S.info?.lang || document.documentElement.lang) === 'en' ? 'en' : 'ko'; }

export async function checkForUpdate(force = false) {
  try {
    last = await E('update.check', { force });
    paintBanner();
    return last;
  } catch (e) { console.warn('update.check', e); return null; }
}

function bannerEl() { return document.getElementById('updateBanner'); }

export function paintBanner() {
  const el = bannerEl();
  if (!el) return;
  const show = !!(last?.ok && last?.available) && dismissed !== (last?.latest || '');
  el.classList.toggle('hidden', !show);
  el.innerHTML = '';
  if (!show) return;
  el.append(
    h('span', { class: 'ub-ic' }, ic('download')),
    h('div', { class: 'ub-tx' },
      h('strong', null, t('studio.update.availableTitle', { version: last.latest ?? '' })),
      h('small', null, t('studio.update.availableBody', { current: last.current ?? '', latest: last.latest ?? '' }))),
    h('div', { class: 'ub-act' },
      btn(t('studio.update.whatsNew'), () => openReleaseNotes(), { cls: 'sm ghost' }),
      btn(t('studio.update.updateNow'), () => openUpdateDialog(), { cls: 'sm primary', icon: 'download' }),
      btn('', () => { dismissed = last?.latest || ''; try { localStorage.setItem(DISMISS_KEY, dismissed); } catch { } paintBanner(); }, { cls: 'sm icon ghost', icon: 'x', tip: t('studio.update.later') })),
  );
}

async function openReleaseNotes() {
  const url = last?.releaseNotesUrl || last?.releaseUrl;
  if (!url) return;
  await E('update.openPage', { url }).catch(() => null);
}

export function onProgress(p) {
  progress = p;
  const bar = document.querySelector('#updateDlg .uprog i');
  const txt = document.querySelector('#updateDlg .uprog span');
  if (bar) bar.style.width = (p.percent || 0) + '%';
  if (txt) txt.textContent = t('studio.update.downloading', { percent: p.percent ?? 0, name: p.fileName ?? '' });
}

/** Banner wiring: engine events + one quiet check shortly after the Studio connects. */
export function initUpdate() {
  paintBanner();
  onEngine('update.available', b => { last = b; paintBanner(); });
  onEngine('selfbuild.log', l => onSelfBuildLog(l));
  onEngine('selfbuild.state', () => { if (sbPaint) sbPaint(); });
  onEngine('update.apkReady', b => toast(t('studio.selfbuild.apkDone', { devices: b?.devices ?? 0 }), 'ok', 9000));
  onEngine('update.progress', b => onProgress(b));
  setTimeout(() => checkForUpdate(false), 2500);
}

/** The update dialog: edition choice, size, SHA-256, download → verify → install. */
export async function openUpdateDialog(edition = preferredEdition()) {
  if (!last) last = await checkForUpdate(true);
  if (!last?.ok) {
    await info(t('studio.update.checkFailed'), (typeof last?.error === 'string' ? last.error : t('studio.update.offline')), { icon: 'warn', danger: true });
    return;
  }
  const pick = { edition };
  const pickT = e => e ? (e.id === last.target?.id ? target() : e) : null;
  const shown = () => (pick.edition === 'en' ? (target()?.edition === 'en' ? target() : other()) || target() : (target()?.edition === 'en' ? other() : null) || target());
  const box = h('div', { id: 'updateDlg' });
  const infoBox = h('div', { class: 'uinfo' });
  const fill = () => {
    infoBox.innerHTML = '';
    const g = shown();
    infoBox.append(
      h('dl', { class: 'kv' },
        h('dt', null, t('studio.update.installed')), h('dd', null, last.current || ''),
        h('dt', null, t('studio.update.latest')), h('dd', null, last.latest || ''),
        g ? h('dt', null, t('studio.update.file')) : null, g ? h('dd', null, g.fileName || '') : null,
        g ? h('dt', null, t('studio.update.size')) : null, g ? h('dd', null, g.size ? bytes(g.size) : '—') : null,
        g ? h('dt', null, 'SHA-256') : null, g ? h('dd', { class: 'mono tiny', style: { wordBreak: 'break-all' } }, g.sha256 || '—') : null),
      h('div', { class: 'dim small', style: { marginTop: '8px' } }, t('studio.update.verifyHint')),
      h('div', { class: 'uprog' }, h('i'), h('span', null, '')));
  };
  box.append(
    h('p', { class: 'sub' }, t('studio.update.body')),
    field(t('studio.update.edition'), seg([['ko', t('studio.update.editionKo')], ['en', t('studio.update.editionEn')]], pick.edition, v => { pick.edition = v; fill(); })),
    infoBox);
  fill();
  const res = await modal({
    title: t('studio.update.dialogTitle', { version: last.latest ?? '' }), body: box, icon: 'download', wide: true, cancelValue: 'cancel',
    buttons: [
      { label: t('studio.update.releasePage'), value: 'page', cls: 'ghost' },
      { label: t('studio.update.downloadAndInstall'), value: 'go', cls: 'primary' },
    ],
  });
  if (res === 'page') { await openReleaseNotes(); return; }
  if (res !== 'go') return;
  await runDownload(pick.edition);
}

async function runDownload(edition) {
  const file = edition === 'en' ? (target()?.edition === 'en' ? target() : other()) : (target()?.edition === 'en' ? other() : target());
  if (!file) { toast(t('studio.update.noFile'), 'err'); return; }
  const id = 'd-' + Date.now();
  const bar = h('i'), label = h('span', null, t('studio.update.starting'));
  const body = h('div', { class: 'uprog' }, bar, label);
  toast(t('studio.update.downloading', { percent: 0, name: file.fileName }), 'info', 6000);
  // Progress comes from the engine's update.progress events; the promise settles when the file is verified.
  const watcher = onEngine('update.progress', b => { bar.style.width = (b.percent || 0) + '%'; label.textContent = t('studio.update.downloading', { percent: b.percent ?? 0, name: b.fileName ?? file.fileName }); });
  let r = null;
  try { r = await E('update.download', { edition, id }, 600000); }
  catch (e) { watcher(); toast(e.message || String(e), 'err', 7000); return; }
  watcher();
  if (!r?.ok) { toast(t('studio.update.failed', { error: r?.error || '' }), 'err', 8000); return; }
  bar.style.width = '100%';
  const companions = Array.isArray(r.files) ? r.files.filter(f => f.platform !== 'Windows') : [];
  const ok = await modal({
    title: t('studio.update.verifiedTitle'), icon: 'check',
    msg: t('studio.update.verifiedBody', { name: r.fileName || file.fileName, sha: (r.sha256 || '').slice(0, 16) })
      + (companions.length ? '\n' + t('studio.update.companionCached', { count: companions.length }) : (Array.isArray(r.files) ? '\n' + t('studio.update.companionNone') : '')),
    body: h('div', { class: 'dim small mono', style: { wordBreak: 'break-all' } }, r.path || ''),
    cancelValue: false, buttons: [{ label: t('studio.update.installNow'), value: true, cls: 'primary' }],
  });
  if (!ok) { toast(t('studio.update.savedTo', { path: r.path || '' }), 'info', 8000); return; }
  const ins = await E('update.install', { path: r.path }, 120000).catch(e => ({ ok: false, error: e.message }));
  if (ins?.ok) toast(t('studio.update.installerStarted'), 'ok', 8000);
  else toast(t('studio.update.failed', { error: ins?.error || '' }), 'err', 8000);
}

/** Settings card: manual check, auto-check, current/last state. */
export function updateCard() {
  const box = h('div');
  const cacheBox = h('div', { class: 'cachebox' });
  const paint = () => {
    box.innerHTML = '';
    box.append(
      h('dl', { class: 'kv' },
        h('dt', null, t('studio.update.installed')), h('dd', null, last?.current || (S.status?.version ?? '—')),
        h('dt', null, t('studio.update.latest')), h('dd', null, last?.latest || '—'),
        h('dt', null, t('studio.update.checked')), h('dd', null, last?.checkedAt ? new Date(last.checkedAt).toLocaleString() : '—'),
        last?.error ? h('dt', null, '⚠') : null, last?.error ? h('dd', { style: { color: 'var(--bad)' } }, String(last.error)) : null),
      cacheBox,
      h('div', { class: 'row', style: { marginTop: '10px', gap: '8px' } },
        btn(t('studio.update.checkNow'), async () => { const r = await checkForUpdate(true); paint(); toast(r?.available ? t('studio.update.availableShort', { version: r.latest }) : t('studio.update.upToDate'), r?.available ? 'info' : 'ok'); }, { icon: 'refresh' }),
        last?.available ? btn(t('studio.update.updateNow'), () => openUpdateDialog(), { cls: 'primary', icon: 'download' }) : null,
        btn(t('studio.update.releasePage'), () => openReleaseNotes(), { cls: 'ghost' })));
  };
  const paintCache = async () => {
    cacheBox.innerHTML = '';
    let list = [];
    try { list = (await E('update.cache')) || []; } catch { }
    cacheBox.append(h('div', { class: 'dim small', style: { marginTop: '12px' } }, t('studio.update.cacheTitle')));
    if (!list.length) { cacheBox.append(h('div', { class: 'dim small' }, t('studio.update.cacheEmpty'))); return; }
    for (const p of list) cacheBox.append(h('div', { class: 'mono tiny', style: { marginTop: '4px' } },
      `${p.platform === 'Windows' ? 'PC' : 'Android'} · ${p.edition} · ${p.version} · ${p.fileName} · ${bytes(p.size)}${p.exists ? '' : ' ⚠'}`));
  };
  paint(); paintCache();
  const tgl = h('div');
  E('settings.get', { key: 'update.autoCheck' }).then(v => {
    tgl.append(toggle(t('studio.update.autoCheck'), v !== false, async x => { await E('settings.set', { key: 'update.autoCheck', value: x }); }));
  }).catch(() => { });
  setTimeout(paint, 1200);
  return h('div', null, tgl, box);
}


/**
 * v1.6.0 OTA web bundle card: the PC-side half of the hot-update centre. It shows which bundle the engine serves,
 * offers check / apply / roll back, and opens the same patch-notes overlay the tablet shows. The engine does the
 * download + SHA-256 verification + atomic switch (BundleManager); this card never touches files itself.
 */
export function bundleCard() {
  const box = h('div');
  const paint = async () => {
    box.innerHTML = '';
    let state = null, offer = null;
    try { state = await E('bundle.status'); } catch { }
    try { offer = await E('bundle.check', { force: false }); } catch { }
    const active = state?.activeVersion || t('deck.bundle.builtin');
    box.append(h('dl', { class: 'kv' },
      h('dt', null, t('deck.bundle.installed', { version: active })),
      h('dt', null, t('deck.bundle.native', { version: state?.nativeVersion ?? S.status?.version ?? '—' })),
      h('dt', null, t('deck.update.latest')), h('dd', null, offer?.version || '—'),
      state?.previousVersion ? h('dt', null, t('deck.bundle.step.activate')) : null,
      state?.previousVersion ? h('dd', null, state.previousVersion) : null,
      offer?.requiresNativeUpdate ? h('dt', null, '⚠') : null,
      offer?.requiresNativeUpdate ? h('dd', { style: { color: 'var(--warn)' } }, t('deck.bundle.needsAppBody', { version: offer.minNativeVersion || '' })) : null,
      state?.healthy === false ? h('dt', null, '⚠') : null,
      state?.healthy === false ? h('dd', { style: { color: 'var(--warn)' } }, t('deck.bundle.note.2')) : null));
    const row = h('div', { class: 'row', style: { marginTop: '10px', gap: '8px' } });
    row.append(btn(t('deck.bundle.check'), async () => {
      const r = await E('bundle.check', { force: true }).catch(e => ({ ok: false, error: e.message }));
      toast(r?.ok ? (r.available ? t('deck.bundle.available', { version: r.version }) : t('deck.bundle.upToDate')) : t('deck.bundle.failed', { error: r?.error || '' }), r?.ok ? 'ok' : 'err');
      paint();
    }, { icon: 'refresh' }));
    row.append(btn(t('deck.bundle.apply'), async () => {
      if (!await ask(t('deck.bundle.title'), t('deck.bundle.body'), { icon: 'download' })) return;
      toast(t('deck.bundle.step.download'), 'info', 4000);
      const r = await E('bundle.apply', null, 300000).catch(e => ({ ok: false, error: e.message }));
      if (r?.ok) {
        toast(t('deck.bundle.ready', { version: r.version || '' }), 'ok', 9000);
        window.showPatchNotesAgain?.();
        paint();
      } else toast(t('deck.bundle.failed', { error: r?.error || '' }), 'err', 9000);
    }, { cls: 'primary', icon: 'download' }));
    if (state?.previousVersion) {
      row.append(btn(t('deck.backup.restore'), async () => {
        if (!await ask(t('deck.bundle.title'), t('deck.bundle.readyBody'), { icon: 'warn' })) return;
        const r = await E('bundle.rollback', { reason: 'studio' }).catch(e => ({ ok: false, error: e.message }));
        toast(r?.ok ? t('deck.bundle.upToDate') : t('deck.bundle.failed', { error: r?.error || '' }), r?.ok ? 'ok' : 'err');
        paint();
      }, { cls: 'ghost', icon: 'back' }));
    }
    box.append(row);
    if (state?.installed?.length) {
      box.append(h('div', { class: 'dim small', style: { marginTop: '10px' } }, '—'));
      for (const b of state.installed) box.append(h('div', { class: 'mono tiny', style: { marginTop: '2px' } }, `v${b.version} · ${bytes(b.bytes || 0)}${b.active ? ' ●' : ''}`));
    }
  };
  paint();
  return h('div', null, box);
}

/**
 * v2.1.1 "PC self build" card: download this PC's own source, compile it here, swap the files and restart.
 * The engine does the work (SelfBuildUpdater); this card only reports what it says, line by line, and never claims a
 * build succeeded unless the engine returned ok.
 */
const SB_STAGE_KEY = 'studio.selfbuild.stage.';
let sbState = null;
let sbLog = [];
let sbPaint = null;

export function onSelfBuildLog(line) {
  if (!line) return;
  sbLog.push(line);
  if (sbLog.length > 200) sbLog = sbLog.slice(-200);
  const box = document.querySelector('#selfBuildLog');
  if (box) { box.append(logLineEl(line)); box.scrollTop = box.scrollHeight; }
}

const LOG_KEYS = {
  start: 'studio.selfbuild.log.start', 'source-url': 'studio.selfbuild.log.source-url', 'source-done': 'studio.selfbuild.log.source-done',
  extracted: 'studio.selfbuild.log.extracted', probe: 'studio.selfbuild.log.probe',
  'tool-failed': 'studio.selfbuild.log.tool-failed', 'tool-missing': 'studio.selfbuild.log.tool-missing',
  'publish-start': 'studio.selfbuild.log.publish-start', 'publish-done': 'studio.selfbuild.log.publish-done',
  'apk-start': 'studio.selfbuild.log.apk-start', 'apk-done': 'studio.selfbuild.log.apk-done', 'apk-failed': 'studio.selfbuild.log.apk-failed',
  script: 'studio.selfbuild.log.script', done: 'studio.selfbuild.log.done', error: 'studio.selfbuild.log.error', cancelled: 'studio.selfbuild.log.cancelled',
};

function logText(line) {
  const key = LOG_KEYS[line.code || ''] || '';
  if (!key) return line.message || '';
  return t(key, { ...(line.data || {}), message: line.message || '' });
}

function logLineEl(line) {
  return h('div', { class: 'sblog-line ' + (line.level || 'info') },
    h('time', null, line.at ? new Date(line.at).toLocaleTimeString() : ''),
    h('span', null, logText(line)));
}

export function selfBuildCard() {
  const box = h('div');
  const paint = async () => {
    let status = null;
    try { status = await E('selfbuild.status'); } catch { }
    if (status) sbState = status;
    box.innerHTML = '';
    const st = status || {};
    const tools = st.tools || null;
    const stage = st.stage || 'idle';
    const stageKey = SB_STAGE_KEY + stage;
    const stageText = t(stageKey) === stageKey ? stage : t(stageKey);

    const states = h('dl', { class: 'kv' },
      h('dt', null, t('studio.selfbuild.stageLabel')), h('dd', null, stageText),
      st.projectRoot ? h('dt', null, t('studio.selfbuild.source')) : null,
      st.projectRoot ? h('dd', { class: 'mono tiny' }, st.projectRoot) : null,
      st.artifacts && st.artifacts.length ? h('dt', null, t('studio.selfbuild.artifacts')) : null,
      st.artifacts && st.artifacts.length ? h('dd', { class: 'mono tiny' }, st.artifacts.map(a => `${a.name} · ${bytes(a.bytes || 0)}`).join(' · ')) : null,
      st.error ? h('dt', null, '⚠') : null,
      st.error ? h('dd', { style: { color: 'var(--bad)' } }, st.error) : null);
    box.append(states);

    if (stage !== 'idle') {
      const bar = h('i'), label = h('span', null, stageText + ' · ' + (st.percent ?? 0) + '%');
      bar.style.width = (st.percent ?? 0) + '%';
      box.append(h('div', { class: 'uprog' }, bar, label));
    }

    if (tools) {
      const TOOL_KEYS = { dotnet: 'studio.selfbuild.tool.dotnet', java: 'studio.selfbuild.tool.java', androidSdk: 'studio.selfbuild.tool.androidSdk' };
      box.append(h('div', { class: 'sb-tools' }, ...Object.keys(TOOL_KEYS).map(k => {
        const tl = tools[k] || {};
        return h('span', { class: 'sb-tool ' + (tl.present ? 'ok' : 'missing'), title: tl.detail || '' },
          h('b', null, t(TOOL_KEYS[k])), tl.present ? (tl.version || t('studio.selfbuild.present')) : t('studio.selfbuild.missing'));
      })));
      if (!tools.gradleWrapper) box.append(dim(t('studio.selfbuild.gradleAfterSource')));
    }

    const row1 = h('div', { class: 'row', style: { marginTop: '10px', gap: '8px' } });
    row1.append(btn(t('studio.selfbuild.probe'), async () => {
      const r = await E('selfbuild.probe', { force: true }).catch(e => ({ ok: false, error: e.message }));
      toast(r?.ok ? t('studio.selfbuild.probed') : t('studio.selfbuild.failed', { error: r?.error || '' }), r?.ok ? 'ok' : 'err');
      paint();
    }, { icon: 'refresh', cls: 'sm' }));
    row1.append(btn(t('studio.selfbuild.installTools'), async () => {
      if (!await ask(t('studio.selfbuild.installToolsTitle'), t('studio.selfbuild.installHint'), { icon: 'download' })) return;
      toast(t('studio.selfbuild.installing'), 'info', 5000);
      const r = await E('selfbuild.tools', { elevate: true }, 1800000).catch(e => ({ ok: false, error: e.message }));
      toast(r?.ok ? t('studio.selfbuild.toolsInstalled') : t('studio.selfbuild.failed', { error: r?.error || (r?.errors?.[0]?.error ?? '') }), r?.ok ? 'ok' : 'err', 9000);
      paint();
    }, { cls: 'sm ghost', icon: 'download' }));

    const mode = { all: true };
    const modeRow = h('div', { class: 'row', style: { marginTop: '10px', gap: '8px' } },
      toggle(t('studio.selfbuild.withApk'), mode.all, v => { mode.all = v; }));
    box.append(modeRow);

    // A source ZIP the user already downloaded (e.g. TRAY_Control_Deck_Source_v2.1.0-selfbuild.zip) can be used as is,
    // so a PC without GitHub access still builds.
    const srcZip = { path: '' };
    const zipRow = h('div', { class: 'row', style: { marginTop: '10px', gap: '8px' } },
      h('div', { class: 'mono tiny', style: { flex: '1 1 220px', minWidth: 0, overflowWrap: 'anywhere' } }, srcZip.path || t('studio.selfbuild.noZip')),
      btn(t('studio.selfbuild.pickZip'), async () => {
        const r = await host('dialog.open', { filter: t('studio.selfbuild.zipFilter') });
        if (r?.length) { srcZip.path = r[0]; paint(); }
      }, { cls: 'sm', icon: 'folder' }),
      srcZip.path ? btn('', () => { srcZip.path = ''; paint(); }, { cls: 'sm icon ghost', icon: 'x', tip: t('studio.selfbuild.clearZip') }) : null);
    box.append(zipRow);

    const row2 = h('div', { class: 'row', style: { marginTop: '8px', gap: '8px' } });
    if (st.running) {
      row2.append(btn(t('studio.selfbuild.cancel'), async () => { await E('selfbuild.cancel').catch(() => null); toast(t('studio.selfbuild.cancelling'), 'info'); paint(); }, { cls: 'sm ghost', icon: 'x' }));
    } else {
      row2.append(btn(t('studio.selfbuild.start'), async () => {
        if (!await ask(t('studio.selfbuild.startTitle'), t('studio.selfbuild.startBody'), { icon: 'hammer' })) return;
        sbLog = [];
        const r = await E('selfbuild.run', { mode: mode.all ? 'all' : 'windows', restart: true, sourceZipPath: srcZip.path || null }, 3600000).catch(e => ({ ok: false, error: e.message }));
        if (r?.ok) {
          toast(t('studio.selfbuild.done', { seconds: r.seconds ?? 0 }), 'ok', 10000);
          if (r.restartPending) {
            const go = await ask(t('studio.selfbuild.restartTitle'), t('studio.selfbuild.restartBody'), { icon: 'refresh' });
            if (go) await E('selfbuild.restart').catch(e => toast(e.message, 'err'));
          }
        } else toast(t('studio.selfbuild.failed', { error: r?.error || '' }), 'err', 12000);
        paint();
      }, { cls: 'primary sm wrap', icon: 'hammer' }));
      row2.append(btn(t('studio.selfbuild.apkOnly'), async () => {
        const r = await E('selfbuild.run', { mode: 'android', restart: false }, 3600000).catch(e => ({ ok: false, error: e.message }));
        toast(r?.ok ? t('studio.selfbuild.apkDone', { devices: r.offeredDevices ?? 0 }) : t('studio.selfbuild.failed', { error: r?.error || '' }), r?.ok ? 'ok' : 'err', 10000);
        paint();
      }, { cls: 'sm ghost wrap', icon: 'upload' }));
      if (st.restartPending) row2.append(btn(t('studio.selfbuild.restartNow'), async () => {
        const r = await E('selfbuild.restart').catch(e => ({ ok: false, error: e.message }));
        if (!r?.ok) toast(t('studio.selfbuild.failed', { error: r?.error || '' }), 'err');
      }, { cls: 'sm wrap', icon: 'refresh' }));
    }
    box.append(row2);
    box.append(dim(t('studio.selfbuild.signatureNote')));

    const logBox = h('div', { id: 'selfBuildLog', class: 'sblog' });
    for (const line of sbLog.slice(-60)) logBox.append(logLineEl(line));
    box.append(h('div', { class: 'dim small', style: { marginTop: '12px' } }, t('studio.selfbuild.logTitle')), logBox);
  };
  sbPaint = () => { if (document.body.contains(box)) paint(); };
  paint();
  return h('div', null, box);
}
