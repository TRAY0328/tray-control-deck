namespace TrayDeck.Core.Model;

/// <summary>One cooldown button (League summoner spell, Valorant ability, a custom "coffee" timer).</summary>
public sealed class CooldownDef
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Name { get; set; } = "";
    public int Seconds { get; set; } = 300;
    /// <summary>Optional per-language names, the same shape the preset catalogue uses.</summary>
    public Dictionary<string, string>? Names { get; set; }
    /// <summary>builtin icon name (flash, teleport, ignite, heal, ult, smoke, …).</summary>
    public string? Icon { get; set; }
    public string? Accent { get; set; }
    /// <summary>Group shown as a sub-header on the cooldown screen (LoL, Valorant, Custom).</summary>
    public string Group { get; set; } = "custom";
    /// <summary>Seconds before the end that the deck pulses/beeps (0 = no early warning).</summary>
    public int WarnSec { get; set; } = 5;
    public bool Sound { get; set; } = true;

    public string NameIn(string? lang) =>
        Names is not null && lang is not null && Names.TryGetValue(lang, out var v) && !string.IsNullOrWhiteSpace(v) ? v : Name;
}

/// <summary>The shipped cooldown sets. Values are the games' current published timings (2026 season).</summary>
public static class CooldownCatalog
{
    public static List<CooldownDef> BuiltIn() =>
    [
        new() { Id = "lol-flash", Name = "점멸", Names = new() { ["en"] = "Flash", ["ja"] = "フラッシュ", ["zh-CN"] = "闪现" }, Seconds = 300, Icon = "flash", Accent = "#ffd166", Group = "lol" },
        new() { Id = "lol-teleport", Name = "순간이동", Names = new() { ["en"] = "Teleport", ["ja"] = "テレポート", ["zh-CN"] = "传送" }, Seconds = 360, Icon = "teleport", Accent = "#5b8cff", Group = "lol" },
        new() { Id = "lol-ignite", Name = "점화", Names = new() { ["en"] = "Ignite", ["ja"] = "イグナイト", ["zh-CN"] = "引燃" }, Seconds = 180, Icon = "ignite", Accent = "#ff7a45", Group = "lol" },
        new() { Id = "lol-heal", Name = "회복", Names = new() { ["en"] = "Heal", ["ja"] = "ヒール", ["zh-CN"] = "治疗" }, Seconds = 240, Icon = "heal", Accent = "#37d58a", Group = "lol" },
        new() { Id = "lol-barrier", Name = "방어막", Names = new() { ["en"] = "Barrier", ["ja"] = "バリア", ["zh-CN"] = "屏障" }, Seconds = 180, Icon = "shield", Accent = "#c8d4ff", Group = "lol" },
        new() { Id = "lol-smite", Name = "강타", Names = new() { ["en"] = "Smite", ["ja"] = "スマイト", ["zh-CN"] = "惩戒" }, Seconds = 15, Icon = "bolt", Accent = "#b26bff", Group = "lol" },
        new() { Id = "val-ult", Name = "발로란트 궁", Names = new() { ["en"] = "Valorant ult", ["ja"] = "ヴァロラント ウルト", ["zh-CN"] = "无畏契约大招" }, Seconds = 420, Icon = "ult", Accent = "#ff5a64", Group = "valorant" },
        new() { Id = "val-smoke", Name = "연막", Names = new() { ["en"] = "Smoke", ["ja"] = "スモーク", ["zh-CN"] = "烟雾" }, Seconds = 30, Icon = "smoke", Accent = "#8fa3bf", Group = "valorant" },
        new() { Id = "fps-grenade", Name = "수류탄", Names = new() { ["en"] = "Grenade", ["ja"] = "グレネード", ["zh-CN"] = "手雷" }, Seconds = 45, Icon = "bomb", Accent = "#f5b23c", Group = "fps" },
    ];
}

/// <summary>One running timer. Times are epoch milliseconds supplied by the caller so the board is testable.</summary>
public sealed record CooldownRun(string Id, long StartedMs, int Seconds)
{
    public long DurationMs => Math.Max(1, Seconds) * 1000L;
    public long EndsMs => StartedMs + DurationMs;
    public long RemainingMs(long nowMs) => Math.Max(0, EndsMs - nowMs);
    public double RemainingSec(long nowMs) => RemainingMs(nowMs) / 1000.0;
    public double Progress(long nowMs) => Math.Clamp(1.0 - RemainingMs(nowMs) / (double)DurationMs, 0, 1);
    public bool Done(long nowMs) => nowMs >= EndsMs;
}

/// <summary>
/// The engine-side cooldown board: one authoritative clock per session, so every tablet and the Studio show the same
/// seconds. Purely in memory — a cooldown is a live game aid, not state worth keeping after a restart.
/// </summary>
public sealed class CooldownBoard
{
    private readonly Dictionary<string, CooldownRun> _runs = new(StringComparer.Ordinal);
    private readonly HashSet<string> _warned = new(StringComparer.Ordinal);
    private readonly object _lock = new();

    public IReadOnlyList<CooldownRun> Runs { get { lock (_lock) return _runs.Values.OrderBy(r => r.EndsMs).ToList(); } }
    public int Count { get { lock (_lock) return _runs.Count; } }

    /// <summary>Starts (or restarts) a cooldown. Duration comes from the definition, clamped to 1 s … 2 h.</summary>
    public CooldownRun Start(CooldownDef def, long nowMs)
    {
        var run = new CooldownRun(def.Id, nowMs, Math.Clamp(def.Seconds, 1, 7200));
        lock (_lock) { _runs[def.Id] = run; _warned.Remove(def.Id); }
        return run;
    }

    public bool Stop(string id) { lock (_lock) { _warned.Remove(id); return _runs.Remove(id); } }
    public void Clear() { lock (_lock) { _runs.Clear(); _warned.Clear(); } }

    public double? RemainingSec(string id, long nowMs) { lock (_lock) return _runs.TryGetValue(id, out var r) ? r.RemainingSec(nowMs) : null; }

    /// <summary>Drops finished runs and returns the ids that just completed (the caller turns them into alerts).</summary>
    public IReadOnlyList<string> CollectCompleted(long nowMs)
    {
        List<string> done = [];
        lock (_lock)
        {
            foreach (var (id, run) in _runs.ToList())
            {
                if (!run.Done(nowMs)) continue;
                _runs.Remove(id);
                _warned.Remove(id);
                done.Add(id);
            }
        }
        return done;
    }

    /// <summary>Ids that entered the warning window since the last call (pulse / beep once per run).</summary>
    public IReadOnlyList<string> CollectWarnings(IReadOnlyDictionary<string, CooldownDef> defs, long nowMs)
    {
        List<string> warn = [];
        lock (_lock)
        {
            foreach (var (id, run) in _runs.ToList())
            {
                if (!defs.TryGetValue(id, out var def) || def.WarnSec <= 0) continue;
                if (run.RemainingMs(nowMs) > def.WarnSec * 1000L) continue;
                if (!_warned.Add(id)) continue;
                warn.Add(id);
            }
        }
        return warn;
    }

    public long StartedMs(string id) { lock (_lock) return _runs.TryGetValue(id, out var r) ? r.StartedMs : 0; }
}
