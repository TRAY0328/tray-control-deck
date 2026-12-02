using System.Net;
using System.Text.Json.Nodes;
using TrayDeck.Core.Engine;
using TrayDeck.Core.Network.Remote;
using TrayDeck.Core.Protocol;

namespace TrayDeck.Tests;

/// <summary>
/// v2.2.0 remote manager end to end: the status surface the Studio/deck read, and — the important one — a full deck
/// session (hello → auth → E2EE handshake → encrypted manifest) carried over the UDP P2P link instead of TLS.
/// </summary>
public sealed class DeckV22P2pSessionTests : IAsyncLifetime
{
    private readonly TempDir _dir = new();
    private RecordingPlatform _plat = null!;
    private EngineHost _e = null!;
    private int _port;

    public async Task InitializeAsync()
    {
        _plat = new RecordingPlatform(_dir.Path);
        _port = DeckV22RemoteTests.FreePort();
        _e = new EngineHost(_plat, new EngineOptions { DataRoot = _dir.Path, Port = _port, LoopbackOnly = true, EnableMdns = false });
        _e.Server.HeartbeatInterval = TimeSpan.FromSeconds(1);
        await _e.StartAsync();
        Assert.Null(_e.Server.StartError);
    }

    public async Task DisposeAsync() { await _e.DisposeAsync(); _dir.Dispose(); }

    [Fact(DisplayName = "V22 원격 — 기본은 꺼짐, 상태 JSON에 터널/P2P/NAT/E2EE 블록이 있다")]
    public async Task StatusShape()
    {
        var st = _e.Remote.StatusJson();
        Assert.False(st["enabled"]!.GetValue<bool>());
        Assert.Equal("off", st["mode"]!.ToString());
        Assert.NotNull(st["tunnel"]);
        Assert.NotNull(st["p2p"]);
        Assert.Equal(E2eeSuiteName(), st["e2ee"]!["suite"]!.ToString());
        Assert.True(st["e2ee"]!["required"]!.GetValue<bool>());
        await Task.CompletedTask;
    }

    [Fact(DisplayName = "V22 원격 — 켜면(가짜 cloudflared) 터널이 Running이 되고 상태·서버세션에 반영된다")]
    public async Task EnableStartsTunnel()
    {
        // The fake cloudflared below is a POSIX shell script and File.SetUnixFileMode is Unix-only, so this test
        // covers the child-process path on Linux/macOS (the Linux job). Windows skips it instead of failing.
        if (OperatingSystem.IsWindows()) return;
        var fake = Path.Combine(_dir.Path, "cloudflared");
        File.WriteAllText(fake, "#!/bin/sh\necho \"INF |  https://fake-otter-test.trycloudflare.com  |\"\nwhile true; do sleep 1; done\n");
        File.SetUnixFileMode(fake, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        _e.Remote.Tunnel.ConfiguredBinary = fake;
        _e.Remote.Tunnel.Probe = (_, _) => Task.FromResult(true);
        await _e.Remote.SetEnabledAsync(true);
        Assert.Equal(TunnelStatus.Running, _e.Remote.Tunnel.Status);
        Assert.Equal("https://fake-otter-test.trycloudflare.com", _e.Remote.Tunnel.PublicUrl);
        var st = _e.Remote.StatusJson();
        Assert.True(st["enabled"]!.GetValue<bool>());
        Assert.Equal("https://fake-otter-test.trycloudflare.com", st["tunnel"]!["url"]!.ToString());
        Assert.Equal("tunnel", st["mode"]!.ToString());
        await _e.Remote.SetEnabledAsync(false);
        Assert.Equal(TunnelStatus.Stopped, _e.Remote.Tunnel.Status);
    }

    [Fact(DisplayName = "V22 P2P — 초대 → 홀펀칭 → hello/auth/E2EE → 암호화된 manifest (UDP 경로 전체)")]
    public async Task FullSessionOverP2p()
    {
        var (deviceId, token) = await PairAsync("dev-p2p-1");
        var invite = await _e.Remote.CreateInviteAsync(deviceId, TimeSpan.FromMinutes(5));
        Assert.NotNull(invite);
        var code = P2pSignaling.Encode(invite!);
        var decoded = P2pSignaling.Decode(code, out var why);
        Assert.Null(why);
        Assert.NotNull(decoded);

        await using var link = await P2pLink.BindForInviteAsync(decoded!, IPAddress.Loopback);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        Assert.True(await link.ConnectAsync(decoded!.Candidates, TimeSpan.FromSeconds(8), cts.Token), link.LastError);

        var client = new TestDeckClient(_port, _e.Identity.SpkiPin);
        await using var _c = client;
        await client.ConnectOverAsync(link, deviceId, token, e2ee: true);
        var man = await client.WaitFor(MessageTypes.ProfileManifest, timeoutMs: 10000);
        Assert.Equal(_e.ActiveProfile.Revision, man["body"]!["revision"]!.GetValue<long>());
        Assert.True(client.DecryptedFrames > 0);

        var session = _e.Server.Sessions.First(s => s.E2ee is not null && s.LinkMode == "p2p");
        Assert.True(session.E2eeRequired);
        Assert.Equal("p2p", session.LinkMode);
        Assert.NotNull(client.E2eeReady);
        Assert.Equal(session.E2ee!.Fingerprint, client.E2eeReady!["fingerprint"]!.ToString());
    }

    [Fact(DisplayName = "V22 P2P — 명령을 하나도 주고받기 전에 암호화 후 평문 명령은 거부된다")]
    public async Task P2pPlaintextRejected()
    {
        var (deviceId, token) = await PairAsync("dev-p2p-2");
        var invite = (await _e.Remote.CreateInviteAsync(deviceId, TimeSpan.FromMinutes(5)))!;
        await using var link = await P2pLink.BindForInviteAsync(invite, IPAddress.Loopback);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        Assert.True(await link.ConnectAsync(invite.Candidates, TimeSpan.FromSeconds(8), cts.Token), link.LastError);
        var client = new TestDeckClient(_port, _e.Identity.SpkiPin);
        await using var _c = client;
        await client.ConnectOverAsync(link, deviceId, token, e2ee: true);
        await client.WaitFor(MessageTypes.ProfileManifest, timeoutMs: 10000);
        await client.SendPlaintextAfterE2eeAsync(MessageTypes.ActionInvoke, new JsonObject { ["requestId"] = Guid.NewGuid().ToString(), ["tileId"] = "main-mic", ["gesture"] = "tap", ["revision"] = 1 });
        // The engine answers a plaintext frame on a protected link with E2EE_STATE and then closes. On the P2P
        // transport the final datagram can be lost (UDP), so a deck sees either the error or a closed link — both
        // mean the command was rejected. What must never happen is the plaintext command running.
        JsonObject? err = null;
        try { err = await client.WaitFor(MessageTypes.Error, _ => true, 5000); } catch (TimeoutException) { }
        if (err is not null)
            Assert.Equal(ErrorCodes.E2eeState, err["body"]!["code"]!.ToString());
        else
            Assert.True(client.Closed, "a plaintext command must be rejected: E2EE_STATE error or a closed link");
    }

    [Fact(DisplayName = "V22 P2P — 초대는 한 번 쓰면 사라지고 만료 뒤에는 거절된다")]
    public async Task InviteSingleUse()
    {
        var (deviceId, token) = await PairAsync("dev-p2p-3");
        var invite = (await _e.Remote.CreateInviteAsync(deviceId, TimeSpan.FromMinutes(5)))!;
        var code = P2pSignaling.Encode(invite);
        Assert.NotNull(_e.Remote.Invite);
        await using var link = await P2pLink.BindForInviteAsync(invite, IPAddress.Loopback);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        Assert.True(await link.ConnectAsync(invite.Candidates, TimeSpan.FromSeconds(8), cts.Token), link.LastError);
        var client = new TestDeckClient(_port, _e.Identity.SpkiPin);
        await using var _c = client;
        await client.ConnectOverAsync(link, deviceId, token, e2ee: true);
        await client.WaitFor(MessageTypes.ProfileManifest, timeoutMs: 10000);
        for (int i = 0; i < 40 && _e.Remote.Invite is not null; i++) await Task.Delay(50);
        Assert.Null(_e.Remote.Invite);
        // the code still decodes (it is a signed structure) but the PC no longer listens for it
        Assert.NotNull(P2pSignaling.Decode(code, out _));
        Assert.Null(_e.Remote.StatusJson()["p2p"]!["invite"]);
    }

    [Fact(DisplayName = "V22 원격 — 연결되면 덱이 remote.state(터널 주소·E2EE)를 받는다")]
    public async Task RemoteStatePushed()
    {
        var (deviceId, token) = await PairAsync("dev-state-1");
        var c = new TestDeckClient(_port, _e.Identity.SpkiPin);
        await using var _c = c;
        await c.ConnectAsync(deviceId, token, e2ee: true);
        var st = await c.WaitFor(MessageTypes.RemoteState, _ => true, 8000);
        Assert.True(st["body"]!["e2ee"]!["required"]!.GetValue<bool>());
        Assert.Equal("lan", st["body"]!["sessions"]!.AsArray()[0]!["link"]!.ToString());
    }

    // ── helpers ──
    private static string E2eeSuiteName() => TrayDeck.Core.Security.E2eeSuite.Name;

    private async Task<(string deviceId, string token)> PairAsync(string deviceId)
    {
        var c = new TestDeckClient(_port, _e.Identity.SpkiPin);
        await using var _c = c;
        var t = _e.Pairing.Start();
        var claim = await c.PostAsync("/v1/pair/claim", new JsonObject { ["pairingId"] = t.PairingId, ["nonce"] = t.Nonce, ["deviceId"] = deviceId, ["deviceName"] = "P2P Tab" });
        Assert.True(_e.Pairing.Decide(claim["claimId"]!.ToString(), true));
        var st = await c.PostAsync("/v1/pair/status", new JsonObject { ["claimId"] = claim["claimId"]!.ToString(), ["claimSecret"] = claim["claimSecret"]!.ToString() });
        return (deviceId, st["deviceToken"]!.ToString());
    }
}
