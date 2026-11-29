using System.Text.Json.Nodes;

namespace TrayDeck.Core.Model;

/// <summary>
/// v2.1.0 standby mode: the tablet becomes a desk clock — flip/modern clock, Pomodoro, quick media, CPU/RAM gauges —
/// with a micro pixel shift so an OLED panel does not burn in.
/// </summary>
public sealed class StandbyConfig
{
    public bool Enabled { get; set; } = true;
    /// <summary>flip | modern | minimal</summary>
    public string ClockStyle { get; set; } = "flip";
    public bool ShowSeconds { get; set; } = true;
    public bool ShowDate { get; set; } = true;
    public bool ShowWeather { get; set; } = true;
    public bool ShowMedia { get; set; } = true;
    /// <summary>PC CPU/RAM mini gauges (the deck reads the same telemetry the dashboard tile uses).</summary>
    public bool ShowGauge { get; set; } = true;
    public int PomodoroFocusSec { get; set; } = 1500;
    public int PomodoroBreakSec { get; set; } = 300;
    public int PomodoroRounds { get; set; } = 4;
    /// <summary>Move the whole layout by a few pixels every minute (0 = off, 1–8 px).</summary>
    public int PixelShift { get; set; } = 3;
    /// <summary>0.15–0.7 dim overlay; the OLED mode uses the darkest.</summary>
    public double Dim { get; set; } = 0.25;
    /// <summary>Enter standby by itself when the charger is connected (also available as a trigger rule).</summary>
    public bool AutoOnCharge { get; set; }
    /// <summary>Leave standby when the charger is removed.</summary>
    public bool ExitOnUnplug { get; set; }

    public static readonly string[] Styles = ["flip", "modern", "minimal"];
}

/// <summary>
/// A rule that reacts to the device's own power state (charger in/out, battery level, screen on/off). It runs on the
/// tablet, so it works while the PC is asleep; the PC-side rule engine keeps handling PC events.
/// </summary>
public sealed class DeviceTriggerRule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;
    /// <summary>charge.connected | charge.disconnected | battery.below | battery.above | screen.on | screen.off</summary>
    public string Event { get; set; } = DeviceEvents.ChargeConnected;
    /// <summary>Used by battery.below / battery.above (percent 1–100).</summary>
    public int Threshold { get; set; } = 20;
    /// <summary>standby.enter | standby.exit | page.open | lowpower.on | lowpower.off | cooldown.start | voice.toggle | macro.run</summary>
    public string Action { get; set; } = DeviceActions.StandbyEnter;
    public string? PageId { get; set; }
    public string? CooldownId { get; set; }
    public string? MacroId { get; set; }
    /// <summary>Ignore repeats within this window (a charger is sometimes reported twice).</summary>
    public int DebounceSec { get; set; } = 20;
}

public static class DeviceEvents
{
    public const string ChargeConnected = "charge.connected", ChargeDisconnected = "charge.disconnected",
        BatteryBelow = "battery.below", BatteryAbove = "battery.above", ScreenOn = "screen.on", ScreenOff = "screen.off";

    public static readonly string[] All = [ChargeConnected, ChargeDisconnected, BatteryBelow, BatteryAbove, ScreenOn, ScreenOff];
}

public static class DeviceActions
{
    public const string StandbyEnter = "standby.enter", StandbyExit = "standby.exit", PageOpen = "page.open",
        LowPowerOn = "lowpower.on", LowPowerOff = "lowpower.off", CooldownStart = "cooldown.start",
        VoiceToggle = "voice.toggle", MacroRun = "macro.run";

    public static readonly string[] All = [StandbyEnter, StandbyExit, PageOpen, LowPowerOn, LowPowerOff, CooldownStart, VoiceToggle, MacroRun];
}

/// <summary>What the tablet reported about itself, the input every device trigger is evaluated against.</summary>
public sealed record DeviceState(bool Charging, int Battery, bool ScreenOn)
{
    public static readonly DeviceState Unknown = new(false, -1, true);
}

public sealed record DeviceEvent(string Kind, bool Charging, int Battery, bool ScreenOn, long AtMs);

/// <summary>
/// Pure evaluation of the device triggers. The tablet (JS) uses the same rules; the engine replays them for the audit
/// log and so a Studio export behaves identically. A rule fires only on the transition that matches it, once per
/// debounce window — plugging a charger should not re-open standby every time Android repeats the broadcast.
/// </summary>
public static class DeviceTriggerEngine
{
    /// <summary>Fires the rules that this state change activates. <paramref name="lastFired"/> is updated for debouncing.</summary>
    public static IReadOnlyList<DeviceTriggerRule> Evaluate(IEnumerable<DeviceTriggerRule> rules, DeviceEvent ev, IDictionary<string, long> lastFired)
    {
        var hits = new List<DeviceTriggerRule>();
        foreach (var r in rules)
        {
            if (!r.Enabled || r.Event != ev.Kind) continue;
            if (r.Event == DeviceEvents.BatteryBelow && (ev.Battery < 0 || ev.Battery > r.Threshold)) continue;
            if (r.Event == DeviceEvents.BatteryAbove && (ev.Battery < 0 || ev.Battery < r.Threshold)) continue;
            if (lastFired.TryGetValue(r.Id, out var at) && ev.AtMs - at < Math.Max(0, r.DebounceSec) * 1000L) continue;
            lastFired[r.Id] = ev.AtMs;
            hits.Add(r);
        }
        return hits;
    }

    /// <summary>Turns a raw power snapshot into the transitions worth evaluating (the first snapshot only seeds state).</summary>
    public static IReadOnlyList<DeviceEvent> Transitions(DeviceState? previous, DeviceState now, long atMs)
    {
        if (previous is null) return [];
        var ev = new List<DeviceEvent>(3);
        if (now.Charging != previous.Charging)
            ev.Add(new DeviceEvent(now.Charging ? DeviceEvents.ChargeConnected : DeviceEvents.ChargeDisconnected, now.Charging, now.Battery, now.ScreenOn, atMs));
        if (now.Battery >= 0 && previous.Battery >= 0 && now.Battery != previous.Battery)
        {
            // A level change only matters as "crossed the threshold": report both kinds and let Evaluate filter.
            ev.Add(new DeviceEvent(DeviceEvents.BatteryBelow, now.Charging, now.Battery, now.ScreenOn, atMs));
            ev.Add(new DeviceEvent(DeviceEvents.BatteryAbove, now.Charging, now.Battery, now.ScreenOn, atMs));
        }
        if (now.ScreenOn != previous.ScreenOn)
            ev.Add(new DeviceEvent(now.ScreenOn ? DeviceEvents.ScreenOn : DeviceEvents.ScreenOff, now.Charging, now.Battery, now.ScreenOn, atMs));
        return ev;
    }

    /// <summary>The JSON shape the tablet sends in device.state / the bridge hands to the rule engine.</summary>
    public static JsonObject ToJson(DeviceState s) => new() { ["charging"] = s.Charging, ["battery"] = s.Battery, ["screenOn"] = s.ScreenOn };

    public static DeviceState FromJson(JsonObject? o)
    {
        if (o is null) return DeviceState.Unknown;
        var battery = -1;
        if (o["battery"] is JsonValue v && v.GetValueKind() == System.Text.Json.JsonValueKind.Number)
        {
            if (v.TryGetValue<double>(out var d)) battery = (int)Math.Round(d);
            else if (v.TryGetValue<int>(out var i)) battery = i;
        }
        return new DeviceState(o["charging"]?.GetValue<bool>() == true, battery, o["screenOn"]?.GetValue<bool>() != false);
    }
}
