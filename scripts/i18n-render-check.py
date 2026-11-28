#!/usr/bin/env python3
"""English/Japanese/Chinese render check for the Studio HTML UI and the deck (tablet/phone) UI.

Renders every screen in a headless Chromium against the preview mock host, then asserts that:
  * the visible text contains no Hangul (가-힣) in a non-Korean language,
  * title / placeholder / aria-label attributes contain no Hangul,
  * the page raised no JavaScript errors (pageerror) and no console errors,
and saves a screenshot per screen to evidence/i18n-preview/.

Usage:
  python3 scripts/i18n-render-check.py [--lang en|ja|zh-CN] [--only studio|deck] [--keep]
Exit code is non-zero when any screen fails, so it can gate a release.

Requires Playwright for Python (`pip install playwright && playwright install chromium`). The
container used during development keeps the Chromium system libraries in work/tray-control-deck/libs;
set I18N_LD_LIBRARY_PATH to that folder if Chromium cannot start.
"""
import argparse
import json
import os
import re
import sys
import threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
STUDIO_UI = os.path.join(ROOT, 'windows/src/TrayDeck.Studio/ui')
DECK_UI = os.path.join(ROOT, 'android/app/src/main/assets/ui')
FX = os.path.join(ROOT, 'themes/runtime')
SHARED_UI = os.path.join(ROOT, 'shared/ui')
EVIDENCE = os.path.join(ROOT, 'evidence/i18n-preview')
HAN = re.compile('[\uac00-\ud7a3]')

STUDIO_SCREENS = ['home', 'library', 'sensors', 'media', 'macros', 'automation', 'themes', 'ambient',
                  'connect', 'data', 'logs', 'settings', 'editor']
DECK_SCREENS = ['deck', 'widgets', 'offline', 'pair']

MIME = {'.html': 'text/html; charset=utf-8', '.js': 'text/javascript; charset=utf-8', '.css': 'text/css; charset=utf-8',
        '.svg': 'image/svg+xml', '.png': 'image/png', '.json': 'application/json; charset=utf-8'}


class Handler(BaseHTTPRequestHandler):
    root = STUDIO_UI

    def log_message(self, *a):
        pass

    def do_GET(self):
        path = self.path.split('?')[0]
        rel = path.lstrip('/')
        if rel == 'fx/builtin-themes.js':
            # Gradle writes this file into the APK at build time; the preview builds it here the same way.
            themes = []
            for f in sorted(os.listdir(os.path.join(ROOT, 'themes/builtin'))):
                if f.endswith('.json'):
                    themes.append(open(os.path.join(ROOT, 'themes/builtin', f), encoding='utf-8').read().strip())
            body = ('// generated from themes/builtin — preview copy\nexport default [\n' + ',\n'.join(themes) + '\n];\n').encode()
            self.send_response(200)
            self.send_header('Content-Type', 'text/javascript; charset=utf-8')
            self.send_header('Content-Length', str(len(body)))
            self.end_headers()
            self.wfile.write(body)
            return
        if rel.startswith('fx/'):
            full = os.path.join(FX, rel[3:])
            if not os.path.isfile(full):
                # shared overlay files are copied into ui/fx (or the APK) at build time
                full = os.path.join(SHARED_UI, rel[3:])
        elif rel.startswith('patch-notes.'):
            full = os.path.join(SHARED_UI, rel)
        else:
            full = os.path.join(self.root, rel)
        if not os.path.isfile(full):
            self.send_response(404)
            self.end_headers()
            return
        body = open(full, 'rb').read()
        self.send_response(200)
        self.send_header('Content-Type', MIME.get(os.path.splitext(full)[1], 'application/octet-stream'))
        self.send_header('Content-Length', str(len(body)))
        self.end_headers()
        self.wfile.write(body)


def serve(root):
    handler = type('H', (Handler,), {'root': root})
    srv = ThreadingHTTPServer(('127.0.0.1', 0), handler)
    threading.Thread(target=srv.serve_forever, daemon=True).start()
    return srv, srv.server_address[1]


def studio_init_script(profile, actions, themes, start, lang='en'):
    mock = open(os.path.join(ROOT, 'windows/ui-preview/mock-host.js'), encoding='utf-8').read()
    return (f'window.__PROFILE__={profile};window.__ACTIONS__={actions};window.__THEMES__={themes};'
            f'window.__START__={json.dumps(start)};window.__TRAY_DEV__=true;window.__PREVIEW_LANG__={json.dumps(lang)};\n{mock}')


def deck_init_script(lang='en'):
    mock = open(os.path.join(ROOT, 'android/ui-preview/mock-bridge.js'), encoding='utf-8').read()
    profile = open(os.path.join(ROOT, 'protocol/fixtures/default-profile.json'), encoding='utf-8').read()
    return f'window.__PROFILE__={profile};window.__TRAY_DEV__=true;window.__PREVIEW_LANG__={json.dumps(lang)};\n{mock}'


def scan(page):
    """Return (hangul_texts, hangul_attrs, js_errors) for the current page."""
    return page.evaluate("""() => {
      const han = /[\\uac00-\\ud7a3]/;
      const text = [];
      const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
      let n;
      while ((n = walker.nextNode())) {
        const t = (n.nodeValue || '').trim();
        if (t && han.test(t) && n.parentElement && !n.parentElement.closest('[aria-hidden="true"]')) text.push(t.slice(0, 120));
      }
      const attrs = [];
      for (const el of document.querySelectorAll('[title],[placeholder],[aria-label],[alt]')) {
        for (const a of ['title', 'placeholder', 'aria-label', 'alt']) {
          const v = el.getAttribute(a);
          if (v && han.test(v)) attrs.push(a + '=' + v.slice(0, 120));
        }
      }
      return { text: [...new Set(text)], attrs: [...new Set(attrs)] };
    }""")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--lang', default='en', choices=['en', 'ja', 'zh-CN'])
    ap.add_argument('--only', default='all', choices=['all', 'studio', 'deck'])
    ap.add_argument('--wait', type=int, default=2200)
    args = ap.parse_args()

    libs = os.environ.get('I18N_LD_LIBRARY_PATH')
    if libs and libs not in os.environ.get('LD_LIBRARY_PATH', ''):
        os.environ['LD_LIBRARY_PATH'] = libs + ((':' + os.environ['LD_LIBRARY_PATH']) if os.environ.get('LD_LIBRARY_PATH') else '')
        os.execv(sys.executable, [sys.executable] + sys.argv)

    from playwright.sync_api import sync_playwright

    os.makedirs(EVIDENCE, exist_ok=True)
    results = []
    srv, port = serve(STUDIO_UI)
    deck_srv, deck_port = serve(DECK_UI)
    profile = open(os.path.join(ROOT, 'protocol/fixtures/default-profile.json'), encoding='utf-8').read()
    actions = open(os.path.join(ROOT, 'windows/ui-preview/actions.json'), encoding='utf-8').read()
    themes = open(os.path.join(ROOT, 'themes/lab/builtin-themes.json'), encoding='utf-8').read()

    with sync_playwright() as pw:
        browser = pw.chromium.launch()

        def render(name, url, init, shot, wait=None):
            ctx = browser.new_context(viewport={'width': 1520, 'height': 900}, device_scale_factor=1, color_scheme='dark')
            errors = []
            page = ctx.new_page()
            page.on('pageerror', lambda e: errors.append('pageerror: ' + str(e).split('\n')[0]))
            page.on('console', lambda m: errors.append('console: ' + m.text[:200]) if m.type == 'error' else None)
            page.add_init_script(init)
            page.goto(url)
            page.wait_for_timeout(wait or args.wait)
            if shot:
                try:
                    shot(page)
                    page.wait_for_timeout(400)
                except Exception as e:  # a screen-shaping step that failed is itself a finding
                    errors.append('step: ' + str(e).split('\n')[0])
            found = scan(page)
            page.screenshot(path=os.path.join(EVIDENCE, name + '.png'))
            ctx.close()
            results.append(dict(name=name, text=found['text'], attrs=found['attrs'], errors=errors))
            ok = not found['text'] and not found['attrs'] and not errors
            print(('PASS ' if ok else 'FAIL ') + name + ('' if ok else f"  text={len(found['text'])} attrs={len(found['attrs'])} errors={len(errors)}"))

        if args.only in ('all', 'studio'):
            for screen in STUDIO_SCREENS:
                def shot(page, screen=screen):
                    if screen == 'macroflow':
                        node = page.locator('.mf-node')
                        if node.count():
                            node.first.click()
                render(f'studio-{args.lang}-{screen}', f'http://127.0.0.1:{port}/index.html?lang={args.lang}&start={screen}',
                       studio_init_script(profile, actions, themes, screen, args.lang), shot)

        if args.only in ('all', 'deck'):
            for screen in DECK_SCREENS:
                def deck_shot(page, screen=screen):
                    if screen == 'settings':
                        page.click('#tSet')
                render(f'deck-{args.lang}-{screen}', f'http://127.0.0.1:{deck_port}/index.html?lang={args.lang}&s={screen}',
                       deck_init_script(args.lang), deck_shot, wait=3200)

        browser.close()
    srv.shutdown()
    deck_srv.shutdown()

    failed = [r for r in results if r['text'] or r['attrs'] or r['errors']]
    report = dict(lang=args.lang, total=len(results), failed=len(failed), results=results)
    with open(os.path.join(EVIDENCE, f'report-{args.lang}.json'), 'w', encoding='utf-8') as f:
        json.dump(report, f, ensure_ascii=False, indent=1)
    print(f"\n{len(results) - len(failed)}/{len(results)} screens clean in {args.lang}; screenshots in evidence/i18n-preview/")
    for r in failed[:6]:
        print(' -', r['name'], '|', (r['text'][:3] + r['attrs'][:2] + r['errors'][:2]))
    return 1 if failed else 0


if __name__ == '__main__':
    sys.exit(main())
