using System.Text.Json.Nodes;
using TrayDeck.Core.Platform;
using TrayDeck.Core.Telemetry;

namespace TrayDeck.Core.Integrations;

/// <summary>
/// Live binding for the streaming tools: OBS (scene / stream / record / mic), Discord (mute / deafen) and the Windows
/// media session (what is playing right now). Tiles and ambient screens can bind these sensor ids exactly like CPU or
/// memory, so an OBS scene or a song title becomes a normal deck tile instead of a separate special case.
/// Values come from the bridges' last confirmed state; when a tool is off the sensor is UNSUPPORTED, never 0.
/// </summary>
public sealed class LiveStatusProvider(ObsBridge obs, DiscordBridge discord, IMediaController media) : ISensorProvider, IAsyncDisposable
{
    public string Name => "integrations";
    public int IntervalMs => 1000;

    private MediaSessionState? _media;
    private DateTime _mediaAt = DateTime.MinValue;
    private string? _mediaError;
    private readonly SemaphoreSlim _mediaGate = new(1, 1);

    private static readonly (string Id, string Group, string Name, string Kind, string Unit)[] Defs =
    [
        ("obs.connected", "OBS", "OBS 연결", "bool", "bool"),
        ("obs.streaming", "OBS", "방송 중", "bool", "bool"),
        ("obs.recording", "OBS", "녹화 중", "bool", "bool"),
        ("obs.micMuted", "OBS", "OBS 마이크 음소거", "bool", "bool"),
        ("obs.scene", "OBS", "현재 장면", "text", ""),
        ("obs.streamSec", "OBS", "방송 시간", "duration", "s"),
        ("obs.recordSec", "OBS", "녹화 시간", "duration", "s"),
        ("discord.connected", "Discord", "Discord 연결", "bool", "bool"),
        ("discord.muted", "Discord", "Discord 마이크 음소거", "bool", "bool"),
        ("discord.deafened", "Discord", "Discord 헤드셋 차단", "bool", "bool"),
        ("media.playing", "미디어", "재생 중", "bool", "bool"),
        ("media.status", "미디어", "재생 상태", "enum", ""),
        ("media.title", "미디어", "곡 제목", "text", ""),
        ("media.artist", "미디어", "아티스트", "text", ""),
        ("media.album", "미디어", "앨범", "text", ""),
        ("media.position", "미디어", "재생 위치", "duration", "s"),
        ("media.duration", "미디어", "길이", "duration", "s"),
    ];

    public Task<IReadOnlyList<SensorInfo>> DiscoverAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<SensorInfo>>(
        [.. Defs.Select(d => new SensorInfo(d.Id, Name, d.Group, d.Name, d.Kind, d.Unit, AccuracyNote: d.Group == "OBS" ? "obs-websocket v5" : d.Group == "Discord" ? "local RPC" : "Windows SMTC"))]);

    public async Task<IReadOnlyList<SensorReading>> ReadBatchAsync(CancellationToken ct)
    {
        await RefreshMediaAsync(ct).ConfigureAwait(false);
        var o = obs.State; var d = discord.State; var m = _media;
        var list = new List<SensorReading>(Defs.Length);
        void Add(string id, double? v, SensorStatus s, string? text = null) => list.Add(new SensorReading(id, v, s, text));
        const SensorStatus Off = SensorStatus.UNSUPPORTED;
        Add("obs.connected", o.Connected ? 1 : 0, SensorStatus.OK, o.Error);
        Add("obs.streaming", o.Connected ? (o.Streaming ? 1 : 0) : null, o.Connected ? SensorStatus.OK : Off);
        Add("obs.recording", o.Connected ? (o.Recording ? 1 : 0) : null, o.Connected ? SensorStatus.OK : Off);
        Add("obs.micMuted", o.Connected ? (o.MicMuted ? 1 : 0) : null, o.Connected ? SensorStatus.OK : Off);
        Add("obs.scene", o.Connected && o.Scene is not null ? 1 : null, o.Connected && o.Scene is not null ? SensorStatus.OK : Off, o.Scene);
        Add("obs.streamSec", o.Streaming ? o.StreamSeconds : null, o.Streaming ? SensorStatus.OK : Off);
        Add("obs.recordSec", o.Recording ? o.RecordSeconds : null, o.Recording ? SensorStatus.OK : Off);
        Add("discord.connected", d.Connected ? 1 : 0, SensorStatus.OK, d.Error);
        Add("discord.muted", d.Connected ? (d.Muted ? 1 : 0) : null, d.Connected ? SensorStatus.OK : Off);
        Add("discord.deafened", d.Connected ? (d.Deafened ? 1 : 0) : null, d.Connected ? SensorStatus.OK : Off);
        Add("media.playing", m is null ? null : (string.Equals(m.Status, "Playing", StringComparison.OrdinalIgnoreCase) ? 1 : 0), m is null ? (_mediaError is null ? Off : SensorStatus.ERROR) : SensorStatus.OK);
        Add("media.status", m is null ? null : 1, m is null ? Off : SensorStatus.OK, m?.Status);
        Add("media.title", m?.Title is null ? null : 1, m?.Title is null ? Off : SensorStatus.OK, m?.Title);
        Add("media.artist", m?.Artist is null ? null : 1, m?.Artist is null ? Off : SensorStatus.OK, m?.Artist);
        Add("media.album", m?.Album is null ? null : 1, m?.Album is null ? Off : SensorStatus.OK, m?.Album);
        Add("media.position", m?.PositionSec, m?.PositionSec is null ? Off : SensorStatus.OK);
        Add("media.duration", m?.DurationSec, m?.DurationSec is null ? Off : SensorStatus.OK);
        return list;
    }

    /// <summary>Current media session (also used by the Studio status strip); refreshed at most once a second.</summary>
    public async Task<MediaSessionState?> RefreshMediaAsync(CancellationToken ct)
    {
        if (DateTime.UtcNow - _mediaAt < TimeSpan.FromSeconds(1)) return _media;
        if (!await _mediaGate.WaitAsync(0, ct).ConfigureAwait(false)) return _media;
        try
        {
            _mediaAt = DateTime.UtcNow;
            _media = await media.GetCurrentAsync().ConfigureAwait(false);
            _mediaError = null;
            return _media;
        }
        catch (Exception ex) { _mediaError = ex.Message; return _media; }
        finally { _mediaGate.Release(); }
    }

    public ProviderHealth Health() => new(Name, true, obs.State.Error ?? discord.State.Error, Defs.Length, 0);

    public ValueTask DisposeAsync() { _mediaGate.Dispose(); return ValueTask.CompletedTask; }
}
