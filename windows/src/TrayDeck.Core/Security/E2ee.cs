using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace TrayDeck.Core.Security;

/// <summary>v2.2.0 E2EE constants and primitives shared by the handshake, the PC and (mirrored) the deck clients.</summary>
public static class E2eeSuite
{
    /// <summary>X25519 key agreement (preferred: small keys, fast, forward secret).</summary>
    public const string X25519Suite = "x25519-hkdf-sha256-aes256gcm";
    /// <summary>P-256 ECDH agreement for platforms without X25519 (Android 10/11 Conscrypt). Same HKDF + AES-GCM core.</summary>
    public const string P256Suite = "p256-hkdf-sha256-aes256gcm";
    /// <summary>Default suite used by the engine when it initiates (the deck chooses from <see cref="Supported"/>).</summary>
    public const string Name = X25519Suite;
    public static readonly string[] Supported = [X25519Suite, P256Suite];

    internal const string Info = "TRAY-DECK-E2EE-v1";
    private static readonly byte[] InfoBytes = Encoding.ASCII.GetBytes(Info);

    /// <summary>
    /// PSK for the handshake MAC, derived from the device token the deck already holds and the per-device salt the PC
    /// hands out with auth.ok. The PC stores only the token's HMAC and the salt, never the PSK or the token itself.
    /// </summary>
    public static byte[] Psk(string deviceToken, ReadOnlySpan<byte> salt) =>
        Hkdf(salt, Encoding.UTF8.GetBytes(deviceToken), Encoding.ASCII.GetBytes(Info + "|psk"), 32);

    public static byte[] Hkdf(ReadOnlySpan<byte> salt, ReadOnlySpan<byte> ikm, ReadOnlySpan<byte> info, int length)
    {
        var prk = HMACSHA256.HashData(salt.Length == 0 ? new byte[32] : salt.ToArray(), ikm.ToArray());
        var okm = new byte[length];
        var t = Array.Empty<byte>();
        int pos = 0, counter = 1;
        while (pos < length)
        {
            var input = new byte[t.Length + info.Length + 1];
            t.CopyTo(input, 0);
            info.CopyTo(input.AsSpan(t.Length));
            input[^1] = (byte)counter++;
            t = HMACSHA256.HashData(prk, input);
            int n = Math.Min(t.Length, length - pos);
            Array.Copy(t, 0, okm, pos, n);
            pos += n;
        }
        return okm;
    }

    /// <summary>Human-readable key fingerprint (Crockford base32 of SHA-256 over both ephemeral public keys).</summary>
    public static string Fingerprint(ReadOnlySpan<byte> clientEpk, ReadOnlySpan<byte> serverEpk)
    {
        var data = new byte[InfoBytes.Length + clientEpk.Length + serverEpk.Length];
        InfoBytes.CopyTo(data, 0);
        clientEpk.CopyTo(data.AsSpan(InfoBytes.Length));
        serverEpk.CopyTo(data.AsSpan(InfoBytes.Length + clientEpk.Length));
        return ShortCodeGen.Fingerprint(Convert.ToBase64String(SHA256.HashData(data)));
    }

    /// <summary>Six-digit short authentication string for the two screens to compare (derived with the PSK, so a relay cannot force a match).</summary>
    public static string Sas(ReadOnlySpan<byte> transcript, ReadOnlySpan<byte> psk)
    {
        var mac = HMACSHA256.HashData(psk, [.. InfoBytes, .. transcript]);
        uint v = BinaryPrimitives.ReadUInt32BigEndian(mac);
        return (v % 1_000_000).ToString("D6");
    }

    /// <summary>The suite a client offer names, when the engine supports it.</summary>
    public static string? SuiteInOffer(string offerJson)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(offerJson);
            var suite = doc.RootElement.GetProperty("suite").GetString();
            return suite is not null && Supported.Contains(suite) ? suite : null;
        }
        catch { return null; }
    }

    /// <summary>
    /// v2.2.1: the suite to use for a deck's hello offer list. The deck lists what it can run (Android only has P-256),
    /// and the engine picks the first entry of <see cref="Supported"/> it names — null when it offered nothing usable.
    /// </summary>
    public static string? NegotiateSuite(System.Text.Json.Nodes.JsonArray? offered)
    {
        if (offered is null) return null;
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var v in offered)
            if (v is System.Text.Json.Nodes.JsonValue jv && jv.TryGetValue<string>(out var name) && !string.IsNullOrEmpty(name))
                names.Add(name);
        return Supported.FirstOrDefault(names.Contains);
    }

    public static byte[] Sha256(ReadOnlySpan<byte> data) => SHA256.HashData(data);
}

/// <summary>
/// One side of the v2.2.0 end-to-end handshake:
/// <list type="number">
/// <item>client → <c>e2ee.client</c> { epk, nonce }</item>
/// <item>server → <c>e2ee.server</c> { epk, nonce, proof }</item>
/// <item>client → <c>e2ee.confirm</c> { proof }</item>
/// </list>
/// Both proofs are HMAC-SHA256 over the full transcript keyed by the pairing PSK, so a relay that swaps ephemeral keys
/// (a man in the middle) cannot produce or verify either proof. Keys are HKDF output over the X25519 shared secret —
/// forward secret and independent per direction.
/// </summary>
public sealed class E2eeHandshake
{
    public bool IsServer { get; }
    /// <summary>The suite this handshake runs (chosen from the client's offer).</summary>
    public string Suite => _suite;
    public byte[] Epk { get; }
    public byte[] Nonce { get; }
    public string? PeerEpkB64 { get; private set; }
    public string Fingerprint { get; private set; } = "";
    public string Sas { get; private set; } = "";
    public bool Complete { get; private set; }

    private readonly byte[] _privateKey;
    private readonly System.Security.Cryptography.ECDiffieHellman? _ecdh;
    private readonly byte[] _psk;
    private readonly string _hostId, _deviceId;
    private readonly string _suite;
    private byte[]? _peerEpk, _peerNonce, _shared;
    private byte[]? _transcript;

    private E2eeHandshake(bool server, byte[] psk, string hostId, string deviceId, string suite, byte[]? privateKey, byte[]? nonce)
    {
        IsServer = server;
        _psk = psk;
        _hostId = hostId;
        _deviceId = deviceId;
        _suite = suite;
        if (suite == E2eeSuite.P256Suite)
        {
            _ecdh = System.Security.Cryptography.ECDiffieHellman.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
            _privateKey = [];
            Epk = ExportP256(_ecdh);
        }
        else if (suite == E2eeSuite.X25519Suite)
        {
            if (privateKey is { Length: 32 }) { _privateKey = privateKey; Epk = X25519.PublicKey(privateKey); }
            else { var (k, p) = X25519.GenerateKeyPair(); _privateKey = k; Epk = p; }
        }
        else throw new E2eeException("SUITE_MISMATCH", "unsupported suite " + suite);
        Nonce = nonce is { Length: 16 } ? nonce : CryptoUtil.Random(16);
    }

    public static E2eeHandshake Client(byte[] psk, string hostId, string deviceId, string suite = E2eeSuite.Name, byte[]? privateKey = null, byte[]? nonce = null) =>
        new(false, psk, hostId, deviceId, suite, privateKey, nonce);

    public static E2eeHandshake Server(byte[] psk, string hostId, string deviceId, string suite = E2eeSuite.Name, byte[]? privateKey = null, byte[]? nonce = null) =>
        new(true, psk, hostId, deviceId, suite, privateKey, nonce);

    /// <summary>Client's first message body.</summary>
    public string ClientOffer() => new System.Text.Json.Nodes.JsonObject
    {
        ["suite"] = _suite,
        ["epk"] = B64(Epk),
        ["nonce"] = B64(Nonce),
    }.ToJsonString();

    /// <summary>Server: read the client offer, derive the shared secret and answer with its own key plus the server proof.</summary>
    public string ServerReply(string clientOfferJson)
    {
        if (!IsServer) throw new InvalidOperationException("server role only");
        using var doc = System.Text.Json.JsonDocument.Parse(clientOfferJson);
        var root = doc.RootElement;
        var suite = root.GetProperty("suite").GetString() ?? "";
        if (suite != _suite) throw new E2eeException("SUITE_MISMATCH", "unsupported suite " + suite);
        _peerEpk = FromB64(root.GetProperty("epk").GetString() ?? "");
        _peerNonce = FromB64(root.GetProperty("nonce").GetString() ?? "");
        if ((_suite == E2eeSuite.P256Suite ? _peerEpk.Length != 65 : _peerEpk.Length != 32) || _peerNonce.Length != 16) throw new E2eeException("BAD_HANDSHAKE", "epk/nonce size");
        DeriveShared();
        _transcript = Transcript();
        return new System.Text.Json.Nodes.JsonObject
        {
            ["suite"] = _suite,
            ["epk"] = B64(Epk),
            ["nonce"] = B64(Nonce),
            ["proof"] = B64(HmacProof("s")),
        }.ToJsonString();
    }

    /// <summary>Client: check the server proof, then produce its own confirmation.</summary>
    public string ClientConfirm(string serverReplyJson)
    {
        if (IsServer) throw new InvalidOperationException("client role only");
        using var doc = System.Text.Json.JsonDocument.Parse(serverReplyJson);
        var root = doc.RootElement;
        if ((root.GetProperty("suite").GetString() ?? "") != _suite) throw new E2eeException("SUITE_MISMATCH", "unsupported suite");
        _peerEpk = FromB64(root.GetProperty("epk").GetString() ?? "");
        _peerNonce = FromB64(root.GetProperty("nonce").GetString() ?? "");
        if ((_suite == E2eeSuite.P256Suite ? _peerEpk.Length != 65 : _peerEpk.Length != 32) || _peerNonce.Length != 16) throw new E2eeException("BAD_HANDSHAKE", "epk/nonce size");
        DeriveShared();
        _transcript = Transcript();
        var proof = FromB64(root.GetProperty("proof").GetString() ?? "");
        if (!CryptographicOperations.FixedTimeEquals(proof, HmacProof("s"))) throw new E2eeException("E2EE_PROOF_FAILED", "server proof did not verify");
        Complete = true;
        return new System.Text.Json.Nodes.JsonObject { ["proof"] = B64(HmacProof("c")) }.ToJsonString();
    }

    /// <summary>Server: verify the client's confirmation. Only then does the session become usable.</summary>
    public void ServerVerify(string clientConfirmJson)
    {
        if (!IsServer) throw new InvalidOperationException("server role only");
        using var doc = System.Text.Json.JsonDocument.Parse(clientConfirmJson);
        var proof = FromB64(doc.RootElement.GetProperty("proof").GetString() ?? "");
        if (!CryptographicOperations.FixedTimeEquals(proof, HmacProof("c"))) throw new E2eeException("E2EE_PROOF_FAILED", "client proof did not verify");
        Complete = true;
    }

    /// <summary>Builds the frame cipher both sides use. Call only after the proofs succeeded.</summary>
    public E2eeSession Finish()
    {
        if (!Complete) throw new E2eeException("E2EE_INCOMPLETE", "handshake not confirmed");
        var clientEpk = IsServer ? _peerEpk! : Epk;
        var serverEpk = IsServer ? Epk : _peerEpk!;
        var okm = E2eeSuite.Hkdf(_shared!, SHA256.HashData(_transcript!), [.. Encoding.ASCII.GetBytes(E2eeSuite.Info + "|keys"), .. clientEpk, .. serverEpk], 72);
        var c2s = okm[..32];
        var s2c = okm[32..64];
        var c2sPrefix = okm[64..68];
        var s2cPrefix = okm[68..72];
        var session = E2eeSession.Create(IsServer, c2s, s2c, c2sPrefix, s2cPrefix, _psk, _transcript!, Fingerprint, Sas);
        session.Suite = _suite;
        return session;
    }

    private void DeriveShared()
    {
        _shared = _suite == E2eeSuite.P256Suite ? DeriveP256(_ecdh!, _peerEpk!) : X25519.ScalarMult(_privateKey, _peerEpk!);
        if (_shared.All(b => b == 0)) throw new E2eeException("E2EE_BAD_POINT", "peer sent a low-order point");
        var clientEpk = IsServer ? _peerEpk! : Epk;
        var serverEpk = IsServer ? Epk : _peerEpk!;
        Fingerprint = E2eeSuite.Fingerprint(clientEpk, serverEpk);
    }

    private byte[] Transcript()
    {
        // Deterministic on both sides: host/device ids, both nonces, both public keys, the suite id.
        var clientEpk = IsServer ? _peerEpk! : Epk;
        var serverEpk = IsServer ? Epk : _peerEpk!;
        var clientNonce = IsServer ? _peerNonce! : Nonce;
        var serverNonce = IsServer ? Nonce : _peerNonce!;
        using var ms = new MemoryStream();
        void W(string s) { var b = Encoding.UTF8.GetBytes(s); ms.Write(b); ms.WriteByte(0); }
        W(E2eeSuite.Info); W(_suite); W(_hostId); W(_deviceId);
        ms.Write(clientNonce); ms.Write(serverNonce); ms.Write(clientEpk); ms.Write(serverEpk);
        var t = ms.ToArray();
        Sas = E2eeSuite.Sas(t, _psk);
        return t;
    }

    private byte[] HmacProof(string who)
    {
        var key = E2eeSuite.Hkdf(_psk, Encoding.ASCII.GetBytes(E2eeSuite.Info + "|proof"), Encoding.ASCII.GetBytes("mac"), 32);
        var input = new byte[1 + _transcript!.Length];
        input[0] = (byte)who[0];
        _transcript.CopyTo(input, 1);
        return HMACSHA256.HashData(key, input);
    }

    private static byte[] ExportP256(System.Security.Cryptography.ECDiffieHellman ecdh)
    {
        var p = ecdh.ExportParameters(false);
        var point = new byte[65];
        point[0] = 0x04;
        p.Q.X!.CopyTo(point, 1);
        p.Q.Y!.CopyTo(point, 33);
        return point;
    }

    private static byte[] DeriveP256(System.Security.Cryptography.ECDiffieHellman own, byte[] peerPoint)
    {
        if (peerPoint.Length != 65 || peerPoint[0] != 0x04) throw new E2eeException("E2EE_BAD_POINT", "P-256 point must be uncompressed 65 bytes");
        using var peer = System.Security.Cryptography.ECDiffieHellman.Create(new System.Security.Cryptography.ECParameters
        {
            Curve = System.Security.Cryptography.ECCurve.NamedCurves.nistP256,
            Q = new System.Security.Cryptography.ECPoint { X = peerPoint[1..33], Y = peerPoint[33..65] },
        });
        var secret = own.DeriveRawSecretAgreement(peer.PublicKey);
        if (secret.Length != 32) Array.Resize(ref secret, 32);
        return secret;
    }

    public static string B64(ReadOnlySpan<byte> b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[] FromB64(string s)
    {
        var t = s.Replace('-', '+').Replace('_', '/');
        switch (t.Length % 4) { case 2: t += "=="; break; case 3: t += "="; break; }
        try { return Convert.FromBase64String(t); } catch (FormatException) { throw new E2eeException("BAD_HANDSHAKE", "base64url expected"); }
    }
}

public sealed class E2eeException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>
/// The frame cipher that runs on top of TLS/tunnel/P2P: AES-256-GCM with a per-direction key, a 4-byte direction
/// prefix plus an 8-byte frame counter as the nonce, and a sliding replay window. The outer envelope keeps nothing
/// but a counter and opaque bytes, so a tunnel provider sees neither message types nor payloads.
/// </summary>
public sealed class E2eeSession
{
    public const int MaxPayloadBytes = Protocol.ProtocolInfo.MaxControlMessageBytes;
    private const int WindowSize = 128;

    public string Fingerprint { get; }
    public string Sas { get; }
    /// <summary>v2.2.1: the suite this session negotiated (P-256 for Android, X25519 when the deck supports it).</summary>
    public string Suite { get; internal set; } = E2eeSuite.Name;
    public long Sent { get; private set; }
    public long Received { get; private set; }
    public long ReplayRejected { get; private set; }
    public long TamperRejected { get; private set; }
    public DateTime EstablishedUtc { get; } = DateTime.UtcNow;
    public DateTime LastFrameUtc { get; private set; } = DateTime.UtcNow;

    private readonly bool _isServer;
    private readonly byte[] _sendKey, _recvKey, _sendPrefix, _recvPrefix;
    private readonly byte[] _confirmKey;
    private readonly object _sendLock = new();
    private readonly object _recvLock = new();
    private long _sendSeq;
    private long _highest;
    private ulong _window;
    private bool _anyReceived;

    private E2eeSession(bool isServer, byte[] sendKey, byte[] recvKey, byte[] sendPrefix, byte[] recvPrefix, byte[] confirmKey, string fingerprint, string sas)
    {
        _isServer = isServer; _sendKey = sendKey; _recvKey = recvKey; _sendPrefix = sendPrefix; _recvPrefix = recvPrefix;
        _confirmKey = confirmKey; Fingerprint = fingerprint; Sas = sas;
    }

    public static E2eeSession Create(bool isServer, byte[] c2sKey, byte[] s2cKey, byte[] c2sPrefix, byte[] s2cPrefix, byte[] psk, byte[] transcript, string fingerprint, string sas)
    {
        var conf = E2eeSuite.Hkdf(psk, Encoding.ASCII.GetBytes(E2eeSuite.Info + "|confirm"), [.. transcript], 32);
        return isServer
            ? new E2eeSession(true, s2cKey, c2sKey, s2cPrefix, c2sPrefix, conf, fingerprint, sas)
            : new E2eeSession(false, c2sKey, s2cKey, c2sPrefix, s2cPrefix, conf, fingerprint, sas);
    }


    /// <summary>Encrypts one plaintext frame. The counter is the wire field and the nonce, so a replayed frame cannot decrypt under a different one.</summary>
    public (long seq, byte[] payload) Seal(ReadOnlySpan<byte> plaintext)
    {
        if (plaintext.Length > MaxPayloadBytes) throw new E2eeException("PAYLOAD_TOO_LARGE", "frame too large");
        lock (_sendLock)
        {
            long seq = ++_sendSeq;
            var payload = new byte[12 + plaintext.Length + 16];
            var nonce = Nonce(_sendPrefix, seq);
            var tag = payload.AsSpan(12 + plaintext.Length, 16);
            using var gcm = new AesGcm(_sendKey, 16);
            gcm.Encrypt(nonce, plaintext, payload.AsSpan(12, plaintext.Length), tag, Nonce(_sendPrefix, seq));
            // Layout: nonce prefix (4) | counter (8) | ciphertext | tag — the receiver rebuilds the nonce from its own
            // prefix plus the same counter and never trusts bytes off the wire for it.
            _sendPrefix.CopyTo(payload, 0);
            BinaryPrimitives.WriteInt64BigEndian(payload.AsSpan(4), seq);
            Sent++;
            LastFrameUtc = DateTime.UtcNow;
            return (seq, payload);
        }
    }

    /// <summary>Opens a frame. Rejects replays (counter at or below the window) and anything that fails authentication.</summary>
    public byte[] Open(ReadOnlySpan<byte> payload, out string? error)
    {
        error = null;
        if (payload.Length < 12 + 16) { error = "E2EE_SHORT_FRAME"; TamperRejected++; return []; }
        long seq = BinaryPrimitives.ReadInt64BigEndian(payload[4..12]);
        if (!payload[..4].SequenceEqual(_recvPrefix)) { error = "E2EE_PREFIX_MISMATCH"; TamperRejected++; return []; }
        if (seq <= 0) { error = "E2EE_BAD_COUNTER"; TamperRejected++; return []; }
        lock (_recvLock)
        {
            if (_anyReceived && seq <= _highest - WindowSize) { error = "E2EE_REPLAY"; ReplayRejected++; return []; }
            var plaintext = new byte[payload.Length - 28];
            try
            {
                using var gcm = new AesGcm(_recvKey, 16);
                gcm.Decrypt(Nonce(_recvPrefix, seq), payload[12..^16], payload[^16..], plaintext, Nonce(_recvPrefix, seq));
            }
            catch (CryptographicException) { error = "E2EE_AUTH_FAILED"; TamperRejected++; return []; }
            // Sliding window duplicate check.
            if (_anyReceived && seq <= _highest)
            {
                long back = _highest - seq;
                if (back >= WindowSize || ((_window >> (int)back) & 1) != 0) { error = "E2EE_REPLAY"; ReplayRejected++; return []; }
                _window |= 1UL << (int)back;
            }
            else
            {
                long shift = _anyReceived ? seq - _highest : 0;
                _window = shift >= WindowSize ? 0 : _window << (int)shift;
                _window |= 1;
                _highest = seq;
                _anyReceived = true;
            }
            Received++;
            LastFrameUtc = DateTime.UtcNow;
            return plaintext;
        }
    }

    private static byte[] Nonce(ReadOnlySpan<byte> prefix, long seq)
    {
        var n = new byte[12];
        prefix[..4].CopyTo(n);
        BinaryPrimitives.WriteInt64BigEndian(n.AsSpan(4), seq);
        return n;
    }

    /// <summary>
    /// The 8-byte confirmation code both screens show after the handshake. Derived from the PSK + frame keys, so a
    /// relay cannot make two different sessions display the same code.
    /// </summary>
    public string ConfirmationCode()
    {
        // confirmKey and transcript are identical on both sides, so both screens show the same code.
        var mac = HMACSHA256.HashData(_confirmKey, Encoding.ASCII.GetBytes("confirm"));
        uint v = BinaryPrimitives.ReadUInt32BigEndian(mac);
        return (v % 100_000_000).ToString("D8");
    }
}
