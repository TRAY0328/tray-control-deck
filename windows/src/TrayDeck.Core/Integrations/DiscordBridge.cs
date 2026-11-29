using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using System.Text.Json.Nodes;
using TrayDeck.Core.Platform;

namespace TrayDeck.Core.Integrations;

public sealed record DiscordConfig(bool Enabled, string? ClientId, string? PipeName);

public sealed record DiscordState(bool Connected, bool Muted, bool Deafened, string? User, string? Error, DateTime UpdatedUtc)
{
    public static readonly DiscordState Disabled = new(false, false, false, null, "disabled", DateTime.MinValue);
}

/// <summary>
/// Reads and changes the Discord desktop client's own mute/deafen flags over its local RPC pipe
/// (<c>\\.\pipe\discord-ipc-0</c>), i.e. the same values the Discord window shows — not a simulated key press.
/// Discord only answers apps registered with a client ID, so the user supplies one in Studio settings; without it the
/// bridge stays off and the older global-hotkey actions remain the fallback. Nothing is sent anywhere except the local pipe.
/// </summary>
public sealed class DiscordBridge : IAsyncDisposable
{
    private readonly Func<DiscordConfig> _config;
    private readonly Action<string, string>? _log;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _cts = new();
    private NamedPipeClientStream? _pipe;
    private Task? _loop;
    private volatile DiscordState _state = DiscordState.Disabled;
    private DateTime _lastAttempt = DateTime.MinValue;

    public DiscordBridge(Func<DiscordConfig> config, Action<string, string>? log = null) { _config = config; _log = log; }

    public DiscordState State => _state;

    public void Start() { if (_loop is null) _loop = Task.Run(LoopAsync); }

    private async Task LoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            var cfg = _config();
            if (!cfg.Enabled || string.IsNullOrWhiteSpace(cfg.ClientId))
            {
                if (_state.Connected || _state != DiscordState.Disabled) { _state = DiscordState.Disabled; await CloseAsync().ConfigureAwait(false); }
                await Delay(4000).ConfigureAwait(false);
                continue;
            }
            if (!OperatingSystem.IsWindows())
            {
                _state = _state with { Error = "Discord IPC is Windows only", UpdatedUtc = DateTime.UtcNow };
                await Delay(10000).ConfigureAwait(false);
                continue;
            }
            try
            {
                var data = await RequestAsync("GET_VOICE_SETTINGS", null, _cts.Token).ConfigureAwait(false);
                if (data is null) { _state = _state with { Connected = false, UpdatedUtc = DateTime.UtcNow }; await CloseAsync().ConfigureAwait(false); }
                else _state = new DiscordState(true, data["mute"]?.GetValue<bool>() == true, data["deaf"]?.GetValue<bool>() == true, _state.User, null, DateTime.UtcNow);
            }
            catch (OperationCanceledException) when (_cts.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                _state = _state with { Connected = false, Error = ex.Message, UpdatedUtc = DateTime.UtcNow };
                await CloseAsync().ConfigureAwait(false);
                _log?.Invoke("discord", ex.Message);
            }
            await Delay(2000).ConfigureAwait(false);
        }
        await CloseAsync().ConfigureAwait(false);
    }

    private async Task Delay(int ms) { try { await Task.Delay(ms, _cts.Token).ConfigureAwait(false); } catch (OperationCanceledException) { } }

    public async Task<OpResult> SetAsync(bool? mute, bool? deaf)
    {
        var cfg = _config();
        if (!cfg.Enabled) return OpResult.Unsupported("Discord integration is off (Studio › Settings › Discord)");
        if (string.IsNullOrWhiteSpace(cfg.ClientId)) return OpResult.Fail(Protocol.ErrorCodes.ActionDisabled, "Discord client ID is not set (Studio › Settings)");
        var args = new JsonObject();
        if (mute is { } m) args["mute"] = m;
        if (deaf is { } d) args["deaf"] = d;
        if (args.Count == 0) return OpResult.Fail(Protocol.ErrorCodes.ActionFailed, "no change requested");
        var data = await RequestAsync("SET_VOICE_SETTINGS", args, _cts.Token).ConfigureAwait(false);
        if (data is null) return OpResult.Fail(Protocol.ErrorCodes.NetworkUnreachable, _state.Error ?? "Discord is not running or did not answer");
        _state = _state with
        {
            Connected = true, Muted = data["mute"]?.GetValue<bool>() ?? _state.Muted, Deafened = data["deaf"]?.GetValue<bool>() ?? _state.Deafened,
            User = data["user"]?["username"]?.ToString() ?? _state.User, Error = null, UpdatedUtc = DateTime.UtcNow,
        };
        return new OpResult(true, null, null, new JsonObject { ["muted"] = _state.Muted, ["deafened"] = _state.Deafened });
    }

    private async Task<JsonObject?> RequestAsync(string cmd, JsonObject? args, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!await EnsureConnectedAsync(ct).ConfigureAwait(false)) return null;
            var nonce = Guid.NewGuid().ToString("N");
            await SendAsync(new JsonObject { ["cmd"] = cmd, ["args"] = args ?? new JsonObject(), ["nonce"] = nonce }, ct).ConfigureAwait(false);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            while (true)
            {
                var (op, payload) = await ReceiveAsync(timeout.Token).ConfigureAwait(false);
                if (payload is null) return null;
                if (op == 3) { await SendRawAsync(4, payload, timeout.Token).ConfigureAwait(false); continue; } // PING → PONG
                if (op != 1) continue;
                if (payload["nonce"]?.ToString() != nonce) continue;
                if (payload["evt"]?.ToString() == "ERROR")
                {
                    _state = _state with { Error = payload["data"]?["message"]?.ToString() ?? "RPC error", UpdatedUtc = DateTime.UtcNow };
                    return null;
                }
                return payload["data"] as JsonObject ?? new JsonObject();
            }
        }
        catch (Exception ex)
        {
            _log?.Invoke("discord", ex.Message);
            _state = _state with { Error = ex.Message, UpdatedUtc = DateTime.UtcNow };
            await CloseAsync().ConfigureAwait(false);
            return null;
        }
        finally { _gate.Release(); }
    }

    private async Task<bool> EnsureConnectedAsync(CancellationToken ct)
    {
        if (_pipe is { IsConnected: true }) return true;
        await CloseAsync().ConfigureAwait(false);
        if (DateTime.UtcNow - _lastAttempt < TimeSpan.FromSeconds(1)) return false;
        _lastAttempt = DateTime.UtcNow;
        var cfg = _config();
        var names = string.IsNullOrWhiteSpace(cfg.PipeName) ? Enumerable.Range(0, 10).Select(i => $"discord-ipc-{i}") : [cfg.PipeName];
        foreach (var name in names)
        {
            var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                using var t = CancellationTokenSource.CreateLinkedTokenSource(ct);
                t.CancelAfter(TimeSpan.FromMilliseconds(800));
                await pipe.ConnectAsync(t.Token).ConfigureAwait(false);
                _pipe = pipe;
                await SendAsync(new JsonObject { ["v"] = 1, ["client_id"] = cfg.ClientId }, ct).ConfigureAwait(false);
                var (op, ready) = await ReceiveAsync(ct).ConfigureAwait(false);
                if (ready is null) { await CloseAsync().ConfigureAwait(false); continue; }
                if (ready["evt"]?.ToString() == "READY")
                    _state = new DiscordState(true, _state.Muted, _state.Deafened, ready["data"]?["user"]?["username"]?.ToString(), null, DateTime.UtcNow);
                return true;
            }
            catch { try { pipe.Dispose(); } catch { } }
        }
        _state = _state with { Connected = false, Error = "no discord-ipc pipe (is Discord running?)", UpdatedUtc = DateTime.UtcNow };
        return false;
    }

    private Task SendAsync(JsonObject payload, CancellationToken ct) => SendRawAsync(1, payload, ct);

    private async Task SendRawAsync(int op, JsonObject payload, CancellationToken ct)
    {
        var pipe = _pipe ?? throw new IOException("not connected");
        var json = Encoding.UTF8.GetBytes(payload.ToJsonString());
        var head = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(0, 4), op);
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(4, 4), json.Length);
        await pipe.WriteAsync(head, ct).ConfigureAwait(false);
        await pipe.WriteAsync(json, ct).ConfigureAwait(false);
        await pipe.FlushAsync(ct).ConfigureAwait(false);
    }

    private async Task<(int op, JsonObject? payload)> ReceiveAsync(CancellationToken ct)
    {
        var pipe = _pipe ?? throw new IOException("not connected");
        var head = new byte[8];
        await pipe.ReadExactlyAsync(head, ct).ConfigureAwait(false);
        var op = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(0, 4));
        var len = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(4, 4));
        if (len is <= 0 or > 1 << 20) throw new IOException("bad frame length");
        var body = new byte[len];
        await pipe.ReadExactlyAsync(body, ct).ConfigureAwait(false);
        JsonObject? payload = null;
        try { payload = JsonNode.Parse(body) as JsonObject; } catch { }
        return (op, payload);
    }

    private async Task CloseAsync()
    {
        var p = _pipe; _pipe = null;
        if (p is null) return;
        try { await p.DisposeAsync().ConfigureAwait(false); } catch { }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        if (_loop != null) { try { await _loop.ConfigureAwait(false); } catch { } }
        await CloseAsync().ConfigureAwait(false);
        _cts.Dispose();
    }
}
