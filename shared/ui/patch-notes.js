// TRAY Control Deck — "what's new" overlay, shared by Studio (WebView2) and the tablet/phone player (WebView).
// One implementation for both surfaces: it only needs a t() function and a version label, and never fetches anything
// (both pages run with connect-src 'none'). Motion is rich by design — staggered cards, an orbiting glow and a short
// particle burst — but everything collapses to a plain fade when the page asks for reduced motion.

const CARDS = [
  { n: 1, icon: 'download', accent: 'var(--accent, #5b8cff)' },
  { n: 2, icon: 'globe', accent: 'var(--accent2, #3fd6e0)' },
  { n: 3, icon: 'record', accent: 'var(--accent3, #ff8a5b)' },
  { n: 4, icon: 'wave', accent: 'var(--accent, #b26bff)' },
  { n: 5, icon: 'zap', accent: 'var(--accent2, #37d58a)' },
];

// v1.6.0 card set (same layout, its own catalogue keys: patchnotes.v1_6_0.card1..5).
const CARDS_16 = [
  { n: 1, icon: 'download', accent: 'var(--accent, #5b8cff)' },
  { n: 2, icon: 'zap', accent: 'var(--accent2, #3fd6e0)' },
  { n: 3, icon: 'grid', accent: 'var(--accent, #b26bff)' },
  { n: 4, icon: 'shield', accent: 'var(--accent3, #ff8a5b)' },
  { n: 5, icon: 'activity', accent: 'var(--accent2, #37d58a)' },
];

/** Which catalogue prefix the overlay speaks: the newest set for this build, the 1.5 set for older ones. */
function prefixFor(version) {
  return String(version || '').startsWith('1.6') ? 'patchnotes.v1_6_0.' : 'patchnotes.v1_5_0.';
}

const ICONS = {
  download: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M12 3v12"/><path d="m7 11 5 5 5-5"/><path d="M4 20h16"/></svg>',
  globe: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8"><circle cx="12" cy="12" r="9"/><path d="M3 12h18M12 3c2.6 3 2.6 15 0 18M12 3c-2.6 3-2.6 15 0 18"/></svg>',
  record: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8"><circle cx="12" cy="12" r="7"/><circle cx="12" cy="12" r="3" fill="currentColor" stroke="none"/></svg>',
  wave: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"><path d="M3 12h2l2-6 3 12 3-9 2 5h2l2-3h3"/></svg>',
  zap: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round"><path d="M13 2 4 14h7l-1 8 9-12h-7z"/></svg>',
  spark: '<svg viewBox="0 0 24 24" fill="currentColor"><path d="M12 2l1.6 4.9L18 8.5l-4.4 1.6L12 15l-1.6-4.9L6 8.5l4.4-1.6z"/></svg>',
};

const reducer = () => { try { return matchMedia('(prefers-reduced-motion: reduce)').matches; } catch { return false; } };

/** True when this build's patch notes have not been shown yet. */
export function patchNotesPending(storage, key, version) {
  try { return String(storage.getItem(key) || '') !== String(version || ''); } catch { return false; }
}
export function markPatchNotesSeen(storage, key, version) {
  try { storage.setItem(key, String(version || '')); } catch { }
}

/**
 * Shows the overlay. opts: { t, version, reduced, onClose, again }
 * Returns a close function. Re-opening later is the same call with { again: true }.
 */
export function showPatchNotes(opts) {
  const t = opts.t;
  const version = opts.version || '';
  const P = prefixFor(version);
  const reduced = opts.reduced ?? reducer();
  const host = document.createElement('div');
  host.className = 'pn-overlay' + (reduced ? ' pn-reduced' : '');
  host.setAttribute('role', 'dialog');
  host.setAttribute('aria-modal', 'true');
  host.setAttribute('aria-label', t(P + 'title'));

  const canvas = document.createElement('canvas');
  canvas.className = 'pn-particles';
  host.append(canvas);
  for (let i = 0; i < 3; i++) {
    const orb = document.createElement('i');
    orb.className = 'pn-orb pn-orb' + (i + 1);
    host.append(orb);
  }

  const panel = document.createElement('div');
  panel.className = 'pn-panel';
  const hero = document.createElement('div');
  hero.className = 'pn-hero';
  hero.innerHTML = `<span class="pn-eyebrow">${esc(t(P + 'eyebrow'))}</span>` +
    `<h1 class="pn-title"><b>${esc(t(P + 'title'))}</b><i>${esc(version)}</i></h1>` +
    `<p class="pn-sub">${esc(t(P + 'subtitle', { version }))}</p>`;
  panel.append(hero);

  const grid = document.createElement('div');
  grid.className = 'pn-grid';
  const cards = P === 'patchnotes.v1_6_0.' ? CARDS_16 : CARDS;
  cards.forEach((c, i) => {
    const card = document.createElement('article');
    card.className = 'pn-card';
    card.style.setProperty('--i', i);
    card.style.setProperty('--c', c.accent);
    card.innerHTML = `<span class="pn-ic">${ICONS[c.icon] || ICONS.spark}</span>` +
      `<h3>${esc(t(P + 'card' + c.n + '.title'))}</h3>` +
      `<p>${esc(t(P + 'card' + c.n + '.body'))}</p>`;
    grid.append(card);
  });
  panel.append(grid);

  const foot = document.createElement('div');
  foot.className = 'pn-foot';
  const chips = document.createElement('div');
  chips.className = 'pn-chips';
  chips.innerHTML = ['ko', 'en', 'ja', 'zh-CN'].map(l => `<span class="pn-chip">${esc(t(P + 'lang.' + (l === 'zh-CN' ? 'zh' : l)))}</span>`).join('');
  const cta = document.createElement('button');
  cta.className = 'pn-cta';
  cta.textContent = t(P + 'cta');
  foot.append(chips, cta);
  panel.append(foot);
  host.append(panel);

  let closed = false;
  const close = () => {
    if (closed) return;
    closed = true;
    host.classList.add('pn-out');
    stopParticles();
    setTimeout(() => { host.remove(); opts.onClose?.(); }, reduced ? 120 : 420);
  };
  cta.onclick = close;
  host.addEventListener('keydown', e => { if (e.key === 'Escape') close(); });
  document.body.append(host);
  requestAnimationFrame(() => host.classList.add('pn-in'));

  // ── particle burst: short, capped, stops when the overlay closes ──────────
  let raf = 0, running = !reduced;
  const parts = [];
  function resize() { canvas.width = innerWidth * Math.min(devicePixelRatio || 1, 2); canvas.height = innerHeight * Math.min(devicePixelRatio || 1, 2); }
  function seed() {
    const n = Math.min(90, Math.round((innerWidth * innerHeight) / 24000));
    const colors = ['#5b8cff', '#3fd6e0', '#ff8a5b', '#b26bff', '#37d58a', '#ffffff'];
    for (let i = 0; i < n; i++) parts.push({
      x: Math.random() * canvas.width, y: Math.random() * canvas.height * .6 - 20, vx: (Math.random() - .5) * 12 * (canvas.width / 1200),
      vy: .5 + Math.random() * 1.6, r: .6 + Math.random() * 2.2, c: colors[(Math.random() * colors.length) | 0], a: .25 + Math.random() * .55, ph: Math.random() * 6.28,
    });
  }
  let t0 = 0;
  function frame(now) {
    if (!running) return;
    if (!t0) t0 = now;
    const age = (now - t0) / 1000;
    const ctx = canvas.getContext('2d');
    ctx.clearRect(0, 0, canvas.width, canvas.height);
    for (const p of parts) {
      p.y += p.vy * (canvas.height / 800); p.x += p.vx * .35 + Math.sin(age * 1.4 + p.ph) * .4;
      if (p.y > canvas.height + 10) { p.y = -10; p.x = Math.random() * canvas.width; }
      ctx.globalAlpha = p.a * Math.max(0, 1 - age / 26);
      ctx.fillStyle = p.c;
      ctx.beginPath(); ctx.arc(p.x, p.y, p.r * (canvas.width / 1200 + .6), 0, 6.283); ctx.fill();
    }
    ctx.globalAlpha = 1;
    raf = requestAnimationFrame(frame);
  }
  function stopParticles() { running = false; cancelAnimationFrame(raf); }
  if (!reduced) { resize(); seed(); raf = requestAnimationFrame(frame); addEventListener('resize', resize, { once: true }); }
  return close;
}

function esc(s) {
  return String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
}
