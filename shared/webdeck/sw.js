// Service worker: the shell is cached so the deck opens instantly and works for taps that the engine can still answer.
// Deck content itself always comes from the engine (never cached here) so a stale profile cannot be shown.
const VERSION = 'tray-webdeck-v1.5.0';
const SHELL = ['./', 'index.html', 'deck.js', 'deck.css', 'manifest.webmanifest', 'icon-192.png', 'icon-512.png', 'apple-touch-icon.png'];

self.addEventListener('install', e => {
  e.waitUntil(caches.open(VERSION).then(c => c.addAll(SHELL)).then(() => self.skipWaiting()));
});
self.addEventListener('activate', e => {
  e.waitUntil(caches.keys().then(keys => Promise.all(keys.filter(k => k !== VERSION).map(k => caches.delete(k)))).then(() => self.clients.claim()));
});
self.addEventListener('fetch', e => {
  const url = new URL(e.request.url);
  if (e.request.method !== 'GET') return;
  // never cache protocol traffic or profile/asset responses
  if (url.pathname.startsWith('/v1/') || url.pathname.startsWith('/api/')) return;
  if (url.pathname.includes('/deck/') || SHELL.some(s => url.pathname.endsWith('/' + s) || url.pathname.endsWith(s))) {
    e.respondWith(caches.match(e.request).then(hit => hit || fetch(e.request).then(res => {
      const copy = res.clone();
      caches.open(VERSION).then(c => c.put(e.request, copy)).catch(() => { });
      return res;
    }).catch(() => caches.match('index.html'))));
  }
});
