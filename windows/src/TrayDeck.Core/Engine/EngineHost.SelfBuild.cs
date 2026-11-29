using System.Diagnostics;
using System.Text.Json.Nodes;
using TrayDeck.Core.Protocol;
using TrayDeck.Core.Update;

namespace TrayDeck.Core.Engine;

/// <summary>
/// v2.1.1 "PC self build" wiring: one <see cref="SelfBuildUpdater"/> per engine, its output forwarded to the Studio over
/// the normal event channel, and the APKs it builds cached where the deck server already serves device updates.
/// The engine never swaps its own files — it hands that to the generated script so Windows can release the handles.
/// </summary>
public sealed partial class EngineHost
{
    private SelfBuildUpdater? _selfBuild;
    private readonly object _selfBuildGate = new();

    public SelfBuildUpdater SelfBuild
    {
        get
        {
            if (_selfBuild is { } existing) return existing;
            lock (_selfBuildGate)
            {
                if (_selfBuild is { } raced) return raced;
                var updater = new SelfBuildUpdater(Options.DataRoot, ProtocolInfo.AppVersion);
                updater.Logged += l => Emit("selfbuild.log", l.ToJson());
                updater.StateChanged += _ => Emit("selfbuild.state", updater.StatusJson());
                return _selfBuild = updater;
            }
        }
    }

    /// <summary>Probes .NET, JDK and the Android SDK; runs the probe only once unless asked to refresh.</summary>
    public async Task<JsonObject> SelfBuildProbeAsync(bool force, CancellationToken ct)
    {
        var updater = SelfBuild;
        if (!force && updater.Tools is { } cached)
            return new JsonObject { ["ok"] = true, ["tools"] = cached.ToJson(), ["cached"] = true, ["state"] = updater.StatusJson() };
        var tools = await updater.ProbeAsync(updater.ProjectRoot, ct);
        return new JsonObject { ["ok"] = true, ["tools"] = tools.ToJson(), ["state"] = updater.StatusJson() };
    }

    public async Task<JsonObject> SelfBuildInstallToolsAsync(bool allowElevation, CancellationToken ct)
    {
        var updater = SelfBuild;
        var r = await updater.InstallMissingToolsAsync(updater.ProjectRoot, allowElevation, ct);
        r["state"] = updater.StatusJson();
        return r;
    }

    /// <summary>Downloads the source, builds what the request asks for, and (optionally) arms the restart script.</summary>
    public async Task<JsonObject> SelfBuildRunAsync(SelfBuildRequest request, CancellationToken ct)
    {
        var result = await SelfBuild.RunAsync(request, ManifestUrl, ct);
        var offered = 0;
        if (result["ok"]?.GetValue<bool>() == true && SelfBuild.LastArtifacts.Any(a => a.name.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)))
            offered = PublishBuiltApks().Count;
        result["offeredDevices"] = offered;
        result["state"] = SelfBuild.StatusJson();
        Audit.Add("update", result["ok"]?.GetValue<bool>() == true ? "SELF_BUILD_DONE" : "SELF_BUILD_FAILED",
            result["ok"]?.GetValue<bool>() == true ? "info" : "warning",
            $"{request.Mode}: {result["error"] ?? "ok"}");
        return result;
    }

    /// <summary>Caches the freshly built APKs as device updates and pushes the offer to every connected deck.</summary>
    public List<CachedPackage> PublishBuiltApks()
    {
        var published = new List<CachedPackage>();
        foreach (var (name, path) in SelfBuild.LastArtifacts.Where(a => a.name.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                if (!File.Exists(path)) continue;
                var p = new CachedPackage(
                    "selfbuild-" + (name.Contains("Phone", StringComparison.OrdinalIgnoreCase) ? "phone" : "tablet"),
                    "Android", "auto", ProtocolInfo.AppVersion, name, BundleManager.Sha256File(path), new FileInfo(path).Length, path, DateTime.UtcNow);
                RecordPackage(p);
                published.Add(p);
            }
            catch (Exception ex) { Log.Warn("update", "SELF_BUILD_APK_CACHE_FAILED", ex.Message); }
        }
        if (published.Count == 0) return published;
        foreach (var s in Server.Sessions.Where(x => x.Authenticated)) OfferUpdateTo(s);
        Emit("update.apkReady", new JsonObject
        {
            ["apks"] = new JsonArray(published.Select(p => (JsonNode)new JsonObject { ["fileName"] = p.FileName, ["sha256"] = p.Sha256, ["bytes"] = p.Size }).ToArray()),
            ["devices"] = Server.Sessions.Count(x => x.Authenticated),
        });
        return published;
    }

    /// <summary>
    /// Starts the generated swap script and leaves. The script waits for this process, closes the engine and Studio,
    /// copies the fresh build over the install folder and starts Studio again.
    /// </summary>
    public JsonObject SelfBuildRestart()
    {
        var script = SelfBuild.SwapScript;
        if (script is null || !File.Exists(script)) return new JsonObject { ["ok"] = false, ["error"] = "no restart script was generated" };
        if (!OperatingSystem.IsWindows()) return new JsonObject { ["ok"] = false, ["error"] = "restart runs on Windows only" };
        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe", $"/c start \"\" \"{script}\"")
            {
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
            });
            Audit.Add("update", "SELF_BUILD_RESTART", "info", Path.GetFileName(script));
            Emit("selfbuild.exit", new JsonObject { ["script"] = script });
            // Give the Studio a moment to close itself before this process goes away.
            _ = Task.Run(async () => { await Task.Delay(900).ConfigureAwait(false); Environment.Exit(0); });
            return new JsonObject { ["ok"] = true, ["script"] = script, ["exiting"] = true };
        }
        catch (Exception ex)
        {
            return new JsonObject { ["ok"] = false, ["error"] = ex.Message };
        }
    }
}
