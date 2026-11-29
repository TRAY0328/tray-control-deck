using System.Text;
using System.Text.Json.Nodes;

namespace TrayDeck.Core.Model;

/// <summary>What a sanitising pass changed, so the caller can report it (Studio toast, tablet toast, audit log).</summary>
public sealed record ProfileSanitizeReport(List<string> DisabledActions, List<string> DisabledRules, List<string> DroppedSteps)
{
    public bool Changed => DisabledActions.Count > 0 || DisabledRules.Count > 0 || DroppedSteps.Count > 0;
    public int Count => DisabledActions.Count + DisabledRules.Count + DroppedSteps.Count;
    public JsonArray ToJson(string language = "ko")
    {
        var lines = new List<string>();
        if (language == "en")
        {
            lines.AddRange(DisabledActions.Select(x => $"action '{x}' turned off until reviewed on the PC"));
            lines.AddRange(DisabledRules.Select(x => $"rule '{x}' turned off until reviewed on the PC"));
            lines.AddRange(DroppedSteps.Select(x => $"script step in '{x}' removed"));
        }
        else
        {
            lines.AddRange(DisabledActions.Select(x => $"액션 '{x}' — PC에서 검토 전까지 꺼 둠"));
            lines.AddRange(DisabledRules.Select(x => $"규칙 '{x}' — PC에서 검토 전까지 꺼 둠"));
            lines.AddRange(DroppedSteps.Select(x => $"매크로 '{x}'의 실행 단계 제거"));
        }
        return new JsonArray(lines.Select(x => (JsonNode)JsonValue.Create(x)!).ToArray());
    }
}

/// <summary>
/// v2.1.1 (GHSA-8275-4jj2-3g5q / GHSA-h4w9-3j3q-g597): one place that decides which actions may run and which rules may
/// fire when a profile did not come from this PC's own Studio.
///
/// A deck profile can name a program to launch, a script to run, a URL to open, a webhook to call or a Home Assistant
/// service to trigger. That is the point of the product on the user's own PC, and it is also the whole attack: a paired
/// tablet sending <c>profile.edit</c>, a <c>.traydeck</c> backup, a community preset or a share code from a stranger could
/// otherwise put "start this exe" on a button and run it on the PC.
///
/// The rule here is deliberately blunt:
///   · <b>device edits</b> keep the host-execution actions the PC already approved (matched by type + exact arguments)
///     and switch every new or changed one off until the user reviews it in Studio;
///   · <b>imports</b> (profile package, deck backup, preset, share code, market file) switch every host-execution action
///     off and disable every automatic rule, whatever the file claims about itself;
///   · a switched-off action keeps its place, label and bindings — it simply refuses to run
///     (<see cref="ActionDef.Enabled"/> is what the dispatcher checks) and is marked <see cref="ActionDef.RequiresReview"/>.
/// </summary>
public static class ProfileSanitizer
{
    /// <summary>
    /// Action types that reach outside the deck: they start a program or script, open a file/URL, talk to a network
    /// endpoint with the PC's credentials, or change the power state of the machine.
    /// </summary>
    public static readonly HashSet<string> HostExecutionTypes = new(StringComparer.Ordinal)
    {
        "script.run", "app.launch", "url.open", "file.open", "folder.open", "media.open", "media.playlist",
        "net.http", "net.ws", "net.udp", "net.osc", "smarthome.ha", "process.terminate",
        "pc.shutdown", "pc.restart", "pc.schedule", "pc.sleep", "pc.hibernate", "system.goodnight",
    };

    public static bool IsHostExecution(ActionDef? a) => a is not null && HostExecutionTypes.Contains(a.Type);

    /// <summary>Stable identity of an action: its type and its exact arguments, independent of key order.</summary>
    public static string Fingerprint(ActionDef a) => a.Type + "\u0001" + Canonical(a.Args);

    /// <summary>Stable identity of a rule, including what it would run.</summary>
    public static string RuleFingerprint(RuleDef r)
    {
        var sb = new StringBuilder();
        sb.Append(r.Trigger.Type).Append('\u0001').Append(r.Trigger.ProcessName).Append('\u0001').Append(r.Trigger.SensorId)
          .Append('\u0001').Append(r.Trigger.Time).Append('\u0001').Append(string.Join(",", r.Trigger.Days ?? []))
          .Append('\u0001').Append(r.AllowHighRisk).Append('\u0001');
        foreach (var c in r.Conditions) sb.Append(c.Field).Append(c.Op).Append(c.Value?.ToJsonString()).Append(';');
        sb.Append('\u0001');
        foreach (var a in r.Actions) sb.Append(a.Type).Append(a.PageId).Append(a.ActionId).Append(a.MacroId).Append(a.Message).Append(';');
        return sb.ToString();
    }

    private static string Canonical(JsonNode? node)
    {
        static string Key(JsonObject o)
        {
            var sb = new StringBuilder("{");
            foreach (var (k, v) in o.OrderBy(x => x.Key, StringComparer.Ordinal)) sb.Append(k).Append(':').Append(Canonical(v)).Append(',');
            return sb.Append('}').ToString();
        }
        return node switch
        {
            null => "null",
            JsonObject o => Key(o),
            JsonArray a => "[" + string.Join(",", a.Select(Canonical)) + "]",
            _ => node.ToJsonString(),
        };
    }

    private static HashSet<string> ApprovedActions(Profile? approved) =>
        approved is null ? [] : approved.Actions.Where(a => a.Enabled && IsHostExecution(a)).Select(Fingerprint).ToHashSet(StringComparer.Ordinal);

    private static HashSet<string> ApprovedRules(Profile? approved) =>
        approved is null ? [] : approved.Rules.Where(r => r.Enabled && !r.NeedsReview).Select(RuleFingerprint).ToHashSet(StringComparer.Ordinal);

    private static HashSet<string> ApprovedInlineSteps(Profile? approved)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (approved is null) return set;
        void Walk(IEnumerable<MacroStep>? steps)
        {
            foreach (var s in steps ?? [])
            {
                if (s.Inline is { } inline && inline.Enabled && IsHostExecution(inline)) set.Add(Fingerprint(inline));
                Walk(s.Then); Walk(s.Else); Walk(s.Body);
            }
        }
        foreach (var m in approved.Macros) Walk(m.Steps);
        return set;
    }

    /// <summary>
    /// Switches off whatever the profile may not run. <paramref name="approved"/> is the deck the PC already trusts
    /// (the active profile) for a device edit; pass null for an import, where nothing is trusted yet.
    /// </summary>
    public static ProfileSanitizeReport Neutralize(Profile target, Profile? approved, bool allHostExecution = false)
    {
        var report = new ProfileSanitizeReport([], [], []);
        var okActions = allHostExecution ? [] : ApprovedActions(approved);
        var okRules = allHostExecution ? [] : ApprovedRules(approved);
        var okSteps = allHostExecution ? [] : ApprovedInlineSteps(approved);

        foreach (var a in target.Actions)
        {
            if (!IsHostExecution(a)) continue;
            if (okActions.Contains(Fingerprint(a))) { a.RequiresReview = false; continue; }
            var wasEnabled = a.Enabled;
            a.Enabled = false;
            a.RequiresReview = true;
            a.Confirm = true;
            if (wasEnabled) report.DisabledActions.Add(Label(a)); // report what this pass actually switched off
        }

        foreach (var r in target.Rules)
        {
            var ruleOk = okRules.Contains(RuleFingerprint(r));
            if (ruleOk) continue;
            var wasOn = r.Enabled;
            r.Enabled = false;
            r.NeedsReview = true;
            r.AllowHighRisk = false;
            if (wasOn) report.DisabledRules.Add(string.IsNullOrWhiteSpace(r.Name) ? r.RuleId : r.Name);
        }

        foreach (var m in target.Macros)
        {
            var dropped = 0;
            void Walk(List<MacroStep>? steps)
            {
                if (steps is null) return;
                for (int i = steps.Count - 1; i >= 0; i--)
                {
                    var s = steps[i];
                    if (s.Inline is { } inline && IsHostExecution(inline) && !okSteps.Contains(Fingerprint(inline)))
                    {
                        steps.RemoveAt(i);
                        dropped++;
                        continue;
                    }
                    Walk(s.Then); Walk(s.Else); Walk(s.Body);
                }
            }
            Walk(m.Steps);
            if (dropped > 0) report.DroppedSteps.Add(string.IsNullOrWhiteSpace(m.Name) ? m.MacroId : m.Name);
        }
        return report;
    }

    private static string Label(ActionDef a) => string.IsNullOrWhiteSpace(a.Name) ? a.ActionId : a.Name!;

    /// <summary>Marks every host-execution action off for an imported deck and disables its automation. Convenience wrapper.</summary>
    public static ProfileSanitizeReport SanitizeImport(Profile target) => Neutralize(target, null, allHostExecution: true);
}
