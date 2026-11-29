using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TrayDeck.Core.Model;
using TrayDeck.Core.Protocol;

namespace TrayDeck.Core.Data;

/// <summary>One entry of the built-in deck marketplace.</summary>
public sealed record MarketPreset(
    string Id, string Name, Dictionary<string, string>? Names, string? Description, Dictionary<string, string>? Descriptions,
    List<string> Tags, string Category, string Author, int Pages, int Tiles, string Accent, Profile Profile)
{
    public string NameIn(string? lang) => Names is not null && lang is not null && Names.TryGetValue(lang, out var v) && !string.IsNullOrWhiteSpace(v) ? v : Name;
    public string DescriptionIn(string? lang) => Descriptions is not null && lang is not null && Descriptions.TryGetValue(lang, out var v) && !string.IsNullOrWhiteSpace(v) ? v : Description ?? "";

    /// <summary>A tiny page/tile picture the deck draws without the whole profile (the marketplace cards use it).</summary>
    public JsonObject Preview(Profile? activeThemeSource = null) => new()
    {
        ["columns"] = Profile.Pages.FirstOrDefault()?.Grid.Columns ?? 5,
        ["rows"] = Profile.Pages.FirstOrDefault()?.Grid.Rows ?? 3,
        ["accent"] = Accent,
        ["tiles"] = new JsonArray(Profile.Pages.FirstOrDefault()?.Tiles.Take(24).Select(t => (JsonNode)new JsonObject
        {
            ["r"] = t.Row, ["c"] = t.Col, ["rs"] = t.RowSpan, ["cs"] = t.ColSpan,
            ["label"] = t.Label, ["accent"] = t.Style.Accent, ["icon"] = t.IconRef, ["kind"] = t.Kind,
        }).ToArray() ?? []),
    };
}

/// <summary>
/// v2.1.0 deck marketplace: the official presets embedded in the engine (so the market works with no network and no
/// website), plus a share code that carries a whole deck — or one page — as text/QR between devices.
///
/// Share code format: <c>TRD1.</c> + base64url(deflate-raw(json)) + <c>.</c> + 8 hex characters of SHA-256.
/// The checksum makes a mistyped or truncated code fail loudly instead of importing half a deck.
/// </summary>
public static class PresetMarket
{
    public const string CodePrefix = "TRD1.";
    public const int MaxCodeChars = 96 * 1024;
    public const int MaxDecodedBytes = 256 * 1024;
    public const int MaxSharePages = 24;
    public const int MaxShareTiles = 400;

    private static readonly Lazy<IReadOnlyList<MarketPreset>> _all = new(LoadEmbedded);

    public static IReadOnlyList<MarketPreset> All() => _all.Value;

    public static MarketPreset? Get(string? id) => All().FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.Ordinal));

    /// <summary>Categories the market UI offers, in display order.</summary>
    public static readonly string[] Categories = ["game", "stream", "video", "coding", "present", "study", "music", "home", "general"];

    // ───────────────────────── catalogue ─────────────────────────

    private static IReadOnlyList<MarketPreset> LoadEmbedded()
    {
        var asm = typeof(PresetMarket).Assembly;
        var list = new List<MarketPreset>();
        foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith("preset:", StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal))
        {
            try
            {
                using var s = asm.GetManifestResourceStream(name);
                if (s is null) continue;
                using var r = new StreamReader(s);
                var text = r.ReadToEnd();
                list.AddRange(ParseFile(text));
            }
            catch { /* a broken bundled preset must not take the market down */ }
        }
        // Deduplicate by id (catalog.json repeats the per-category files) keeping the richer entry.
        return list.GroupBy(p => p.Id, StringComparer.Ordinal).Select(g => g.OrderByDescending(p => p.Tiles).ThenByDescending(p => p.Pages).First())
            .OrderBy(p => Array.IndexOf(Categories, p.Category) is var i && i >= 0 ? i : 99).ThenBy(p => p.Name, StringComparer.Ordinal).ToList();
    }

    /// <summary>Parses one bundled file: a bare preset array, <c>{presets:[…]}</c>, or one preset object.</summary>
    public static IEnumerable<MarketPreset> ParseFile(string json)
    {
        JsonNode? root;
        try { root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { MaxDepth = 32 }); }
        catch { yield break; }
        var arr = root switch
        {
            JsonArray a => a,
            JsonObject o when o["presets"] is JsonArray pa => pa,
            JsonObject o when o["profile"] is JsonObject => new JsonArray(o),
            _ => null
        };
        if (arr is null) yield break;
        foreach (var node in arr)
        {
            if (node is not JsonObject o) continue;
            MarketPreset? p = null;
            try { p = Parse(o); } catch { }
            if (p is not null) yield return p;
        }
    }

    private static MarketPreset? Parse(JsonObject o)
    {
        var id = o["id"]?.ToString();
        if (string.IsNullOrWhiteSpace(id)) id = o["profile"]?["profileId"]?.ToString();
        if (string.IsNullOrWhiteSpace(id)) return null;
        var profileNode = o["profile"] as JsonObject;
        if (profileNode is null) return null;
        var profile = Json.Deserialize<Profile>(profileNode);
        if (profile is null || profile.Pages.Count == 0) return null;
        var first = profile.Pages.OrderBy(p => p.Order).First();
        return new MarketPreset(
            id!, o["name"]?.ToString() ?? profile.Name,
            o["names"] is JsonObject n ? n.ToDictionary(k => k.Key, v => v.Value?.ToString() ?? "") : null,
            o["description"]?.ToString(),
            o["descriptions"] is JsonObject d ? d.ToDictionary(k => k.Key, v => v.Value?.ToString() ?? "") : null,
            (o["tags"] as JsonArray)?.Select(x => x?.ToString() ?? "").Where(x => x.Length > 0).Take(12).ToList() ?? [],
            o["category"]?.ToString() ?? "general",
            o["author"]?.ToString() ?? "TRAY",
            profile.Pages.Count, profile.Pages.Sum(p => p.Tiles.Count),
            first.Tiles.FirstOrDefault(t => t.Style.Accent is { Length: > 0 })?.Style.Accent ?? "#5b8cff",
            profile);
    }

    /// <summary>The market list, filtered and searched in the requested UI language.</summary>
    public static IReadOnlyList<MarketPreset> Search(string? category, string? query, string? lang)
    {
        IEnumerable<MarketPreset> q = All();
        if (!string.IsNullOrWhiteSpace(category) && category != "all") q = q.Where(p => p.Category == category);
        var text = (query ?? "").Trim();
        if (text.Length > 0)
            q = q.Where(p =>
                p.NameIn(lang).Contains(text, StringComparison.OrdinalIgnoreCase) ||
                p.DescriptionIn(lang).Contains(text, StringComparison.OrdinalIgnoreCase) ||
                p.Tags.Any(t => t.Contains(text, StringComparison.OrdinalIgnoreCase)));
        return q.ToList();
    }

    public static JsonArray ListJson(string? category, string? query, string? lang)
    {
        var arr = new JsonArray();
        foreach (var p in Search(category, query, lang))
            arr.Add(new JsonObject
            {
                ["id"] = p.Id, ["name"] = p.NameIn(lang), ["description"] = p.DescriptionIn(lang), ["category"] = p.Category,
                ["author"] = p.Author, ["tags"] = new JsonArray(p.Tags.Select(t => (JsonNode)JsonValue.Create(t)!).ToArray()),
                ["pages"] = p.Pages, ["tiles"] = p.Tiles, ["accent"] = p.Accent, ["preview"] = p.Preview(),
            });
        return arr;
    }

    // ───────────────────────── share codes ─────────────────────────

    /// <summary>The profile in a share code is a *deck*, not a PC: no device ids, paths or credentials are ever written.</summary>
    public static string Encode(Profile profile, string? pageId = null)
    {
        var source = profile;
        if (!string.IsNullOrWhiteSpace(pageId))
        {
            var page = profile.Pages.FirstOrDefault(p => p.PageId == pageId);
            if (page is not null) source = new Profile
            {
                SchemaVersion = profile.SchemaVersion, ProfileId = profile.ProfileId, Name = page.Name, HomePageId = page.PageId,
                Pages = [page], Actions = profile.Actions.Where(a => page.Tiles.Any(t => t.Bindings.Values.Any(b => b.ActionId == a.ActionId))).ToList(),
                Macros = profile.Macros.Where(m => page.Tiles.Any(t => t.Bindings.Values.Any(b => profile.Actions.FirstOrDefault(a => a.ActionId == b.ActionId)?.Type == "macro.run"))).ToList(),
                Themes = profile.Themes.Where(t => t.ThemeId == page.ThemeId).ToList(),
                Cooldowns = profile.Cooldowns, Voice = profile.Voice, Standby = profile.Standby, Triggers = profile.Triggers,
            };
        }
        var payload = new JsonObject
        {
            ["v"] = 1,
            ["name"] = source.Name,
            ["at"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            ["app"] = ProtocolInfo.AppVersion,
            ["pages"] = new JsonArray(source.Pages.Take(MaxSharePages).Select(p => (JsonNode)Json.ToObject(p)).ToArray()),
            ["actions"] = new JsonArray(source.Actions.Take(400).Select(a => (JsonNode)Json.ToObject(a)).ToArray()),
            ["macros"] = new JsonArray(source.Macros.Take(100).Select(m => (JsonNode)Json.ToObject(m)).ToArray()),
            ["themes"] = new JsonArray(source.Themes.Take(24).Select(t => (JsonNode)Json.ToObject(t)).ToArray()),
            ["cooldowns"] = new JsonArray(source.Cooldowns.Take(40).Select(c => (JsonNode)Json.ToObject(c)).ToArray()),
            ["voice"] = Json.ToObject(source.Voice),
            ["standby"] = Json.ToObject(source.Standby),
            ["triggers"] = new JsonArray(source.Triggers.Take(20).Select(t => (JsonNode)Json.ToObject(t)).ToArray()),
        };
        var raw = Encoding.UTF8.GetBytes(payload.ToJsonString(Json.Indented));
        using var ms = new MemoryStream();
        using (var z = new DeflateStream(ms, CompressionLevel.SmallestSize, leaveOpen: true)) z.Write(raw);
        var b64 = Base64Url(ms.ToArray());
        var sum = Convert.ToHexString(SHA256.HashData(raw))[..8].ToLowerInvariant();
        return CodePrefix + b64 + "." + sum;
    }

    public static (Profile? profile, string? error) Decode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return (null, "code is empty");
        var text = code.Trim().Replace("\n", "").Replace(" ", "");
        if (text.Length > MaxCodeChars) return (null, "code is too large");
        if (!text.StartsWith(CodePrefix, StringComparison.Ordinal)) return (null, "not a TRAY deck code");
        var body = text[CodePrefix.Length..];
        var dot = body.LastIndexOf('.');
        if (dot <= 0 || dot >= body.Length - 1) return (null, "code is truncated");
        var b64 = body[..dot];
        var sum = body[(dot + 1)..].ToLowerInvariant();
        byte[] zip;
        try { zip = FromBase64Url(b64); } catch { return (null, "code is not valid base64"); }
        if (zip.Length > MaxDecodedBytes) return (null, "code is too large");
        byte[] raw;
        try
        {
            using var input = new MemoryStream(zip);
            using var z = new DeflateStream(input, CompressionMode.Decompress);
            using var outMs = new MemoryStream();
            var buf = new byte[16 * 1024];
            int n;
            while ((n = z.Read(buf, 0, buf.Length)) > 0)
            {
                outMs.Write(buf, 0, n);
                if (outMs.Length > MaxDecodedBytes) return (null, "deck is too large");
            }
            raw = outMs.ToArray();
        }
        catch { return (null, "code is damaged"); }
        var check = Convert.ToHexString(SHA256.HashData(raw))[..8].ToLowerInvariant();
        if (check != sum) return (null, "checksum mismatch");
        JsonObject? o;
        try { o = JsonNode.Parse(raw) as JsonObject; } catch { return (null, "deck json is invalid"); }
        if (o is null) return (null, "deck json is invalid");
        var profile = new Profile
        {
            SchemaVersion = 1,
            ProfileId = "shared-" + Math.Abs(BitConverter.ToInt32(SHA256.HashData(raw), 0) % 100000).ToString("D5"),
            Name = o["name"]?.ToString() is { Length: > 0 } nm ? nm : "공유한 조작대",
            Pages = (o["pages"] as JsonArray)?.OfType<JsonObject>().Take(24).Select(p => Json.Deserialize<Page>(p)).Where(p => p is not null).Cast<Page>().ToList() ?? [],
            Actions = (o["actions"] as JsonArray)?.OfType<JsonObject>().Take(400).Select(a => Json.Deserialize<ActionDef>(a)).Where(a => a is not null).Cast<ActionDef>().ToList() ?? [],
            Macros = (o["macros"] as JsonArray)?.OfType<JsonObject>().Take(100).Select(m => Json.Deserialize<MacroDef>(m)).Where(m => m is not null).Cast<MacroDef>().ToList() ?? [],
            Themes = (o["themes"] as JsonArray)?.OfType<JsonObject>().Take(24).Select(t => Json.Deserialize<ThemeDef>(t)).Where(t => t is not null).Cast<ThemeDef>().ToList() ?? [],
            Cooldowns = (o["cooldowns"] as JsonArray)?.OfType<JsonObject>().Take(40).Select(c => Json.Deserialize<CooldownDef>(c)).Where(c => c is not null).Cast<CooldownDef>().ToList() ?? [],
            Voice = o["voice"] is JsonObject v ? Json.Deserialize<VoiceConfig>(v) ?? new() : new(),
            Standby = o["standby"] is JsonObject sb ? Json.Deserialize<StandbyConfig>(sb) ?? new() : new(),
            Triggers = (o["triggers"] as JsonArray)?.OfType<JsonObject>().Take(20).Select(t => Json.Deserialize<DeviceTriggerRule>(t)).Where(t => t is not null).Cast<DeviceTriggerRule>().ToList() ?? [],
        };
        if (profile.Pages.Count == 0) return (null, "deck has no pages");
        profile.HomePageId = profile.Pages.OrderBy(p => p.Order).First().PageId;
        foreach (var page in profile.Pages)
        {
            page.Grid = GridLayout.SanitizeGrid(page.Grid);
            page.Tiles = page.Tiles.Take(MaxShareTiles).ToList();
            GridLayout.Normalize(page.Grid, page.Tiles);
        }
        return (profile, null);
    }

    private static string Base64Url(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string s)
    {
        var t = s.Replace('-', '+').Replace('_', '/');
        switch (t.Length % 4) { case 2: t += "=="; break; case 3: t += "="; break; }
        return Convert.FromBase64String(t);
    }

    // ───────────────────────── apply: merge or overwrite ─────────────────────────

    /// <summary>Result of applying a deck to the active profile.</summary>
    public sealed record ApplyResult(Profile Profile, int PagesAdded, int ActionsAdded, int MacrosAdded, string Mode, IReadOnlyList<string> Notes);

    /// <summary>
    /// Applies <paramref name="incoming"/> to <paramref name="active"/>.
    ///   overwrite — the deck's pages/actions/macros/themes replace the current ones; settings, voice phrases, cooldowns,
    ///               standby and device triggers stay (they describe this device, not the deck).
    ///   merge     — the deck's pages are appended with fresh ids; actions, macros and themes that collide get new ids and
    ///               every binding/step is remapped, so the current deck keeps working exactly as before.
    /// The active profile object is not mutated (a new instance is returned).
    /// </summary>
    public static ApplyResult Apply(Profile active, Profile incoming, string mode)
    {
        var copy = Json.Deserialize<Profile>(Json.Serialize(active)) ?? new Profile();
        if (mode == "overwrite")
        {
            var pages = Json.Deserialize<List<Page>>(Json.Serialize(incoming.Pages)) ?? [];
            copy.Pages = pages;
            copy.Actions = Json.Deserialize<List<ActionDef>>(Json.Serialize(incoming.Actions)) ?? [];
            copy.Macros = Json.Deserialize<List<MacroDef>>(Json.Serialize(incoming.Macros)) ?? [];
            copy.Themes = Json.Deserialize<List<ThemeDef>>(Json.Serialize(incoming.Themes)) ?? [];
            copy.HomePageId = pages.OrderBy(p => p.Order).FirstOrDefault()?.PageId ?? copy.HomePageId;
            foreach (var page in copy.Pages) GridLayout.Normalize(page.Grid, page.Tiles);
            return new ApplyResult(copy, pages.Count, copy.Actions.Count, copy.Macros.Count, "overwrite", []);
        }

        // ── merge ──
        var notes = new List<string>();
        var themeMap = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var theme in incoming.Themes)
        {
            if (string.IsNullOrWhiteSpace(theme.ThemeId)) continue;
            var id = theme.ThemeId;
            if (copy.Themes.Any(t => t.ThemeId == id)) id = id + "-" + Math.Abs(theme.ThemeId.GetHashCode() % 1000).ToString("D3");
            themeMap[theme.ThemeId] = id;
            var clone = Json.Deserialize<ThemeDef>(Json.Serialize(theme));
            if (clone is null) continue;
            clone.ThemeId = id;
            copy.Themes.Add(clone);
        }

        var actionMap = new Dictionary<string, string>(StringComparer.Ordinal);
        var actionsAdded = 0;
        foreach (var a in incoming.Actions)
        {
            if (string.IsNullOrWhiteSpace(a.ActionId)) continue;
            var id = a.ActionId;
            if (copy.Actions.Any(x => x.ActionId == id))
            {
                id = id.Length > 40 ? id[..40] : id;
                while (copy.Actions.Any(x => x.ActionId == id)) id += "m";
            }
            actionMap[a.ActionId] = id;
            var clone = Json.Deserialize<ActionDef>(Json.Serialize(a));
            if (clone is null) continue;
            clone.ActionId = id;
            copy.Actions.Add(clone);
            actionsAdded++;
        }

        var macroMap = new Dictionary<string, string>(StringComparer.Ordinal);
        var macrosAdded = 0;
        foreach (var m in incoming.Macros)
        {
            if (string.IsNullOrWhiteSpace(m.MacroId)) continue;
            var id = m.MacroId;
            if (copy.Macros.Any(x => x.MacroId == id))
            {
                id = id.Length > 40 ? id[..40] : id;
                while (copy.Macros.Any(x => x.MacroId == id)) id += "m";
            }
            macroMap[m.MacroId] = id;
            var clone = Json.Deserialize<MacroDef>(Json.Serialize(m));
            if (clone is null) continue;
            clone.MacroId = id;
            RemapSteps(clone.Steps, actionMap, macroMap);
            copy.Macros.Add(clone);
            macrosAdded++;
        }

        var pagesAdded = 0;
        foreach (var page in incoming.Pages)
        {
            var clone = Json.Deserialize<Page>(Json.Serialize(page));
            if (clone is null) continue;
            var baseId = clone.PageId;
            var id = baseId;
            while (copy.Pages.Any(p => p.PageId == id)) id += "m";
            clone.PageId = id;
            if (themeMap.TryGetValue(page.ThemeId, out var themeId)) clone.ThemeId = themeId;
            foreach (var tile in clone.Tiles)
            {
                var newBindings = new Dictionary<string, Binding>();
                foreach (var (gesture, b) in tile.Bindings)
                {
                    var target = b.ActionId is not null && actionMap.TryGetValue(b.ActionId, out var mapped) ? mapped : b.ActionId;
                    newBindings[gesture] = new Binding { ActionId = target ?? "" };
                }
                tile.Bindings = newBindings;
            }
            clone.Grid = GridLayout.SanitizeGrid(clone.Grid);
            var norm = GridLayout.Normalize(clone.Grid, clone.Tiles);
            if (!norm.Ok) notes.Add("unplaced:" + string.Join(',', norm.Unplaced));
            copy.Pages.Add(clone);
            pagesAdded++;
        }

        // Device-side feature packs: append what is missing, never duplicate an existing id.
        foreach (var c in incoming.Cooldowns) if (copy.Cooldowns.All(x => x.Id != c.Id)) copy.Cooldowns.Add(Json.Deserialize<CooldownDef>(Json.Serialize(c))!);
        foreach (var t in incoming.Triggers) if (copy.Triggers.All(x => x.Id != t.Id)) copy.Triggers.Add(Json.Deserialize<DeviceTriggerRule>(Json.Serialize(t))!);
        if (incoming.Voice.Commands.Count > 0)
        {
            var have = copy.Voice.Commands.Select(c => VoiceMatcher.Normalize(c.Phrase)).ToHashSet();
            foreach (var cmd in incoming.Voice.Commands.Where(c => !have.Contains(VoiceMatcher.Normalize(c.Phrase))))
                copy.Voice.Commands.Add(Json.Deserialize<VoiceCommand>(Json.Serialize(cmd))!);
        }
        return new ApplyResult(copy, pagesAdded, actionsAdded, macrosAdded, "merge", notes);
    }

    private static void RemapSteps(List<MacroStep> steps, IReadOnlyDictionary<string, string> actions, IReadOnlyDictionary<string, string> macros)
    {
        foreach (var s in steps)
        {
            if (s.ActionId is { Length: > 0 } a && actions.TryGetValue(a, out var na)) s.ActionId = na;
            if (s.MacroId is { Length: > 0 } m && macros.TryGetValue(m, out var nm)) s.MacroId = nm;
            if (s.Then is { Count: > 0 }) RemapSteps(s.Then, actions, macros);
            if (s.Else is { Count: > 0 }) RemapSteps(s.Else, actions, macros);
            if (s.Body is { Count: > 0 }) RemapSteps(s.Body, actions, macros);
        }
    }
}
