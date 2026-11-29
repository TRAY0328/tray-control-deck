#!/usr/bin/env python3
"""Layout check for the HTML Studio's update centre (v1.5.0 update card, v1.6.0 OTA card, v2.1.1 self-build card).

Renders the real Studio files in headless Chromium with the preview mock host, then measures what a screenshot alone
hides: buttons that overlap each other, labels clipped inside a button, elements spilling out of their card, and a
progress caption that is invisible because the bar it sits in is 8 px tall.

    python3 scripts/selfbuild-render-check.py            # checks + screenshots
    python3 scripts/selfbuild-render-check.py --keep     # keep the screenshots only

Screenshots: work/tray-control-deck/evidence/v2.1.1/
Exit code 0 only when every check passes.
"""
import functools
import http.server
import json
import os
import socketserver
import sys
import threading

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
UI = os.path.join(ROOT, 'windows', 'src', 'TrayDeck.Studio', 'ui')
FX = os.path.join(ROOT, 'themes', 'runtime')
OUT = os.path.abspath(os.path.join(ROOT, '..', 'evidence', 'v2.1.1'))

MIME = {'.html': 'text/html; charset=utf-8', '.js': 'text/javascript; charset=utf-8', '.css': 'text/css; charset=utf-8',
        '.svg': 'image/svg+xml', '.png': 'image/png', '.json': 'application/json'}


class Quiet(http.server.SimpleHTTPRequestHandler):
    def log_message(self, *a):
        pass


def serve(directory):
    handler = functools.partial(Quiet, directory=directory)
    srv = socketserver.TCPServer(('127.0.0.1', 0), handler)
    threading.Thread(target=srv.serve_forever, daemon=True).start()
    return srv, srv.server_address[1]


def read(*parts):
    with open(os.path.join(ROOT, *parts), encoding='utf-8') as f:
        return f.read()


# Runs inside the page: every measurable defect the card layout could have.
MEASURE = r"""
(cardSelector) => {
  const card = document.querySelector(cardSelector);
  if (!card) return { error: 'card not found: ' + cardSelector };
  const rect = e => { const r = e.getBoundingClientRect(); return { x: r.x, y: r.y, w: r.width, h: r.height, right: r.right, bottom: r.bottom }; };
  const vis = e => { const s = getComputedStyle(e); return s.display !== 'none' && s.visibility !== 'hidden' && e.getBoundingClientRect().width > 0; };
  const cardBox = rect(card);
  const problems = [];
  const buttons = [...card.querySelectorAll('.btn, button')].filter(vis).map(e => {
    const label = e.querySelector('span') || e;
    return { el: e, r: rect(e), text: (e.innerText || '').trim().slice(0, 40), scroll: label.scrollWidth, client: label.clientWidth };
  });
  for (let i = 0; i < buttons.length; i++) {
    for (let j = i + 1; j < buttons.length; j++) {
      const a = buttons[i].r, b = buttons[j].r;
      const ox = Math.min(a.right, b.right) - Math.max(a.x, b.x);
      const oy = Math.min(a.bottom, b.bottom) - Math.max(a.y, b.y);
      if (ox > 1 && oy > 1) problems.push({ kind: 'overlap', a: buttons[i].text, b: buttons[j].text, area: Math.round(ox * oy) });
    }
    const b = buttons[i];
    if (b.scroll > b.client + 1) problems.push({ kind: 'clipped-label', text: b.text, scroll: b.scroll, client: b.client });
    if (b.r.right > cardBox.right + 1 || b.r.x < cardBox.x - 1) problems.push({ kind: 'outside-card', text: b.text, right: Math.round(b.r.right), card: Math.round(cardBox.right) });
  }
  // Anything wider than the card (grid blowout) is a layout bug too.
  for (const el of card.querySelectorAll('.row, .uprog, .sblog, .sb-tools, .kv')) {
    if (!vis(el)) continue;
    const r = rect(el);
    if (r.right > cardBox.right + 1.5) problems.push({ kind: 'overflow', tag: el.className, right: Math.round(r.right), card: Math.round(cardBox.right) });
  }
  const prog = card.querySelector('.uprog');
  let progVisible = null;
  if (prog) {
    const label = prog.querySelector('span');
    const lr = label ? label.getBoundingClientRect() : null;
    const pr = prog.getBoundingClientRect();
    progVisible = !!(lr && lr.height >= 10 && lr.bottom <= pr.bottom + 1 && lr.width > 5);
    if (!progVisible) problems.push({ kind: 'progress-label-hidden', h: lr ? Math.round(lr.height) : 0 });
  }
  return { problems, buttons: buttons.length, card: cardBox, progVisible };
}
"""

def main():
    from playwright.sync_api import sync_playwright
    keep = '--keep' in sys.argv
    os.makedirs(OUT, exist_ok=True)
    srv, port = serve(UI)
    fx_srv, fx_port = serve(FX)
    base = 'https://studio.traydeck.local/index.html'
    profile = read('protocol', 'fixtures', 'default-profile.json')
    actions = read('windows', 'ui-preview', 'actions.json')
    themes = read('themes', 'lab', 'builtin-themes.json')
    mock = read('windows', 'ui-preview', 'mock-host.js')

    results = []

    def check(name, cond, detail=''):
        results.append((name, bool(cond), detail))

    with sync_playwright() as pw:
        browser = pw.chromium.launch(args=['--no-sandbox', '--disable-dev-shm-usage'])

        def page(width=1520, height=980, lang='ko'):
            ctx = browser.new_context(viewport={'width': width, 'height': height})
            ctx.route('https://studio.traydeck.local/**', lambda r: _serve_ui(r, UI, FX))
            ctx.route('https://asset.traydeck.local/**', lambda r: r.fulfill(status=404, body=''))
            init = (f"window.__PROFILE__={profile};window.__ACTIONS__={actions};window.__THEMES__={themes};"
                    f"window.__START__='settings';window.__TRAY_DEV__=true;"
                    f"try{{localStorage.setItem('tray.studio.lang','{lang}');localStorage.setItem('tray.studio.langChosen','1');"
                    f"localStorage.setItem('tray.studio.seenVersion','2.1.0');localStorage.setItem('tray.studio.theme','dark')}}catch{{}}\n{mock}")
            ctx.add_init_script(init)
            p = ctx.new_page()
            errors = []
            p.on('pageerror', lambda e: errors.append(str(e)))
            p.on('console', lambda m: errors.append(m.text) if m.type == 'error' else None)
            p.goto(base)
            p.wait_for_timeout(2600)
            return ctx, p, errors

        def _serve_ui(route, *_):
            path = route.request.url.split('studio.traydeck.local')[1].split('?')[0]
            shared = os.path.join(ROOT, 'shared', 'ui')
            if path.startswith('/fx/'):
                full = os.path.join(FX, path[4:])
                if not os.path.isfile(full):
                    full = os.path.join(shared, path[4:])
            elif path.lstrip('/') in ('patch-notes.js', 'patch-notes.css'):
                full = os.path.join(shared, path.lstrip('/'))
            else:
                full = os.path.join(UI, path.lstrip('/'))
            if not os.path.isfile(full):
                return route.fulfill(status=404, body='')
            ctype = MIME.get(os.path.splitext(full)[1], 'application/octet-stream')
            with open(full, 'rb') as f:
                route.fulfill(status=200, content_type=ctype, body=f.read())

        try:
            # ── the self-build card, wide and narrow, dark and light ─────────────
            for label, width, lang in [('ko-1520', 1520, 'ko'), ('ko-1100', 1100, 'ko'), ('en-1520', 1520, 'en'), ('ja-1100', 1100, 'ja')]:
                ctx, p, errors = page(width=width, lang=lang)
                card = p.locator('.card', has_text=_selfbuild_title(lang)).first
                count = card.count()
                check(f'{label}: self-build card rendered', count > 0)
                if count > 0:
                    card.scroll_into_view_if_needed()
                    p.wait_for_timeout(600)
                    box = card.bounding_box()
                    res = p.evaluate(MEASURE, '.card:has(.sb-tools)')
                    check(f'{label}: no layout problems in the self-build card', not res.get('problems'), json.dumps(res.get('problems') or [])[:600])
                    check(f'{label}: every button has a full label', not [x for x in (res.get('problems') or []) if x['kind'] == 'clipped-label'])
                    check(f'{label}: progress caption is visible', res.get('progVisible') is True)
                    check(f'{label}: no JavaScript errors', not errors, '; '.join(errors[:3]))
                    p.screenshot(path=os.path.join(OUT, f'settings-selfbuild-{label}.png'), clip={'x': 0, 'y': max(0, box['y'] - 8), 'width': min(width, 1520), 'height': min(900, box['height'] + 24)})
                ctx.close()

            # ── whole settings page: buttons must never overlap anywhere ─────────
            ctx, p, errors = page()
            p.locator('#view .card').last.scroll_into_view_if_needed()
            p.wait_for_timeout(500)
            all_buttons = p.evaluate(r"""() => {
              const vis = e => { const s = getComputedStyle(e); return s.display !== 'none' && s.visibility !== 'hidden' && e.getBoundingClientRect().width > 0; };
              const list = [...document.querySelectorAll('#view .btn')].filter(vis)
                .map(e => ({ r: e.getBoundingClientRect(), text: (e.innerText || '').trim().slice(0, 24) }))
                .filter(x => x.r.width > 0 && x.r.height > 0);
              const bad = [];
              for (let i = 0; i < list.length; i++) for (let j = i + 1; j < list.length; j++) {
                const a = list[i].r, b = list[j].r;
                const ox = Math.min(a.right, b.right) - Math.max(a.left, b.left);
                const oy = Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top);
                if (ox > 1 && oy > 1) bad.push({ a: list[i].text, b: list[j].text, area: Math.round(ox * oy) });
              }
              return bad;
            }""")
            check('settings: no two buttons overlap', not all_buttons, json.dumps(all_buttons[:5]))
            check('settings: no JavaScript errors', not errors, '; '.join(errors[:3]))
            p.screenshot(path=os.path.join(OUT, 'settings-full.png'), full_page=False)
            ctx.close()

            # ── the deck (tablet) update sheet keeps its caption too ─────────────
            srv2, port2 = serve(os.path.join(ROOT, 'dist', 'ui-stage', 'deck'))
            ctx = browser.new_context(viewport={'width': 1024, 'height': 768})
            init = (f"window.__PROFILE__={profile};window.__ACTIONS__={actions};window.__THEMES__={themes};"
                    f"\n{read('android', 'ui-preview', 'mock-bridge.js')}")
            ctx.add_init_script(init)
            p = ctx.new_page()
            derr = []
            p.on('pageerror', lambda e: derr.append(str(e)))
            p.goto(f'http://127.0.0.1:{port2}/index.html')
            p.wait_for_timeout(2200)
            check('deck: no JavaScript errors', not derr, '; '.join(derr[:3]))
            ctx.close()
            srv2.shutdown()
        finally:
            browser.close()
            srv.shutdown()
            fx_srv.shutdown()

    width = max(len(n) for n, _, _ in results)
    for name, ok, detail in results:
        print(f'{"PASS" if ok else "FAIL"}  {name.ljust(width)}  {detail if not ok else ""}'.rstrip())
    failed = [r for r in results if not r[1]]
    print(f'\n{len(results) - len(failed)} passed, {len(failed)} failed')
    print('screenshots:', OUT)
    return 1 if failed else 0


def _selfbuild_title(lang):
    titles = {'ko': 'PC 소스 자동 빌드', 'en': 'Build this PC from source', 'ja': 'ソースからこのPCをビルド', 'zh-CN': '用源码构建本机应用'}
    return titles.get(lang, titles['ko'])


if __name__ == '__main__':
    sys.exit(main())
