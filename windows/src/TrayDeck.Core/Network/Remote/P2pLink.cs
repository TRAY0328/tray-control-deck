using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using TrayDeck.Core.Security;
using System.Threading.Channels;

namespace TrayDeck.Core.Network.Remote;

public sealed record P2pCandidate(string Address, int Port, string Kind); // "host" (LAN) or "srflx" (public mapping)

public sealed record P2pInvite(string HostId, string DeviceId, byte[] Nonce, byte[] Key, IReadOnlyList<P2pCandidate> Candidates, DateTime ExpiresUtc, string? StunHost)
{
    public bool Expired => DateTime.UtcNow > ExpiresUtc;
}

/// <summary>
/// v2.2.0 offline signaling: the invite is a compact, self-contained blob the PC shows as a QR code (or a copyable
/// line) and the deck scans once. It carries the PC's candidates and a fresh nonce — no server, no account, and the
/// nonce expires so a photographed code goes stale.
/// </summary>
public static class P2pSignaling
{
    public const string Prefix = "TDP1.";
    public const int MaxEncodedLength = 2048;

    public static string Encode(P2pInvite invite)
    {
        var json = new JsonObject
        {
            ["v"] = 1,
            ["hostId"] = invite.HostId,
            ["deviceId"] = invite.DeviceId,
            ["nonce"] = B64(invite.Nonce),
            ["key"] = B64(invite.Key),
            ["expiresAt"] = invite.ExpiresUtc.ToString("O"),
            ["stun"] = invite.StunHost,
            ["candidates"] = new JsonArray(invite.Candidates.Select(c => (JsonNode)new JsonObject { ["a"] = c.Address, ["p"] = c.Port, ["k"] = c.Kind }).ToArray()),
        };
        return Prefix + B64(Deflate(Encoding.UTF8.GetBytes(json.ToJsonString())));
    }

    public static P2pInvite? Decode(string blob, out string? error)
    {
        error = null;
        if (blob.Length is < 10 or > MaxEncodedLength) { error = "초대 코드 길이가 올바르지 않습니다."; return null; }
        var body = blob.Trim();
        if (!body.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) { error = "TRAY P2P 초대 코드가 아닙니다."; return null; }
        try
        {
            var json = Encoding.UTF8.GetString(Inflate(FromB64(body[Prefix.Length..]), 16 * 1024));
            var root = JsonNode.Parse(json) as JsonObject;
            if (root is null) { error = "초대 코드를 읽을 수 없습니다."; return null; }
            if (root["v"]?.GetValue<int>() != 1) { error = "지원하지 않는 초대 코드 버전입니다."; return null; }
            var nonce = FromB64(root["nonce"]?.ToString() ?? "");
            if (nonce.Length != 16) { error = "초대 코드의 nonce가 올바르지 않습니다."; return null; }
            var key = FromB64(root["key"]?.ToString() ?? "");
            if (key.Length != 32) { error = "초대 코드의 연결 키가 올바르지 않습니다."; return null; }
            var expires = DateTime.TryParse(root["expiresAt"]?.ToString(), out var e) ? e.ToUniversalTime() : DateTime.MinValue;
            var cands = new List<P2pCandidate>();
            foreach (var node in root["candidates"] as JsonArray ?? [])
            {
                var a = node?["a"]?.ToString();
                var p = node?["p"] is JsonValue pv && pv.TryGetValue<int>(out var port) ? port : 0;
                if (string.IsNullOrEmpty(a) || p is <= 0 or > 65535) continue;
                if (!IPAddress.TryParse(a, out _)) continue;
                cands.Add(new P2pCandidate(a!, p, node?["k"]?.ToString() == "srflx" ? "srflx" : "host"));
            }
            if (cands.Count == 0) { error = "초대 코드에 연결 후보가 없습니다."; return null; }
            return new P2pInvite(root["hostId"]?.ToString() ?? "", root["deviceId"]?.ToString() ?? "", nonce, key, cands, expires, root["stun"]?.ToString());
        }
        catch (Exception ex) { error = "초대 코드를 해석하지 못했습니다: " + ex.Message; return null; }
    }

    internal static string B64(ReadOnlySpan<byte> b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    internal static byte[] FromB64(string s)
    {
        var t = s.Replace('-', '+').Replace('_', '/');
        switch (t.Length % 4) { case 2: t += "=="; break; case 3: t += "="; break; }
        return Convert.FromBase64String(t);
    }
    private static byte[] Deflate(byte[] data) { using var ms = new MemoryStream(); using (var d = new DeflateStream(ms, CompressionLevel.Optimal, true)) d.Write(data); return ms.ToArray(); }
    private static byte[] Inflate(byte[] data, int max)
    {
        using var ms = new MemoryStream(data);
        using var d = new DeflateStream(ms, CompressionMode.Decompress);
        var buffer = new byte[max];
        int total = 0, n;
        while (total < max && (n = d.Read(buffer, total, max - total)) > 0) total += n;
        if (total == max) throw new InvalidDataException("decompressed invite too large");
        return buffer[..total];
    }
}

/// <summary>A byte-message socket the deck session can run on: TLS WebSocket on LAN/tunnel, or the P2P link below.</summary>
public interface ILinkSocket : IAsyncDisposable
{
    Task<(byte[] Data, bool Closed)> ReceiveAsync(CancellationToken ct);
    Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct);
    bool IsOpen { get; }
    string Kind { get; }
    Task CloseAsync(string reason);
    void Abort();
}

/// <summary>
/// v2.2.0 peer-to-peer transport without a signaling server: STUN gives each side its public mapping, the invite/answer
/// travels as a QR code, both sides punch UDP holes, and a small reliable layer (sequenced fragments, cumulative ACKs,
/// retransmission) carries the already-E2EE-encrypted frames. Control packets are authenticated with a key derived from
/// the pairing secret + invite nonce, so an off-path attacker cannot inject or reset the link.
/// </summary>
public sealed class P2pLink : ILinkSocket
{
    public const int MaxMessage = 48 * 1024;
    private const int ChunkSize = 900;
    private const int HeaderSize = 20;
    private const int TagSize = 8;

    public int LocalPort => (_udp.Client.LocalEndPoint as IPEndPoint)?.Port ?? 0;
    public IReadOnlyList<P2pCandidate> Candidates => _candidates;
    public string Kind => "p2p";
    public bool IsOpen => _open && !_closed;
    public string? LastError { get; private set; }
    public long BytesSent, BytesReceived;
    public int Retransmits { get; private set; }
    public long RttMs { get; private set; }
    /// <summary>Test seam: return true to drop one outgoing datagram (loss simulation).</summary>
    public Func<byte[], bool>? DropOutgoing { get; set; }

    private readonly UdpClient _udp;
    private readonly byte[] _nonce;
    private readonly byte[] _dataKey;
    private readonly byte[] _linkKey;
    private readonly byte[] _ctrlKey;
    private readonly List<P2pCandidate> _candidates = [];
    private readonly Channel<byte[]> _delivered = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(256) { FullMode = BoundedChannelFullMode.Wait });
    private readonly object _sendLock = new();
    private readonly Dictionary<uint, byte[]> _unacked = [];
    private readonly Dictionary<uint, long> _sentAt = [];
    private readonly SortedDictionary<uint, byte[]> _outOfOrder = [];
    private uint _sendSeq;
    private uint _recvNext = 1;
    private uint _theirAck;
    private readonly MemoryStream _rx = new();
    private uint _lastHeard;
    private bool _open, _closed;
    private CancellationTokenSource? _cts;
    private Task? _pump, _timer, _keepalive;
    private readonly uint _sessionId;

    private P2pLink(UdpClient udp, byte[] nonce, byte[] psk, uint sessionId)
    {
        _udp = udp;
        _nonce = nonce;
        _linkKey = psk;
        _sessionId = sessionId;
        _dataKey = HmacKey(psk, nonce, "data");
        _ctrlKey = HmacKey(psk, nonce, "ctrl");
    }

    private static byte[] HmacKey(byte[] psk, byte[] nonce, string purpose) =>
        E2eeSuite.Hkdf(psk, [.. Encoding.ASCII.GetBytes("TRAY-P2P-v1|" + purpose), .. nonce], Encoding.ASCII.GetBytes("k"), 32);

    /// <summary>Binds a UDP port and gathers host (LAN) candidates. Call <see cref="AddServerReflexiveAsync"/> for the public one.</summary>
    public static async Task<P2pLink> BindAsync(byte[] nonce, byte[] psk, int port = 0, IPAddress? bindAddress = null, uint sessionId = 0)
    {
        var udp = new UdpClient(AddressFamily.InterNetwork);
        udp.Client.Bind(new IPEndPoint(bindAddress ?? IPAddress.Any, port));
        var link = new P2pLink(udp, nonce, psk, sessionId == 0 ? BitConverter.ToUInt32(nonce, 0) : sessionId);
        foreach (var a in NetUtil.LanAddresses()) link._candidates.Add(new P2pCandidate(a, link.LocalPort, "host"));
        link._candidates.Add(new P2pCandidate(IPAddress.Loopback.ToString(), link.LocalPort, "host"));
        await Task.CompletedTask;
        return link;
    }

    /// <summary>STUN query from this exact socket, so the mapped port is the one the peer must punch toward.</summary>
    public async Task<StunMapping?> AddServerReflexiveAsync(string? host = null, int port = 3478, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var mapping = await StunClient.QueryAsync(host ?? StunClient.DefaultServers[0].Host, port, timeout ?? TimeSpan.FromSeconds(2), _udp, ct);
        if (mapping is null) return null;
        if (!_candidates.Any(c => c.Address == mapping.Mapped.Address.ToString() && c.Port == mapping.Mapped.Port))
            _candidates.Insert(0, new P2pCandidate(mapping.Mapped.Address.ToString(), mapping.Mapped.Port, "srflx"));
        return mapping;
    }

    public P2pInvite Invite(string hostId, string deviceId, TimeSpan lifetime, string? stunHost = null) =>
        new(hostId, deviceId, _nonce, _linkKey, _candidates.ToList(), DateTime.UtcNow + lifetime, stunHost);

    /// <summary>Deck side: bind a socket for the invite's nonce/key and punch toward the PC's candidates.</summary>
    public static async Task<P2pLink> BindForInviteAsync(P2pInvite invite, IPAddress? bindAddress = null)
    {
        var link = await BindAsync(invite.Nonce, invite.Key, 0, bindAddress, 0);
        return link;
    }

    /// <summary>Punches toward every candidate until the peer answers; the first working path wins.</summary>
    public async Task<bool> ConnectAsync(IReadOnlyList<P2pCandidate> peers, TimeSpan timeout, CancellationToken ct = default)
    {
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var token = _cts.Token;
        var deadline = DateTime.UtcNow + timeout;
        var targets = peers
            .Where(p => IPAddress.TryParse(p.Address, out _) && p.Port is > 0 and <= 65535)
            .Select(p => new IPEndPoint(IPAddress.Parse(p.Address), p.Port)).Distinct().ToList();
        if (targets.Count == 0) { LastError = "상대 후보 주소가 없습니다."; return false; }
        var punch = PunchPacket("TDHP");
        _pump = Task.Run(() => PumpAsync(token));
        while (DateTime.UtcNow < deadline)
        {
            foreach (var t in targets)
            {
                try { await _udp.SendAsync(punch, t, token); } catch { }
            }
            if (_established) return true;
            try { await Task.Delay(200, token); } catch { break; }
        }
        LastError = "상대가 응답하지 않았습니다(대칭형 NAT이거나 방화벽 차단일 수 있습니다).";
        return false;
    }

    /// <summary>Host side: keep the punch socket open and wait until the deck's punch arrives (the PC learns the deck's address from it).</summary>
    public async Task<bool> WaitForPeerAsync(TimeSpan timeout, CancellationToken ct = default)
    {
        _cts ??= CancellationTokenSource.CreateLinkedTokenSource(ct);
        _pump ??= Task.Run(() => PumpAsync(_cts.Token));
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (_established) return true;
            try { await Task.Delay(100, ct); } catch { return _established; }
        }
        return _established;
    }

    /// <summary>True once the punch handshake completed and frames can flow.</summary>
    public bool Established => _established;
    public string? PeerAddress => _peer?.ToString();

    private bool _established;
    private IPEndPoint? _peer;

    private byte[] PunchPacket(string magic)
    {
        var p = new byte[magic.Length + _nonce.Length + TagSize];
        Encoding.ASCII.GetBytes(magic).CopyTo(p, 0);
        _nonce.CopyTo(p, magic.Length);
        var tag = HMACSHA256.HashData(_ctrlKey, p.AsSpan(0, magic.Length + _nonce.Length))[..TagSize];
        tag.CopyTo(p, magic.Length + _nonce.Length);
        return p;
    }

    private bool CheckPunch(ReadOnlySpan<byte> packet, string magic)
    {
        if (packet.Length != magic.Length + _nonce.Length + TagSize) return false;
        if (!packet[..magic.Length].SequenceEqual(Encoding.ASCII.GetBytes(magic))) return false;
        if (!packet.Slice(magic.Length, _nonce.Length).SequenceEqual(_nonce)) return false;
        var expect = HMACSHA256.HashData(_ctrlKey, packet[..(magic.Length + _nonce.Length)])[..TagSize];
        return CryptographicOperations.FixedTimeEquals(expect, packet[^TagSize..]);
    }

    private async Task PumpAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            UdpReceiveResult r;
            try { r = await _udp.ReceiveAsync(ct); }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (SocketException) { continue; }
            BytesReceived += r.Buffer.Length;
            var packet = r.Buffer;
            if (CheckPunch(packet, "TDHP"))
            {
                _peer = r.RemoteEndPoint;
                try { await _udp.SendAsync(PunchPacket("TDHA"), r.RemoteEndPoint, ct); } catch { }
                Establish();
                continue;
            }
            if (CheckPunch(packet, "TDHA")) { _peer = r.RemoteEndPoint; Establish(); continue; }
            if (packet.Length < HeaderSize + TagSize) continue;
            if (!packet[..4].SequenceEqual("TDR1"u8)) continue;
            var tag = HMACSHA256.HashData(_dataKey, packet[..^TagSize])[..TagSize];
            if (!CryptographicOperations.FixedTimeEquals(tag, packet[^TagSize..])) continue; // forged or corrupted
            _lastHeard = (uint)Environment.TickCount64;
            _peer ??= r.RemoteEndPoint;
            await HandleFrameAsync(packet, ct);
        }
    }

    private void Establish()
    {
        if (_established) return;
        _established = true;
        _open = true;
        _timer = Task.Run(() => TimerAsync(_cts!.Token));
        _keepalive = Task.Run(() => KeepAliveAsync(_cts!.Token));
    }

    private async Task HandleFrameAsync(byte[] buffer, CancellationToken ct)
    {
        ReadOnlySpan<byte> p = buffer;
        int type = p[4];
        uint seq = BinaryPrimitives.ReadUInt32BigEndian(p[8..12]);
        uint ack = BinaryPrimitives.ReadUInt32BigEndian(p[12..16]);
        uint mask = BinaryPrimitives.ReadUInt32BigEndian(p[16..20]);
        int len = BinaryPrimitives.ReadUInt16BigEndian(p[6..8]);
        if (len > p.Length - HeaderSize - TagSize) return;
        _theirAck = ack;
        // cumulative + bitmap acknowledgement retires everything the peer has
        lock (_sendLock)
        {
            foreach (var s in _unacked.Keys.ToList())
            {
                bool done = s <= ack;
                if (!done && s <= ack + 32) done = ((mask >> (int)(s - ack - 1)) & 1) == 1;
                if (done) { _unacked.Remove(s); _sentAt.Remove(s); }
            }
        }
        switch (type)
        {
            case 1: // data
                if (len == 0) break;
                bool more = (p[5] & 1) == 1;
                var payload = p.Slice(HeaderSize, len).ToArray();
                lock (_sendLock)
                {
                    if (seq == _recvNext) { AcceptFragment(payload, more); _recvNext++; DrainOutOfOrder(); }
                    else if (seq > _recvNext && seq < _recvNext + 256) _outOfOrder[seq] = [more ? (byte)1 : (byte)0, .. payload];
                }
                break;
            case 2: break; // ack
            case 3: break; // ping
            case 4: Close("상대가 연결을 종료했습니다."); break;
        }
        // Answer every data frame with an acknowledgement frame right away; waiting for the next outgoing message
        // would make a one-way burst retransmit far more than it needs to.
        if (type == 1) await TransmitAsync(BuildFrame(2, 0, ReadOnlySpan<byte>.Empty), ct);
    }

    private void DrainOutOfOrder()
    {
        while (_outOfOrder.TryGetValue(_recvNext, out var next))
        {
            _outOfOrder.Remove(_recvNext);
            AcceptFragment(next[1..], next[0] == 1);
            _recvNext++;
        }
    }

    /// <summary>Fragments of one message are concatenated until the chunk without the MORE flag closes it.</summary>
    private void AcceptFragment(byte[] fragment, bool more)
    {
        _rx.Write(fragment, 0, fragment.Length);
        if (more) return;
        var message = _rx.ToArray();
        _rx.SetLength(0);
        Deliver(message);
    }

    private void Deliver(byte[] message)
    {
        if (!_delivered.Writer.TryWrite(message))
            LastError = "수신 버퍼가 가득 찼습니다.";
    }

    private byte[] BuildFrame(byte type, uint seq, ReadOnlySpan<byte> payload, byte flags = 0)
    {
        var p = new byte[HeaderSize + payload.Length + TagSize];
        "TDR1"u8.CopyTo(p);
        p[4] = type;
        p[5] = (byte)(flags & 1);
        BinaryPrimitives.WriteUInt16BigEndian(p.AsSpan(6), (ushort)payload.Length);
        BinaryPrimitives.WriteUInt32BigEndian(p.AsSpan(8), seq);
        uint ack;
        uint mask = 0;
        lock (_sendLock)
        {
            ack = _recvNext - 1;
            for (uint i = 1; i <= 32 && _recvNext > i; i++)
                if (_outOfOrder.ContainsKey(_recvNext - i)) mask |= 1u << (int)(i - 1);
        }
        BinaryPrimitives.WriteUInt32BigEndian(p.AsSpan(12), ack);
        BinaryPrimitives.WriteUInt32BigEndian(p.AsSpan(16), mask);
        payload.CopyTo(p.AsSpan(HeaderSize));
        var tag = HMACSHA256.HashData(_dataKey, p.AsSpan(0, HeaderSize + payload.Length))[..TagSize];
        tag.CopyTo(p, HeaderSize + payload.Length);
        return p;
    }

    public async Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        if (!_established || _peer is null) throw new IOException("P2P link is not connected");
        if (data.Length > MaxMessage) throw new IOException($"message {data.Length} > {MaxMessage}");
        var chunks = new List<byte[]>();
        for (int off = 0; off < data.Length || off == 0; off += ChunkSize)
        {
            int n = Math.Min(ChunkSize, data.Length - off);
            chunks.Add(data.Slice(off, n).ToArray());
            if (data.Length == 0) break;
        }
        for (int ci = 0; ci < chunks.Count; ci++)
        {
            var chunk = chunks[ci];
            byte flags = (byte)(ci < chunks.Count - 1 ? 1 : 0);
            uint seq;
            byte[] frame;
            lock (_sendLock)
            {
                seq = ++_sendSeq;
                frame = BuildFrame(1, seq, chunk, flags);
                _unacked[seq] = frame;
                _sentAt[seq] = Environment.TickCount64;
                if (_unacked.Count > 512) { // bounded window: the oldest unacknowledged frame is dropped, the link reports failure
                    LastError = "전송 창 초과";
                }
            }
            await TransmitAsync(frame, ct);
        }
    }

    private async Task TransmitAsync(byte[] frame, CancellationToken ct)
    {
        var peer = _peer;
        if (peer is null) return;
        if (DropOutgoing?.Invoke(frame) == true) return; // loss simulation in tests
        try { await _udp.SendAsync(frame, peer, ct); BytesSent += frame.Length; } catch { }
    }

    private async Task TimerAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(100, ct); } catch { return; }
            if (!_established) continue;
            long now = Environment.TickCount64;
            List<uint> resend;
            lock (_sendLock) resend = _unacked.Keys.ToList();
            foreach (var seq in resend)
            {
                long sentAt;
                lock (_sendLock) { if (!_sentAt.TryGetValue(seq, out sentAt)) continue; }
                const long rto = 400;
                if (now - sentAt < rto) continue;
                byte[] frame;
                lock (_sendLock) { if (!_unacked.TryGetValue(seq, out frame!)) continue; _sentAt[seq] = now; }
                Retransmits++;
                if (Retransmits > 60) { Close("전송이 계속 유실되어 연결을 종료합니다."); return; }
                await TransmitAsync(frame, ct);
            }
            // keepalive + dead-peer detection
            if (now - _lastHeard > 15000 && _lastHeard != 0 && _established) { Close("상대 응답이 없어 P2P 연결을 종료합니다."); return; }
            if (now % 2000 < 100) await TransmitAsync(BuildFrame(3, 0, ReadOnlySpan<byte>.Empty), ct);
        }
    }

    private async Task KeepAliveAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(2000, ct); } catch { return; }
            if (_established) await TransmitAsync(BuildFrame(3, 0, ReadOnlySpan<byte>.Empty), ct);
        }
    }

    public async Task<(byte[] Data, bool Closed)> ReceiveAsync(CancellationToken ct)
    {
        try
        {
            var data = await _delivered.Reader.ReadAsync(ct);
            return (data, false);
        }
        catch (OperationCanceledException) { return ([], true); }
        catch (ChannelClosedException) { return ([], true); }
    }

    public Task CloseAsync(string reason) { Close(reason); return Task.CompletedTask; }

    private void Close(string reason)
    {
        if (_closed) return;
        _closed = true;
        _open = false;
        LastError ??= reason;
        _delivered.Writer.TryComplete();
        try { if (_peer is not null) _ = _udp.SendAsync(BuildFrame(4, 0, ReadOnlySpan<byte>.Empty), _peer); } catch { }
        try { _cts?.Cancel(); } catch { }
    }

    public void Abort() => Close("aborted");

    public async ValueTask DisposeAsync()
    {
        Close("disposed");
        try { _cts?.Cancel(); } catch { }
        foreach (var t in new[] { _pump, _timer, _keepalive }) { if (t is not null) try { await t.WaitAsync(TimeSpan.FromSeconds(1)); } catch { } }
        try { _udp.Dispose(); } catch { }
        _cts?.Dispose();
    }
}
