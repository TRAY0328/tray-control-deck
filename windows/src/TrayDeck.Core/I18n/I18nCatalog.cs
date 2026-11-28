using System.Collections.Concurrent;
using System.Text.Json.Nodes;

namespace TrayDeck.Core.I18n;

/// <summary>
/// The four language files (i18n/ko.json, en, ja, zh-CN) embedded in the engine assembly, so the browser Studio and the
/// web deck can be served with exactly the catalogue the desktop apps ship — one source of truth, checked by
/// scripts/i18n-check.py in CI. Values are plain strings or {one, other} plural objects, the same shape the JS uses.
/// </summary>
public static class I18nCatalog
{
    public static readonly string[] Languages = ["ko", "en", "ja", "zh-CN"];
    private static readonly ConcurrentDictionary<string, JsonObject> Cache = new();

    public static string Normalize(string? lang)
    {
        var v = (lang ?? "").Trim().ToLowerInvariant();
        if (v.StartsWith("ko")) return "ko";
        if (v.StartsWith("ja")) return "ja";
        if (v.StartsWith("zh")) return "zh-CN";
        if (v.StartsWith("en")) return "en";
        return "en";
    }

    public static JsonObject Load(string lang)
    {
        lang = Normalize(lang);
        return Cache.GetOrAdd(lang, l =>
        {
            var asm = typeof(I18nCatalog).Assembly;
            var name = "i18n:" + l;
            using var s = asm.GetManifestResourceStream(name);
            if (s is null) return new JsonObject();
            using var r = new StreamReader(s);
            try { return JsonNode.Parse(r.ReadToEnd()) as JsonObject ?? new JsonObject(); }
            catch { return new JsonObject(); }
        });
    }

    /// <summary>Looks a key up in the chosen language, falling back to Korean (the source catalogue), then the key.</summary>
    public static string? Get(string lang, string key)
    {
        var table = Load(lang);
        if (table[key] is JsonValue v) return v.ToString();
        if (table[key] is JsonObject o) return (o["other"] ?? o["one"])?.ToString();
        var ko = Load("ko");
        if (ko[key] is JsonValue k) return k.ToString();
        return null;
    }

    public static string Text(string lang) => Load(lang).ToJsonString();
}
