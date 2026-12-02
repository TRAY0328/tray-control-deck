using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using TrayDeck.Core.Network;
using TrayDeck.Core.Network.Remote;
using TrayDeck.Core.Security;

namespace TrayDeck.Tests;

/// <summary>
/// v2.2.0 transport layer: cloudflared quick-tunnel life cycle (real child process, fake binary), STUN parsing and NAT
/// classification (mock STUN responder), offline signaling, and the UDP P2P link with simulated packet loss.
/// </summary>
public sealed class DeckV22TransportTests
{
    // ── cloudflared ──────────────────────────────────────────────────────────────────────────────────────────────

    [Fact(DisplayName = "V22 터널 — cloudflared 인자와 URL 파싱")]
    public void ParsesUrlAndArgs()
    {
        Assert.Equal("https://silly-blue-otter.trycloudflare.com", CloudflaredTunnel.ParseQuickTunnelUrl("INF |  https://silly-blue-otter.trycloudflare.com  |"));
        Assert.Equal("https://abc-def.trycloudflare.com", CloudflaredTunnel.ParseQuickTunnelUrl("2026-12-02T00:00:00Z INF Registered tunnel connection url=https://abc-def.trycloudflare.com"));
        Assert.Null(CloudflaredTunnel.ParseQuickTunnelUrl("INF no url here"));
        var args = CloudflaredTunnel.BuildArgs(43728);
        Assert.Contains("tunnel", args);
        Assert.Contains("https://127.0.0.1:43728", args);
        Assert.Contains("--no-tls-verify", args);
        Assert.Contains("--no-autoupdate", args);
        Assert.EndsWith(OperatingSystem.IsWindows() ? "cloudflared-windows-amd64.exe" : "cloudflared-linux-amd64", CloudflaredTunnel.AssetName().Replace("arm64", "amd64"));
    }

    [Fact(DisplayName = "V22 터널 — 가짜 cloudflared 프로세스 기동·URL 수신·종료 정리")]
    public async Task TunnelProcessLifecycle()
    {
        // The fake cloudflared is a POSIX shell script: it proves the child-process manager on Linux/macOS only.
        // The Linux job runs this test; Windows skips it rather than pretending to test a script it cannot run.
        if (OperatingSystem.IsWindows()) return;
        using var dir = new TempDir();
        var script = WriteFakeCloudflared(dir.Path, """
            #!/bin/sh
            echo "INF Requesting new quick Tunnel on trycloudflare.com..."
            echo "INF |  https://quiet-test-otter.trycloudflare.com  |"
            while true; do sleep 1; done
            """);
        var tunnel = new CloudflaredTunnel(43728, dir.Path) { ConfiguredBinary = script, Probe = (_, _) => Task.FromResult(true), StartupTimeout = TimeSpan.FromSeconds(10) };
        Assert.True(await tunnel.StartAsync());
        Assert.Equal(TunnelStatus.Running, tunnel.Status);
        Assert.Equal("https://quiet-test-otter.trycloudflare.com", tunnel.PublicUrl);
        var pid = tunnel.ProcessId;
        Assert.NotNull(pid);
        await tunnel.StopAsync();
        Assert.Equal(TunnelStatus.Stopped, tunnel.Status);
        Assert.Null(tunnel.PublicUrl);
        await Task.Delay(300);
        Assert.True(ProcessGone(pid!.Value), "cloudflared child must not survive StopAsync");
        await tunnel.DisposeAsync();
    }

    [Fact(DisplayName = "V22 터널 — 바이너리가 없으면 Missing 상태와 안내를 남긴다(가짜 생성 실패)")]
    public async Task TunnelMissingBinary()
    {
        using var dir = new TempDir();
        var tunnel = new CloudflaredTunnel(43728, dir.Path) { ConfiguredBinary = Path.Combine(dir.Path, "not-here") };
        Assert.False(await tunnel.StartAsync());
        Assert.Equal(TunnelStatus.Missing, tunnel.Status);
        Assert.Contains("cloudflared", tunnel.LastError);
        await tunnel.DisposeAsync();
    }

    [Fact(DisplayName = "V22 터널 — 주소를 못 받으면 타임아웃으로 실패하고 프로세스를 남기지 않는다")]
    public async Task TunnelStartupTimeout()
    {
        // POSIX shell script again — verified by the Linux job, skipped on Windows.
        if (OperatingSystem.IsWindows()) return;
        using var dir = new TempDir();
        var script = WriteFakeCloudflared(dir.Path, """
            #!/bin/sh
            echo "INF starting, no url yet"
            while true; do sleep 1; done
            """);
        var tunnel = new CloudflaredTunnel(43729, dir.Path) { ConfiguredBinary = script, StartupTimeout = TimeSpan.FromSeconds(2) };
        Assert.False(await tunnel.StartAsync());
        Assert.Equal(TunnelStatus.Failed, tunnel.Status);
        Assert.Null(tunnel.ProcessId);
        await tunnel.DisposeAsync();
    }

    // ── STUN / NAT ──────────────────────────────────────────────────────────────────────────────────────────────

    [Fact(DisplayName = "V22 STUN — XOR-MAPPED-ADDRESS 응답 파싱")]
    public void ParsesStunResponse()
    {
        var txid = RandomNumberGenerator.GetBytes(12);
        var response = BuildStunResponse(txid, IPAddress.Parse("203.0.113.7"), 54321);
        var local = new IPEndPoint(IPAddress.Parse("192.168.0.10"), 40000);
        var m = StunClient.Parse(response, txid, local, 12);
        Assert.NotNull(m);
        Assert.Equal("203.0.113.7:54321", m!.Mapped.ToString());
        Assert.Equal(local, m.Local);
    }

    [Fact(DisplayName = "V22 STUN — 위조된 트랜잭션/쿠키는 받지 않는다")]
    public void RejectsForgedStun()
    {
        var txid = RandomNumberGenerator.GetBytes(12);
        var response = BuildStunResponse(txid, IPAddress.Parse("203.0.113.7"), 54321);
        Assert.Null(StunClient.Parse(response, RandomNumberGenerator.GetBytes(12), new IPEndPoint(IPAddress.Loopback, 1), 1));
        var badCookie = response.ToArray();
        badCookie[4] ^= 0xFF;
        Assert.Null(StunClient.Parse(badCookie, txid, new IPEndPoint(IPAddress.Loopback, 1), 1));
    }

    [Fact(DisplayName = "V22 NAT — 공인 매핑이 일정하면 콘형(P2P 가능), 목적지마다 다르면 대칭형")]
    public async Task NatClassification()
    {
        using var a = new MockStunServer(offset: 0);
        using var b = new MockStunServer(offset: 0);
        var cone = await NatProbe.ProbeAsync([("127.0.0.1", a.Port), ("127.0.0.1", b.Port)], TimeSpan.FromMilliseconds(600));
        Assert.Equal(NatType.ConeNat, cone.Kind);
        Assert.True(cone.P2pViable);

        using var c1 = new MockStunServer(offset: 0);
        using var c2 = new MockStunServer(offset: 5);
        var symmetric = await NatProbe.ProbeAsync([("127.0.0.1", c1.Port), ("127.0.0.1", c2.Port)], TimeSpan.FromMilliseconds(600));
        Assert.Equal(NatType.SymmetricNat, symmetric.Kind);
        Assert.False(symmetric.P2pViable);
    }

    [Fact(DisplayName = "V22 NAT — 응답이 없으면 차단으로 보고한다")]
    public async Task NatBlocked()
    {
        var profile = await NatProbe.ProbeAsync([("127.0.0.1", 9)], TimeSpan.FromMilliseconds(300));
        Assert.Equal(NatType.Blocked, profile.Kind);
        Assert.False(profile.P2pViable);
    }

    // ── signaling ───────────────────────────────────────────────────────────────────────────────────────────────

    [Fact(DisplayName = "V22 P2P 초대 코드 — 압축 인코딩/디코딩, 만료·변조 거절")]
    public void InviteRoundTrip()
    {
        var invite = new P2pInvite("host-1", "dev-1", RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(32),
            [new P2pCandidate("192.168.0.10", 40001, "host"), new P2pCandidate("203.0.113.7", 40001, "srflx")],
            DateTime.UtcNow.AddMinutes(10), "stun.cloudflare.com");
        var blob = P2pSignaling.Encode(invite);
        Assert.StartsWith("TDP1.", blob);
        Assert.True(blob.Length < P2pSignaling.MaxEncodedLength, $"invite should stay QR-sized, got {blob.Length}");
        var decoded = P2pSignaling.Decode(blob, out var error);
        Assert.Null(error);
        Assert.NotNull(decoded);
        Assert.Equal(2, decoded!.Candidates.Count);
        Assert.Equal(invite.Nonce, decoded.Nonce);
        Assert.False(decoded.Expired);

        var expired = P2pSignaling.Decode(P2pSignaling.Encode(invite with { ExpiresUtc = DateTime.UtcNow.AddMinutes(-1) }), out _);
        Assert.True(expired!.Expired);

        Assert.Null(P2pSignaling.Decode("TDP1.not-base64", out var e1));
        Assert.NotNull(e1);
        Assert.Null(P2pSignaling.Decode("https://example.com", out var e2));
        Assert.NotNull(e2);
    }

    // ── P2P link ───────────────────────────────────────────────────────────────────────────────────────────────

    [Fact(DisplayName = "V22 P2P 링크 — 루프백 홀펀칭 후 양방향 메시지 전송")]
    public async Task P2pLinkRoundTrip()
    {
        var nonce = RandomNumberGenerator.GetBytes(16);
        var psk = RandomNumberGenerator.GetBytes(32);
        await using var a = await P2pLink.BindAsync(nonce, psk, bindAddress: IPAddress.Loopback);
        await using var b = await P2pLink.BindAsync(nonce, psk, bindAddress: IPAddress.Loopback);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var ca = a.ConnectAsync(b.Candidates, TimeSpan.FromSeconds(6), cts.Token);
        var cb = b.ConnectAsync(a.Candidates, TimeSpan.FromSeconds(6), cts.Token);
        Assert.True(await ca, a.LastError);
        Assert.True(await cb, b.LastError);

        var payload = Encoding.UTF8.GetBytes("{\"type\":\"e2ee.data\",\"body\":{\"c\":\"AAAA\"}}");
        await a.SendAsync(payload, cts.Token);
        var (got, closed) = await b.ReceiveAsync(cts.Token);
        Assert.False(closed);
        Assert.Equal(payload, got);

        // a message larger than one datagram must be fragmented and reassembled
        var big = RandomNumberGenerator.GetBytes(9000);
        await b.SendAsync(big, cts.Token);
        var (gotBig, _) = await a.ReceiveAsync(cts.Token);
        Assert.Equal(big, gotBig);
    }

    [Fact(DisplayName = "V22 P2P 링크 — 15% 패킷 손실에서도 재전송으로 모든 메시지가 도착한다")]
    public async Task P2pLinkSurvivesLoss()
    {
        var nonce = RandomNumberGenerator.GetBytes(16);
        var psk = RandomNumberGenerator.GetBytes(32);
        await using var a = await P2pLink.BindAsync(nonce, psk, bindAddress: IPAddress.Loopback);
        await using var b = await P2pLink.BindAsync(nonce, psk, bindAddress: IPAddress.Loopback);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var rnd = new Random(1234);
        a.DropOutgoing = _ => rnd.NextDouble() < 0.15;
        b.DropOutgoing = _ => rnd.NextDouble() < 0.15;
        var ta = a.ConnectAsync(b.Candidates, TimeSpan.FromSeconds(8), cts.Token);
        var tb = b.ConnectAsync(a.Candidates, TimeSpan.FromSeconds(8), cts.Token);
        Assert.True(await ta, a.LastError);
        Assert.True(await tb, b.LastError);

        const int count = 25;
        var sent = new List<byte[]>();
        var received = new List<byte[]>();
        var reader = Task.Run(async () =>
        {
            for (int i = 0; i < count; i++)
            {
                var (msg, closed) = await b.ReceiveAsync(cts.Token);
                if (closed) break;
                received.Add(msg);
            }
        });
        for (int i = 0; i < count; i++)
        {
            var msg = RandomNumberGenerator.GetBytes(200 + i * 3);
            sent.Add(msg);
            await a.SendAsync(msg, cts.Token);
        }
        await reader.WaitAsync(TimeSpan.FromSeconds(18));
        Assert.Equal(count, received.Count);
        for (int i = 0; i < count; i++) Assert.Equal(sent[i], received[i]);
        Assert.True(a.Retransmits > 0, "loss should have forced retransmissions");
    }

    [Fact(DisplayName = "V22 P2P 링크 — 패어링 키가 다른 상대의 펀치 패킷은 무시한다")]
    public async Task P2pRejectsWrongKeyPunch()
    {
        var nonce = RandomNumberGenerator.GetBytes(16);
        await using var a = await P2pLink.BindAsync(nonce, RandomNumberGenerator.GetBytes(32), bindAddress: IPAddress.Loopback);
        await using var b = await P2pLink.BindAsync(nonce, RandomNumberGenerator.GetBytes(32), bindAddress: IPAddress.Loopback);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        Assert.False(await a.ConnectAsync(b.Candidates, TimeSpan.FromSeconds(2), cts.Token));
        Assert.Contains("응답", a.LastError);
    }

    // ── helpers ────────────────────────────────────────────────────────────────────────────────────────────────

    private static string WriteFakeCloudflared(string dir, string body)
    {
        var path = Path.Combine(dir, "cloudflared");
        File.WriteAllText(path, body.Replace("\r\n", "\n"));
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return path;
    }

    private static bool ProcessGone(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return p.HasExited; } catch { return true; }
    }

    internal static byte[] BuildStunResponse(byte[] txid, IPAddress mapped, int port)
    {
        var value = new byte[8];
        value[1] = 0x01;
        BinaryPrimitives.WriteUInt16BigEndian(value.AsSpan(2), (ushort)(port ^ 0x2112));
        var addr = mapped.GetAddressBytes();
        for (int i = 0; i < 4; i++) value[4 + i] = (byte)(addr[i] ^ new byte[] { 0x21, 0x12, 0xA4, 0x42 }[i]);
        var msg = new byte[20 + 4 + 8];
        BinaryPrimitives.WriteUInt16BigEndian(msg.AsSpan(0), 0x0101);
        BinaryPrimitives.WriteUInt16BigEndian(msg.AsSpan(2), 12);
        BinaryPrimitives.WriteUInt32BigEndian(msg.AsSpan(4), 0x2112A442);
        txid.CopyTo(msg, 8);
        BinaryPrimitives.WriteUInt16BigEndian(msg.AsSpan(20), 0x0020);
        BinaryPrimitives.WriteUInt16BigEndian(msg.AsSpan(22), 8);
        value.CopyTo(msg, 24);
        return msg;
    }

    /// <summary>A UDP STUN responder that answers with the sender's endpoint, optionally shifting the port per query.</summary>
    private sealed class MockStunServer : IDisposable
    {
        private readonly UdpClient _udp;
        private readonly int _offset;
        private readonly Task _loop;
        public int Port => ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;

        public MockStunServer(int offset)
        {
            _offset = offset;
            _udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            _loop = Task.Run(LoopAsync);
        }

        private async Task LoopAsync()
        {
            while (true)
            {
                UdpReceiveResult r;
                try { r = await _udp.ReceiveAsync(); } catch { return; }
                if (r.Buffer.Length < 20) continue;
                var txid = r.Buffer[8..20];
                var mapped = new IPAddress(new[] { (byte)127, (byte)0, (byte)0, (byte)1 });
                var response = BuildStunResponse(txid, mapped, r.RemoteEndPoint.Port + _offset);
                try { await _udp.SendAsync(response, r.RemoteEndPoint); } catch { return; }
            }
        }

        public void Dispose() { try { _udp.Dispose(); } catch { } }
    }
}
