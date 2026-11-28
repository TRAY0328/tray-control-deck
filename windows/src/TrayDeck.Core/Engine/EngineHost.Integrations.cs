using System.Diagnostics;
using System.Text.Json.Nodes;
using TrayDeck.Core.Integrations;
using TrayDeck.Core.Platform;
using TrayDeck.Core.Protocol;
using TrayDeck.Core.Update;

namespace TrayDeck.Core.Engine;

/// <summary>
/// v1.5.0 additions to the composition root: in-app update, the OBS/Discord bridges, and the audio-reactive meter.
/// Kept in its own file so the core host stays readable; every member here is reachable from Studio over IPC or from
/// the tablet over the deck protocol.
/// </summary>
public sealed partial class EngineHost
{
    public ObsBridge ObsLink { get; private set; } = null!;
    public DiscordBridge Discord { get; private set; } = null!;
    public LiveStatusProvider Live { get; private set; } = null!;
    public UpdateService Updates { get; } = new();

    // ── language / edition ──────────────────────────────────────────────────
    /// <summary>True when the running engine should behave as the English edition (Studio language setting, else OS).</summary>
    public bool UiEnglish => Settings.Get<string?>("ui.lang", null) switch
    {
        "en" => true,
        "ko" or "ja" or "zh-CN" => false,
        _ => !System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ko", StringComparison.OrdinalIgnoreCase),
    };

    public string ManifestUrl => Settings.Get("update.manifestUrl", UpdateService.DefaultManifestUrl);

    /// <summary>IDeckHostServices: engine settings as text, used for tokens the profile must not carry.</summary>
    public string? Setting(string key) => Settings.Get<string?>(key, null);

    // ── in-app update ───────────────────────────────────────────────────────
    private UpdateCheckResult? _lastUpdate;
    private DateTime _lastUpdateAt = DateTime.MinValue;

    public async Task<UpdateCheckResult> CheckForUpdateAsync(bool force, CancellationToken ct)
    {
        if (!force && _lastUpdate is not null && DateTime.UtcNow - _lastUpdateAt < TimeSpan.FromMinutes(10)) return _lastUpdate;
        var r = await Updates.CheckAsync(ProtocolInfo.AppVersion, "Windows", null, UiEnglish, ManifestUrl, ct);
        _lastUpdate = r; _lastUpdateAt = DateTime.UtcNow;
        if (r.Ok && r.Available) Emit("update.available", UpdateJson(r));
        return r;
    }

    public static JsonObject UpdateJson(UpdateCheckResult r) => new()
    {
        ["ok"] = r.Ok, ["current"] = r.CurrentVersion, ["latest"] = r.LatestVersion, ["available"] = r.Available,
        ["releaseUrl"] = r.ReleaseUrl, ["releaseNotesUrl"] = r.ReleaseNotesUrl, ["changelogUrl"] = r.ChangelogUrl,
        ["manifestUrl"] = r.ManifestUrl, ["checkedAt"] = r.CheckedAtUtc.ToString("O"), ["error"] = r.Error,
        ["target"] = r.Target is null ? null : TargetJson(r.Target), ["otherEdition"] = r.OtherEdition is null ? null : TargetJson(r.OtherEdition),
    };

    private static JsonObject TargetJson(UpdateTarget t) => new()
    {
        ["id"] = t.Id, ["edition"] = t.Edition ?? (t.IsEnglishEdition ? "en" : "ko"), ["appName"] = t.AppName, ["platform"] = t.Platform,
        ["packageId"] = t.PackageId, ["updateMode"] = t.UpdateMode, ["version"] = t.Version, ["fileName"] = t.FileName,
        ["size"] = t.Size, ["sha256"] = t.Sha256, ["downloadUrl"] = t.DownloadUrl,
    };

    public string UpdateFolder { get { var d = Path.Combine(Options.DataRoot, "updates"); Directory.CreateDirectory(d); return d; } }

    /// <summary>
    /// Downloads what the user approved: the Windows installer for this PC and, from the same manifest, the Android
    /// APKs of the same edition. The APKs are cached so a connected tablet/phone can be updated from this PC later
    /// (the deck server offers them and serves the verified file). Each file is verified against its SHA-256 before
    /// it is recorded; a file that fails verification is deleted and reported, never handed to the device.
    /// </summary>
    public async Task<JsonObject> DownloadUpdateAsync(string edition, CancellationToken ct)
    {
        var want = string.Equals(edition, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ko";
        var (manifest, fetchError) = await Updates.FetchManifestAsync(ManifestUrl, ct);
        if (manifest is null) return new JsonObject { ["ok"] = false, ["error"] = fetchError ?? "manifest unavailable" };
        bool IsWanted(UpdateTarget t) => string.Equals(t.Edition, want, StringComparison.OrdinalIgnoreCase)
            || (t.Edition is null && t.IsEnglishEdition == (want == "en"));
        var (wMatch, wOther) = UpdateService.ChooseTarget(manifest, "Windows", null, want == "en");
        var windows = new[] { wMatch, wOther }.FirstOrDefault(t => t is not null && IsWanted(t)) ?? wMatch;
        var apks = manifest.Targets
            .Where(t => string.Equals(t.Platform, "Android", StringComparison.OrdinalIgnoreCase) && IsWanted(t))
            .Where(t => windows is null || !string.Equals(t.FileName, windows.FileName, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var check = new UpdateCheckResult(true, ProtocolInfo.AppVersion, manifest.Version, UpdateService.IsNewer(ProtocolInfo.AppVersion, manifest.Version),
            wMatch, wOther, manifest.ReleaseUrl, manifest.ReleaseNotesUrl, manifest.ChangelogUrl, ManifestUrl, DateTime.UtcNow, null);
        _lastUpdate = check; _lastUpdateAt = DateTime.UtcNow;

        var files = new JsonArray();
        var errors = new JsonArray();
        int done = 0;
        var all = new List<UpdateTarget>();
        if (windows is not null) all.Add(windows);
        all.AddRange(apks.Cast<UpdateTarget>());
        foreach (var target in all)
        {
            var index = done++;
            var progress = new Progress<double>(p =>
            {
                var pct = (int)Math.Round(((index + p) / Math.Max(1, all.Count)) * 100);
                if (pct % 2 != 0) return;
                Emit("update.progress", new JsonObject { ["percent"] = pct, ["fileName"] = target.FileName, ["of"] = all.Count });
            });
            var r = await Updates.DownloadAsync(target, UpdateFolder, progress, ct);
            Audit.Add("update", r.Ok ? "UPDATE_DOWNLOADED" : "UPDATE_DOWNLOAD_FAILED", r.Ok ? "info" : "warn", $"{target.FileName} {r.Bytes} {r.Error}");
            if (!r.Ok) { errors.Add(new JsonObject { ["fileName"] = target.FileName, ["error"] = r.Error }); continue; }
            RecordPackage(new CachedPackage(target.Id, target.Platform, want, target.Version, Path.GetFileName(r.Path ?? target.FileName), r.Sha256 ?? target.Sha256,
                r.Bytes, r.Path ?? "", DateTime.UtcNow));
            files.Add(new JsonObject
            {
                ["fileName"] = Path.GetFileName(r.Path ?? target.FileName), ["path"] = r.Path, ["bytes"] = r.Bytes, ["sha256"] = r.Sha256, ["verified"] = r.Verified,
                ["platform"] = target.Platform, ["id"] = target.Id, ["edition"] = want, ["version"] = target.Version, ["updateMode"] = target.UpdateMode,
            });
        }
        var win = files.OfType<JsonObject>().FirstOrDefault(f => f["platform"]?.ToString() == "Windows");
        var winTarget = windows;
        return new JsonObject
        {
            ["ok"] = win is not null, ["path"] = win?["path"]?.DeepClone(), ["bytes"] = win?["bytes"]?.DeepClone(), ["sha256"] = win?["sha256"]?.DeepClone(),
            ["verified"] = win?["verified"]?.DeepClone(), ["fileName"] = win?["fileName"]?.DeepClone(),
            ["version"] = winTarget?.Version ?? check.LatestVersion, ["releaseUrl"] = check.ReleaseUrl, ["updateMode"] = winTarget?.UpdateMode ?? "in_place",
            ["files"] = files, ["errors"] = errors, ["apkCached"] = files.OfType<JsonObject>().Count(f => f["platform"]?.ToString() != "Windows"),
            ["error"] = win is null ? ((errors.FirstOrDefault() as JsonObject)?["error"]?.ToString() ?? "no installer in the manifest") : null,
        };
    }

    /// <summary>Re-verifies the file and starts the installer the user chose. Returns the launched path.</summary>
    public async Task<JsonObject> InstallUpdateAsync(string path, CancellationToken ct)
    {
        if (!File.Exists(path)) return new JsonObject { ["ok"] = false, ["error"] = "file not found" };
        var check = _lastUpdate ?? await CheckForUpdateAsync(true, ct);
        var target = new[] { check.Target, check.OtherEdition }.FirstOrDefault(t => t is not null && string.Equals(t.FileName, Path.GetFileName(path), StringComparison.OrdinalIgnoreCase));
        if (target is null) return new JsonObject { ["ok"] = false, ["error"] = "this file is not part of the published release" };
        var (ok, hash) = await UpdateService.VerifyFileAsync(path, target.Sha256, ct);
        if (!ok) return new JsonObject { ["ok"] = false, ["error"] = "SHA-256 mismatch", ["sha256"] = hash };
        if (!OperatingSystem.IsWindows()) return new JsonObject { ["ok"] = false, ["error"] = "installers run on Windows only" };
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        Audit.Add("update", "UPDATE_INSTALLER_STARTED", "info", Path.GetFileName(path));
        return new JsonObject { ["ok"] = true, ["sha256"] = hash, ["started"] = true };
    }

    /// <summary>Checks once at startup (opt-out) so Studio can show the banner without the user pressing anything.</summary>
    private async Task AutoUpdateCheckAsync()
    {
        if (!Settings.Get("update.autoCheck", true)) return;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            await CheckForUpdateAsync(force: false, cts.Token);
        }
        catch (Exception ex) { Log.Info("update", "AUTO_CHECK_FAILED", ex.Message); }
    }

    // ── integrations: OBS / Discord / media ─────────────────────────────────
    public JsonObject IntegrationStatusJson(MediaSessionState? media) => new()
    {
        ["obs"] = new JsonObject
        {
            ["enabled"] = Obs.Enabled, ["connected"] = ObsLink.State.Connected, ["streaming"] = ObsLink.State.Streaming, ["recording"] = ObsLink.State.Recording,
            ["micMuted"] = ObsLink.State.MicMuted, ["scene"] = ObsLink.State.Scene, ["micInput"] = ObsLink.State.MicInput,
            ["streamSec"] = ObsLink.State.StreamSeconds, ["recordSec"] = ObsLink.State.RecordSeconds, ["error"] = ObsLink.State.Error,
        },
        ["discord"] = new JsonObject
        {
            ["enabled"] = Settings.Get("discord.enabled", false), ["connected"] = Discord.State.Connected, ["muted"] = Discord.State.Muted,
            ["deafened"] = Discord.State.Deafened, ["user"] = Discord.State.User, ["error"] = Discord.State.Error,
        },
        ["media"] = media is null ? null : new JsonObject
        {
            ["appId"] = media.AppId, ["title"] = media.Title, ["artist"] = media.Artist, ["album"] = media.Album, ["status"] = media.Status,
            ["positionSec"] = media.PositionSec, ["durationSec"] = media.DurationSec, ["canPlay"] = media.CanPlay, ["canNext"] = media.CanNext, ["canPrevious"] = media.CanPrevious,
        },
    };

    // ── audio-reactive theme meter ──────────────────────────────────────────
    /// <summary>Throttled level/peak/beat derived from the same WASAPI loopback frames the visualiser uses.</summary>
    public sealed record FxAudio(double Level, double Peak, bool Beat, long Ts);

    public bool StudioAudioWatch { get; set; }
    private DateTime _lastFxSent;
    private DateTime _lastBeat;
    private double _peakHold;
    private int _beatHoldMs = 120;

    public FxAudio? LastFxAudio { get; private set; }

    /// <summary>Re-evaluates whether loopback capture has to run (called when the Studio preview starts or stops).</summary>
    public void RefreshSpectrum() => UpdateSpectrum();

    private void PublishFxAudio(float[] bands)
    {
        // level = perceptual loudness proxy (RMS of the smoothed bands), peak decays over ~1.2 s
        double sum = 0;
        foreach (var b in bands) sum += b * b;
        var level = Math.Clamp(Math.Sqrt(sum / bands.Length), 0, 1);
        _peakHold = Math.Max(level, _peakHold - 0.012);
        var threshold = Math.Max(0.12, _peakHold * 0.55);
        var beat = level >= threshold && (DateTime.UtcNow - _lastBeat).TotalMilliseconds >= _beatHoldMs;
        if (beat) _lastBeat = DateTime.UtcNow;
        var fx = new FxAudio(Math.Round(level, 3), Math.Round(_peakHold, 3), beat, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        LastFxAudio = fx;
        var on = Settings.Get("theme.audioOn", true);
        var now = DateTime.UtcNow;
        if (!on) return;
        var wantsTablet = Server.Sessions.Any(x => x.FxAudioSubscribed);
        var wantsStudio = StudioAudioWatch;
        if (!wantsTablet && !wantsStudio) return;
        var throttle = Settings.Get("theme.audioThrottleMs", 33);
        if ((now - _lastFxSent).TotalMilliseconds < Math.Clamp(throttle, 16, 500)) return;
        _lastFxSent = now;
        var body = new JsonObject { ["level"] = fx.Level, ["peak"] = fx.Peak, ["beat"] = fx.Beat, ["ts"] = fx.Ts };
        if (wantsTablet) foreach (var s in Server.Sessions.Where(x => x.FxAudioSubscribed)) s.Send(MessageTypes.FxAudio, (JsonObject)body.DeepClone(), lowPriority: true);
        if (wantsStudio) Emit("theme.audio", (JsonObject)body.DeepClone());
    }

    public JsonObject FxAudioStatusJson() => new()
    {
        ["live"] = Settings.Get("visualizer.enabled", false), ["themeAudio"] = Settings.Get("theme.audioOn", true),
        ["throttleMs"] = Settings.Get("theme.audioThrottleMs", 33), ["last"] = LastFxAudio is null ? null : new JsonObject
        {
            ["level"] = LastFxAudio.Level, ["peak"] = LastFxAudio.Peak, ["beat"] = LastFxAudio.Beat, ["ts"] = LastFxAudio.Ts,
        },
    };
}
