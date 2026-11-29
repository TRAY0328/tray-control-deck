using System.Text.Json.Nodes;
using TrayDeck.Core.Actions;
using TrayDeck.Core.Data;
using TrayDeck.Core.I18n;
using TrayDeck.Core.Model;
using TrayDeck.Core.Network;
using TrayDeck.Core.Platform;
using TrayDeck.Core.Protocol;

namespace TrayDeck.Core.Engine;

/// <summary>
/// v2.1.0 live layer: voice commands, the air-mouse laser, the remote file explorer + PC lock, the deck marketplace,
/// the game cooldown board, the OBS control center and the standby dashboard's PC gauges.
///
/// All of it rides on the v2.0 <c>live.request → live.result</c> pair. The PC stays the authority: cooldown seconds,
/// OBS state and file bytes come from here, and a request that cannot be honoured says why instead of pretending.
/// </summary>
public sealed partial class EngineHost
{
    public CooldownBoard Cooldowns { get; } = new();
    private readonly Dictionary<string, long> _deviceRuleFired = new(StringComparer.Ordinal);
    private readonly object _v21Lock = new();
    private long _lastVoiceAtMs;
    private string? _lastObsPush;
    private long _lastObsPushMs;

    /// <summary>The cooldown definitions in effect: the profile's own list, or the shipped LoL/Valorant/FPS set.</summary>
    public IReadOnlyList<CooldownDef> EffectiveCooldowns => _active.Cooldowns.Count > 0 ? _active.Cooldowns : CooldownCatalog.BuiltIn();

    private IReadOnlyDictionary<string, CooldownDef> CooldownDefs() =>
        EffectiveCooldowns.GroupBy(d => d.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

    private void StartV21()
    {
        LoadCooldownsIntoBoard();
        _loops.Add(Task.Run(() => Loop(500, CooldownTick)));
        _loops.Add(Task.Run(() => Loop(2000, ObsPushTick)));
        ObsLink.Changed += _ => ObsPushSoon();
    }

    private void LoadCooldownsIntoBoard()
    {
        // No timer survives a restart (a cooldown is live game state); only the definitions come from the profile.
        lock (_v21Lock) Cooldowns.Clear();
    }

    // ───────────────────────── loops ─────────────────────────

    private Task CooldownTick()
    {
        if (Cooldowns.Count == 0) return Task.CompletedTask;
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var defs = CooldownDefs();
        var done = Cooldowns.CollectCompleted(now);
        var warn = Cooldowns.CollectWarnings(defs, now);
        var targets = Server.Sessions.Where(x => x.Authenticated && x.CooldownSubscribed).ToList();
        if (targets.Count == 0 && done.Count == 0) return Task.CompletedTask;
        var runs = new JsonArray();
        foreach (var r in Cooldowns.Runs)
            runs.Add(new JsonObject
            {
                ["id"] = r.Id, ["startedMs"] = r.StartedMs, ["seconds"] = r.Seconds,
                ["remainingMs"] = r.RemainingMs(now), ["progress"] = Math.Round(r.Progress(now), 4),
                ["name"] = defs.TryGetValue(r.Id, out var d) ? d.Name : r.Id,
            });
        var body = new JsonObject
        {
            ["at"] = now, ["runs"] = runs,
            ["done"] = new JsonArray(done.Select(x => (JsonNode)JsonValue.Create(x)!).ToArray()),
            ["warn"] = new JsonArray(warn.Select(x => (JsonNode)JsonValue.Create(x)!).ToArray()),
        };
        foreach (var s in targets) s.Send(MessageTypes.CooldownState, body, lowPriority: true);
        foreach (var id in done)
        {
            var name = defs.TryGetValue(id, out var d) ? d.NameIn(Settings.Get<string?>("ui.lang", null)) : id;
            Emit("notify", new JsonObject { ["title"] = Loc.T("쿨다운 완료"), ["body"] = name });
            Audit.Add("deck", "COOLDOWN_DONE", "info", name);
        }
        return Task.CompletedTask;
    }

    private void ObsPushSoon() { lock (_v21Lock) _lastObsPushMs = 0; }

    private Task ObsPushTick()
    {
        var targets = Server.Sessions.Where(x => x.Authenticated && x.ObsSubscribed).ToList();
        if (targets.Count == 0) return Task.CompletedTask;
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var snap = ObsLink.SnapshotJson();
        var sig = snap["connected"] + "|" + snap["streaming"] + "|" + snap["recording"] + "|" + snap["scene"] + "|" + snap["micMuted"] + "|" + snap["recordPaused"];
        lock (_v21Lock)
        {
            if (sig == _lastObsPush && now - _lastObsPushMs < 5000) return Task.CompletedTask;
            _lastObsPush = sig;
            _lastObsPushMs = now;
        }
        foreach (var s in targets) s.Send(MessageTypes.ObsState, snap, lowPriority: true);
        return Task.CompletedTask;
    }

    // ───────────────────────── request router ─────────────────────────

    /// <summary>Handles the v2.1 ops. Returns false for anything it does not own (the v2.0 switch then answers).</summary>
    private bool HandleLiveV21(ClientSession s, JsonObject b, string op)
    {
        switch (op)
        {
            // ── file explorer + PC lock ───────────────────────────────────────
            case "files.roots": FilesRoots(s, b); return true;
            case "files.list": FilesList(s, b); return true;
            case "files.open": FilesOpen(s, b); return true;
            case "files.download": FilesDownload(s, b); return true;
            case "files.stat": FilesStat(s, b); return true;
            case "pc.lock": PcLock(s, b); return true;
            case "pc.session": PcSession(s, b); return true;
            case "pc.notify": PcNotify(s, b); return true;

            // ── voice ─────────────────────────────────────────────────────────
            case "voice.run": VoiceRun(s, b, execute: true); return true;
            case "voice.test": VoiceRun(s, b, execute: false); return true;
            case "voice.config": VoiceConfigJson(s, b); return true;

            // ── cooldowns ─────────────────────────────────────────────────────
            case "cooldown.list": CooldownList(s, b); return true;
            case "cooldown.start": CooldownStart(s, b); return true;
            case "cooldown.stop": CooldownStop(s, b); return true;
            case "cooldown.watch": s.CooldownSubscribed = b.GetBool("on") != false; Reply(s, b, new JsonObject { ["ok"] = true, ["watching"] = s.CooldownSubscribed, ["runs"] = CooldownRunsJson() }); return true;

            // ── OBS control center ────────────────────────────────────────────
            case "obs.status": Reply(s, b, new JsonObject { ["ok"] = true, ["obs"] = ObsLink.SnapshotJson() }); return true;
            case "obs.watch": s.ObsSubscribed = b.GetBool("on") != false; Reply(s, b, new JsonObject { ["ok"] = true, ["watching"] = s.ObsSubscribed, ["obs"] = ObsLink.SnapshotJson() }); return true;
            case "obs.config": ObsConfigOp(s, b); return true;
            case "obs.scene": ObsScene(s, b); return true;
            case "obs.record": ObsOutputOp(s, b, "record"); return true;
            case "obs.stream": ObsOutputOp(s, b, "stream"); return true;
            case "obs.recordPause": ObsPause(s, b); return true;
            case "obs.mute": ObsMute(s, b); return true;
            case "obs.source": ObsSource(s, b); return true;

            // ── marketplace + share codes ─────────────────────────────────────
            case "preset.market": Reply(s, b, new JsonObject { ["ok"] = true, ["presets"] = PresetMarket.ListJson(b.GetString("category", 24), b.GetString("query", 80), s.Locale) }); return true;
            case "preset.apply": PresetApply(s, b); return true;
            case "preset.share": PresetShare(s, b); return true;
            case "preset.decode": PresetDecode(s, b); return true;

            // ── standby data + laser ─────────────────────────────────────────
            case "standby.stats": StandbyStats(s, b); return true;
            case "laser.on": LaserShow(s, b); return true;
            case "laser.move": LaserMove(s, b); return true;
            case "laser.off": Reply(s, b, new JsonObject { ["ok"] = Platform.Laser.Hide().Ok }); return true;

            // ── device triggers (the tablet evaluates; the engine records and mirrors) ──
            case "device.report": DeviceReport(s, b); return true;
            default: return false;
        }
    }

    // ───────────────────────── files ─────────────────────────

    private void FilesRoots(ClientSession s, JsonObject b)
    {
        if (!Platform.Files.Supported) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.CapabilityUnsupported, ["message"] = "이 PC에서는 파일 탐색을 켤 수 없습니다" }); return; }
        var arr = new JsonArray();
        foreach (var r in Platform.Files.Roots())
            arr.Add(new JsonObject { ["id"] = r.Id, ["name"] = r.Name, ["path"] = r.Path, ["kind"] = r.Kind, ["free"] = r.FreeBytes, ["total"] = r.TotalBytes });
        var home = Platform.Files.Roots().FirstOrDefault(r => r.Id == "home")?.Path ?? "";
        Reply(s, b, new JsonObject { ["ok"] = true, ["roots"] = arr, ["maxChunk"] = IFileBrowser.MaxChunkBytes, ["maxDownload"] = IFileBrowser.MaxDownloadBytes, ["home"] = home });
    }

    private void FilesList(ClientSession s, JsonObject b)
    {
        var path = b.GetString("path", 512);
        if (string.IsNullOrWhiteSpace(path)) path = Platform.Files.Roots().FirstOrDefault(r => r.Id == "home")?.Path ?? "";
        // A request that names a parent id rather than an absolute path lets the deck walk up without inventing paths.
        var offset = (int)Math.Clamp(b.GetLong("offset") ?? 0, 0, 100_000);
        var limit = (int)Math.Clamp(b.GetLong("limit") ?? 120, 1, 300);
        var r = Platform.Files.List(path, offset, limit, out var listing);
        if (!r.Ok || listing is null) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = r.Code, ["message"] = r.Message }); return; }
        var entries = new JsonArray();
        foreach (var e in listing.Entries)
            entries.Add(new JsonObject
            {
                ["name"] = e.Name, ["path"] = e.Path, ["dir"] = e.IsDir, ["size"] = e.Size,
                ["modified"] = e.ModifiedMs, ["ext"] = e.Ext, ["hidden"] = e.Hidden,
            });
        var crumbs = new JsonArray();
        foreach (var (name, p) in PathGuard.Breadcrumb(listing.Path, null).Take(12))
            crumbs.Add(new JsonObject { ["name"] = name, ["path"] = p });
        Reply(s, b, new JsonObject
        {
            ["ok"] = true, ["path"] = listing.Path, ["name"] = listing.Name, ["parent"] = listing.Parent,
            ["entries"] = entries, ["total"] = listing.Total, ["truncated"] = listing.Truncated,
            ["offset"] = offset, ["breadcrumb"] = crumbs,
        });
    }

    private void FilesOpen(ClientSession s, JsonObject b)
    {
        if (RemotePaused) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.RemotePaused }); return; }
        var path = b.GetString("path", 512);
        var r = Platform.Files.Open(path ?? "");
        Audit.Add("deck", r.Ok ? "FILE_OPENED" : "FILE_OPEN_FAILED", r.Ok ? "info" : "warning", $"{s.DeviceName}: {Path.GetFileName(path ?? "")} {r.Code}");
        Reply(s, b, r.ToJson());
    }

    private void FilesDownload(ClientSession s, JsonObject b)
    {
        var path = b.GetString("path", 512) ?? "";
        var offset = b.GetLong("offset") ?? 0;
        var max = (int)Math.Clamp(b.GetLong("max") ?? 96 * 1024, 1, IFileBrowser.MaxChunkBytes);
        var r = Platform.Files.ReadChunk(path, offset, max, out var chunk);
        if (!r.Ok || chunk is null) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = r.Code, ["message"] = r.Message }); return; }
        Reply(s, b, new JsonObject
        {
            ["ok"] = true, ["offset"] = chunk.Offset, ["total"] = chunk.Total, ["mime"] = chunk.Mime,
            ["name"] = Path.GetFileName(path), ["base64"] = Convert.ToBase64String(chunk.Bytes), ["bytes"] = chunk.Bytes.Length,
        });
    }

    private void FilesStat(ClientSession s, JsonObject b)
    {
        var r = Platform.Files.Stat(b.GetString("path", 512) ?? "", out var e);
        Reply(s, b, !r.Ok || e is null
            ? new JsonObject { ["ok"] = false, ["code"] = r.Code, ["message"] = r.Message }
            : new JsonObject { ["ok"] = true, ["name"] = e.Name, ["path"] = e.Path, ["dir"] = e.IsDir, ["size"] = e.Size, ["modified"] = e.ModifiedMs, ["ext"] = e.Ext });
    }

    private void PcLock(ClientSession s, JsonObject b)
    {
        if (RemotePaused) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.RemotePaused }); return; }
        var r = Platform.Power.Lock();
        Audit.Add("deck", r.Ok ? "PC_LOCKED" : "PC_LOCK_FAILED", r.Ok ? "info" : "warning", $"{s.DeviceName}: {r.Code}");
        Reply(s, b, r.Ok ? new JsonObject { ["ok"] = true, ["locked"] = true } : new JsonObject { ["ok"] = false, ["code"] = r.Code, ["message"] = r.Message });
    }

    private void PcSession(ClientSession s, JsonObject b) => Reply(s, b, new JsonObject
    {
        ["ok"] = true, ["locked"] = Platform.Session.IsLocked, ["host"] = HostName, ["os"] = Platform.OsDescription,
        ["remotePaused"] = RemotePaused, ["at"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
    });

    private void PcNotify(ClientSession s, JsonObject b)
    {
        var title = b.GetString("title", 80) ?? Loc.T("TRAY Control Deck");
        var body = b.GetString("body", 240) ?? "";
        Emit("notify", new JsonObject { ["title"] = title, ["body"] = body, ["source"] = "deck" });
        Reply(s, b, new JsonObject { ["ok"] = true });
    }

    // ───────────────────────── voice ─────────────────────────

    /// <summary>
    /// Matches recognised speech against the profile's phrases and runs the bound target.
    /// The tablet owns the microphone; this owns the decision, so "음소거" does the same thing from any device.
    /// </summary>
    private async void VoiceRun(ClientSession s, JsonObject b, bool execute)
    {
        try
        {
            var text = b.GetString("text", 400) ?? "";
            if (text.Length == 0) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.InvalidMessage, ["message"] = "인식된 문장이 없습니다" }); return; }
            var cfg = _active.Voice;
            var threshold = Math.Clamp(b.GetDouble("threshold") ?? cfg.Threshold, 0.4, 0.99);
            var match = VoiceMatcher.Best(cfg.Commands, text, threshold);
            var rank = VoiceMatcher.Rank(cfg.Commands, text, 3);
            var rankJson = new JsonArray(rank.Select(m => (JsonNode)new JsonObject
            {
                ["phrase"] = m.Phrase, ["score"] = m.Score, ["commandId"] = m.Command.Id, ["label"] = LabelOf(m.Command),
            }).ToArray());
            if (match is null)
            {
                Reply(s, b, new JsonObject { ["ok"] = true, ["matched"] = false, ["text"] = text, ["candidates"] = rankJson });
                return;
            }
            var label = LabelOf(match.Command);
            if (!execute)
            {
                Reply(s, b, new JsonObject { ["ok"] = true, ["matched"] = true, ["text"] = text, ["phrase"] = match.Phrase, ["score"] = match.Score, ["exact"] = match.Exact, ["label"] = label, ["candidates"] = rankJson });
                return;
            }
            if (RemotePaused) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.RemotePaused, ["matched"] = true, ["phrase"] = match.Phrase }); return; }
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (now - _lastVoiceAtMs < 350) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.RateLimited, ["matched"] = true, ["message"] = "너무 빠릅니다" }); return; }
            _lastVoiceAtMs = now;

            ActionOutcome? outcome = null;
            string? targetKind = null;
            var cmd = match.Command;
            if (!string.IsNullOrWhiteSpace(cmd.PageId))
            {
                targetKind = "page";
                var page = _active.Pages.FirstOrDefault(p => p.PageId == cmd.PageId);
                if (page is null) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.TargetNotFound, ["message"] = "페이지가 없습니다" }); return; }
                Server.Broadcast(MessageTypes.PageSuggest, new JsonObject { ["pageId"] = page.PageId, ["source"] = "voice" });
                CurrentPageId = page.PageId;
                outcome = ActionOutcome.Success("페이지: " + page.Name);
            }
            else
            {
                ActionDef? action = null;
                if (!string.IsNullOrWhiteSpace(cmd.TileId))
                {
                    targetKind = "tile";
                    var tile = _active.Pages.SelectMany(p => p.Tiles).FirstOrDefault(t => t.TileId == cmd.TileId);
                    if (tile?.Bindings.TryGetValue(GestureKeys.Tap, out var binding) == true)
                        action = _active.Actions.FirstOrDefault(a => a.ActionId == binding.ActionId);
                }
                if (action is null && !string.IsNullOrWhiteSpace(cmd.ActionId))
                {
                    targetKind ??= "action";
                    action = _active.Actions.FirstOrDefault(a => a.ActionId == cmd.ActionId);
                    if (action is not null) action = Json.Deserialize<ActionDef>(Json.Serialize(action));
                }
                if (action is null && !string.IsNullOrWhiteSpace(cmd.ActionType))
                {
                    targetKind ??= "type";
                    action = new ActionDef { ActionId = "voice-" + Guid.NewGuid().ToString("N")[..8], Type = cmd.ActionType, Args = cmd.ActionArgs is null ? new JsonObject() : (JsonObject)cmd.ActionArgs.DeepClone(), RiskClass = RiskClass.Medium };
                }
                if (action is null) { Reply(s, b, new JsonObject { ["ok"] = false, ["matched"] = true, ["phrase"] = match.Phrase, ["code"] = ErrorCodes.TargetNotFound, ["message"] = "연결된 버튼이나 동작이 없습니다" }); return; }
                outcome = await Dispatcher.ExecuteAsync(action, new ActionContext { Profile = _active, DeviceId = s.DeviceId });
            }
            Audit.Add("deck", "VOICE_COMMAND", "info", $"{s.DeviceName}: \"{text}\" → {label} ({(match.Score * 100):0}%)");
            var okBody = new JsonObject
            {
                ["ok"] = outcome?.Ok == true, ["matched"] = true, ["phrase"] = match.Phrase, ["score"] = match.Score, ["exact"] = match.Exact,
                ["label"] = label, ["target"] = targetKind, ["status"] = outcome?.Status, ["code"] = outcome?.Code, ["message"] = outcome?.Message,
                ["candidates"] = rankJson,
            };
            Reply(s, b, okBody);
        }
        catch (Exception ex)
        {
            Log.Error("deck", "VOICE_RUN_FAILED", ex.Message);
            Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.ActionFailed, ["message"] = ex.Message });
        }
    }

    private string LabelOf(VoiceCommand c)
    {
        if (!string.IsNullOrWhiteSpace(c.TileId))
        {
            var tile = _active.Pages.SelectMany(p => p.Tiles).FirstOrDefault(t => t.TileId == c.TileId);
            if (tile is not null) return string.IsNullOrWhiteSpace(tile.Label) ? c.Phrase : tile.Label;
        }
        if (!string.IsNullOrWhiteSpace(c.ActionId))
        {
            var a = _active.Actions.FirstOrDefault(x => x.ActionId == c.ActionId);
            if (a is not null) return string.IsNullOrWhiteSpace(a.Name) ? a.Type : a.Name;
        }
        if (!string.IsNullOrWhiteSpace(c.PageId))
        {
            var p = _active.Pages.FirstOrDefault(x => x.PageId == c.PageId);
            if (p is not null) return p.Name;
        }
        return c.ActionType ?? c.Phrase;
    }

    private void VoiceConfigJson(ClientSession s, JsonObject b) => Reply(s, b, new JsonObject
    {
        ["ok"] = true, ["enabled"] = _active.Voice.Enabled, ["mode"] = _active.Voice.Mode, ["language"] = _active.Voice.Language,
        ["threshold"] = _active.Voice.Threshold, ["feedback"] = _active.Voice.Feedback,
        ["commands"] = new JsonArray(_active.Voice.Commands.Select(c => (JsonNode)new JsonObject
        {
            ["id"] = c.Id, ["phrase"] = c.Phrase, ["aliases"] = new JsonArray(c.Aliases.Select(a => (JsonNode)JsonValue.Create(a)!).ToArray()),
            ["tileId"] = c.TileId, ["actionId"] = c.ActionId, ["pageId"] = c.PageId, ["actionType"] = c.ActionType, ["enabled"] = c.Enabled,
        }).ToArray()),
    });

    // ───────────────────────── cooldowns ─────────────────────────

    private JsonArray CooldownDefsJson() => new(EffectiveCooldowns.Select(d => (JsonNode)new JsonObject
    {
        ["id"] = d.Id, ["name"] = d.NameIn(Settings.Get<string?>("ui.lang", null)), ["seconds"] = d.Seconds, ["icon"] = d.Icon,
        ["accent"] = d.Accent, ["group"] = d.Group, ["warnSec"] = d.WarnSec, ["sound"] = d.Sound,
    }).ToArray());

    private JsonArray CooldownRunsJson()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return new JsonArray(Cooldowns.Runs.Select(r => (JsonNode)new JsonObject
        {
            ["id"] = r.Id, ["startedMs"] = r.StartedMs, ["seconds"] = r.Seconds,
            ["remainingMs"] = r.RemainingMs(now), ["progress"] = Math.Round(r.Progress(now), 4),
        }).ToArray());
    }

    private void CooldownList(ClientSession s, JsonObject b) => Reply(s, b, new JsonObject
    {
        ["ok"] = true, ["definitions"] = CooldownDefsJson(), ["runs"] = CooldownRunsJson(),
        ["at"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
    });

    private void CooldownStart(ClientSession s, JsonObject b)
    {
        var id = b.GetString("id", 64) ?? "";
        var def = EffectiveCooldowns.FirstOrDefault(d => d.Id == id);
        if (def is null) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.TargetNotFound, ["message"] = "쿨다운을 찾을 수 없습니다" }); return; }
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var run = Cooldowns.Start(def, now);
        Audit.Add("deck", "COOLDOWN_STARTED", "info", $"{s.DeviceName}: {def.Name} {def.Seconds}s");
        Reply(s, b, new JsonObject { ["ok"] = true, ["id"] = def.Id, ["startedMs"] = run.StartedMs, ["seconds"] = run.Seconds, ["remainingMs"] = run.RemainingMs(now) });
        BroadcastCooldown();
    }

    private void CooldownStop(ClientSession s, JsonObject b)
    {
        var id = b.GetString("id", 64) ?? "";
        var all = b.GetBool("all") == true;
        if (all) Cooldowns.Clear(); else if (!Cooldowns.Stop(id)) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.TargetNotFound, ["message"] = "실행 중이 아닙니다" }); return; }
        Reply(s, b, new JsonObject { ["ok"] = true, ["runs"] = CooldownRunsJson() });
        BroadcastCooldown();
    }

    private void BroadcastCooldown(bool lowPriority = true)
    {
        var body = new JsonObject { ["at"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), ["runs"] = CooldownRunsJson() };
        foreach (var s in Server.Sessions.Where(x => x.Authenticated && x.CooldownSubscribed)) s.Send(MessageTypes.CooldownState, body, lowPriority);
    }

    // ───────────────────────── OBS ─────────────────────────

    private void ObsConfigOp(ClientSession s, JsonObject b)
    {
        var cur = Obs;
        var host = (b.GetString("host", 120) ?? cur.Host).Trim();
        var port = (int)Math.Clamp(b.GetLong("port") ?? cur.Port, 1, 65535);
        var enabled = b.GetBool("enabled") ?? cur.Enabled;
        var password = b["password"] is null ? cur.Password : b.GetString("password", 200);
        Settings.Set("obs", new ObsConfig(host, port, password, enabled));
        if (b.GetString("micInput", 120) is { Length: > 0 } mic) Settings.Set("obs.micInput", mic);
        Audit.Add("obs", "CONFIGURED", "info", $"{host}:{port} enabled={enabled}");
        Reply(s, b, new JsonObject { ["ok"] = true, ["obs"] = ObsLink.SnapshotJson() });
    }

    private async void ObsScene(ClientSession s, JsonObject b)
    {
        try
        {
            if (RemotePaused) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.RemotePaused }); return; }
            var r = await ObsLink.SetSceneAsync(b.GetString("scene", 120), (int)(b.GetLong("step") ?? 0));
            Reply(s, b, WithObs(r));
        }
        catch (Exception ex) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.ActionFailed, ["message"] = ex.Message }); }
    }

    private async void ObsOutputOp(ClientSession s, JsonObject b, string which)
    {
        try
        {
            if (RemotePaused) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.RemotePaused }); return; }
            var mode = b.GetString("mode", 12) ?? "toggle";
            var r = which == "record" ? await ObsLink.RecordAsync(mode) : await ObsLink.StreamAsync(mode);
            Audit.Add("obs", which.ToUpperInvariant() + "_" + (r.Ok ? "OK" : "FAILED"), r.Ok ? "info" : "warning", $"{s.DeviceName}: {mode}");
            Reply(s, b, WithObs(r));
        }
        catch (Exception ex) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.ActionFailed, ["message"] = ex.Message }); }
    }

    private async void ObsPause(ClientSession s, JsonObject b)
    {
        try
        {
            if (RemotePaused) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.RemotePaused }); return; }
            Reply(s, b, WithObs(await ObsLink.RecordPauseAsync(b.GetBool("pause"))));
        }
        catch (Exception ex) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.ActionFailed, ["message"] = ex.Message }); }
    }

    private async void ObsMute(ClientSession s, JsonObject b)
    {
        try
        {
            if (RemotePaused) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.RemotePaused }); return; }
            var input = b.GetString("input", 120);
            var r = string.IsNullOrWhiteSpace(input) ? await ObsLink.MicMuteAsync(b.GetBool("mute")) : await ObsLink.SetInputMuteAsync(input!, b.GetBool("mute"));
            Reply(s, b, WithObs(r));
        }
        catch (Exception ex) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.ActionFailed, ["message"] = ex.Message }); }
    }

    private async void ObsSource(ClientSession s, JsonObject b)
    {
        try
        {
            if (RemotePaused) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.RemotePaused }); return; }
            var r = await ObsLink.SetSourceVisibleAsync(b.GetString("source", 120) ?? "", b.GetBool("visible"), b.GetString("scene", 120));
            Reply(s, b, WithObs(r));
        }
        catch (Exception ex) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.ActionFailed, ["message"] = ex.Message }); }
    }

    private JsonObject WithObs(OpResult r)
    {
        var o = r.ToJson();
        o["obs"] = ObsLink.SnapshotJson();
        return o;
    }

    // ───────────────────────── marketplace ─────────────────────────

    private void PresetApply(ClientSession s, JsonObject b)
    {
        var mode = b.GetString("mode", 12) == "overwrite" ? "overwrite" : "merge";
        Profile? incoming = null;
        string source;
        var code = b.GetString("code", PresetMarket.MaxCodeChars);
        var id = b.GetString("id", 64);
        if (!string.IsNullOrWhiteSpace(code))
        {
            var (p, err) = PresetMarket.Decode(code);
            if (p is null) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.InvalidMessage, ["message"] = err }); return; }
            incoming = p; source = "code";
        }
        else
        {
            var preset = PresetMarket.Get(id);
            if (preset is null) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.TargetNotFound, ["message"] = "프리셋을 찾을 수 없습니다" }); return; }
            incoming = preset.Profile; source = preset.Id;
        }
        var result = PresetMarket.Apply(_active, incoming, mode);
        var draft = result.Profile;
        draft.Revision = _active.Revision;
        // v2.1.1 (GHSA-h4w9-3j3q-g597): a share code from a stranger is an import like any other — a program action it
        // carries is switched off until the user reviews it on the PC, even though the pages and buttons arrive intact.
        var sanitized = ProfileSanitizer.Neutralize(draft, _active);
        var notes = result.Notes.ToList();
        notes.AddRange(sanitized.DisabledActions.Select(x => $"'{x}' is off until you review it on the PC"));
        notes.AddRange(sanitized.DisabledRules.Select(x => $"automation '{x}' is off until you review it on the PC"));
        var applied = Apply(draft, $"market {(mode == "overwrite" ? "덮어쓰기" : "병합")}: {incoming.Name}");
        Audit.Add("profile", applied.ok ? "MARKET_APPLIED" : "MARKET_REJECTED", applied.ok ? "info" : "warning", $"{s.DeviceName}: {source} {mode}");
        Reply(s, b, new JsonObject
        {
            ["ok"] = applied.ok, ["mode"] = mode, ["source"] = source, ["revision"] = applied.revision,
            ["pages"] = draft.Pages.Count, ["pagesAdded"] = result.PagesAdded, ["actionsAdded"] = result.ActionsAdded, ["macrosAdded"] = result.MacrosAdded,
            ["notes"] = new JsonArray(notes.Select(n => (JsonNode)JsonValue.Create(n)!).ToArray()),
            ["issues"] = new JsonArray(applied.issues.Where(i => i.Severity == "error").Take(8).Select(i => (JsonNode)JsonValue.Create(i.Message)!).ToArray()),
        });
    }

    private void PresetShare(ClientSession s, JsonObject b)
    {
        try
        {
            var pageId = b.GetString("pageId", 64);
            var code = PresetMarket.Encode(_active, pageId);
            string? qr = null;
            try { qr = QrDataUrl(code); } catch { }
            Reply(s, b, new JsonObject
            {
                ["ok"] = true, ["code"] = code, ["chars"] = code.Length, ["qr"] = qr,
                ["pages"] = string.IsNullOrWhiteSpace(pageId) ? _active.Pages.Count : 1,
                ["tiles"] = string.IsNullOrWhiteSpace(pageId) ? _active.Pages.Sum(p => p.Tiles.Count) : _active.Pages.FirstOrDefault(p => p.PageId == pageId)?.Tiles.Count ?? 0,
            });
        }
        catch (Exception ex) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.ActionFailed, ["message"] = ex.Message }); }
    }

    private void PresetDecode(ClientSession s, JsonObject b)
    {
        var (p, err) = PresetMarket.Decode(b.GetString("code", PresetMarket.MaxCodeChars));
        if (p is null) { Reply(s, b, new JsonObject { ["ok"] = false, ["code"] = ErrorCodes.InvalidMessage, ["message"] = err }); return; }
        var first = p.Pages.OrderBy(x => x.Order).First();
        Reply(s, b, new JsonObject
        {
            ["ok"] = true, ["name"] = p.Name, ["pages"] = p.Pages.Count, ["tiles"] = p.Pages.Sum(x => x.Tiles.Count),
            ["actions"] = p.Actions.Count, ["macros"] = p.Macros.Count, ["cooldowns"] = p.Cooldowns.Count,
            ["voice"] = p.Voice.Commands.Count, ["theme"] = first.ThemeId,
            ["preview"] = new MarketPreset("code", p.Name, null, null, null, [], "general", "shared", p.Pages.Count,
                p.Pages.Sum(x => x.Tiles.Count), first.Tiles.FirstOrDefault(t => t.Style.Accent is { Length: > 0 })?.Style.Accent ?? "#5b8cff", p).Preview(),
        });
    }

    /// <summary>QR PNG data URL for a share code (QRCoder, already a dependency for pairing).</summary>
    private static string QrDataUrl(string text)
    {
        using var gen = new QRCoder.QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCoder.QRCodeGenerator.ECCLevel.M, forceUtf8: true, utf8BOM: false, QRCoder.QRCodeGenerator.EciMode.Utf8);
        var png = new QRCoder.PngByteQRCode(data).GetGraphic(6);
        return "data:image/png;base64," + Convert.ToBase64String(png);
    }

    // ───────────────────────── standby + laser ─────────────────────────

    private void StandbyStats(ClientSession s, JsonObject b)
    {
        double? Val(string id) => Sensors.Latest(id)?.Value;
        var media = _lastMedia;
        Reply(s, b, new JsonObject
        {
            ["ok"] = true,
            ["cpu"] = Val("cpu.usage.total"), ["ram"] = Val("mem.load"), ["gpuTemp"] = Val("gpu.nv.0.temp"),
            ["netRx"] = Val("net.total.rx"), ["netTx"] = Val("net.total.tx"),
            ["uptimeSec"] = Val("sys.uptime"),
            ["host"] = HostName,
            ["locked"] = Platform.Session.IsLocked,
            ["foreground"] = Platform.Shell.ForegroundWindow() is { Known: true } f ? new JsonObject { ["process"] = f.Process, ["title"] = f.Title } : null,
            ["media"] = media is null ? null : new JsonObject
            {
                ["title"] = media["title"], ["artist"] = media["artist"], ["status"] = media["status"], ["thumbHash"] = media["thumbHash"],
            },
            ["at"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        });
    }

    private void LaserShow(ClientSession s, JsonObject b)
    {
        var r = Platform.Laser.Show(b.GetDouble("x") ?? 0.5, b.GetDouble("y") ?? 0.5,
            (int)(b.GetLong("size") ?? 22), b.GetString("color", 16) ?? "#ff2b3a");
        Reply(s, b, r.ToJson());
    }

    private void LaserMove(ClientSession s, JsonObject b)
    {
        var r = Platform.Laser.Move(b.GetDouble("x") ?? 0.5, b.GetDouble("y") ?? 0.5);
        if (!r.Ok) Reply(s, b, r.ToJson());
    }

    // ───────────────────────── device triggers ─────────────────────────

    /// <summary>
    /// The tablet evaluates its own triggers (they must work with the PC asleep); this records the transition, and when a
    /// rule asks for a PC-side effect that only makes sense here (notify) it runs it too.
    /// </summary>
    private void DeviceReport(ClientSession s, JsonObject b)
    {
        var state = DeviceTriggerEngine.FromJson(b);
        var prev = _deviceRuleFired.TryGetValue("state.battery", out var lastLevel) && _deviceRuleFired.TryGetValue("state.charging", out var lastCharging)
            ? new DeviceState(lastCharging == 1, (int)lastLevel, b.GetBool("screenOn") != false)
            : (DeviceState?)null;
        var at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var transitions = DeviceTriggerEngine.Transitions(prev, state, at);
        var fired = new List<string>();
        foreach (var ev in transitions)
            foreach (var rule in DeviceTriggerEngine.Evaluate(_active.Triggers, ev, _deviceRuleFired))
            {
                fired.Add(rule.Id);
                Audit.Add("deck", "DEVICE_TRIGGER", "info", $"{s.DeviceName}: {rule.Name} ({ev.Kind})");
                if (rule.Action == DeviceActions.CooldownStart && !string.IsNullOrWhiteSpace(rule.CooldownId))
                {
                    var def = EffectiveCooldowns.FirstOrDefault(d => d.Id == rule.CooldownId);
                    if (def is not null) Cooldowns.Start(def, at);
                }
            }
        _deviceRuleFired["state.battery"] = state.Battery;
        _deviceRuleFired["state.charging"] = state.Charging ? 1 : 0;
        Reply(s, b, new JsonObject { ["ok"] = true, ["fired"] = new JsonArray(fired.Select(f => (JsonNode)JsonValue.Create(f)!).ToArray()), ["transitions"] = transitions.Count });
    }
}
