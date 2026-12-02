// Cross-implementation test: the browser deck's E2EE (shared/webdeck/e2ee.js) against the engine's own C# code
// (Security/E2ee.cs via the harness binary). It verifies the parts that must match byte for byte — the transcript,
// the PSK derivation, both proofs, the AES-GCM frame layout, the fingerprint/confirmation code and replay refusal.
//
//   node tests/e2ee-interop.mjs
//
import { spawn } from 'node:child_process';
import { createInterface } from 'node:readline';
import { randomBytes } from 'node:crypto';
import * as E from '../shared/webdeck/e2ee.js';

import { fileURLToPath } from 'node:url';
import { dirname, join } from 'node:path';
const here = dirname(fileURLToPath(import.meta.url));
const harnessPath = process.env.E2EE_HARNESS || join(here, '../windows/tests/TrayDeck.Tests/bin/Debug/net10.0/harness.dll');
const b64u = E.b64u;

class Harness {
  constructor() {
    this.proc = spawn('dotnet', [harnessPath], {
      env: { ...process.env, DOTNET_ROOT: '/workspace/dotnet-sdk', DOTNET_SYSTEM_GLOBALIZATION_INVARIANT: '1', LD_LIBRARY_PATH: process.env.LD_LIBRARY_PATH || '' },
      stdio: ['pipe', 'pipe', 'inherit'],
    });
    this.rl = createInterface({ input: this.proc.stdout });
    this.queue = [];
    this.waiters = [];
    this.rl.on('line', line => {
      const v = JSON.parse(line);
      const w = this.waiters.shift();
      if (w) w(v); else this.queue.push(v);
    });
  }
  send(obj) { this.proc.stdin.write(JSON.stringify(obj) + '\n'); }
  next() {
    if (this.queue.length) return Promise.resolve(this.queue.shift());
    return new Promise((res, rej) => {
      const timer = setTimeout(() => rej(new Error('harness timeout')), 8000);
      this.waiters.push(v => { clearTimeout(timer); res(v); });
    });
  }
  async call(obj) { this.send(obj); return this.next(); }
  close() { try { this.proc.stdin.end(); this.proc.kill(); } catch { } }
}

let pass = 0, fail = 0;
const ok = (cond, name, detail = '') => {
  if (cond) { pass++; console.log('PASS  ' + name); }
  else { fail++; console.log('FAIL  ' + name + (detail ? ' :: ' + detail : '')); }
};
const eq = (a, b) => JSON.stringify(a) === JSON.stringify(b);

async function runSuite(suite) {
  const h = new Harness();
  try {
    const token = 'device-token-' + randomBytes(8).toString('hex');
    const saltB64 = b64u.enc(randomBytes(32));
    const psk = await E.pskFrom(token, saltB64);
    const hostId = 'host-test-1', deviceId = 'dev-test-1';
    const client = await E.createHandshake({ suite, psk, hostId, deviceId });

    const start = await h.call({ cmd: 'start', token, salt: saltB64, hostId, deviceId, offer: client.offer() });
    ok(!!start.reply, `${suite}: 엔진이 서버 응답을 만든다`, start.error);

    const confirm = await client.accept(start.reply);
    const done = await h.call({ cmd: 'confirm', proof: confirm.proof });
    ok(done.ok === true, `${suite}: 엔진이 클라이언트 증명을 검증한다`, done.error);

    const jsCipher = await client.finish();
    ok(jsCipher.fingerprint === done.fingerprint, `${suite}: 양쪽 지문 일치 (${jsCipher.fingerprint})`, `${jsCipher.fingerprint} != ${done.fingerprint}`);
    ok((await jsCipher.confirmationCode()) === done.code, `${suite}: 확인 코드 일치 (${done.code})`);

    // deck → PC
    const sealed = await jsCipher.seal('{"type":"action.invoke","body":{"tileId":"main-mic"}}');
    const opened = await h.call({ cmd: 'open', c: b64u.enc(sealed.payload) });
    ok(opened.text === '{"type":"action.invoke","body":{"tileId":"main-mic"}}', `${suite}: JS가 봉인한 프레임을 엔진이 연다`, opened.error);

    // PC → deck
    const fromPc = await h.call({ cmd: 'seal', text: '{"type":"profile.manifest","body":{"revision":7}}' });
    const back = await jsCipher.open(b64u.dec(fromPc.c));
    ok(back.text === '{"type":"profile.manifest","body":{"revision":7}}', `${suite}: 엔진이 봉인한 프레임을 JS가 연다`, back.error);

    // replay
    const replay = await jsCipher.open(b64u.dec(fromPc.c));
    ok(replay.error === 'E2EE_REPLAY', `${suite}: 재전송 프레임 거부`, replay.error);

    // tamper
    // tampering the deck's own outbound frame would fail the direction prefix, which proves nothing; take a fresh
    // engine→deck frame instead and corrupt its ciphertext.
    const target = await h.call({ cmd: 'seal', text: 'tamper-target' });
    const tampered = b64u.dec(target.c);
    tampered[16] ^= 0x01;
    const bad = await jsCipher.open(tampered);
    ok(bad.error === 'E2EE_AUTH_FAILED', `${suite}: 변조 프레임 거부 (${bad.error})`);

    // a different pairing key must fail
    const wrong = await E.createHandshake({ suite, psk: await E.pskFrom(token, b64u.enc(randomBytes(32))), hostId, deviceId });
    const h2 = new Harness();
    try {
      const s2 = await h2.call({ cmd: 'start', token, salt: saltB64, hostId, deviceId, offer: wrong.offer() });
      let threw = false;
      try { await wrong.accept(s2.reply); } catch { threw = true; }
      ok(threw, `${suite}: 다른 페어링 키의 응답은 증명 실패`);
    } finally { h2.close(); }
  } finally { h.close(); }
}

const suites = [E.P256];
if (await (async () => { try { await crypto.subtle.generateKey({ name: 'X25519' }, false, ['deriveBits']); return true; } catch { return false; } })()) suites.push(E.X25519);
for (const s of suites) await runSuite(s);
console.log(`\n${pass} passed, ${fail} failed`);
process.exit(fail ? 1 : 0);
