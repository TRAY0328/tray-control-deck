using System.Collections.Concurrent;
using System.Net.Security;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;
using TrayDeck.Core.Engine;
using TrayDeck.Core.Platform;
using TrayDeck.Core.Protocol;
using TrayDeck.Core.Network.Remote;
using TrayDeck.Core.Security;
using TrayDeck.Core.Telemetry;

namespace TrayDeck.Tests;

/// <summary>TEST DOUBLE: records OS calls instead of performing them. Exists only in the test project.</summary>
public sealed class RecordingPlatform : UnsupportedPlatform
{
    public readonly ConcurrentQueue<string> Calls = new();
    public double Volume = 0.5; public bool Muted;
    public readonly HashSet<string> Held = [];
    public bool Locked;
    public int LaunchCount;
    public string? Foreground;
    public override string? ForegroundProcessName() => Foreground;
    public RecordingPlatform(string dir)
    {
        Secrets = new FileKeyProtector(Path.Combine(dir, "security", "test.key"));
        SensorProviders = [];
    }
    public override string Name => "recording-test";
    public override bool IsLocked => Locked;
    public override OpResult Hotkey(IReadOnlyList<string> keys) { Calls.Enqueue("hotkey:" + string.Join("+", keys)); return OpResult.Success; }
    public override OpResult KeyDown(string key) { lock (Held) Held.Add(key); Calls.Enqueue("down:" + key); return OpResult.Success; }
    public override OpResult KeyUp(string key) { lock (Held) Held.Remove(key); Calls.Enqueue("up:" + key); return OpResult.Success; }
    public override void ReleaseAll() { lock (Held) Held.Clear(); Calls.Enqueue("releaseAll"); }
    public override OpResult Text(string text) { Calls.Enqueue("text:" + text.Length); return OpResult.Success; }
    public override OpResult MouseMove(int dx, int dy) { Calls.Enqueue($"move:{dx},{dy}"); return OpResult.Success; }
    public override OpResult MouseClick(string button, bool doubleClick) { Calls.Enqueue("click:" + button); return OpResult.Success; }
    public override (double volume, bool muted)? GetMaster() => (Volume, Muted);
    public override OpResult SetMaster(double v) { Volume = v; Calls.Enqueue($"vol:{v:F2}"); return OpResult.Success; }
    public override OpResult SetMasterMute(bool? m) { Muted = m ?? !Muted; Calls.Enqueue("mute:" + Muted); return OpResult.Success; }
    public override OpResult Launch(LaunchSpec spec, out int? pid) { Interlocked.Increment(ref LaunchCount); pid = 1234; Calls.Enqueue("launch:" + spec.Path); return OpResult.Success; }
    public override OpResult OpenUri(string uri) { Calls.Enqueue("uri:" + uri); return OpResult.Success; }
    public override OpResult Lock() { Calls.Enqueue("lock"); return OpResult.Success; }
}

public sealed class FakeSensors(string name, params string[] ids) : ISensorProvider
{
    public readonly ConcurrentDictionary<string, double?> Values = new();
    public string Name => name;
    public int IntervalMs => 100;
    public Task<IReadOnlyList<SensorInfo>> DiscoverAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<SensorInfo>>(ids.Select(i => new SensorInfo(i, name, "test", i, "percent", "%", RecommendedIntervalMs: 100)).ToList());
    public Task<IReadOnlyList<SensorReading>> ReadBatchAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<SensorReading>>(ids.Select(i => Values.TryGetValue(i, out var v) ? new SensorReading(i, v, v is null ? SensorStatus.UNSUPPORTED : SensorStatus.OK) : new SensorReading(i, null, SensorStatus.UNAVAILABLE)).ToList());
    public ProviderHealth Health() => new(name, true, null, ids.Length, 0);
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

public sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tdtest-" + Guid.NewGuid().ToString("N")[..8]);
    public TempDir() => Directory.CreateDirectory(Path);
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(Path, true); } catch { } }
}

/// <summary>Independent C# implementation of the tablet side of the protocol (pinned TLS, WSS). Used for E2E tests.</summary>
public sealed class TestDeckClient : IAsyncDisposable
{
    private readonly string _pin;
    private readonly int _port;
    public HttpClient Http { get; }
    public ClientWebSocket? Ws { get; private set; }
    public ILinkSocket? Link { get; private set; }
    public readonly ConcurrentQueue<JsonObject> Inbox = new();
    private readonly SemaphoreSlim _signal = new(0);
    private Task? _reader;
    private long _seq;
    public string? HttpToken { get; private set; }
    public JsonObject? AuthOk { get; private set; }
    /// <summary>v2.2.0: set when ConnectAsync negotiated the end-to-end layer; every frame then travels inside it.</summary>
    public E2eeSession? E2ee { get; private set; }
    public E2eeHandshake? Handshake { get; private set; }
    public JsonObject? E2eeReady { get; private set; }
    public string? E2eeSalt { get; private set; }
    /// <summary>v2.2.1: the suites this test deck lists in hello (defaults to the engine's preferred X25519).</summary>
    public string[]? OfferedSuites { get; private set; }
    private readonly TaskCompletionSource _e2eeKey = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int PlaintextFramesAfterE2ee { get; private set; }
    public string TokenForTest { get; set; } = "";
    public string DeviceIdForTest { get; private set; } = "";
    /// <summary>True when the test handed the link in (ConnectOverAsync) and the client should dispose it.</summary>
    public bool OwnsLink { get; set; }

    public static bool PinMatches(X509Certificate? cert, string pin) =>
        cert is not null && Convert.ToBase64String(SHA256.HashData(X509CertificateLoader.LoadCertificate(cert.GetRawCertData()).PublicKey.ExportSubjectPublicKeyInfo())) == pin;

    public TestDeckClient(int port, string pin)
    {
        _port = port; _pin = pin;
        var h = new SocketsHttpHandler { SslOptions = new SslClientAuthenticationOptions { RemoteCertificateValidationCallback = (_, c, _, _) => PinMatches(c, _pin) } };
        Http = new HttpClient(h) { BaseAddress = new Uri($"https://127.0.0.1:{port}"), Timeout = TimeSpan.FromSeconds(10) };
    }

    public async Task<JsonObject> PostAsync(string path, JsonObject body)
    {
        var r = await Http.PostAsync(path, new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"));
        var o = (JsonObject)JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
        o["_status"] = (int)r.StatusCode;
        return o;
    }

    public async Task<(string deviceId, string token)> PairAsync(EngineHost e, string deviceId, bool approve = true)
    {
        var t = e.Pairing.Start();
        var claim = await PostAsync("/v1/pair/claim", new JsonObject { ["pairingId"] = t.PairingId, ["nonce"] = t.Nonce, ["deviceId"] = deviceId, ["deviceName"] = "Test Tab", ["model"] = "SM-TEST" });
        Assert.Equal("PENDING", claim["status"]!.ToString());
        var pending = await PostAsync("/v1/pair/status", new JsonObject { ["claimId"] = claim["claimId"]!.ToString(), ["claimSecret"] = claim["claimSecret"]!.ToString() });
        Assert.Equal("PENDING", pending["status"]!.ToString());
        Assert.True(e.Pairing.Decide(claim["claimId"]!.ToString(), approve));
        var st = await PostAsync("/v1/pair/status", new JsonObject { ["claimId"] = claim["claimId"]!.ToString(), ["claimSecret"] = claim["claimSecret"]!.ToString() });
        return (deviceId, st["deviceToken"]?.ToString() ?? "");
    }

    public async Task ConnectAsync(string deviceId, string token, int[]? versions = null, bool expectOk = true, bool e2ee = false, string? salt = null, (string name, string value)[]? headers = null, string[]? suites = null, bool negotiate = true)
    {
        Ws = new ClientWebSocket();
        Ws.Options.RemoteCertificateValidationCallback = (_, c, _, _) => PinMatches(c, _pin);
        foreach (var (n, v) in headers ?? []) Ws.Options.SetRequestHeader(n, v);
        await Ws.ConnectAsync(new Uri($"wss://127.0.0.1:{_port}/v1/ws"), CancellationToken.None);
        Link = new WebSocketLink(Ws);
        await HandshakeAsync(deviceId, token, versions, expectOk, e2ee, salt, suites, negotiate);
    }

    /// <summary>Runs the deck half of hello → auth → E2EE over whatever transport already carries the session (P2P link included).</summary>
    public async Task HandshakeAsync(string deviceId, string token, int[]? versions = null, bool expectOk = true, bool e2ee = false, string? salt = null, string[]? suites = null, bool negotiate = true)
    {
        if (Link is null) throw new InvalidOperationException("link first");
        _reader = Task.Run(ReadLoop);
        DeviceIdForTest = deviceId;
        OfferedSuites = suites;
        var hello = new JsonObject { ["protocolVersions"] = new JsonArray((versions ?? [1]).Select(v => (JsonNode)v).ToArray()), ["deviceId"] = deviceId };
        if (e2ee) hello["e2ee"] = new JsonArray((suites ?? [E2eeSuite.Name]).Select(s => (JsonNode)s).ToArray());
        await SendAsync("hello", hello);
        if (versions is not null && !versions.Contains(1)) return;
        var ch = await WaitFor("auth.challenge");
        await SendAsync("auth.proof", new JsonObject { ["deviceId"] = deviceId, ["deviceToken"] = token, ["challenge"] = ch["body"]!["challenge"]!.ToString() });
        if (!expectOk) return;
        AuthOk = (JsonObject)(await WaitFor("auth.ok"))["body"]!;
        E2eeSalt = salt ?? AuthOk["e2eeSalt"]?.ToString();
        HttpToken = AuthOk["httpToken"]!.ToString();
        Http.DefaultRequestHeaders.Authorization = new("Bearer", HttpToken);
        if (e2ee && negotiate) await NegotiateE2eeAsync(token);
    }

    /// <summary>Connects over an already-established link (the UDP P2P path) instead of a TLS WebSocket.</summary>
    public async Task ConnectOverAsync(ILinkSocket link, string deviceId, string token, bool e2ee = true, string? salt = null)
    {
        Link = link;
        OwnsLink = false;
        await HandshakeAsync(deviceId, token, null, true, e2ee, salt);
    }

    /// <summary>Opens the socket and sends hello only — for the tests that expect the engine to refuse before auth.</summary>
    public async Task HelloOnlyAsync(string deviceId, JsonArray? e2ee, (string name, string value)[]? headers = null)
    {
        Ws = new ClientWebSocket();
        Ws.Options.RemoteCertificateValidationCallback = (_, c, _, _) => PinMatches(c, _pin);
        foreach (var (n, v) in headers ?? []) Ws.Options.SetRequestHeader(n, v);
        await Ws.ConnectAsync(new Uri($"wss://127.0.0.1:{_port}/v1/ws"), CancellationToken.None);
        Link = new WebSocketLink(Ws);
        await HelloOverAsync(deviceId, e2ee);
    }

    public async Task HelloOverAsync(string deviceId, JsonArray? e2ee)
    {
        _reader = Task.Run(ReadLoop);
        var hello = new JsonObject { ["protocolVersions"] = new JsonArray((JsonNode)1), ["deviceId"] = deviceId };
        if (e2ee is not null) hello["e2ee"] = e2ee;
        await SendAsync("hello", hello);
    }

    /// <summary>The deck's half of the v2.2.0 handshake, from the salt the pair/status reply (or auth.ok) carried.</summary>
    public async Task NegotiateE2eeAsync(string token)
    {
        Assert.False(string.IsNullOrEmpty(E2eeSalt), "server did not hand out an E2EE salt");
        var psk = E2eeSuite.Psk(token, E2eeHandshake.FromB64(E2eeSalt!));
        // v2.2.1: the deck runs the suite the server acknowledged (Android has only P-256).
        var suite = AuthOk!["e2eeSuite"]?.ToString() is { Length: > 0 } acked ? acked : OfferedSuites is { Length: > 0 } o ? o[0] : E2eeSuite.Name;
        Handshake = E2eeHandshake.Client(psk, AuthOk!["hostId"]?.ToString() ?? "", DeviceIdForTest, suite);
        await SendAsync(MessageTypes.E2eeClient, JsonNode.Parse(Handshake.ClientOffer()) as JsonObject ?? new JsonObject());
        var reply = (await WaitFor(MessageTypes.E2eeServer))["body"]!.ToJsonString();
        var confirm = Handshake.ClientConfirm(reply);
        await SendAsync(MessageTypes.E2eeConfirm, JsonNode.Parse(confirm) as JsonObject ?? new JsonObject());
        E2eeReady = (JsonObject)(await WaitFor(MessageTypes.E2eeReady))["body"]!;
        E2ee = Handshake.Finish();
        _e2eeKey.TrySetResult();
    }

    public Task SendAsync(string type, JsonObject body)
    {
        var inner = new JsonObject
        {
            ["protocolVersion"] = 1, ["type"] = type, ["messageId"] = Guid.NewGuid().ToString(), ["seq"] = Interlocked.Increment(ref _seq), ["sentAt"] = DateTime.UtcNow.ToString("O"), ["body"] = body
        };
        if (E2ee is { } cipher && type != MessageTypes.E2eeClient && type != MessageTypes.E2eeConfirm && type != "hello" && type != "auth.proof")
        {
            var (seq, payload) = cipher.Seal(Encoding.UTF8.GetBytes(inner.ToJsonString()));
            var outer = new JsonObject
            {
                ["protocolVersion"] = 1, ["type"] = MessageTypes.E2eeData, ["messageId"] = Guid.NewGuid().ToString(), ["seq"] = Interlocked.Increment(ref _seq),
                ["sentAt"] = DateTime.UtcNow.ToString("O"),
                ["body"] = new JsonObject { ["s"] = seq, ["c"] = Convert.ToBase64String(payload).TrimEnd('=').Replace('+', '-').Replace('/', '_') }
            };
            return SendRawAsync(outer.ToJsonString());
        }
        return SendRawAsync(inner.ToJsonString());
    }

    /// <summary>Sends a frame exactly as given (used to test that plaintext is refused once encryption is on).</summary>
    public Task SendPlaintextAfterE2eeAsync(string type, JsonObject body) => SendRawAsync(new JsonObject
    {
        ["protocolVersion"] = 1, ["type"] = type, ["messageId"] = Guid.NewGuid().ToString(), ["seq"] = Interlocked.Increment(ref _seq), ["sentAt"] = DateTime.UtcNow.ToString("O"), ["body"] = body
    }.ToJsonString());

    public async Task SendRawAsync(string json) => await Link!.SendAsync(Encoding.UTF8.GetBytes(json), CancellationToken.None);

    private async Task ReadLoop()
    {
        var buf = new byte[1 << 20];
        try
        {
            while (Link!.IsOpen)
            {
                var (frame, closed) = await Link.ReceiveAsync(CancellationToken.None);
                if (closed) break;
                frame.CopyTo(buf, 0);
                int len = frame.Length;
                var o = (JsonObject)JsonNode.Parse(buf.AsSpan(0, len))!;
                if (o["type"]?.ToString() == MessageTypes.E2eeData)
                {
                    // The deck can only open it once its half of the handshake finished; hold the frame until then.
                    try { await _e2eeKey.Task.WaitAsync(TimeSpan.FromSeconds(5)); } catch { }
                    var cipher = E2ee ?? throw new InvalidOperationException("encrypted frame before the key was ready");
                    var payload = E2eeHandshake.FromB64(o["body"]!["c"]!.ToString());
                    var plain = cipher.Open(payload, out var err);
                    if (err is not null) { PlaintextE2eeError = err; _signal.Release(); continue; }
                    o = (JsonObject)JsonNode.Parse(plain)!;
                    DecryptedFrames++;
                }
                if (o["type"]?.ToString() == "ping") await SendAsync("pong", new JsonObject { ["t"] = o["body"]!["t"]!.DeepClone() });
                Inbox.Enqueue(o); _signal.Release();
            }
        }
        catch (Exception ex) { CloseReason = ex.GetType().Name + ": " + ex.Message; }
        CloseReason ??= $"link open={Link?.IsOpen} status={Ws?.CloseStatus} desc={Ws?.CloseStatusDescription}";
        Closed = true; _signal.Release();
    }

    public bool Closed { get; private set; }
    public string? CloseReason { get; private set; }
    public string? PlaintextE2eeError { get; private set; }
    public int DecryptedFrames { get; private set; }

    public async Task<JsonObject> WaitFor(string type, Func<JsonObject, bool>? pred = null, int timeoutMs = 8000)
    {
        var end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        var seen = new List<JsonObject>();
        while (DateTime.UtcNow < end)
        {
            while (Inbox.TryDequeue(out var m))
            {
                if (m["type"]?.ToString() == type && (pred is null || pred((JsonObject)m["body"]!))) { foreach (var s in seen) Inbox.Enqueue(s); return m; }
                seen.Add(m);
            }
            if (Closed) break;
            await _signal.WaitAsync(200);
        }
        foreach (var s in seen) Inbox.Enqueue(s);
        throw new TimeoutException($"no {type}; saw: {string.Join(",", seen.Select(s => s["type"] + ":" + s["body"]?["code"]))}; closed={Closed} reason={CloseReason}");
    }

    public async ValueTask DisposeAsync()
    {
        try { if (Ws?.State == WebSocketState.Open) await Ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", new CancellationTokenSource(1000).Token); } catch { }
        if (OwnsLink && Link is not null) { try { await Link.DisposeAsync(); } catch { } }
        Ws?.Dispose(); Http.Dispose();
        if (_reader != null) try { await _reader.WaitAsync(TimeSpan.FromSeconds(1)); } catch { }
    }
}
