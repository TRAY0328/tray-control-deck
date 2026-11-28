using System.Text.Json.Nodes;
using TrayDeck.Core.Network;
using TrayDeck.Core.Protocol;
using TrayDeck.Core.Update;

namespace TrayDeck.Core.Engine;

/// <summary>
/// v1.5.0 cross-device update: when the PC is allowed to download an update for itself it also fetches the matching
/// Android APK (tablet and phone, same edition) so a connected tablet can be updated from the PC over the LAN instead
/// of needing its own internet path. The cache is a plain JSON index plus the files themselves under
/// <c>dataRoot/updates</c>; the deck server only ever serves files that are listed there with a SHA-256.
/// </summary>
public sealed partial class EngineHost
{
    public sealed record CachedPackage(string Id, string Platform, string Edition, string Version, string FileName, string Sha256, long Size, string Path, DateTime AtUtc);

    private JsonObject? _cacheIndex;

    private string CacheIndexPath => Path.Combine(UpdateFolder, "index.json");

    public IReadOnlyList<CachedPackage> CachedPackages()
    {
        try
        {
            if (!File.Exists(CacheIndexPath)) return [];
            var root = JsonNode.Parse(File.ReadAllText(CacheIndexPath));
            if (root?["packages"] is not JsonArray arr) return [];
            var list = new List<CachedPackage>();
            foreach (var n in arr)
            {
                if (n is not JsonObject o) continue;
                var p = new CachedPackage(
                    o["id"]?.ToString() ?? "", o["platform"]?.ToString() ?? "", o["edition"]?.ToString() ?? "ko",
                    o["version"]?.ToString() ?? "", o["fileName"]?.ToString() ?? "", o["sha256"]?.ToString() ?? "",
                    o["size"]?.GetValue<long>() ?? 0, o["path"]?.ToString() ?? "", DateTime.TryParse(o["at"]?.ToString(), out var at) ? at : DateTime.MinValue);
                if (p.FileName.Length > 0 && File.Exists(p.Path)) list.Add(p);
            }
            return list;
        }
        catch (Exception ex) { Log.Info("update", "CACHE_INDEX_FAILED", ex.Message); return []; }
    }

    private void RecordPackage(CachedPackage p)
    {
        var list = CachedPackages().Where(x => !string.Equals(x.FileName, p.FileName, StringComparison.OrdinalIgnoreCase)).ToList();
        list.Add(p);
        var arr = new JsonArray();
        foreach (var x in list)
            arr.Add(new JsonObject
            {
                ["id"] = x.Id, ["platform"] = x.Platform, ["edition"] = x.Edition, ["version"] = x.Version, ["fileName"] = x.FileName,
                ["sha256"] = x.Sha256, ["size"] = x.Size, ["path"] = x.Path, ["at"] = x.AtUtc.ToString("O"),
            });
        _cacheIndex = new JsonObject { ["packages"] = arr };
        try { File.WriteAllText(CacheIndexPath, _cacheIndex.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception ex) { Log.Info("update", "CACHE_INDEX_WRITE_FAILED", ex.Message); }
    }

    /// <summary>The APK a device with this package id and version should install, if the PC already has a newer one.</summary>
    public CachedPackage? OfferFor(string? packageId, string? deviceVersion, string? deviceLanguage)
    {
        if (string.IsNullOrWhiteSpace(packageId)) return null;
        var edition = deviceLanguage is "en" ? "en" : "ko";
        var candidates = CachedPackages()
            .Where(p => string.Equals(p.Platform, "Android", StringComparison.OrdinalIgnoreCase))
            .Where(p => string.Equals(Path.GetFileNameWithoutExtension(p.FileName).Contains("Phone", StringComparison.OrdinalIgnoreCase) ? "com.tray.controldeck.phone" : "com.tray.controldeck", packageId, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var same = candidates.Where(p => string.Equals(p.Edition, edition, StringComparison.OrdinalIgnoreCase)).ToList();
        var pick = (same.Count > 0 ? same : candidates).OrderByDescending(p => p.AtUtc).FirstOrDefault();
        if (pick is null) return null;
        if (deviceVersion is { Length: > 0 } v && !UpdateService.IsNewer(v, pick.Version)) return null;
        return pick;
    }

    public JsonObject? ServedUpdateFile(string fileName)
    {
        var p = CachedPackages().FirstOrDefault(x => string.Equals(x.FileName, fileName, StringComparison.OrdinalIgnoreCase));
        if (p is null) return null;
        return new JsonObject { ["path"] = p.Path, ["sha256"] = p.Sha256, ["size"] = p.Size };
    }

    private void OfferUpdateTo(ClientSession s)
    {
        var p = OfferFor(s.PackageId, s.AppVersion, s.Locale);
        if (p is null) return;
        s.Send(MessageTypes.UpdateOffer, new JsonObject
        {
            ["version"] = p.Version, ["id"] = p.Id, ["fileName"] = p.FileName, ["sha256"] = p.Sha256, ["size"] = p.Size,
            ["updateMode"] = "in_place", ["url"] = "/v1/update/" + Uri.EscapeDataString(p.FileName), ["fromPc"] = true,
        });
    }
}
