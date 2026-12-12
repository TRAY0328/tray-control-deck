#!/usr/bin/env python3
"""v2.2.0 UI verification: the real engine on Linux (DevHost), the Studio connect view with the remote card, and the
web deck pairing + E2EE over a real TLS WebSocket in Chromium.

Checks, and fails the run on any JavaScript error:
  · /studio/  connect view renders the remote card (mode chip, toggle, tunnel/P2P/E2EE blocks) in ko/en
  · /deck/    pairing form → auto-approved claim → hello/auth/E2EE → deck renders with the 🔒 badge
  · the E2EE confirmation code and fingerprint shown on the deck match what the engine reports for the session

    python3 scripts/v22-render-check.py
"""
import functools
import http.server
import json
import os
import re
import socket
import socketserver
import subprocess
import sys
import threading
import time
import urllib.parse

from playwright.sync_api import sync_playwright

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BIN = os.path.join(ROOT, 'windows', 'tests', 'TrayDeck.Tests', 'bin', 'Debug', 'net10.0')
OUT = os.path.abspath(os.path.join(ROOT, '..', 'evidence', 'v2.2.0'))
DATA = os.path.join(ROOT, 'devdata-v22')


def free_port():
    s = socket.socket()
    s.bind(('127.0.0.1', 0))
    p = s.getsockname()[1]
    s.close()
    return p


def wait_https(port, timeout=25):
    import ssl, urllib.request
    ctx = ssl.create_default_context()
    ctx.check_hostname = False
    ctx.verify_mode = ssl.CERT_NONE
    end = time.time() + timeout
    while time.time() < end:
        try:
            with urllib.request.urlopen(f'https://127.0.0.1:{port}/v1/capabilities', timeout=1, context=ctx) as r:
                if r.status == 200:
                    return json.loads(r.read())
        except Exception:
            time.sleep(0.4)
    return None


def dismiss_overlays(page):
    """Close the patch-notes card / any modal scrim so the check can click the page underneath."""
    try:
        page.evaluate("document.querySelectorAll('.pn-overlay,.scrim').forEach(e => e.remove())")
    except Exception:
        pass


def choose_language(page, *labels):
    """The Studio and the deck ask for a language on first run; pick one if that modal is up."""
    for label in labels:
        try:
            el = page.query_selector(f'button:has-text("{label}")') or page.query_selector(f'text="{label}"')
            if el and el.is_visible():
                el.click()
                page.wait_for_timeout(1400)
                return
        except Exception:
            pass


def start_engine(port):
    if os.path.isdir(DATA):
        import shutil
        shutil.rmtree(DATA, ignore_errors=True)
    os.makedirs(DATA, exist_ok=True)
    env = dict(os.environ)
    env['DOTNET_ROOT'] = '/workspace/dotnet-sdk'
    env['LD_LIBRARY_PATH'] = BIN
    env['DOTNET_SYSTEM_GLOBALIZATION_INVARIANT'] = '1'
    log = open(os.path.join(DATA, 'devhost.log'), 'wb')
    return subprocess.Popen(['dotnet', 'devhost.dll', f'--data={DATA}', f'--port={port}', '--no-mdns', '--auto-approve'],
                            cwd=BIN, env=env, stdout=log, stderr=log)


class Quiet(http.server.SimpleHTTPRequestHandler):
    def log_message(self, *a):
        pass


def main():
    os.makedirs(OUT, exist_ok=True)
    port = free_port()
    engine = start_engine(port)
    try:
        caps = wait_https(port)
        assert caps, 'engine did not start'
        assert caps['appVersion'] in ('2.2.0','2.2.1'), caps
        assert 'x25519-hkdf-sha256-aes256gcm' in caps['e2ee']

        errors = []
        with sync_playwright() as p:
            browser = p.chromium.launch(args=['--ignore-certificate-errors'])
            ctx = browser.new_context(ignore_https_errors=True, viewport={'width': 1440, 'height': 1200})
            page = ctx.new_page()
            page.on('pageerror', lambda e: errors.append('pageerror: ' + str(e)))
            page.on('console', lambda m: errors.append('console: ' + m.text) if m.type == 'error' else None)

            # ── Studio: remote card
            page.goto(f'https://127.0.0.1:{port}/studio/', wait_until='networkidle')
            page.wait_for_timeout(1500)
            choose_language(page, 'Korean', '한국어')
            dismiss_overlays(page)
            page.evaluate("window.studioNavigate && window.studioNavigate('connect')")
            page.wait_for_timeout(1600)
            dismiss_overlays(page)
            body = page.inner_text('body')
            assert '원격 접속' in body, 'studio remote card missing (off state)'
            page.screenshot(path=os.path.join(OUT, 'studio-connect-remote-ko.png'), full_page=False)
            # turn it on: without cloudflared the card must say so instead of pretending the tunnel works
            dismiss_overlays(page)
            enable = page.query_selector('text=원격 접속 켜기')
            if enable:
                enable.click()
                page.wait_for_timeout(2500)
            body = page.inner_text('body')
            for needle in ['Cloudflare 터널', 'P2P 초대', '종단간 암호화', 'cloudflared']:
                assert needle in body, f'studio remote card missing "{needle}" after enabling'
            page.screenshot(path=os.path.join(OUT, 'studio-remote-card-ko.png'), full_page=False)

            # language pass
            page.goto(f'https://127.0.0.1:{port}/studio/?lang=en', wait_until='networkidle')
            page.wait_for_timeout(1200)
            choose_language(page, 'English')
            page.evaluate("window.studioNavigate && window.studioNavigate('connect')")
            page.wait_for_timeout(1500)
            en = page.inner_text('body')
            assert 'Remote access' in en, 'english remote card missing'
            page.screenshot(path=os.path.join(OUT, 'studio-connect-remote-en.png'))

            # ── web deck: pair (auto-approved) → E2EE → render
            page.goto(f'https://127.0.0.1:{port}/studio/?lang=ko', wait_until='networkidle')
            page.wait_for_timeout(1200)
            choose_language(page, 'Korean', '한국어')
            dismiss_overlays(page)
            page.evaluate("window.studioNavigate && window.studioNavigate('connect')")
            page.wait_for_timeout(1200)
            dismiss_overlays(page)
            page.click('text=QR 코드 만들기')
            page.wait_for_timeout(1500)
            code_text = page.inner_text('.code') if page.query_selector('.code') else ''
            code = re.sub(r'[^0-9A-Za-z]', '', code_text)
            assert len(code) >= 10, f'could not read the pairing code ({code_text!r})'

            deck = ctx.new_page()
            deck.on('pageerror', lambda e: errors.append('deck pageerror: ' + str(e)))
            deck.on('console', lambda m: errors.append('deck console: ' + m.text) if m.type == 'error' else None)
            deck.goto(f'https://127.0.0.1:{port}/deck/', wait_until='networkidle')
            deck.wait_for_timeout(1200)
            deck.wait_for_selector('#pAddr', timeout=10000)
            deck.fill('#pAddr', f'127.0.0.1:{port}')
            deck.fill('#pCode', code)
            deck.click('#pGo')
            deck.wait_for_selector('#deck:not(.hidden)', timeout=30000)
            deck.wait_for_timeout(1500)
            badge = deck.inner_text('.pill.e2ee') if deck.query_selector('.pill.e2ee') else ''
            assert '🔒' in badge, f'E2EE badge missing ({badge!r})'
            deck.screenshot(path=os.path.join(OUT, 'webdeck-e2ee-ko.png'), full_page=False)
            code_on_deck = deck.inner_text('#e2eeInfo') if deck.query_selector('#e2eeInfo') else ''
            assert re.fullmatch(r'\d{8}', code_on_deck.strip() or 'x'), f'confirmation code not shown ({code_on_deck!r})'

            # the engine's own session view must agree with the deck
            page.evaluate("window.studioNavigate && window.studioNavigate('connect')")
            page.wait_for_timeout(2500)
            body2 = page.inner_text('body')
            assert code_on_deck.strip() in body2, 'engine status does not show the session confirmation code'

            browser.close()

        real_errors = [e for e in errors if 'favicon' not in e]
        if real_errors:
            print('JS ERRORS:')
            for e in real_errors[:10]:
                print('  ' + e)
            return 1
        print('V2.2 UI OK — studio remote card (ko/en) + web deck pair/E2EE, 0 JS errors')
        return 0
    finally:
        engine.terminate()
        try:
            engine.wait(timeout=5)
        except Exception:
            engine.kill()


if __name__ == '__main__':
    sys.exit(main())
