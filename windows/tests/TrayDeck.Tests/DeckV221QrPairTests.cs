using System.Text.Json.Nodes;
using TrayDeck.Core.Engine;
using TrayDeck.Core.Protocol;
using TrayDeck.Core.Security;

namespace TrayDeck.Tests;

/// <summary>
/// v2.2.1 regression for the reported "QR will not connect, two errors repeat forever" bug.
///
/// v2.2.0 decided whether a deck wanted encryption by looking for the engine's preferred suite (X25519) alone. The
/// Android app can only do P-256 (Conscrypt has no X25519 on its minSdk), so every phone looked like a plaintext deck:
/// the PC marked the session online, sent the E2EE salt anyway, the app began the handshake, and the server answered
/// E2EE_FAILED and closed — once per reconnect, which is the loop the user photographed.
/// These tests pin the negotiated behaviour: any supported suite is accepted, a deck that offers nothing usable gets no
/// salt, and a full QR-paired session works over P-256.
/// </summary>
public sealed class DeckV221QrPairTests : IAsyncLifetime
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

    [Fact(DisplayName = "V221 E2EE — 제안 목록에서 지원하는 스위트를 고른다 (P-256 전용 안드로이드 포함)")]
    public void NegotiatesAnySupportedSuite()
    {
        Assert.Equal(E2eeSuite.P256Suite, E2eeSuite.NegotiateSuite(new JsonArray((JsonNode)E2eeSuite.P256Suite)));
        Assert.Equal(E2eeSuite.X25519Suite, E2eeSuite.NegotiateSuite(new JsonArray((JsonNode)E2eeSuite.P256Suite, (JsonNode)E2eeSuite.X25519Suite)));
        Assert.Null(E2eeSuite.NegotiateSuite(new JsonArray((JsonNode)"x25519-draft-unknown")));
        Assert.Null(E2eeSuite.NegotiateSuite(null));
    }

    [Fact(DisplayName = "V221 QR — P-256만 제안하는 기기도 auth.ok에서 salt·스위트를 받고 E2EE 세션을 끝낸다")]
    public async Task P256OnlyDeckCompletesSession()
    {
        await using var c = new TestDeckClient(_port, _e.Identity.SpkiPin);
        var (dev, tok) = await c.PairAsync(_e, "dev-" + Guid.NewGuid().ToString("N")[..10]);
        await c.ConnectAsync(dev, tok, e2ee: true, suites: [E2eeSuite.P256Suite]);

        Assert.Equal(E2eeSuite.P256Suite, c.AuthOk!["e2eeSuite"]?.ToString());
        Assert.Contains(E2eeSuite.P256Suite, c.AuthOk!["e2ee"]!.AsArray().Select(x => x!.ToString()));
        Assert.False(string.IsNullOrEmpty(c.AuthOk!["e2eeSalt"]?.ToString()), "auth.ok must carry the salt for a deck that offered a supported suite");
        Assert.NotNull(c.Handshake);
        Assert.NotNull(c.E2eeReady);
        Assert.Equal(E2eeSuite.P256Suite, c.E2eeReady!["suite"]?.ToString());
        Assert.NotNull(c.E2ee);
        // Frames really flow inside the negotiated cipher in both directions.
        await c.SendAsync("ping", new JsonObject { ["t"] = 1 });
        await c.WaitFor("pong");
        Assert.True(c.DecryptedFrames > 0);
    }

    [Fact(DisplayName = "V221 QR — E2EE를 제안하지 않은 LAN 기기는 salt 없이 평문 세션을 유지한다")]
    public async Task PlaintextLanDeckStaysOnlineWithoutSalt()
    {
        await using var c = new TestDeckClient(_port, _e.Identity.SpkiPin);
        var (dev, tok) = await c.PairAsync(_e, "dev-" + Guid.NewGuid().ToString("N")[..10]);
        await c.ConnectAsync(dev, tok, e2ee: false);

        Assert.Null(c.AuthOk!["e2eeSalt"]?.ToString());
        Assert.Null(c.AuthOk!["e2eeSuite"]?.ToString());
        await c.SendAsync("ping", new JsonObject { ["t"] = 2 });
        await c.WaitFor("pong");
        Assert.Null(c.CloseReason?.Contains("e2ee") == true ? c.CloseReason : null);
    }

    [Fact(DisplayName = "V221 QR — 모르는 스위트만 제안하면 E2EE로 치지 않고 salt를 주지 않는다 (앱이 헛된 핸드셰이크를 시작하지 않음)")]
    public async Task UnknownSuiteOnlyGetsNoSalt()
    {
        await using var c = new TestDeckClient(_port, _e.Identity.SpkiPin);
        var (dev, tok) = await c.PairAsync(_e, "dev-" + Guid.NewGuid().ToString("N")[..10]);
        await c.ConnectAsync(dev, tok, e2ee: true, suites: ["x25519-draft-unknown"], negotiate: false);

        Assert.Null(c.AuthOk!["e2eeSalt"]?.ToString());
        Assert.Null(c.AuthOk!["e2eeSuite"]?.ToString());
        await c.SendAsync("ping", new JsonObject { ["t"] = 3 });
        await c.WaitFor("pong");
    }
}
