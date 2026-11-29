using System.Globalization;
using System.Text;

namespace TrayDeck.Core.Model;

/// <summary>
/// v2.1.0 voice command catalogue. The tablet recognises speech (Android SpeechRecognizer, or the WebView's
/// SpeechRecognition as a fallback) and sends the recognised text here; the PC matches it against the phrases the
/// user registered and runs the bound tile/macro/action. The phrases live in the profile, so they follow the deck to
/// every tablet and survive a reinstall.
/// </summary>
public sealed class VoiceConfig
{
    public bool Enabled { get; set; }
    /// <summary>push = hold to talk, continuous = listen while the deck is awake.</summary>
    public string Mode { get; set; } = "push";
    /// <summary>BCP-47 tag handed to SpeechRecognizer ("ko-KR", "en-US", "ja-JP", "zh-CN").</summary>
    public string Language { get; set; } = "ko-KR";
    /// <summary>0.5–0.95: how close a phrase must be. Below it the deck asks again instead of running something.</summary>
    public double Threshold { get; set; } = 0.75;
    /// <summary>Play a short tone / vibrate when a command is recognised.</summary>
    public bool Feedback { get; set; } = true;
    public List<VoiceCommand> Commands { get; set; } = [];

    public static readonly string[] Modes = ["push", "continuous"];

    /// <summary>Default starter set the editor offers (phrases are ordinary words the user would say).</summary>
    public static VoiceConfig Default() => new()
    {
        Enabled = true,
        Commands =
        [
            new VoiceCommand { Phrase = "녹화 시작", Aliases = ["record start"], ActionType = "obs.record", ActionArgs = new() { ["mode"] = "start" } },
            new VoiceCommand { Phrase = "녹화 중지", Aliases = ["record stop"], ActionType = "obs.record", ActionArgs = new() { ["mode"] = "stop" } },
            new VoiceCommand { Phrase = "음소거", Aliases = ["mute"], ActionType = "audio.master.mute", ActionArgs = new() { ["mode"] = "toggle" } },
            new VoiceCommand { Phrase = "다음 슬라이드", Aliases = ["next slide"], ActionType = "keyboard.hotkey", ActionArgs = new() { ["keys"] = new System.Text.Json.Nodes.JsonArray("RIGHT") } },
            new VoiceCommand { Phrase = "이전 슬라이드", Aliases = ["previous slide"], ActionType = "keyboard.hotkey", ActionArgs = new() { ["keys"] = new System.Text.Json.Nodes.JsonArray("LEFT") } },
            new VoiceCommand { Phrase = "화면 잠금", Aliases = ["lock pc"], ActionType = "pc.lock", ActionArgs = new() { } },
        ],
    };
}

public sealed class VoiceCommand
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    /// <summary>What the user says, in their own language.</summary>
    public string Phrase { get; set; } = "";
    /// <summary>Other ways to say the same thing ("레이저", "laser pointer").</summary>
    public List<string> Aliases { get; set; } = [];
    /// <summary>One of: a tile id (runs the tile's tap binding), an action id, a deck page id, or a raw action type.</summary>
    public string? TileId { get; set; }
    public string? ActionId { get; set; }
    public string? PageId { get; set; }
    public string? ActionType { get; set; }
    public System.Text.Json.Nodes.JsonObject? ActionArgs { get; set; }
    public bool Enabled { get; set; } = true;

    public IEnumerable<string> AllPhrases()
    {
        if (!string.IsNullOrWhiteSpace(Phrase)) yield return Phrase;
        foreach (var a in Aliases) if (!string.IsNullOrWhiteSpace(a)) yield return a;
    }
}

public sealed record VoiceMatch(VoiceCommand Command, string Phrase, double Score, bool Exact);

/// <summary>
/// Pure matching used by the engine and mirrored by the JS preview so a phrase behaves the same on both sides.
///
/// Recognition is noisy: spaces, punctuation, filler endings ("…해줘", "…해 주세요", "please") and code-switching
/// ("레코드 스타트") all show up. Normalise first, then score exact → containment → token overlap → edit distance.
/// The threshold the user set decides; a weak match returns nothing (the deck asks again instead of guessing).
/// </summary>
public static class VoiceMatcher
{
    private static readonly char[] Filler = [' ', '\t', '\n', '\r', '.', ',', '!', '?', '~', 'ㆍ', '·', '…', '"', '\'', '`', '”', '’', '-', '_', '(', ')', '[', ']'];

    /// <summary>Normalised form: NFKC, lower-case, no spaces/punctuation, Korean/Japanese particles trimmed.</summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var s = text.Normalize(NormalizationForm.FormKC).ToLowerInvariant();
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
        {
            if (char.IsWhiteSpace(c) || Array.IndexOf(Filler, c) >= 0) continue;
            sb.Append(c);
        }
        var v = sb.ToString();
        foreach (var tail in Suffixes)
            if (v.Length > tail.Length + 1 && v.EndsWith(tail, StringComparison.Ordinal)) { v = v[..^tail.Length]; break; }
        return v;
    }

    private static readonly string[] Suffixes = ["해주세요", "해줘요", "해줘", "해라", "해", "시작해", "켜줘", "꺼줘", "please", "juseyo", "haejwo"];

    /// <summary>0..1 similarity between two phrases after normalisation.</summary>
    public static double Score(string? spoken, string? phrase)
    {
        var a = Normalize(spoken);
        var b = Normalize(phrase);
        if (a.Length == 0 || b.Length == 0) return 0;
        if (a == b) return 1.0;
        // Korean recognition often inserts/omits a final particle or a syllable; containment is a strong signal.
        if (a.Contains(b, StringComparison.Ordinal) || b.Contains(a, StringComparison.Ordinal))
        {
            var shorter = Math.Min(a.Length, b.Length);
            var longer = Math.Max(a.Length, b.Length);
            if (longer == 0) return 0;
            // "음소거" inside "음소거해줘" is 1.0-ish, "록" inside "녹화" is not.
            return shorter / (double)longer >= 0.5 ? 0.92 : 0.55;
        }
        var lev = 1.0 - Distance(a, b) / (double)Math.Max(a.Length, b.Length);
        // token-level overlap catches "다음 슬라이드" vs "슬라이드 다음".
        var tokensA = Tokens(spoken);
        var tokensB = Tokens(phrase);
        var overlap = tokensA.Count == 0 || tokensB.Count == 0 ? 0 : tokensA.Intersect(tokensB).Count() / (double)Math.Max(tokensA.Count, tokensB.Count);
        return Math.Round(Math.Max(lev, overlap * 0.95), 4);
    }

    private static List<string> Tokens(string? text) =>
        (text ?? "").Normalize(NormalizationForm.FormKC).ToLowerInvariant()
            .Split([' ', '\t', ',', '.', '!', '?'], StringSplitOptions.RemoveEmptyEntries)
            .Select(Normalize).Where(x => x.Length > 0).ToList();

    /// <summary>Best match at or above the threshold; null when nothing is close enough.</summary>
    public static VoiceMatch? Best(IEnumerable<VoiceCommand> commands, string? spoken, double threshold = 0.75)
    {
        VoiceMatch? best = null;
        foreach (var c in commands)
        {
            if (!c.Enabled) continue;
            foreach (var p in c.AllPhrases())
            {
                var s = Score(spoken, p);
                if (s < threshold) continue;
                if (best is null || s > best.Score) best = new VoiceMatch(c, p, s, Normalize(spoken) == Normalize(p));
            }
        }
        return best;
    }

    /// <summary>All matches ordered by score (the editor's "did you mean" list and the render check use this).</summary>
    public static IReadOnlyList<VoiceMatch> Rank(IEnumerable<VoiceCommand> commands, string? spoken, int max = 3)
    {
        var list = new List<VoiceMatch>();
        foreach (var c in commands)
        {
            if (!c.Enabled) continue;
            foreach (var p in c.AllPhrases())
                list.Add(new VoiceMatch(c, p, Score(spoken, p), Normalize(spoken) == Normalize(p)));
        }
        return list.Where(m => m.Score > 0).OrderByDescending(m => m.Score).ThenBy(m => m.Phrase.Length).Take(max).ToList();
    }

    private static int Distance(string a, string b)
    {
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) prev[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }

    /// <summary>The language pack's culture fallback for SpeechRecognizer when the tag is unusable.</summary>
    public static string SafeLanguage(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return "ko-KR";
        var t = tag.Trim().Replace('_', '-');
        // The four shipped UI languages first (SpeechRecognizer wants a real BCP-47 tag), then any other culture.
        foreach (var known in new[] { "ko-KR", "en-US", "ja-JP", "zh-CN" })
            if (t.StartsWith(known[..2], StringComparison.OrdinalIgnoreCase))
                return known[..2] is "zh" ? (t.StartsWith("zh-TW", StringComparison.OrdinalIgnoreCase) ? "zh-TW" : "zh-CN") : known;
        try
        {
            var c = CultureInfo.GetCultureInfo(t);
            return c.Name.Length == 0 ? "ko-KR" : c.Name;
        }
        catch { return "ko-KR"; }
    }
}
