using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using TrayDeck.Core.Actions;
using TrayDeck.Core.Platform;

namespace TrayDeck.Core.Integrations;

/// <summary>OBS state as last confirmed by obs-websocket, not as requested.</summary>
public sealed record ObsState(bool Connected, bool Streaming, bool Recording, bool MicMuted, string? Scene, string? MicInput,
    double? StreamSeconds, double? RecordSeconds, string? Error, DateTime UpdatedUtc)
{
    public static readonly ObsState Disabled = new(false, false, false, false, null, null, null, null, "disabled", DateTime.MinValue);
    public static readonly ObsState Disconnected = new(false, false, false, false, null, null, null, null, "not connected", DateTime.MinValue);
}

/// <summary>v2.1.0: one audio/video source of the current scene, as the OBS control center lists it.</summary>
public sealed record ObsInput(string Name, string Kind, string Category, bool Muted, double? VolumeMul, bool Visible, bool InScene);

/// <summary>v2.1.0: stream/record health the deck badge shows (elapsed, dropped frames, bitrate).</summary>
public sealed record ObsOutput(bool Active, bool Paused, double? Seconds, long? SkippedFrames, long? TotalFrames, double? Kbps);

/// <summary>
/// Keeps one obs-websocket v5 connection open and asks OBS for its real state (stream, record, program scene, input mute).
/// Control requests share the same socket, so a scene change and the state that follows it come from one session.
/// The connection is only opened while OBS is enabled in Studio settings; every failure is reported, never guessed.
/// </summary>
public sealed class ObsBridge : IAsyncDisposable
{
    private readonly Func<ObsConfig> _config;
    private readonly Func<string?> _micInput;
    private readonly Action<string, string>? _log;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private ClientWebSocket? _ws;
    private int _id;
    private readonly CancellationTokenSource _cts = new();
    private Task? _poll;
    private volatile ObsState _state = ObsState.Disabled;
    private DateTime _lastAttempt = DateTime.MinValue;
    // v2.1.0 control-center cache (scenes + sources + output health), refreshed on the same poll, never guessed.
    private volatile IReadOnlyList<string> _scenes = [];
    private volatile IReadOnlyList<ObsInput> _inputs = [];
    private ObsOutput _stream = new(false, false, null, null, null, null);
    private ObsOutput _record = new(false, false, null, null, null, null);
    public IReadOnlyList<string> Scenes => _scenes;
    public IReadOnlyList<ObsInput> Inputs => _inputs;
    public ObsOutput StreamOutput => _stream;
    public ObsOutput RecordOutput => _record;
    /// <summary>Fires after every state change so the engine can push it to the deck.</summary>
    public event Action<ObsState>? Changed;

    public ObsBridge(Func<ObsConfig> config, Func<string?> micInput, Action<string, string>? log = null)
    {
        _config = config; _micInput = micInput; _log = log;
    }

    public ObsState State => _state;

    public void Start()
    {
        if (_poll != null) return;
        _poll = Task.Run(PollLoopAsync);
    }

    private async Task PollLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            var cfg = _config();
            if (!cfg.Enabled)
            {
                if (_state.Connected || _state != ObsState.Disabled) { _state = ObsState.Disabled; await CloseAsync(); }
                await Delay(3000);
                continue;
            }
            try
            {
                var stream = await RequestAsync("GetStreamStatus", null, _cts.Token);
                var rec = await RequestAsync("GetRecordStatus", null, _cts.Token);
                var scene = await RequestAsync("GetCurrentProgramScene", null, _cts.Token);
                var mic = _micInput();
                JsonObject? mute = mic is { Length: > 0 } ? await RequestAsync("GetInputMute", new JsonObject { ["inputName"] = mic }, _cts.Token) : null;
                if (stream is null || scene is null)
                {
                    _state = _state with { Connected = false, Error = "no response", UpdatedUtc = DateTime.UtcNow };
                }
                else
                {
                    _state = new ObsState(true,
                        stream["outputActive"]?.GetValue<bool>() == true,
                        rec?["outputActive"]?.GetValue<bool>() == true,
                        mute?["inputMuted"]?.GetValue<bool>() == true,
                        scene["sceneName"]?.ToString(), mic,
                        Seconds(stream), Seconds(rec), null, DateTime.UtcNow);
                    _stream = Output(stream);
                    _record = Output(rec);
                }
                await RefreshScenesAndInputsAsync().ConfigureAwait(false);
                try { Changed?.Invoke(_state); } catch { }
            }
            catch (OperationCanceledException) when (_cts.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                _state = _state with { Connected = false, Error = ex.Message, UpdatedUtc = DateTime.UtcNow };
                await CloseAsync();
                _log?.Invoke("obs", ex.Message);
            }
            await Delay(2000);
        }
        await CloseAsync();
    }

    private static double? Seconds(JsonObject? o) => o?["outputDuration"]?.GetValue<double?>() is { } ms ? Math.Round(ms / 1000.0, 1) : null;
    private static long? LongOf(JsonObject? o, string key) => o?[key]?.GetValue<long?>();

    private static ObsOutput Output(JsonObject? o) => o is null
        ? new ObsOutput(false, false, null, null, null, null)
        : new ObsOutput(o["outputActive"]?.GetValue<bool>() == true, o["outputPaused"]?.GetValue<bool>() == true,
            Seconds(o), LongOf(o, "outputSkippedFrames"), LongOf(o, "outputTotalFrames"),
            o["outputBytes"]?.GetValue<double?>() is { } bytes && Seconds(o) is { } sec && sec > 0 ? Math.Round(bytes * 8 / 1000.0 / sec, 1) : null);

    private async Task Delay(int ms) { try { await Task.Delay(ms, _cts.Token).ConfigureAwait(false); } catch (OperationCanceledException) { } }

    // ── control ─────────────────────────────────────────────────────────────

    private OpResult Guard()
    {
        var cfg = _config();
        if (!cfg.Enabled) return OpResult.Unsupported("OBS integration is off (Studio › Settings › OBS WebSocket)");
        return new OpResult(true);
    }

    public async Task<OpResult> SetSceneAsync(string? scene, int step = 0)
    {
        var g = Guard(); if (!g.Ok) return g;
        string? name = scene;
        if (step != 0 || string.IsNullOrWhiteSpace(name))
        {
            var list = await RequestAsync("GetSceneList", null, _cts.Token);
            var names = (list?["scenes"] as JsonArray)?.Select(s => s?["sceneName"]?.ToString()).Where(s => !string.IsNullOrEmpty(s)).ToList() ?? [];
            if (names.Count == 0) return OpResult.Fail(Protocol.ErrorCodes.TargetNotFound, "OBS reported no scenes");
            if (step == 0) return OpResult.Fail(Protocol.ErrorCodes.TargetNotFound, "Scene name is empty");
            var current = _state.Scene;
            var idx = current is null ? -1 : names.IndexOf(current);
            var next = ((idx + step) % names.Count + names.Count) % names.Count;
            name = names[next];
        }
        var r = await RequestAsync("SetCurrentProgramScene", new JsonObject { ["sceneName"] = name }, _cts.Token);
        if (r is null) return OpResult.Fail(Protocol.ErrorCodes.NetworkUnreachable, "OBS WebSocket is not reachable");
        _state = _state with { Scene = name, Connected = true, UpdatedUtc = DateTime.UtcNow };
        return new OpResult(true, null, null, new JsonObject { ["scene"] = name });
    }

    public async Task<OpResult> RecordAsync(string mode)
    {
        var g = Guard(); if (!g.Ok) return g;
        var r = await RequestAsync(mode switch { "start" => "StartRecord", "stop" => "StopRecord", _ => "ToggleRecord" }, null, _cts.Token);
        if (r is null) return OpResult.Fail(Protocol.ErrorCodes.NetworkUnreachable, "OBS WebSocket is not reachable");
        var active = (await RequestAsync("GetRecordStatus", null, _cts.Token))?["outputActive"]?.GetValue<bool>();
        return new OpResult(true, null, null, new JsonObject { ["recording"] = active });
    }

    public async Task<OpResult> StreamAsync(string mode)
    {
        var g = Guard(); if (!g.Ok) return g;
        var r = await RequestAsync(mode switch { "start" => "StartStream", "stop" => "StopStream", _ => "ToggleStream" }, null, _cts.Token);
        if (r is null) return OpResult.Fail(Protocol.ErrorCodes.NetworkUnreachable, "OBS WebSocket is not reachable");
        var active = (await RequestAsync("GetStreamStatus", null, _cts.Token))?["outputActive"]?.GetValue<bool>();
        return new OpResult(true, null, null, new JsonObject { ["streaming"] = active });
    }

    public async Task<OpResult> MicMuteAsync(bool? mute)
    {
        var g = Guard(); if (!g.Ok) return g;
        var input = _micInput();
        if (string.IsNullOrWhiteSpace(input)) return OpResult.Fail(Protocol.ErrorCodes.ActionDisabled, "No OBS microphone input is configured (Studio › Settings)");
        var target = mute ?? !_state.MicMuted;
        var r = await RequestAsync("SetInputMute", new JsonObject { ["inputName"] = input, ["inputMuted"] = target }, _cts.Token);
        if (r is null) return OpResult.Fail(Protocol.ErrorCodes.NetworkUnreachable, "OBS WebSocket is not reachable");
        var now = (await RequestAsync("GetInputMute", new JsonObject { ["inputName"] = input }, _cts.Token))?["inputMuted"]?.GetValue<bool>();
        return new OpResult(true, null, null, new JsonObject { ["muted"] = now, ["input"] = input });
    }

    // ── v2.1.0 control center ────────────────────────────────────────────────

    /// <summary>Requests every scene name (program list) — the deck's scene chips.</summary>
    public async Task<OpResult> SceneListAsync()
    {
        var g = Guard(); if (!g.Ok) return g;
        var list = await RequestAsync("GetSceneList", null, _cts.Token);
        if (list is null) return OpResult.Fail(Protocol.ErrorCodes.NetworkUnreachable, _state.Error ?? "OBS WebSocket is not reachable");
        var names = (list["scenes"] as JsonArray)?.Select(x => x?["sceneName"]?.ToString()).Where(x => !string.IsNullOrEmpty(x)).Cast<string>().ToList() ?? [];
        _scenes = names;
        return new OpResult(true, null, null, new JsonObject { ["scenes"] = new JsonArray(names.Select(n => (JsonNode)JsonValue.Create(n)!).ToArray()), ["current"] = _state.Scene });
    }

    /// <summary>Sources of the current scene (mic, camera, desktop audio, video capture) with mute/visibility.</summary>
    public async Task<OpResult> InputsAsync()
    {
        var g = Guard(); if (!g.Ok) return g;
        await RefreshScenesAndInputsAsync().ConfigureAwait(false);
        if (!_state.Connected) return OpResult.Fail(Protocol.ErrorCodes.NetworkUnreachable, _state.Error ?? "OBS WebSocket is not reachable");
        return new OpResult(true, null, null, new JsonObject { ["inputs"] = InputsJson() });
    }

    /// <summary>Mutes/unmutes any OBS input (not just the configured microphone). null toggles.</summary>
    public async Task<OpResult> SetInputMuteAsync(string input, bool? mute)
    {
        var g = Guard(); if (!g.Ok) return g;
        if (string.IsNullOrWhiteSpace(input)) return OpResult.Fail(Protocol.ErrorCodes.InvalidMessage, "input name is required");
        var current = _inputs.FirstOrDefault(i => string.Equals(i.Name, input, StringComparison.Ordinal));
        var target = mute ?? !(current?.Muted ?? false);
        var r = await RequestAsync("SetInputMute", new JsonObject { ["inputName"] = input, ["inputMuted"] = target }, _cts.Token);
        if (r is null) return OpResult.Fail(Protocol.ErrorCodes.NetworkUnreachable, "OBS WebSocket is not reachable");
        var back = (await RequestAsync("GetInputMute", new JsonObject { ["inputName"] = input }, _cts.Token))?["inputMuted"]?.GetValue<bool>();
        await RefreshScenesAndInputsAsync().ConfigureAwait(false);
        return new OpResult(true, null, null, new JsonObject { ["input"] = input, ["muted"] = back ?? target });
    }

    /// <summary>Shows/hides a source in the current program scene (camera off, screen share on).</summary>
    public async Task<OpResult> SetSourceVisibleAsync(string source, bool? visible, string? scene = null)
    {
        var g = Guard(); if (!g.Ok) return g;
        var target = scene ?? _state.Scene;
        if (string.IsNullOrWhiteSpace(source)) return OpResult.Fail(Protocol.ErrorCodes.InvalidMessage, "source name is required");
        if (string.IsNullOrWhiteSpace(target)) return OpResult.Fail(Protocol.ErrorCodes.TargetNotFound, "OBS reported no program scene");
        var itemId = await RequestAsync("GetSceneItemId", new JsonObject { ["sceneName"] = target, ["sourceName"] = source }, _cts.Token);
        if (itemId?["sceneItemId"]?.GetValue<long?>() is not { } id)
            return OpResult.Fail(Protocol.ErrorCodes.TargetNotFound, "source is not in this scene: " + source);
        var current = _inputs.FirstOrDefault(i => string.Equals(i.Name, source, StringComparison.Ordinal))?.Visible ?? false;
        var want = visible ?? !current;
        var r = await RequestAsync("SetSceneItemEnabled", new JsonObject { ["sceneName"] = target, ["sceneItemId"] = id, ["sceneItemEnabled"] = want }, _cts.Token);
        if (r is null) return OpResult.Fail(Protocol.ErrorCodes.NetworkUnreachable, "OBS WebSocket is not reachable");
        await RefreshScenesAndInputsAsync().ConfigureAwait(false);
        return new OpResult(true, null, null, new JsonObject { ["source"] = source, ["visible"] = want, ["scene"] = target });
    }

    /// <summary>Pauses/resumes a recording (OBS keeps the file and continues on resume).</summary>
    public async Task<OpResult> RecordPauseAsync(bool? pause)
    {
        var g = Guard(); if (!g.Ok) return g;
        var r = await RequestAsync("ToggleRecordPause", null, _cts.Token);
        if (r is null) return OpResult.Fail(Protocol.ErrorCodes.NetworkUnreachable, "OBS WebSocket is not reachable");
        var status = await RequestAsync("GetRecordStatus", null, _cts.Token);
        _record = Output(status);
        return new OpResult(true, null, null, new JsonObject { ["paused"] = status?["outputPaused"]?.GetValue<bool>() == true, ["recording"] = status?["outputActive"]?.GetValue<bool>() == true });
    }

    /// <summary>Everything the deck's control center draws in one payload.</summary>
    public JsonObject SnapshotJson() => new()
    {
        ["enabled"] = _config().Enabled,
        ["connected"] = _state.Connected,
        ["streaming"] = _state.Streaming,
        ["recording"] = _state.Recording,
        ["micMuted"] = _state.MicMuted,
        ["scene"] = _state.Scene,
        ["micInput"] = _state.MicInput,
        ["streamSeconds"] = _stream.Seconds, ["recordSeconds"] = _record.Seconds,
        ["streamSkipped"] = _stream.SkippedFrames, ["streamTotal"] = _stream.TotalFrames, ["streamKbps"] = _stream.Kbps,
        ["recordPaused"] = _record.Paused,
        ["dropPercent"] = _stream is { SkippedFrames: { } sk, TotalFrames: > 0 } && _stream.TotalFrames is { } tot ? Math.Round(sk * 100.0 / tot, 2) : null,
        ["error"] = _state.Error,
        ["scenes"] = new JsonArray(_scenes.Select(s => (JsonNode)JsonValue.Create(s)!).ToArray()),
        ["inputs"] = InputsJson(),
        ["at"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
    };

    private JsonArray InputsJson()
    {
        var arr = new JsonArray();
        foreach (var i in _inputs)
            arr.Add(new JsonObject { ["name"] = i.Name, ["kind"] = i.Kind, ["category"] = i.Category, ["muted"] = i.Muted, ["volume"] = i.VolumeMul, ["visible"] = i.Visible, ["inScene"] = i.InScene });
        return arr;
    }

    /// <summary>Reads the scene list plus each source's mute/visibility in the program scene (bounded to 40 sources).</summary>
    private async Task RefreshScenesAndInputsAsync()
    {
        try
        {
            var list = await RequestAsync("GetSceneList", null, _cts.Token).ConfigureAwait(false);
            if (list is null) return;
            _scenes = (list["scenes"] as JsonArray)?.Select(x => x?["sceneName"]?.ToString()).Where(x => !string.IsNullOrEmpty(x)).Cast<string>().ToList() ?? [];
            var scene = _state.Scene;
            if (string.IsNullOrWhiteSpace(scene)) { _inputs = []; return; }
            var items = await RequestAsync("GetSceneItemList", new JsonObject { ["sceneName"] = scene }, _cts.Token).ConfigureAwait(false);
            var sceneSources = (items?["sceneItems"] as JsonArray)?.Take(40).ToList() ?? [];
            var inputs = new List<ObsInput>();
            foreach (var item in sceneSources)
            {
                var name = item?["sourceName"]?.ToString();
                if (string.IsNullOrWhiteSpace(name)) continue;
                var kind = item?["inputKind"]?.ToString() ?? item?["sourceType"]?.ToString() ?? "";
                var visible = item?["sceneItemEnabled"]?.GetValue<bool>() != false;
                var muted = false; double? vol = null;
                if (!string.IsNullOrEmpty(item?["inputKind"]?.ToString()))
                {
                    var m = await RequestAsync("GetInputMute", new JsonObject { ["inputName"] = name }, _cts.Token).ConfigureAwait(false);
                    muted = m?["inputMuted"]?.GetValue<bool>() == true;
                    var v = await RequestAsync("GetInputVolume", new JsonObject { ["inputName"] = name }, _cts.Token).ConfigureAwait(false);
                    vol = v?["inputVolumeMul"]?.GetValue<double?>();
                }
                var category = kind.Contains("audio", StringComparison.OrdinalIgnoreCase) ? "audio" : "video";
                inputs.Add(new ObsInput(name!, kind, category, muted, vol, visible, true));
            }
            _inputs = inputs;
        }
        catch (Exception ex) { _log?.Invoke("obs", "refresh: " + ex.Message); }
    }

    /// <summary>obs-websocket v5 authentication string. Exposed for the unit test that pins the algorithm.</summary>
    public static string AuthSignature(string password, string salt, string challenge)
    {
        var secret = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(password + salt)));
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret + challenge)));
    }

    public async Task<OpResult> TestAsync()
    {
        var g = Guard(); if (!g.Ok) return g;
        var v = await RequestAsync("GetVersion", null, _cts.Token);
        if (v is null) return OpResult.Fail(Protocol.ErrorCodes.NetworkUnreachable, _state.Error ?? "OBS WebSocket is not reachable");
        await PollOnceAsync();
        return new OpResult(true, null, null, StateJson(v));
    }

    public async Task PollOnceAsync()
    {
        var stream = await RequestAsync("GetStreamStatus", null, _cts.Token);
        var rec = await RequestAsync("GetRecordStatus", null, _cts.Token);
        var scene = await RequestAsync("GetCurrentProgramScene", null, _cts.Token);
        var mic = _micInput();
        var mute = mic is { Length: > 0 } ? await RequestAsync("GetInputMute", new JsonObject { ["inputName"] = mic }, _cts.Token) : null;
        if (stream is null || scene is null) { _state = _state with { Connected = false, UpdatedUtc = DateTime.UtcNow }; return; }
        _state = new ObsState(true, stream["outputActive"]?.GetValue<bool>() == true, rec?["outputActive"]?.GetValue<bool>() == true,
            mute?["inputMuted"]?.GetValue<bool>() == true, scene["sceneName"]?.ToString(), mic, Seconds(stream), Seconds(rec), null, DateTime.UtcNow);
    }

    private static JsonObject StateJson(JsonObject? version) => new()
    {
        ["obsVersion"] = version?["obsVersion"]?.ToString(), ["obsWebSocketVersion"] = version?["obsWebSocketVersion"]?.ToString(),
    };

    // ── websocket plumbing ──────────────────────────────────────────────────

    private async Task<JsonObject?> RequestAsync(string requestType, JsonObject? data, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!await EnsureConnectedAsync(ct).ConfigureAwait(false)) return null;
            var id = "req" + (++_id).ToString();
            var payload = new JsonObject { ["op"] = 6, ["d"] = new JsonObject { ["requestType"] = requestType, ["requestId"] = id, ["requestData"] = data } };
            await SendAsync(payload, ct).ConfigureAwait(false);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            while (true)
            {
                var m = await ReceiveAsync(timeout.Token).ConfigureAwait(false);
                if (m is null) { await CloseAsync().ConfigureAwait(false); return null; }
                if (m["op"]?.GetValue<int>() != 7) continue; // events (op 5) are ignored; state is polled
                if (m["d"]?["requestId"]?.ToString() != id) continue;
                if (m["d"]?["requestStatus"]?["result"]?.GetValue<bool>() != true)
                {
                    var comment = m["d"]?["requestStatus"]?["comment"]?.ToString();
                    _log?.Invoke("obs", requestType + ": " + (comment ?? "rejected"));
                    return null;
                }
                return m["d"]?["responseData"] as JsonObject;
            }
        }
        catch (Exception ex)
        {
            _log?.Invoke("obs", ex.Message);
            await CloseAsync().ConfigureAwait(false);
            return null;
        }
        finally { _gate.Release(); }
    }

    private async Task<bool> EnsureConnectedAsync(CancellationToken ct)
    {
        if (_ws is { State: WebSocketState.Open }) return true;
        await CloseAsync().ConfigureAwait(false);
        var cfg = _config();
        if (!cfg.Enabled) return false;
        if (DateTime.UtcNow - _lastAttempt < TimeSpan.FromSeconds(1)) return false;
        _lastAttempt = DateTime.UtcNow;
        var ws = new ClientWebSocket();
        using var t = CancellationTokenSource.CreateLinkedTokenSource(ct);
        t.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            await ws.ConnectAsync(new Uri($"ws://{cfg.Host}:{cfg.Port}"), t.Token).ConfigureAwait(false);
            var hello = await ReceiveAsync(ws, t.Token).ConfigureAwait(false) ?? throw new IOException("no hello");
            var identify = new JsonObject { ["op"] = 1, ["d"] = new JsonObject { ["rpcVersion"] = 1, ["eventSubscriptions"] = 0 } };
            if (hello["d"]?["authentication"] is JsonObject auth)
            {
                if (string.IsNullOrEmpty(cfg.Password)) { ws.Dispose(); _state = _state with { Error = "password required", UpdatedUtc = DateTime.UtcNow }; return false; }
                ((JsonObject)identify["d"]!)["authentication"] = AuthSignature(cfg.Password!, auth["salt"]?.ToString() ?? "", auth["challenge"]?.ToString() ?? "");
            }
            await SendAsync(ws, identify, t.Token).ConfigureAwait(false);
            var ok = await ReceiveAsync(ws, t.Token).ConfigureAwait(false);
            if (ok?["op"]?.GetValue<int>() != 2) { ws.Dispose(); _state = _state with { Error = "identify rejected", UpdatedUtc = DateTime.UtcNow }; return false; }
            _ws = ws;
            return true;
        }
        catch (Exception ex)
        {
            ws.Dispose();
            _state = _state with { Connected = false, Error = ex.Message, UpdatedUtc = DateTime.UtcNow };
            return false;
        }
    }

    private Task SendAsync(JsonObject o, CancellationToken ct) => SendAsync(_ws!, o, ct);

    private static async Task SendAsync(ClientWebSocket ws, JsonObject o, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(o.ToJsonString());
        await ws.SendAsync(bytes, WebSocketMessageType.Text, true, ct).ConfigureAwait(false);
    }

    private Task<JsonObject?> ReceiveAsync(CancellationToken ct) => ReceiveAsync(_ws!, ct);

    private static async Task<JsonObject?> ReceiveAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var buf = new byte[64 * 1024];
        using var ms = new MemoryStream();
        while (true)
        {
            var r = await ws.ReceiveAsync(buf, ct).ConfigureAwait(false);
            if (r.MessageType == WebSocketMessageType.Close) return null;
            ms.Write(buf, 0, r.Count);
            if (ms.Length > 4 << 20) return null;
            if (r.EndOfMessage) break;
        }
        try { return JsonNode.Parse(ms.ToArray()) as JsonObject; } catch { return null; }
    }

    private async Task CloseAsync()
    {
        var ws = _ws; _ws = null;
        if (ws is null) return;
        try { if (ws.State == WebSocketState.Open) await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None).ConfigureAwait(false); } catch { }
        try { ws.Dispose(); } catch { }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        if (_poll != null) { try { await _poll.ConfigureAwait(false); } catch { } }
        await CloseAsync().ConfigureAwait(false);
        _cts.Dispose();
    }
}
