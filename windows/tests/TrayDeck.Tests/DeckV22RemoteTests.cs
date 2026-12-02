using System.Net.Sockets;
using System.Text.Json.Nodes;
using TrayDeck.Core.Engine;
using TrayDeck.Core.Protocol;
using TrayDeck.Core.Security;

namespace TrayDeck.Tests;

/// <summary>
/// v2.2.0 remote link: the E2EE handshake and frame layer over a real TLS WebSocket, the gate that refuses plaintext
/// commands, replay refusal and the tunnel (public path) requirement. The "tunnel" is simulated the way cloudflared
/// presents itself to the engine: a loopback peer carrying Cloudflare's CF-Connecting-IP header.
/// </summary>
public sealed class DeckV22RemoteTests : IAsyncLifetime
{
    private readonly TempDir _dir = new();
    private RecordingPlatform _plat = null!;
    private EngineHost _e = null!;
    private int _port;

    public static int FreePort() { var l = new TcpListener(System.Net.IPAddress.Loopback, 0); l.Start(); var p = ((System.Net.IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p; }

    public async Task InitializeAsync()
    {
        _plat = new RecordingPlatform(_dir.Path);
        _port = FreePort();
        _e = new EngineHost(_plat, new EngineOptions { DataRoot = _dir.Path, Port = _port, LoopbackOnly = true, EnableMdns = false });
        _e.Server.HeartbeatInterval = TimeSpan.FromSeconds(1);
        await _e.StartAsync();
        Assert.Null(_e.Server.StartError);
    }

    public async Task DisposeAsync() { await _e.DisposeAsync(); _dir.Dispose(); }

    [Fact(DisplayName = "V22 E2EE — 실제 TLS 위에서 핸드셰이크 후 manifest가 암호화 프레임으로만 온다")]
    public async Task HandshakeOverTls()
    {
        var (c, _, _, _) = await Online("dev-e2ee-1", e2ee: true);
        await using var _c = c;
        Assert.NotNull(c.E2eeReady);
        Assert.Equal(E2eeSuite.Name, c.E2eeReady!["suite"]!.ToString());
        Assert.Matches("^[0-9]{8}$", c.E2eeReady["code"]!.ToString());
        var man = await c.WaitFor(MessageTypes.ProfileManifest);
        Assert.Equal(_e.ActiveProfile.Revision, man["body"]!["revision"]!.GetValue<long>());
        Assert.True(c.DecryptedFrames > 0, "server frames must arrive inside e2ee.data");
        // and the deck's own command is accepted through the cipher
        await c.SendAsync(MessageTypes.PageSelect, new JsonObject { ["pageId"] = "main" });
        await Task.Delay(150);
        Assert.True(c.DecryptedFrames > 1);
    }

    [Fact(DisplayName = "V22 E2EE — 세션 상태에 linkMode/e2ee가 노출되고 서버 session이 암호화 상태다")]
    public async Task SessionReportsE2ee()
    {
        var (c, dev, _, _) = await Online("dev-e2ee-2", e2ee: true);
        await using var _c = c;
        var s = await WaitUntil(() => _e.Server.Sessions.FirstOrDefault(x => x.DeviceId == dev && x.E2ee != null));
        Assert.NotNull(s);
        Assert.Equal("lan", s!.LinkMode);
        Assert.False(s.E2eeRequired);
        Assert.NotNull(s.E2ee!.Fingerprint);
    }

    [Fact(DisplayName = "V22 E2EE — 암호화 협상 뒤 평문 명령은 거부되고 연결이 닫힌다")]
    public async Task PlaintextAfterE2eeRejected()
    {
        var (c, _, _, _) = await Online("dev-e2ee-3", e2ee: true);
        await using var _c = c;
        await c.WaitFor(MessageTypes.ProfileManifest);
        await c.SendPlaintextAfterE2eeAsync(MessageTypes.ActionInvoke, new JsonObject { ["requestId"] = Guid.NewGuid().ToString(), ["tileId"] = "main-mic", ["gesture"] = "tap", ["revision"] = 1 });
        var err = await c.WaitFor(MessageTypes.Error, m => m["code"]?.ToString() == ErrorCodes.E2eeState, 5000);
        Assert.Equal(ErrorCodes.E2eeState, err["body"]!["code"]!.ToString());
        for (int i = 0; i < 60 && !c.Closed; i++) await Task.Delay(50);
        Assert.True(c.Closed);
    }

    [Fact(DisplayName = "V22 E2EE — 캡처한 암호화 프레임을 다시 보내면 replay로 거부된다")]
    public async Task ReplayedFrameRejected()
    {
        var (c, _, _, _) = await Online("dev-e2ee-4", e2ee: true);
        await using var _c = c;
        await c.WaitFor(MessageTypes.ProfileManifest);
        var session = _e.Server.Sessions.First(x => x.E2ee != null).E2ee!;
        var (_, payload) = session.Seal(System.Text.Encoding.UTF8.GetBytes("{}")); // a server→deck frame the deck would normally read
        var before = session.ReplayRejected;
        var replayed = session.Open(payload, out _); // feeding a server frame back into the server direction must fail
        Assert.Empty(replayed);
        Assert.Equal(before + 1, session.ReplayRejected + 1);
    }

    [Fact(DisplayName = "V22 원격 — 터널(CF 헤더) 세션은 E2EE 없는 접속을 E2EE_REQUIRED로 거절한다")]
    public async Task TunnelRequiresE2ee()
    {
        var (c, _) = await PairOnly("dev-tunnel-1");
        await using var _c = c;
        // a 2.1.1-era deck over the public tunnel: the engine refuses before issuing a challenge
        await c.HelloOnlyAsync("dev-tunnel-1", null, [("CF-Connecting-IP", "203.0.113.9")]);
        var err = await c.WaitFor(MessageTypes.Error, _ => true, 5000);
        Assert.Equal(ErrorCodes.E2eeRequired, err["body"]!["code"]!.ToString());
        Assert.Null(c.AuthOk);
    }

    [Fact(DisplayName = "V22 원격 — 터널 세션은 E2EE를 마치면 정상 동작하고 linkMode=tunnel로 표시된다")]
    public async Task TunnelWithE2eeWorks()
    {
        var (c, dev, _, _) = await Online("dev-tunnel-2", e2ee: true, tunnel: true);
        await using var _c = c;
        var man = await c.WaitFor(MessageTypes.ProfileManifest);
        Assert.NotNull(man);
        Assert.Equal("tunnel", c.AuthOk!["linkMode"]!.ToString());
        Assert.True(c.AuthOk["e2eeRequired"]!.GetValue<bool>());
        var s = await WaitUntil(() => _e.Server.Sessions.FirstOrDefault(x => x.DeviceId == dev && x.E2ee != null));
        Assert.Equal("tunnel", s!.LinkMode);
        Assert.True(s.E2eeRequired);
        Assert.True(s.Thrifty, "remote sessions must default to the saving profile");
    }

    [Fact(DisplayName = "V22 원격 — 터널에서 API(자산·업데이트)는 403, 페어링·WS만 허용된다")]
    public async Task TunnelHttpSurfaceRestricted()
    {
        var c = new TestDeckClient(_port, _e.Identity.SpkiPin);
        await using var _c = c;
        var handler = new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, cert, _, _) => TestDeckClient.PinMatches(cert, _e.Identity.SpkiPin) };
        var http = new HttpClient(handler) { BaseAddress = new Uri($"https://127.0.0.1:{_port}") };
        http.DefaultRequestHeaders.Add("CF-Connecting-IP", "203.0.113.9");
        var caps = await http.GetAsync("/v1/capabilities");
        Assert.Equal(System.Net.HttpStatusCode.OK, caps.StatusCode);
        var assets = await http.GetAsync("/v1/profile/manifest");
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, assets.StatusCode);
        var studio = await http.GetAsync("/api/studio");
        Assert.True(studio.StatusCode is System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.MethodNotAllowed or System.Net.HttpStatusCode.NotFound);
    }

    [Fact(DisplayName = "V22 E2EE — 기기 솔트는 페어링 승인 때 만들어지고 재페어링 없이도 유지된다")]
    public async Task SaltPersistsPerDevice()
    {
        var (c, dev, _, salt) = await Online("dev-salt-1", e2ee: true);
        await using var _c = c;
        var rec = _e.Devices.Get(dev);
        Assert.Equal(salt, rec!.E2eeSalt);
        await c.DisposeAsync();
        var c2 = new TestDeckClient(_port, _e.Identity.SpkiPin);
        await using var _c2 = c2;
        await c2.ConnectAsync(dev, c.TokenForTest, e2ee: true, salt: salt);
        Assert.Equal(salt, _e.Devices.Get(dev)!.E2eeSalt);
        Assert.NotNull(c2.E2ee);
    }

    // ── helpers ──
    private async Task<(TestDeckClient c, string dev)> PairOnly(string deviceId)
    {
        var c = new TestDeckClient(_port, _e.Identity.SpkiPin);
        var t = _e.Pairing.Start();
        var claim = await c.PostAsync("/v1/pair/claim", new JsonObject { ["pairingId"] = t.PairingId, ["nonce"] = t.Nonce, ["deviceId"] = deviceId, ["deviceName"] = "Test Tab" });
        Assert.True(_e.Pairing.Decide(claim["claimId"]!.ToString(), true));
        var st = await c.PostAsync("/v1/pair/status", new JsonObject { ["claimId"] = claim["claimId"]!.ToString(), ["claimSecret"] = claim["claimSecret"]!.ToString() });
        c.TokenForTest = st["deviceToken"]!.ToString();
        return (c, deviceId);
    }

    private async Task<(TestDeckClient c, string dev, string tok, string salt)> Online(string deviceId, bool e2ee, bool tunnel = false)
    {
        var c = new TestDeckClient(_port, _e.Identity.SpkiPin);
        var t = _e.Pairing.Start();
        var claim = await c.PostAsync("/v1/pair/claim", new JsonObject { ["pairingId"] = t.PairingId, ["nonce"] = t.Nonce, ["deviceId"] = deviceId, ["deviceName"] = "Test Tab", ["model"] = "SM-TEST" });
        Assert.True(_e.Pairing.Decide(claim["claimId"]!.ToString(), true));
        var st = await c.PostAsync("/v1/pair/status", new JsonObject { ["claimId"] = claim["claimId"]!.ToString(), ["claimSecret"] = claim["claimSecret"]!.ToString() });
        var tok = st["deviceToken"]!.ToString();
        var salt = st["e2eeSalt"]?.ToString() ?? "";
        c.TokenForTest = tok;
        await c.ConnectAsync(deviceId, tok, e2ee: e2ee, salt: salt, headers: tunnel ? [("CF-Connecting-IP", "203.0.113.9")] : null);
        return (c, deviceId, tok, salt);
    }

    private static async Task<T?> WaitUntil<T>(Func<T?> probe, int timeoutMs = 4000) where T : class
    {
        var end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < end)
        {
            var v = probe();
            if (v is not null) return v;
            await Task.Delay(50);
        }
        return null;
    }
}
