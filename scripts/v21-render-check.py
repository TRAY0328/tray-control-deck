#!/usr/bin/env python3
"""Headless Chromium check + screenshots for the v2.1.0 surfaces (the real deck files, the preview bridge mock).

Opens each new surface, asserts it actually rendered and that the calls it makes reached the mock bridge, then saves
screenshots to work/tray-control-deck/evidence/v2.1.0/. A JavaScript error fails the run.

Also runs one "old APK" pass: the bridge mock with every v2.1 method removed, which is what a v2.0.0 APK does with
this OTA bundle. Nothing may throw; the voice/air-mouse/file surfaces must say what is missing.

    python3 scripts/v21-render-check.py
"""
import functools
import http.server
import json
import os
import socketserver
import subprocess
import sys
import threading

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
STAGE = os.path.join(ROOT, 'dist', 'ui-stage')
OUT = os.path.abspath(os.path.join(ROOT, '..', 'evidence', 'v2.1.0'))


class Quiet(http.server.SimpleHTTPRequestHandler):
    def log_message(self, *a):
        pass

    def handle(self):
        try:
            super().handle()
        except (BrokenPipeError, ConnectionResetError):
            pass


def serve(directory):
    handler = functools.partial(Quiet, directory=directory)
    srv = socketserver.TCPServer(('127.0.0.1', 0), handler)
    threading.Thread(target=srv.serve_forever, daemon=True).start()
    return srv, srv.server_address[1]


def read(*parts):
    with open(os.path.join(ROOT, *parts), encoding='utf-8') as f:
        return f.read()


def main():
    from playwright.sync_api import sync_playwright
    os.makedirs(OUT, exist_ok=True)
    subprocess.run([sys.executable, os.path.join(ROOT, 'scripts', 'build-web-bundle.py'), '--stage-ui', STAGE], check=True)
    srv, port = serve(os.path.join(STAGE, 'deck'))
    base = f'http://127.0.0.1:{port}/index.html'
    profile = read('protocol', 'fixtures', 'default-profile.json')
    mock = read('android', 'ui-preview', 'mock-bridge.js')
    # The "old APK" pass: the same mock with every v2.1 bridge method removed.
    strip = """
      for (const m of ['voiceAvailable','voiceStart','voiceStop','motionAvailable','motionStart','motionStop','powerState',
                       'fileBegin','fileChunk','fileFinish','fileCancel','notify','live','liveFire']) {
        try { delete window.TrayNative.call.__v21; } catch {}
      }
      const origCall = window.TrayNative.call.bind(window.TrayNative);
      window.TrayNative.call = (method, args) => {
        if (['voiceAvailable','voiceStart','voiceStop','motionAvailable','motionStart','motionStop','powerState',
             'fileBegin','fileChunk','fileFinish','fileCancel','notify','live','liveFire'].includes(method)) return null;
        return origCall(method, args);
      };
    """
    errors, shots, checks = [], [], []

    def ok(name, cond, detail=''):
        checks.append((name, bool(cond), detail))
        if not cond:
            errors.append(f'{name} FAILED {detail}')

    with sync_playwright() as pw:
        browser = pw.chromium.launch(args=['--no-sandbox', '--disable-dev-shm-usage', '--autoplay-policy=no-user-gesture-required'])

        def page(lang='ko', mobile=False, old_apk=False, viewport=None):
            vp = viewport or ({'width': 430, 'height': 900} if mobile else {'width': 1333, 'height': 820})
            ctx = browser.new_context(viewport=vp, device_scale_factor=2 if mobile else 1.5, is_mobile=mobile,
                                      has_touch=True, locale='ko-KR')
            ctx.add_init_script("try{localStorage.setItem('tray.deck.lang','%s');}catch{}" % lang)
            ctx.add_init_script(f"window.__TRAY_DEV__ = true; window.__PROFILE__ = {profile};\nwindow.__PREVIEW_LANG__ = '{lang}';\n{mock}\n{strip if old_apk else ''}")
            p = ctx.new_page()
            p.on('pageerror', lambda e: errors.append(f'pageerror: {e}'))
            p.on('console', lambda m: errors.append(f'console: {m.text}') if m.type == 'error' else None)
            p.goto(f'{base}?s=deck&lang={lang}')
            p.wait_for_timeout(2000)
            return ctx, p

        def shot(p, name):
            path = os.path.join(OUT, name + '.png')
            p.screenshot(path=path)
            shots.append(name)

        def open_tool(p, tool):
            p.click('#tSet'); p.wait_for_timeout(450)
            p.click('#tool-' + tool); p.wait_for_timeout(900)

        # ── 1. deck with the new top-bar mic + cooldown/standby tiles ──
        ctx, p = page()
        ok('deck tiles render', p.locator('.tile').count() > 20)
        ok('mic button present', p.locator('#tMic').count() == 1)
        ok('all nine tools listed', p.locator('#tSet').count() == 1)
        p.click('#tSet'); p.wait_for_timeout(500)
        for tid in ('voice', 'air', 'files', 'market', 'standby', 'cooldown', 'obs', 'layout', 'trig'):
            ok(f'tool {tid}', p.locator('#tool-' + tid).count() == 1)
        shot(p, 'v21-00-tools')
        p.mouse.click(20, 20); p.wait_for_timeout(300)

        # ── 2. voice ──
        open_tool(p, 'voice')
        ok('voice sheet', p.locator('#v21Voice').count() == 1)
        ok('voice command list', p.locator('.v21cmd').count() >= 3, str(p.locator('.v21cmd').count()))
        p.click('#v21VoiceTest'); p.wait_for_timeout(900)
        ok('voice match chip', p.locator('#v21Chips .v21chip').count() >= 1)
        called = p.evaluate("(window.__calls||[]).filter(c => c[0]==='live' && c[1]==='voice.run').length")
        ok('voice.run reached the PC', called >= 1)
        shot(p, 'v21-01-voice')
        p.mouse.click(20, 20); p.wait_for_timeout(400)

        # ── 3. air mouse + laser ──
        open_tool(p, 'air')
        ok('air mouse pad', p.locator('#v21Air').count() == 1)
        p.click('#v21Gyro'); p.wait_for_timeout(700)
        ok('gyro state shown', 'on' in (p.locator('#v21AirState').get_attribute('class') or '') or '이동' in p.locator('#v21AirState').inner_text() or 'Moving' in p.locator('#v21AirState').inner_text())
        p.click('#v21Laser'); p.wait_for_timeout(300)
        ok('laser command sent', p.evaluate("(window.__calls||[]).some(c => c[1]==='laser.on')"))
        shot(p, 'v21-02-airmouse')
        p.click('#v21AirClose'); p.wait_for_timeout(500)

        # ── 4. file explorer + PC lock ──
        open_tool(p, 'files')
        p.wait_for_timeout(500)
        ok('file rows', p.locator('.v21file').count() >= 4, str(p.locator('.v21file').count()))
        ok('breadcrumb', p.locator('#v21Crumb button').count() >= 2)
        shot(p, 'v21-03-files')
        p.click('#v21Lock'); p.wait_for_timeout(400)
        ok('lock confirm dialog', p.locator('.dialog').count() == 1)
        shot(p, 'v21-04-lock')
        p.click('.dialog [data-v="1"]'); p.wait_for_timeout(500)
        ok('pc.lock sent', p.evaluate("(window.__calls||[]).some(c => c[1]==='pc.lock')"))
        p.mouse.click(20, 20); p.wait_for_timeout(300)
        p.mouse.click(20, 20); p.wait_for_timeout(300)

        # ── 5. marketplace ──
        open_tool(p, 'market')
        p.wait_for_timeout(600)
        ok('market cards', p.locator('.v21card').count() >= 6, str(p.locator('.v21card').count()))
        ok('market previews', p.locator('.v21pg i').count() > 20)
        p.click('#v21Cats .v21cat >> nth=3'); p.wait_for_timeout(500)
        shot(p, 'v21-05-market')
        p.click('#v21Export'); p.wait_for_timeout(400)
        ok('share code filled', len(p.locator('#v21Code').input_value()) > 10)
        p.mouse.click(20, 20); p.wait_for_timeout(400)

        # ── 6. cooldowns ──
        open_tool(p, 'cooldown')
        p.wait_for_timeout(500)
        ok('cooldown buttons', p.locator('.v21cd').count() >= 6, str(p.locator('.v21cd').count()))
        p.locator('.v21cd').nth(2).click(); p.wait_for_timeout(600)
        ok('cooldown started', p.locator('.v21cd.run').count() >= 1)
        shot(p, 'v21-06-cooldowns')
        p.mouse.click(20, 20); p.wait_for_timeout(400)

        # ── 7. OBS control centre ──
        open_tool(p, 'obs')
        p.wait_for_timeout(700)
        ok('obs scenes', p.locator('.v21scene').count() >= 4, str(p.locator('.v21scene').count()))
        ok('obs sources', p.locator('.v21src').count() >= 3)
        ok('obs drop badge', p.locator('#v21Drop').count() == 1)
        shot(p, 'v21-07-obs')
        p.mouse.click(20, 20); p.wait_for_timeout(400)

        # ── 8. standby dashboard ──
        open_tool(p, 'standby')
        p.wait_for_timeout(900)
        ok('standby clock', p.locator('#v21Standby').count() == 1)
        ok('pomodoro panel', p.locator('#v21Pomo').count() == 1)
        ok('pc gauges', p.locator('#v21Cpu').count() == 1)
        p.click('#v21PomoGo'); p.wait_for_timeout(700)
        shot(p, 'v21-08-standby')
        p.click('#v21SbClose'); p.wait_for_timeout(500)

        # ── 9. power rules + grid editor ──
        open_tool(p, 'trig')
        p.wait_for_timeout(400)
        ok('rule rows', p.locator('.v21rule').count() >= 1)
        shot(p, 'v21-09-triggers')
        p.mouse.click(20, 20); p.wait_for_timeout(400)
        open_tool(p, 'layout')
        p.wait_for_timeout(600)
        # layout opens an edit-mode prompt first, then re-opens the editor by itself
        if p.locator('.dialog').count():
            p.click('.dialog [data-v="1"]'); p.wait_for_timeout(1200)
        if not p.locator('#v21Grid').count():
            open_tool(p, 'layout')
            p.wait_for_timeout(800)
        ok('grid editor', p.locator('#v21Grid').count() == 1, p.locator('#v21Grid').count())
        if p.locator('#v21Grid').count():
            ok('grid tiles', p.locator('.v21gt').count() >= 5)
            p.locator('.v21gt').first.click(); p.wait_for_timeout(300)
            p.click('.v21size >> nth=3'); p.wait_for_timeout(500)
            shot(p, 'v21-10-grid')
            if p.locator('#v21GridClose').count():
                p.click('#v21GridClose'); p.wait_for_timeout(400)
        ctx.close()

        # ── English + phone layout ──
        ctx2, p2 = page(lang='en', mobile=True)
        open_tool(p2, 'market'); p2.wait_for_timeout(700)
        shot(p2, 'v21-11-market-mobile-en')
        ok('en market cards', p2.locator('.v21card').count() >= 6)
        p2.mouse.click(10, 10); p2.wait_for_timeout(400)
        open_tool(p2, 'cooldown'); p2.wait_for_timeout(600)
        shot(p2, 'v21-12-cooldown-mobile-en')
        ctx2.close()

        # ── old APK (v2.0.0 native, this bundle): everything must degrade, nothing may throw ──
        ctx3, p3 = page(old_apk=True)
        before = len(errors)
        open_tool(p3, 'voice'); p3.wait_for_timeout(500)
        ok('old apk voice hint', p3.locator('#v21Voice').count() == 1 and p3.locator('.v21tag.warn').count() >= 1)
        p3.mouse.click(10, 10); p3.wait_for_timeout(300)
        open_tool(p3, 'files'); p3.wait_for_timeout(600)
        ok('old apk files notice', p3.locator('.v21empty').count() >= 1)
        p3.mouse.click(10, 10); p3.wait_for_timeout(300)
        open_tool(p3, 'cooldown'); p3.wait_for_timeout(600)
        ok('old apk cooldowns run locally', p3.locator('.v21cd').count() >= 6)
        shot(p3, 'v21-13-old-apk')
        ok('old apk: no js errors', len(errors) == before, '; '.join(errors[before:])[:300])
        ctx3.close()
        browser.close()

    srv.shutdown()
    print('\n'.join(f"{'OK  ' if c else 'FAIL'} {n}" + (f' — {d}' if d else '') for n, c, d in checks))
    print(f'\nscreenshots: {len(shots)} → {OUT}')
    if errors:
        print('\n'.join(errors[:20]))
        print(f'FAILED ({len(errors)} errors)')
        return 1
    print('V2.1 UI OK')
    return 0


if __name__ == '__main__':
    sys.exit(main())
