// Theme Studio — gallery + deep theme editor. The preview uses the exact runtime the tablet uses (fx/themefx.js),
// so what you see here is what the tablet draws. Every edit is a doc.mutate (undo/redo, autosave, apply to tablet).
import { S, doc, E, T, host, h, ic, btn, field, text, num, select, toggle, seg, dim, toast, ask, info, modal, newId, assetUrl, refreshCache, onEngine, t as tr, lang } from './core.js';
// Built-in themes carry their own translations ("i18n": {en|ja|zh-CN: {description, tags}}); the current
// language wins, then English, then the theme's original Korean text.
const themeI18n = th => (th.i18n && (th.i18n[lang] || th.i18n.en)) || {};
const tagsOf = th => themeI18n(th).tags || th.tags || [];
const descOf = th => themeI18n(th).description || th.description || '';
import { createFx, applyTheme, press, normalizeTheme, enter, BACKGROUNDS, OVERLAYS, SURFACES, SHAPES, ICON_STYLES, PRESSES, IDLES, TRANSITIONS, FONT_STACKS } from './fx/themefx.js';

const KO = {
  bg: { none: tr('studio.themestudio.none'), aurora: tr('studio.themestudio.aurora'), stars: tr('studio.themestudio.starlight'), warp: tr('studio.themestudio.warp'), particles: tr('studio.themestudio.particleNetwork'), web: tr('studio.themestudio.web'), grid: tr('studio.themestudio.neonGrid'), matrix: tr('studio.themestudio.digitalRain'), rain: tr('studio.themestudio.rain'), snow: tr('studio.themestudio.snow'), sakura: tr('studio.themestudio.cherryBlossom'), embers: tr('studio.themestudio.embers'),
    bubbles: tr('studio.themestudio.bubbles'), waves: tr('studio.themestudio.ripples'), hex: tr('studio.themestudio.hex'), circuit: tr('studio.themestudio.circuit'), nebula: tr('studio.themestudio.nebula'), lightning: tr('studio.themestudio.lightning'), plasma: tr('studio.themestudio.plasma'), bokeh: tr('studio.themestudio.bokeh'), fireflies: tr('studio.themestudio.fireflies'), sunset: tr('studio.themestudio.retroSunset'), glitch: tr('studio.themestudio.glitch'), topo: tr('studio.themestudio.contours') },
  ov: { none: tr('studio.themestudio.none'), scanlines: tr('studio.themestudio.scanlines'), vignette: tr('studio.themestudio.vignette'), noise: tr('studio.themestudio.noise'), crt: 'CRT', halftone: tr('studio.themestudio.halftone') },
  surface: { solid: tr('studio.themestudio.solid'), glass: tr('studio.themestudio.glass'), gradient: tr('studio.themestudio.gradient'), outline: tr('studio.themes.outline'), neon: tr('studio.themestudio.neon'), holo: tr('studio.themestudio.hologram'), metal: tr('studio.themestudio.metal'), paper: tr('studio.themestudio.paper'), comic: tr('studio.themestudio.comic') },
  shape: { rounded: tr('studio.themestudio.rounded'), pill: tr('studio.themestudio.pill'), cut: tr('studio.themestudio.cutCorner'), sharp: tr('studio.themestudio.angular'), blob: tr('studio.themestudio.blob') },
  icon: { tint: tr('studio.themestudio.tint'), glow: tr('studio.themestudio.glow'), duotone: tr('studio.themestudio.duotone'), mono: tr('studio.themestudio.solid') },
  press: { scale: tr('studio.themestudio.pressOnly'), ripple: tr('studio.themestudio.ripples'), burst: tr('studio.themestudio.burst'), shockwave: tr('studio.themestudio.shockwave'), glitch: tr('studio.themestudio.glitch'), web: tr('studio.themestudio.web'), spark: tr('studio.themestudio.sparks'), pixel: tr('studio.themestudio.pixels') },
  idle: { none: tr('studio.themestudio.none'), float: tr('studio.themestudio.float'), breathe: tr('studio.themestudio.breathe'), shimmer: tr('studio.themestudio.twinkle'), scan: tr('studio.themestudio.scan'), pulse: tr('studio.themestudio.pulse') },
  tr: { slide: tr('studio.ambient.slideshow'), fade: tr('studio.themes.fade'), spring: tr('studio.themes.spring'), flip: tr('studio.themes.3dFlip'), parallax: tr('studio.themes.parallax'), zoom: tr('studio.themestudio.zoom'), cube: tr('studio.themestudio.cube'), glitch: tr('studio.themestudio.glitch') },
  font: { system: tr('studio.themestudio.default'), rounded: tr('studio.themestudio.rounded'), mono: tr('studio.themestudio.mono'), condensed: tr('studio.themestudio.condensed'), serif: tr('studio.themestudio.serif'), display: tr('studio.themestudio.display') },
};
const SAMPLE = [['play', tr('studio.themestudio.play')], ['volume', tr('studio.editor.volume')], ['chip', 'CPU 42%', 2], ['gamepad', tr('studio.themestudio.game')], ['globe', tr('studio.library.browser')], ['record', tr('studio.themestudio.record')], ['moon', tr('studio.shared.powerSaver')], ['zap', tr('studio.shared.macro')]];
const COLOR_KEYS = [['background', tr('studio.themes.background')], ['surface', tr('studio.themestudio.tileSurface')], ['surfaceAlt', tr('studio.themestudio.surface2')], ['text', tr('studio.themes.text')], ['textDim', tr('studio.themes.mutedText')], ['accent', tr('studio.themes.accent')], ['accent2', tr('studio.themestudio.accent2')], ['accent3', tr('studio.themestudio.accent3')], ['success', tr('studio.themes.success')], ['warning', tr('studio.themes.warning')], ['danger', tr('studio.themes.danger')]];
const clamp = (v, a, b) => Math.min(b, Math.max(a, v));
const builtins = () => S.catalog.themes;
const isBuiltin = id => S.catalog.themeIds.includes(id);
const customs = () => (doc.P?.themes || []).filter(t => !isBuiltin(t.themeId));
const allThemes = () => [...builtins(), ...customs()];
const usage = id => (doc.P?.pages || []).filter(p => p.themeId === id).length + (doc.P?.ambient?.themeId === id ? 1 : 0);

export async function ThemeStudio(root, scope) {
  await refreshCache().catch(() => { });
  let editing = null; // themeId being edited (custom themes only)
  const fxs = [];
  scope.add(() => fxs.forEach(f => f.destroy()));
  const render = () => { fxs.forEach(f => f.destroy()); fxs.length = 0; root.innerHTML = ''; editing && customs().some(t => t.themeId === editing) ? editor(editing) : gallery(); };
  scope.onDoc(() => { if (!editing) render(); });

  // ───────── gallery ─────────
  function gallery() {
    editing = null;
    root.classList.remove('split');
    const q = text('', () => { }, { placeholder: tr('studio.themestudio.searchNameOrTag') });
    let tag = '';
    const tags = [...new Set(allThemes().flatMap(th => tagsOf(th)))].sort();
    const grid = h('div', { class: 'grid gauto', style: { '--min': '300px' } });
    const fill = () => {
      fxs.forEach(f => f.destroy()); fxs.length = 0; grid.innerHTML = '';
      const s = q.value.trim().toLowerCase();
      const list = allThemes().filter(th => (!tag || tagsOf(th).includes(tag)) && (!s || `${th.name} ${th.themeId} ${tagsOf(th).join(' ')}`.toLowerCase().includes(s)));
      list.forEach((t, i) => grid.append(card(t, i)));
      if (!list.length) grid.append(h('div', { class: 'empty', style: { gridColumn: '1/-1' } }, tr('studio.settings.noResults')));
    };
    q.addEventListener('input', fill);
    const tagBar = h('div', { class: 'row', style: { marginBottom: '14px' } }, [['', tr('studio.themestudio.all')], ...tags.map(x => [x, x])].map(([v, l]) => {
      const b = btn(l, () => { tag = v; tagBar.querySelectorAll('.btn').forEach(x => x.classList.remove('primary')); b.classList.add('primary'); fill(); }, { cls: 'xs' + (v === tag ? ' primary' : '') }); return b;
    }));
    root.append(h('div', { class: 'page-head' }, h('div', null, h('div', { class: 'eyebrow' }, 'THEME STUDIO'), h('h1', null, tr('studio.themestudio.themeStudio')),
      h('p', null, tr('studio.themestudio.builtInPlusOfYourOwnHover', { builtin: builtins().length, custom: customs().length }))),
      h('div', { class: 'row' }, btn(tr('studio.themestudio.generateARandomTheme'), () => createFrom(randomTheme(), tr('studio.themestudio.randomTheme')), { icon: 'sparkle' }),
        btn(tr('studio.themestudio.importThemePack2'), importPack, { icon: 'upload' }), btn(tr('studio.themestudio.newTheme'), () => createFrom(builtins()[0], tr('studio.themestudio.newTheme')), { cls: 'primary', icon: 'plus' }))),
      h('div', { class: 'row', style: { marginBottom: '10px' } }, h('div', { class: 'search', style: { width: '280px' } }, ic('search'), q)), tagBar, grid);
    fill();
  }

  function card(t, i) {
    const nt = normalizeTheme(t), stage = h('div', { class: 'ts-stage' });
    applyTheme(stage, nt);
    stage.append(tilesEl(nt, true));
    let fx = createFx(stage, nt, { reduced: true, dpr: 1 }); fxs.push(fx); fx.start(); // one static frame
    stage.addEventListener('mouseenter', () => { fx.destroy(); fx = createFx(stage, nt, { dpr: 1, maxFps: 30, quality: 'balanced' }); fxs.push(fx); fx.start(); });
    stage.addEventListener('mouseleave', () => { fx.destroy(); fx = createFx(stage, nt, { reduced: true, dpr: 1 }); fxs.push(fx); fx.start(); });
    stage.addEventListener('pointerdown', e => { const tl = e.target.closest('.tdt'); if (tl) press(tl, e.clientX, e.clientY, nt); fx.touch(e.clientX, e.clientY); });
    const custom = !isBuiltin(t.themeId), used = usage(t.themeId);
    return h('div', { class: 'card hover ts-card', style: { '--i': i }, title: descOf(t) || null }, stage,
      h('div', { class: 'ts-meta' }, h('div', null, h('strong', null, t.name), h('small', null, `${KO.bg[nt.fx.background]} · ${KO.surface[nt.tile.surface]} · ${KO.press[nt.motion.press]}${t.author && t.author !== 'TRAY' ? ' · by ' + t.author : ''}`)),
        h('span', { class: 'chip' + (used ? ' accent' : '') }, used ? tr('studio.themestudio.usedInPlaces', { count: used }) : custom ? tr('studio.themestudio.myThemes') : tr('studio.themestudio.builtIn'))),
      h('div', { class: 'row', style: { padding: '0 14px 14px' } },
        btn(tr('studio.themes.applyToCurrentPage'), () => applyTo('page', t.themeId), { cls: 'xs primary' }),
        custom ? btn(tr('studio.themestudio.edit'), () => { editing = t.themeId; render(); }, { cls: 'xs', icon: 'settings' }) : btn(tr('studio.themestudio.duplicateAndEdit'), () => createFrom(t, t.name + tr('studio.themestudio.custom2')), { cls: 'xs', icon: 'dup' }),
        custom ? btn('', () => removeTheme(t), { cls: 'xs icon danger', icon: 'trash', tip: tr('studio.shared.delete') }) : null));
  }

  function tilesEl(t, small) {
    const g = h('div', { class: 'ts-tiles' + (small ? ' small' : '') });
    SAMPLE.forEach(([icn, l, span], i) => {
      const el = h('div', { class: 'tdt', style: { '--i': i, gridColumn: span ? `span ${span}` : null } }, h('span', { class: 'tdi' }, ic(icn)), h('span', { class: 'tdl' }, l),
        t.motion.idle === 'shimmer' || t.motion.idle === 'scan' ? h('span', { class: 'tdidle' }) : null);
      el.addEventListener('pointerdown', e => { el.style.transform = `scale(${t.motion.pressScale})`; setTimeout(() => el.style.transform = '', 160); });
      g.append(el); enter(el, i);
    });
    return g;
  }

  // ───────── create / apply / delete ─────────
  function createFrom(base, name) {
    const t = structuredClone(normalizeTheme(base));
    t.themeId = newId('my-').slice(0, 14); t.name = name.slice(0, 60); t.author = t.author && t.author !== 'TRAY' ? t.author : tr('studio.themestudio.mine'); t.formatVersion = 2;
    t.tags = [...new Set([...(base.tags || []), tr('studio.themestudio.custom')])].slice(0, 20);
    doc.mutate(tr('studio.themestudio.createTheme'), p => (p.themes ||= []).push(t));
    editing = t.themeId; render(); toast(tr('studio.themestudio.createdEveryValueCanBeChanged', { name: t.name }), 'ok');
  }
  function applyTo(where, id) {
    const pid = doc.pageId;
    if (where === 'page') doc.mutate(tr('studio.themes.applyTheme'), p => { const pg = p.pages.find(x => x.pageId === pid); if (pg) pg.themeId = id; });
    else if (where === 'all') doc.mutate(tr('studio.themes.themeForEverything'), p => p.pages.forEach(x => x.themeId = id));
    else doc.mutate(tr('studio.themestudio.ambientScreenTheme'), p => p.ambient.themeId = id);
    toast(where === 'page' ? tr('studio.themestudio.appliedToThePagePressApplyTo', { page: doc.page?.name }) : where === 'all' ? tr('studio.themestudio.applyToAllPages') : tr('studio.themestudio.applyToTheAmbientScreen'), 'ok');
  }
  async function removeTheme(t) {
    if (usage(t.themeId)) return info(tr('studio.themes.deleteTheme'), tr('studio.themestudio.somePagesOrTheAmbientScreenStill'), { icon: 'warn' });
    if (!await ask(tr('studio.themes.deleteTheme'), tr('studio.themestudio.deleteCanBeUndone', { name: t.name }), { danger: true, ok: tr('studio.shared.delete') })) return;
    doc.mutate(tr('studio.themes.deleteTheme'), p => p.themes = p.themes.filter(x => x.themeId !== t.themeId)); render();
  }
  async function importPack() {
    const f = await host('dialog.open', { filter: tr('studio.themestudio.trayThemePackTraythemeAllFiles') }); if (!f?.length) return;
    const r = await T('theme.importPack', { path: f[0] }, 600000); if (!r) return;
    const have = new Set((doc.P.themes || []).map(t => t.themeId).concat(S.catalog.themeIds));
    const added = [];
    doc.mutate(tr('studio.themestudio.importThemePack'), p => { for (const t of r.themes) { const c = structuredClone(t); if (have.has(c.themeId)) c.themeId = (c.themeId + '-' + newId('').slice(0, 4)).slice(0, 64); have.add(c.themeId); (p.themes ||= []).push(c); added.push(c.name); } });
    await refreshCache().catch(() => { });
    render();
    info(tr('studio.themestudio.themePackImported'), tr('studio.themestudio.importResult', {
      meta: `${r.meta?.name ?? ''}${r.meta?.author ? ' · ' + r.meta.author : ''}`,
      themes: added.length, names: added.join(', '), assets: r.assetsImported,
      license: r.meta?.license || tr('studio.themestudio.noLicenseShown'),
      text: r.license ? '\n\n' + r.license.slice(0, 600) : '',
      warnings: (r.issues || []).length ? '\n\n' + tr('studio.themestudio.warnings') + '\n' + r.issues.slice(0, 6).map(i => '• ' + i.message).join('\n') : '',
    }));
  }

  // ───────── editor ─────────
  function editor(id) {
    root.classList.add('split');
    let live = null; // working copy for instant preview while dragging
    const cur = () => customs().find(t => t.themeId === id);
    const commit = (what, f) => doc.mutate(what, p => { const t = p.themes.find(x => x.themeId === id); f(t); });
    const panel = h('div', { class: 'ts-panel' }), stageWrap = h('div', { class: 'ts-preview' });
    const stage = h('div', { class: 'ts-stage big' }); stageWrap.append(stage);
    let fx = null, form = 'tablet';
    root.append(h('div', { class: 'ts-editor' }, panel, h('div', { class: 'ts-right' }, h('div', { class: 'toolbar' },
      btn(tr('studio.themestudio.gallery'), () => { editing = null; render(); }, { cls: 'sm', icon: 'back' }), h('span', { class: 'tsep' }),
      seg([['tablet', tr('studio.themestudio.tablet')], ['phone', tr('studio.themestudio.phone')]], form, v => { form = v; drawPreview(true); }), h('span', { class: 'tsep' }),
      btn(tr('studio.home.currentPage'), () => applyTo('page', id), { cls: 'sm primary' }), btn(tr('studio.themes.allPages'), () => applyTo('all', id), { cls: 'sm' }), btn(tr('studio.ambient.ambientScreen'), () => applyTo('ambient', id), { cls: 'sm' }),
      h('span', { class: 'tsep' }), btn('', () => createFrom(cur(), cur().name + tr('studio.editor.copy')), { cls: 'sm icon', icon: 'dup', tip: tr('studio.themestudio.duplicate') }),
      btn('', exportPack, { cls: 'sm icon', icon: 'download', tip: tr('studio.themestudio.exportAsTraytheme') })), stageWrap,
      h('div', { class: 'stage-hint' }, tr('studio.themestudio.thePreviewRunsTheSameEngineAs')))));
    stage.addEventListener('pointerdown', e => { const tl = e.target.closest('.tdt'); const t = normalizeTheme(live || cur()); if (tl) press(tl, e.clientX, e.clientY, t); fx?.touch(e.clientX, e.clientY); });
    scope.add(() => fx?.destroy());

    function drawPreview(rebuild) {
      const t = normalizeTheme(live || cur()); if (!t) return;
      stage.dataset.form = form;
      applyTheme(stage, t);
      if (rebuild || !stage.querySelector('.ts-tiles')) { stage.querySelector('.ts-tiles')?.remove(); stage.append(tilesEl(t, false)); }
      if (!fx) { fx = createFx(stage, t, { dpr: 1.5, maxFps: 60, quality: 'max', assetUrl, isVideo: h => (S.assets.find(a => a.hash === h)?.mime || '').startsWith('video/') }); fx.start(); }
      else fx.setTheme(t);
    }
    // instant preview helper: mutate a working copy, redraw, commit later
    const preview = f => { live = structuredClone(live || cur()); f(live); drawPreview(false); };
    const done = (what, f) => { live = null; commit(what, f); };

    // ── sound reaction preview (v1.5.0): the engine sends its WASAPI loopback meter while this editor is open.
    // Without the user's visualiser consent the engine sends nothing, so an explicit demo pulse can stand in —
    // the hint under the controls says which one is running. Nothing here measures audio by itself.
    let liveAudio = false, demo = null;
    E('theme.audioStatus').then(st => { liveAudio = st?.live === true; paintAudioHint(); }).catch(() => { });
    E('theme.audioWatch', { on: true }).catch(() => { });
    scope.add(() => { E('theme.audioWatch', { on: false }).catch(() => { }); if (demo) clearInterval(demo); });
    scope.add(onEngine('theme.audio', b => { if (b) fx?.setAudio(b); }));
    const audioHint = h('div', { class: 'dim small' });
    const paintAudioHint = () => { audioHint.textContent = liveAudio ? tr('studio.themestudio.audioLiveHint') : tr('studio.themestudio.audioNeedsConsent'); };
    const startDemo = () => {
      if (demo) { clearInterval(demo); demo = null; return; }
      let t0 = performance.now();
      demo = setInterval(() => { const e = (performance.now() - t0) / 1000; const lvl = .25 + .6 * Math.pow(Math.max(0, Math.sin(e * 4.2)), 6); fx?.setAudio({ level: lvl, peak: Math.max(lvl, .5), beat: Math.abs(Math.sin(e * 4.2)) > .93 }); }, 33);
    };

    // controls
    const sec = (title, iconName, open, ...kids) => h('details', { class: 'ts-sec', open }, h('summary', null, ic(iconName), title), h('div', { class: 'ts-body' }, ...kids));
    const range = (label, val, min, max, step, onPrev, onDone, fmt = v => v) => {
      const out = h('span', { class: 'mono small ts-val' }, fmt(val));
      const r = h('input', { type: 'range', min, max, step, class: 'ts-range' }); r.value = val;
      r.addEventListener('input', () => { out.textContent = fmt(+r.value); onPrev(+r.value); });
      r.addEventListener('change', () => onDone(+r.value));
      return field(label, h('div', { class: 'row', style: { flexWrap: 'nowrap' } }, r, out));
    };
    const colorRow = (label, val, onPrev, onDone, allowNull) => {
      const p = h('input', { type: 'color' }); p.value = /^#[0-9a-f]{6}/i.test(val || '') ? val.slice(0, 7) : '#808080';
      const t = h('input', { class: 'inp mono', value: val || '', placeholder: allowNull ? tr('studio.themestudio.auto') : '#RRGGBB', style: { width: '120px' } });
      p.addEventListener('input', () => { t.value = p.value.toUpperCase(); onPrev(t.value); });
      p.addEventListener('change', () => onDone(p.value.toUpperCase()));
      t.addEventListener('change', () => { const v = t.value.trim(); if (!v && allowNull) return onDone(null); if (!/^#([0-9a-f]{6}|[0-9a-f]{8})$/i.test(v)) { t.classList.add('bad'); return; } onDone(v.toUpperCase()); });
      return field(label, h('div', { class: 'color' }, p, t, allowNull && val ? btn('', () => onDone(null), { cls: 'xs ghost', icon: 'close', tip: tr('studio.themestudio.auto') }) : null));
    };
    const pick = (label, items, val, key, setter) => field(label, select(items.map(v => [v, key[v] || v]), val, v => done(label, x => setter(x, v))));
    const chips = (items, ko, val, setter, what) => h('div', { class: 'ts-chips' }, items.map(v => h('button', { class: 'ts-chip' + (v === val ? ' on' : ''), type: 'button', onclick: () => done(what, x => setter(x, v)) }, ko[v] || v)));

    function buildPanel() {
      const t = normalizeTheme(cur()); if (!t) return;
      paintAudioHint();
      const raw = cur(), k = t.tokens, f = t.fx, tl = t.tile, m = t.motion;
      const scroll = panel.scrollTop; panel.innerHTML = '';
      const pal = h('div', { class: 'ts-pal' });
      (f.colors || []).forEach((c, i) => pal.append(h('span', { class: 'ts-sw' }, h('input', { type: 'color', value: c.slice(0, 7), oninput: e => preview(x => { x.fx.colors[i] = e.target.value.toUpperCase(); }), onchange: e => done(tr('studio.themestudio.effectColours'), x => { x.fx.colors[i] = e.target.value.toUpperCase(); }) }),
        h('button', { type: 'button', title: tr('studio.themestudio.remove'), onclick: () => done(tr('studio.themestudio.removeEffectColour'), x => x.fx.colors.splice(i, 1)) }, '×'))));
      if ((f.colors || []).length < 8) pal.append(btn(tr('studio.themestudio.addColour'), () => done(tr('studio.themestudio.addEffectColour'), x => { x.fx.colors ||= []; x.fx.colors.push(x.fx.colors.length ? x.fx.colors[x.fx.colors.length - 1] : k.accent); }), { cls: 'xs', icon: 'plus' }));
      const bgAssets = S.assets.filter(a => a.mime.startsWith('image/') || a.mime.startsWith('video/'));
      panel.append(
        h('div', { class: 'ts-title' }, h('div', { class: 'eyebrow' }, 'EDIT THEME'), text(raw.name, v => done(tr('studio.themes.themeName'), x => x.name = v.slice(0, 60) || 'THEME'), { key: 'ts-name' }),
          h('div', { class: 'row', style: { marginTop: '8px' } }, btn(tr('studio.themestudio.shuffleAtRandom'), () => done(tr('studio.themestudio.random'), x => Object.assign(x, { ...randomTheme(), themeId: x.themeId, name: x.name, author: x.author, tags: x.tags })), { cls: 'sm', icon: 'sparkle' }),
            btn(tr('studio.themestudio.coloursOnly'), () => done(tr('studio.themestudio.randomColours'), x => { const r = randomTheme(); x.tokens = { ...x.tokens, ...Object.fromEntries(COLOR_KEYS.map(([c]) => [c, r.tokens[c]])), light: r.tokens.light }; x.fx.colors = r.fx.colors; }), { cls: 'sm' }),
            btn(tr('studio.themestudio.effectOnly'), () => done(tr('studio.themestudio.randomEffect'), x => { const r = randomTheme(); x.fx = { ...x.fx, background: r.fx.background, overlay: r.fx.overlay, intensity: r.fx.intensity, speed: r.fx.speed }; x.motion = r.motion; x.tile = r.tile; }), { cls: 'sm' }))),
        sec(tr('studio.themestudio.backgroundEffect'), 'sparkle', true,
          chips(BACKGROUNDS, KO.bg, f.background, (x, v) => x.fx.background = v, tr('studio.themestudio.backgroundEffect')),
          range(tr('studio.themestudio.strength'), f.intensity, 0, 1, .01, v => preview(x => x.fx.intensity = v), v => done(tr('studio.themestudio.effectStrength'), x => x.fx.intensity = v), v => Math.round(v * 100) + '%'),
          range(tr('studio.themestudio.speed'), f.speed, 0, 4, .05, v => preview(x => x.fx.speed = v), v => done(tr('studio.themestudio.effectSpeed'), x => x.fx.speed = v), v => (+v).toFixed(2) + '×'),
          field(tr('studio.themestudio.effectPalette'), pal, 'top'), dim(tr('studio.themestudio.emptyUsesAccent13UpTo')),
          pick(tr('studio.themestudio.overlay'), OVERLAYS, f.overlay, KO.ov, (x, v) => x.fx.overlay = v),
          field(tr('studio.themestudio.audioReactive'), toggle(tr('studio.themestudio.audioReactiveHint'), f.audio?.on === true, v => { done(tr('studio.themestudio.audioReactive'), x => { x.fx.audio ||= { strength: .6, mode: 'level' }; x.fx.audio.on = v; }); buildPanel(); })),
          f.audio?.on ? field(tr('studio.themestudio.audioMode'), select([['level', tr('studio.themestudio.audioModeLevel')], ['beat', tr('studio.themestudio.audioModeBeat')], ['pulse', tr('studio.themestudio.audioModePulse')]], f.audio?.mode ?? 'level', v => done(tr('studio.themestudio.audioMode'), x => { x.fx.audio ||= { on: true, strength: .6 }; x.fx.audio.mode = v; }))) : null,
          f.audio?.on ? range(tr('studio.themestudio.audioStrength'), f.audio?.strength ?? .6, 0, 1, .01, v => preview(x => { x.fx.audio ||= { on: true, mode: 'level' }; x.fx.audio.strength = v; }), v => done(tr('studio.themestudio.audioStrength'), x => { x.fx.audio ||= { on: true, mode: 'level' }; x.fx.audio.strength = v; }), v => Math.round(v * 100) + '%') : null,
          f.audio?.on ? field(tr('studio.themestudio.audioDemo'), btn(tr('studio.themestudio.audioDemoToggle'), startDemo, { cls: 'sm', icon: 'wave' })) : null,
          f.audio?.on ? audioHint : null,
          field(tr('studio.themestudio.touchResponse'), toggle(tr('studio.themestudio.tappingTheBackgroundSendsRipplesAndSparks'), f.interactive, v => done(tr('studio.themestudio.touchResponse'), x => x.fx.interactive = v))),
          field(tr('studio.themestudio.backgroundImageVideo'), select([[null, tr('studio.shared.none')], ...bgAssets.map(a => [a.hash, a.name])], f.assetHash ?? null, v => done(tr('studio.themestudio.backgroundAsset'), x => x.fx.assetHash = v))),
          f.assetHash ? range(tr('studio.themestudio.darkenAssets'), f.assetDim, 0, .95, .01, v => preview(x => x.fx.assetDim = v), v => done(tr('studio.themestudio.darkenAssets'), x => x.fx.assetDim = v), v => Math.round(v * 100) + '%') : null),
        sec(tr('studio.themestudio.colours'), 'palette', true, ...COLOR_KEYS.map(([key, label]) => colorRow(label, raw.tokens?.[key], v => preview(x => x.tokens[key] = v), v => done(label, x => x.tokens[key] = v), key.startsWith('accent') && key !== 'accent')),
          field(tr('studio.themes.lightTheme'), toggle(tr('studio.themestudio.lightModeContrast'), k.light, v => done(tr('studio.themes.lightTheme'), x => x.tokens.light = v)))),
        sec(tr('studio.themestudio.tiles'), 'grid', true,
          h('div', { class: 'dim tiny', style: { margin: '0 0 6px' } }, tr('studio.themestudio.material')), chips(SURFACES, KO.surface, tl.surface, (x, v) => x.tile.surface = v, tr('studio.themestudio.tileMaterial')),
          h('div', { class: 'dim tiny', style: { margin: '10px 0 6px' } }, tr('studio.themestudio.shape')), chips(SHAPES, KO.shape, tl.shape, (x, v) => x.tile.shape = v, tr('studio.themestudio.tileShape')),
          range(tr('studio.themestudio.corner'), k.radius, 0, 48, 1, v => preview(x => x.tokens.radius = v), v => done(tr('studio.themestudio.corner'), x => x.tokens.radius = v), v => v + 'px'),
          range(tr('studio.themestudio.border'), tl.border, 0, 6, .5, v => preview(x => x.tile.border = v), v => done(tr('studio.themestudio.border'), x => x.tile.border = v), v => v + 'px'),
          range(tr('studio.themestudio.glassBlur'), tl.blur, 0, 40, 1, v => preview(x => x.tile.blur = v), v => done(tr('studio.themestudio.blur'), x => x.tile.blur = v), v => v + 'px'),
          range(tr('studio.themestudio.shadow'), k.shadow, 0, 5, 1, v => preview(x => x.tokens.shadow = v), v => done(tr('studio.themestudio.shadow'), x => x.tokens.shadow = v)),
          range(tr('studio.themes.spacing'), k.spacing, 0, 32, 1, v => preview(x => x.tokens.spacing = v), v => done(tr('studio.themes.spacing'), x => x.tokens.spacing = v), v => v + 'px'),
          pick(tr('studio.themestudio.icons'), ICON_STYLES, tl.iconStyle, KO.icon, (x, v) => x.tile.iconStyle = v),
          h('div', { class: 'row', style: { gap: '16px', margin: '6px 0' } }, toggle(tr('studio.themes.glow'), k.glow, v => done(tr('studio.themes.glow'), x => x.tokens.glow = v)), toggle(tr('studio.themestudio.rgbBorder'), k.rgb, v => done('RGB', x => x.tokens.rgb = v)), toggle(tr('studio.themes.outline'), k.outline, v => done(tr('studio.themes.outline'), x => x.tokens.outline = v)))),
        sec(tr('studio.themes.text'), 'type', false,
          pick(tr('studio.themestudio.font'), Object.keys(FONT_STACKS), k.font, KO.font, (x, v) => x.tokens.font = v), dim(tr('studio.themestudio.onlyFontsInstalledOnTheDeviceAre')),
          range(tr('studio.themestudio.textSize'), k.fontScale, .6, 2, .05, v => preview(x => x.tokens.fontScale = v), v => done(tr('studio.themestudio.textSize'), x => x.tokens.fontScale = v), v => Math.round(v * 100) + '%'),
          field(tr('studio.themestudio.label'), select([['none', tr('studio.themestudio.asWritten')], ['upper', tr('studio.themestudio.uppercaseLatin')]], k.labelCase, v => done(tr('studio.themestudio.labelCase'), x => x.tokens.labelCase = v)))),
        sec(tr('studio.themestudio.motion'), 'zap', true,
          h('div', { class: 'dim tiny', style: { margin: '0 0 6px' } }, tr('studio.themestudio.touchEffect')), chips(PRESSES, KO.press, m.press, (x, v) => x.motion.press = v, tr('studio.themestudio.touchEffect')),
          h('div', { class: 'dim tiny', style: { margin: '10px 0 6px' } }, tr('studio.themestudio.idleMotion')), chips(IDLES, KO.idle, m.idle, (x, v) => x.motion.idle = v, tr('studio.themestudio.idleMotion')),
          h('div', { class: 'dim tiny', style: { margin: '10px 0 6px' } }, tr('studio.themes.pageTransition')), chips(TRANSITIONS, KO.tr, m.pageTransition, (x, v) => x.motion.pageTransition = v, tr('studio.themes.pageTransition')),
          range(tr('studio.ambient.idleTime'), m.durationMs, 0, 1200, 10, v => preview(x => x.motion.durationMs = v), v => done(tr('studio.ambient.idleTime'), x => x.motion.durationMs = v), v => v + 'ms'),
          range(tr('studio.themestudio.pressSize'), m.pressScale, .8, 1, .01, v => preview(x => x.motion.pressScale = v), v => done(tr('studio.themestudio.pressSize'), x => x.motion.pressScale = v), v => Math.round(v * 100) + '%'),
          field(tr('studio.themestudio.staggerIn'), toggle(tr('studio.themestudio.tilesAppearOneByOne'), m.stagger, v => done(tr('studio.themestudio.staggerIn'), x => x.motion.stagger = v)))),
        sec(tr('studio.settings.about'), 'list', false,
          field(tr('studio.themestudio.author'), text(raw.author, v => done(tr('studio.themestudio.author'), x => x.author = v.slice(0, 80) || null))),
          field(tr('studio.themestudio.description'), text(raw.description, v => done(tr('studio.themestudio.description'), x => x.description = v.slice(0, 500) || null), { multi: true }), 'top'),
          field(tr('studio.themestudio.tags'), text((raw.tags || []).join(', '), v => done(tr('studio.themestudio.tags'), x => x.tags = v.split(',').map(s => s.trim()).filter(Boolean).slice(0, 20).map(s => s.slice(0, 24))))),
          field('ID', h('code', { class: 'mono small' }, raw.themeId))),
        sec(tr('studio.themestudio.jsonAdvanced'), 'code', false, jsonEditor()));
      panel.scrollTop = scroll;
    }
    function jsonEditor() {
      const ta = text(JSON.stringify(cur(), null, 2), () => { }, { multi: true });
      ta.style.minHeight = '320px';
      return h('div', null, dim(tr('studio.themestudio.everyValueCanBeEditedDirectlyUnknown')), ta,
        h('div', { class: 'row', style: { marginTop: '8px' } }, btn(tr('studio.themestudio.applyJSON'), () => {
          let o; try { o = JSON.parse(ta.value); } catch (e) { ta.classList.add('bad'); return toast(tr('studio.themestudio.jsonError') + e.message, 'err'); }
          if (!o || typeof o !== 'object' || Array.isArray(o)) return toast(tr('studio.themestudio.mustBeAnObject'), 'err');
          o.themeId = id; // id is fixed while editing (use 복제 for a new id)
          done(tr('studio.themestudio.themeJSON'), x => { for (const key of Object.keys(x)) delete x[key]; Object.assign(x, o); });
        }, { cls: 'sm primary' }), btn(tr('studio.themestudio.revert'), () => { ta.value = JSON.stringify(cur(), null, 2); }, { cls: 'sm' })));
    }
    async function exportPack() {
      const t = cur();
      const path = await host('dialog.save', { fileName: `${t.name}.traytheme`, filter: tr('studio.themestudio.trayThemePackTraytheme') }); if (!path) return;
      await doc.save();
      const ok = await T('theme.exportPack', { themes: [t], meta: { name: t.name, author: t.author || null, description: t.description || null, license: 'CC-BY-4.0' }, path }, 600000);
      if (ok) toast(tr('studio.themestudio.exportedOpenItOnAnotherPCWith'), 'ok');
    }
    scope.onDoc(() => { if (editing === id && cur()) { buildPanel(); drawPreview(true); } else if (editing === id) { editing = null; render(); } });
    buildPanel(); drawPreview(true);
  }
  render();
}

// ───────── random theme generator (harmonious HSL palettes) ─────────
function hsl(hh, s, l) {
  s /= 100; l /= 100; const k = n => (n + hh / 30) % 12, a = s * Math.min(l, 1 - l);
  const f = n => l - a * Math.max(-1, Math.min(k(n) - 3, Math.min(9 - k(n), 1)));
  return '#' + [f(0), f(8), f(4)].map(x => Math.round(x * 255).toString(16).padStart(2, '0')).join('').toUpperCase();
}
const pickr = a => a[Math.floor(Math.random() * a.length)];
export function randomTheme() {
  const base = Math.random() * 360, light = Math.random() < .2, scheme = pickr([[0, 40, -40], [0, 180, 30], [0, 120, 240], [0, 25, 50], [0, 150, 210]]);
  const acc = scheme.map(d => hsl((base + d + 360) % 360, 85, light ? 52 : 62));
  const bg = light ? hsl(base, 30, 95) : hsl(base, 45, 6), sf = light ? '#FFFFFF' : hsl(base, 35, 12), sf2 = light ? hsl(base, 25, 90) : hsl(base, 32, 17);
  return normalizeTheme({
    themeId: 'random', name: tr('studio.themestudio.random'), tags: [tr('studio.themestudio.random')],
    tokens: { background: bg, surface: sf, surfaceAlt: sf2, text: light ? '#141A26' : '#F4F6FC', textDim: light ? '#5E6A80' : hsl(base, 15, 65), accent: acc[0], accent2: acc[1], accent3: acc[2],
      success: '#3CCB7F', warning: '#F5B23C', danger: '#F2545B', radius: pickr([4, 10, 16, 22, 28]), spacing: 10, shadow: light ? 3 : 2, glow: !light && Math.random() < .5, rgb: Math.random() < .12,
      outline: Math.random() < .3, fontScale: 1, light, font: pickr(Object.keys(FONT_STACKS)), labelCase: Math.random() < .3 ? 'upper' : 'none' },
    motion: { pageTransition: pickr(TRANSITIONS), durationMs: pickr([180, 240, 300, 360]), pressScale: pickr([.93, .95, .97]), press: pickr(PRESSES.slice(1)), idle: pickr(IDLES), stagger: true },
    fx: { background: pickr(BACKGROUNDS.slice(1)), intensity: +(.4 + Math.random() * .5).toFixed(2), speed: +(.6 + Math.random() * .8).toFixed(2), colors: acc, overlay: Math.random() < .3 ? pickr(OVERLAYS.slice(1)) : 'none', interactive: true, assetDim: .35 },
    tile: { surface: pickr(SURFACES), shape: pickr(SHAPES), border: pickr([1, 1.5, 2]), iconStyle: pickr(ICON_STYLES), blur: 14 },
  });
}
