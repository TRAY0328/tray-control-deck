#!/usr/bin/env python3
"""v2.1.1 Studio browser-UI check: the page the engine serves must send the studio token, and nothing else may call
the API.

Runs the real Studio page (dist/ui-stage/studio, the same files the OTA bundle ships) in headless Chromium against a
stub that behaves like `DeckServer.Web`:

  · GET /studio/  → the page with the token meta tag and the HttpOnly cookie the engine sets;
  · POST /api/studio → 200 only when `X-Tray-Studio-Token` matches, 403 otherwise.

The check passes when the page boots without a JavaScript error, at least one API call arrived with the right token,
and no call arrived without it. GHSA-fh2c-vcjp-wrmf is the reason this exists: before 2.1.1 the API answered any
loopback client, so the page had no credential to prove and this test had nothing to assert.

    python3 scripts/studio-token-check.py
"""
import http.server
import json
import os
import shutil
import socketserver
import sys
import tempfile
import threading
import urllib.parse

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
STAGE = os.path.join(ROOT, 'dist', 'ui-stage', 'studio')
TOKEN = 'test-studio-token-0123456789abcdefghijklmno'

calls = []          # (path, token header or None, status)
page_errors = []


class Handler(http.server.SimpleHTTPRequestHandler):
    def __init__(self, request, client_address, server):
        super().__init__(request, client_address, server, directory=server.root)

    def log_message(self, *a):
        pass

    def _json(self, status, obj):
        body = json.dumps(obj).encode()
        self.send_response(status)
        self.send_header('Content-Type', 'application/json')
        self.send_header('Content-Length', str(len(body)))
        self.send_header('Cache-Control', 'no-store')
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        path = urllib.parse.urlparse(self.path).path
        if path.startswith('/api/studio/events'):
            self.send_response(403 if not self.headers.get('Cookie') else 200)
            self.send_header('Content-Type', 'text/event-stream')
            self.end_headers()
            return
        if path in ('/studio', '/studio/'):
            with open(os.path.join(self.server.root, 'index.html'), encoding='utf-8') as f:
                html = f.read()
            # exactly what DeckServer.Web.ServePage does: meta token + relaxed CSP for the same-origin API
            html = html.replace("connect-src 'none'", "connect-src 'self'").replace("form-action 'none'", "form-action 'self'")
            html = html.replace('<head>', '<head>\n<meta name="tray-studio-token" content="' + TOKEN + '">', 1)
            body = html.encode()
            self.send_response(200)
            self.send_header('Content-Type', 'text/html; charset=utf-8')
            self.send_header('Content-Length', str(len(body)))
            self.send_header('Set-Cookie', 'tray_studio_session=' + TOKEN + '; Path=/; HttpOnly; SameSite=Strict')
            self.end_headers()
            self.wfile.write(body)
            return
        if path.startswith('/studio/'):
            rel = path[len('/studio/'):]
        else:
            rel = path.lstrip('/')
        full = os.path.normpath(os.path.join(self.server.root, rel))
        if not full.startswith(self.server.root) or not os.path.isfile(full):
            self.send_response(404)
            self.end_headers()
            return
        with open(full, 'rb') as f:
            data = f.read()
        self.send_response(200)
        self.send_header('Content-Type', self.guess_type(full))
        self.send_header('Content-Length', str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def do_POST(self):
        path = urllib.parse.urlparse(self.path).path
        length = int(self.headers.get('Content-Length') or 0)
        body = self.rfile.read(length) if length else b'{}'
        token = self.headers.get('X-Tray-Studio-Token')
        if path != '/api/studio':
            calls.append((path, token, 404))
            self._json(404, {'ok': False})
            return
        if token != TOKEN:
            calls.append((path, token, 403))
            self._json(403, {'ok': False, 'error': 'studio token missing or wrong'})
            return
        try:
            req = json.loads(body or b'{}')
        except Exception:
            req = {}
        op = req.get('op', '')
        calls.append((path, token, 200))
        if op == 'init':
            self._json(200, {'id': req.get('id'), 'ok': True, 'result': {
                'studioVersion': '2.1.1', 'protocol': 1, 'defaultPort': 8443, 'startPage': 'home', 'connected': True,
                'catalog': {'actions': [], 'themes': [], 'themeIds': [], 'tileKinds': [], 'controls': []},
            }})
        else:
            self._json(200, {'id': req.get('id'), 'ok': True, 'result': {}})


class Server(socketserver.ThreadingTCPServer):
    allow_reuse_address = True


def main() -> int:
    if not os.path.isdir(STAGE):
        print('FAIL  dist/ui-stage/studio is missing (run scripts/build-web-bundle.py first)')
        return 1
    from playwright.sync_api import sync_playwright
    with tempfile.TemporaryDirectory() as tmp:
        root = os.path.join(tmp, 'studio')
        shutil.copytree(STAGE, root)
        httpd = Server(('127.0.0.1', 0), Handler)
        httpd.root = root
        port = httpd.server_address[1]
        t = threading.Thread(target=httpd.serve_forever, daemon=True)
        t.start()
        try:
            with sync_playwright() as pw:
                browser = pw.chromium.launch(args=['--no-sandbox'])
                page = browser.new_page()
                page.on('pageerror', lambda e: page_errors.append(str(e)))
                page.goto('http://127.0.0.1:%d/studio/' % port, wait_until='networkidle')
                page.wait_for_timeout(2500)
                browser.close()
        finally:
            httpd.shutdown()

    with_token = [c for c in calls if c[1] == TOKEN and c[2] == 200]
    without = [c for c in calls if not c[1]]
    print('api calls      :', len(calls), '(with token:', len(with_token), ', without:', len(without), ')')
    print('page errors    :', len(page_errors))
    for e in page_errors[:5]:
        print('   ', e)
    ok = True
    if not with_token:
        print('FAIL  the page never called /api/studio with the token it was served')
        ok = False
    if without:
        print('FAIL  a call arrived without the token header:', without[:3])
        ok = False
    if page_errors:
        print('FAIL  the page raised a JavaScript error')
        ok = False
    print('PASS  the Studio page authenticated its own API call' if ok else 'STUDIO TOKEN CHECK FAILED')
    return 0 if ok else 1


if __name__ == '__main__':
    sys.exit(main())
