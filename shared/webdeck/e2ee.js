// TRAY Control Deck — end-to-end encryption for the browser deck (v2.2.0), byte-compatible with the engine.
//
// Suite: X25519 (or P-256 when the browser has no X25519) → HKDF-SHA256 → AES-256-GCM with a per-direction key.
// Handshake: e2ee.client {epk,nonce} → e2ee.server {epk,nonce,proof} → e2ee.confirm {proof}; both proofs are
// HMAC-SHA256 over the transcript keyed by the pairing secret, so a relay that swaps keys cannot pass.
// Every later frame is {type:"e2ee.data", body:{s,c}} where c = prefix(4)||counter(8)||ciphertext||tag(16).
// The replay window and the nonce construction mirror TrayDeck.Core.Security.E2eeSession exactly —
// the cross-implementation tests (node tests/e2ee-interop.mjs) run both sides against each other.

const te = new TextEncoder();
const td = new TextDecoder();
export const INFO = 'TRAY-DECK-E2EE-v1';
export const P256 = 'p256-hkdf-sha256-aes256gcm';
export const X25519 = 'x25519-hkdf-sha256-aes256gcm';

export const b64u = {
  enc(bytes) {
    let s = '';
    const b = new Uint8Array(bytes);
    for (let i = 0; i < b.length; i++) s += String.fromCharCode(b[i]);
    return btoa(s).replace(/=+$/, '').replace(/\+/g, '-').replace(/\//g, '_');
  },
  dec(text) {
    let t = String(text).replace(/-/g, '+').replace(/_/g, '/');
    while (t.length % 4) t += '=';
    const bin = atob(t);
    const out = new Uint8Array(bin.length);
    for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i);
    return out;
  },
};

const subtle = () => globalThis.crypto.subtle;

export async function hkdf(salt, ikm, info, length) {
  const key = await subtle().importKey('raw', ikm, 'HKDF', false, ['deriveBits']);
  const bits = await subtle().deriveBits({ name: 'HKDF', hash: 'SHA-256', salt, info }, key, length * 8);
  return new Uint8Array(bits);
}

async function hmac(keyBytes, data) {
  const k = await subtle().importKey('raw', keyBytes, { name: 'HMAC', hash: 'SHA-256' }, false, ['sign']);
  return new Uint8Array(await subtle().sign('HMAC', k, data));
}

async function sha256(data) { return new Uint8Array(await subtle().digest('SHA-256', data)); }

function concat(...parts) {
  let n = 0;
  for (const p of parts) n += p.length;
  const out = new Uint8Array(n);
  let o = 0;
  for (const p of parts) { out.set(p, o); o += p.length; }
  return out;
}
function u64be(v) {
  const b = new Uint8Array(8);
  let x = BigInt(v);
  for (let i = 7; i >= 0; i--) { b[i] = Number(x & 255n); x >>= 8n; }
  return b;
}
function readU64(b, off) {
  let x = 0n;
  for (let i = 0; i < 8; i++) x = (x << 8n) | BigInt(b[off + i]);
  return Number(x);
}

const crockford = '0123456789ABCDEFGHJKMNPQRSTVWXYZ';
function fingerprintOf(clientEpk, serverEpk) {
  // ShortCodeGen.Fingerprint: first 26 Crockford symbols of SHA-256(Info||clientEpk||serverEpk), 5 bits each.
  return sha256(concat(te.encode(INFO), clientEpk, serverEpk)).then(h => {
    let out = '', buf = 0, bits = 0;
    for (const byte of h) {
      buf = (buf << 8) | byte; bits += 8;
      while (bits >= 5 && out.length < 26) { out += crockford[(buf >> (bits - 5)) & 31]; bits -= 5; }
    }
    return out;
  });
}

async function hasX25519() {
  try {
    await subtle().generateKey({ name: 'X25519' }, false, ['deriveBits']);
    return true;
  } catch { return false; }
}

/** The suite this browser should offer: X25519 when WebCrypto has it, P-256 otherwise. */
export async function pickSuite() {
  return (await hasX25519()) ? X25519 : P256;
}

async function ephemeral(suite) {
  if (suite === X25519) {
    const kp = await subtle().generateKey({ name: 'X25519' }, true, ['deriveBits']);
    const pub = new Uint8Array(await subtle().exportKey('raw', kp.publicKey));
    return { pub, derive: async peer => new Uint8Array(await subtle().deriveBits({ name: 'X25519', public: await subtle().importKey('raw', peer, { name: 'X25519' }, false, []) }, kp.privateKey, 256)) };
  }
  const kp = await subtle().generateKey({ name: 'ECDH', namedCurve: 'P-256' }, true, ['deriveBits']);
  const pub = new Uint8Array(await subtle().exportKey('raw', kp.publicKey));
  return { pub, derive: async peer => new Uint8Array(await subtle().deriveBits({ name: 'ECDH', public: await subtle().importKey('raw', peer, { name: 'ECDH', namedCurve: 'P-256' }, false, []) }, kp.privateKey, 256)) };
}

/** PSK = HKDF(salt = device salt, ikm = device token, info = "…|psk", 32). The PC stores only the token hash + salt. */
export async function pskFrom(token, saltB64) {
  return hkdf(b64u.dec(saltB64), te.encode(token), te.encode(INFO + '|psk'), 32);
}

/**
 * Deck side of the handshake. `epk` is 32 bytes for X25519 and 65 (uncompressed) for P-256, exactly like the engine.
 */
export async function createHandshake({ suite, psk, hostId, deviceId }) {
  const eph = await ephemeral(suite);
  const nonce = crypto.getRandomValues(new Uint8Array(16));
  const state = { suite, eps: eph, nonce, psk, hostId, deviceId, peerEpk: null, peerNonce: null, shared: null, transcript: null, fingerprint: '', complete: false };

  const offer = () => ({ suite, epk: b64u.enc(eph.pub), nonce: b64u.enc(nonce) });

  const transcriptBytes = () => concat(te.encode(INFO), new Uint8Array([0]), te.encode(suite), new Uint8Array([0]),
    te.encode(hostId), new Uint8Array([0]), te.encode(deviceId), new Uint8Array([0]),
    nonce, state.peerNonce, eph.pub, state.peerEpk);

  const proof = async who => {
    const key = await hkdf(psk, te.encode(INFO + '|proof'), te.encode('mac'), 32);
    return hmac(key, concat(te.encode(who), state.transcript));
  };

  const accept = async reply => {
    if (reply.suite !== suite) throw new Error('suite mismatch');
    state.peerEpk = b64u.dec(reply.epk);
    state.peerNonce = b64u.dec(reply.nonce);
    if (state.peerEpk.length !== (suite === P256 ? 65 : 32) || state.peerNonce.length !== 16) throw new Error('bad handshake');
    state.shared = await eph.derive(state.peerEpk);
    if (!state.shared.some(b => b !== 0)) throw new Error('low-order point');
    state.transcript = transcriptBytes();
    const expected = await proof('s');
    const got = b64u.dec(reply.proof || '');
    if (expected.length !== got.length || !expected.every((b, i) => b === got[i])) throw new Error('server proof did not verify');
    state.fingerprint = await fingerprintOf(eph.pub, state.peerEpk);
    state.complete = true;
    return { proof: b64u.enc(await proof('c')) };
  };

  const finish = async () => {
    if (!state.complete) throw new Error('handshake incomplete');
    const okm = await hkdf(state.shared, await sha256(state.transcript), concat(te.encode(INFO + '|keys'), eph.pub, state.peerEpk), 72);
    const confirmKey = await hkdf(psk, te.encode(INFO + '|confirm'), state.transcript, 32);
    return new FrameCipher({
      sendKey: okm.slice(0, 32), recvKey: okm.slice(32, 64),
      sendPrefix: okm.slice(64, 68), recvPrefix: okm.slice(68, 72),
      confirmKey, fingerprint: state.fingerprint,
    });
  };

  return { offer, accept, finish };
}

/** The frame cipher: same nonce layout, AAD and sliding window as the C# E2eeSession. */
export class FrameCipher {
  constructor({ sendKey, recvKey, sendPrefix, recvPrefix, confirmKey, fingerprint }) {
    Object.assign(this, { sendKey, recvKey, sendPrefix, recvPrefix, confirmKey, fingerprint });
    this.sendSeq = 0; this.highest = 0; this.anyReceived = false; this.window = 0n;
    this.sent = 0; this.received = 0; this.replayRejected = 0; this.tamperRejected = 0;
  }

  async seal(text) {
    const plain = typeof text === 'string' ? te.encode(text) : text;
    const seq = ++this.sendSeq;
    const nonce = concat(this.sendPrefix, u64be(seq));
    const key = await subtle().importKey('raw', this.sendKey, 'AES-GCM', false, ['encrypt']);
    const ct = new Uint8Array(await subtle().encrypt({ name: 'AES-GCM', iv: nonce, additionalData: nonce, tagLength: 128 }, key, plain));
    this.sent++;
    return { seq, payload: concat(this.sendPrefix, u64be(seq), ct) };
  }

  async open(payload) {
    if (payload.length < 28) { this.tamperRejected++; return { error: 'E2EE_SHORT_FRAME' }; }
    let prefixOk = true;
    for (let i = 0; i < 4; i++) if (payload[i] !== this.recvPrefix[i]) prefixOk = false;
    if (!prefixOk) { this.tamperRejected++; return { error: 'E2EE_PREFIX_MISMATCH' }; }
    const seq = readU64(payload, 4);
    if (seq <= 0) { this.tamperRejected++; return { error: 'E2EE_BAD_COUNTER' }; }
    if (this.anyReceived && seq <= this.highest - 128) { this.replayRejected++; return { error: 'E2EE_REPLAY' }; }
    const nonce = concat(this.recvPrefix, u64be(seq));
    try {
      const key = await subtle().importKey('raw', this.recvKey, 'AES-GCM', false, ['decrypt']);
      const pt = new Uint8Array(await subtle().decrypt({ name: 'AES-GCM', iv: nonce, additionalData: nonce, tagLength: 128 }, key, payload.slice(12)));
      if (this.anyReceived && seq <= this.highest) {
        const back = this.highest - seq;
        if (back >= 128 || ((this.window >> BigInt(back)) & 1n) === 1n) { this.replayRejected++; return { error: 'E2EE_REPLAY' }; }
        this.window |= 1n << BigInt(back);
      } else {
        const shift = this.anyReceived ? seq - this.highest : 0;
        this.window = shift >= 128 ? 0n : (this.window << BigInt(shift)) & ((1n << 128n) - 1n);
        this.window |= 1n;
        this.highest = seq;
        this.anyReceived = true;
      }
      this.received++;
      return { text: td.decode(pt) };
    } catch { this.tamperRejected++; return { error: 'E2EE_AUTH_FAILED' }; }
  }

  async confirmationCode() {
    const mac = await hmac(this.confirmKey, te.encode('confirm'));
    const v = ((mac[0] << 24) >>> 0) + (mac[1] << 16) + (mac[2] << 8) + mac[3];
    return String(v % 100000000).padStart(8, '0');
  }
}
