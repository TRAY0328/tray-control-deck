using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace TrayDeck.Core.Update;

/// <summary>Whether one external build tool is usable on this PC, and which copy was found.</summary>
public sealed record ToolStatus(bool Present, string? Path, string? Version, string Detail)
{
    public static ToolStatus Missing(string detail) => new(false, null, null, detail);
    public static ToolStatus Found(string path, string? version, string detail) => new(true, path, version, detail);

    public JsonObject ToJson() => new()
    {
        ["present"] = Present, ["path"] = Path, ["version"] = Version, ["detail"] = Detail,
    };
}

/// <summary>Everything the PC needs before it can compile its own source: .NET SDK, JDK, Android SDK and gradlew.</summary>
public sealed record BuildTools(ToolStatus Dotnet, ToolStatus Java, ToolStatus AndroidSdk, bool GradleWrapper, string? AndroidSdkRoot)
{
    /// <summary>The Windows app (Studio + Engine + Sensor helper) needs only the .NET SDK.</summary>
    public bool CanBuildWindows => Dotnet.Present;

    /// <summary>The APK needs a JDK, the Android SDK (platform + build tools) and the gradle wrapper in the source.</summary>
    public bool CanBuildAndroid => Java.Present && AndroidSdk.Present && GradleWrapper;

    public IReadOnlyList<string> Missing => new[]
    {
        Dotnet.Present ? null : "dotnet",
        Java.Present ? null : "java",
        AndroidSdk.Present ? null : "android-sdk",
        GradleWrapper ? null : "gradlew",
    }.Where(x => x is not null).Select(x => x!).ToList();

    public JsonObject ToJson() => new()
    {
        ["dotnet"] = Dotnet.ToJson(), ["java"] = Java.ToJson(), ["androidSdk"] = AndroidSdk.ToJson(),
        ["gradleWrapper"] = GradleWrapper, ["androidSdkRoot"] = AndroidSdkRoot,
        ["canBuildWindows"] = CanBuildWindows, ["canBuildAndroid"] = CanBuildAndroid,
        ["missing"] = new JsonArray(Missing.Select(x => (JsonNode)x!).ToArray()),
    };
}

/// <summary>One line of build output. The UI translates <see cref="Code"/>; <see cref="Message"/> is the raw detail.</summary>
public sealed record SelfBuildLog(string Level, string Code, string Message, JsonObject? Data = null)
{
    public JsonObject ToJson() => new()
    {
        ["level"] = Level, ["code"] = Code, ["message"] = Message,
        ["data"] = Data?.DeepClone(), ["at"] = DateTime.UtcNow.ToString("O"),
    };
}

/// <summary>Result of one external command, with everything it printed.</summary>
public sealed record ProcessOutcome(int ExitCode, string StdOut, string StdErr)
{
    public bool Ok => ExitCode == 0;
    public string All => (StdOut + "\n" + StdErr).Trim();
}

/// <summary>Runs one external program. Injected so the build logic can be tested without executing anything.</summary>
public delegate Task<ProcessOutcome> ProcessRunner(string file, string[] args, string? workingDir, Action<string>? onLine, CancellationToken ct,
    IReadOnlyDictionary<string, string?>? env = null);

public sealed record SelfBuildRequest(string Mode = "all", bool Restart = true, string? SourceUrl = null, string? InstallDir = null)
{
    /// <summary>Use a source ZIP that is already on disk instead of downloading one (lets a user build from a chosen file).</summary>
    public string? SourceZipPath { get; init; }
}

/// <summary>
/// v2.1.1 "PC self build": the Windows app downloads its own source ZIP, compiles it here with the local .NET SDK and
/// (optionally) builds the Android APKs with gradle, then swaps the running files through a small script in %TEMP% and
/// restarts itself.
///
/// Why a separate script: Windows cannot overwrite the executables the running process has mapped. The app writes a
/// .cmd that waits for this process to exit, closes the engine, copies the fresh build over the install folder and
/// starts Studio again — so the user presses one button and ends up in the new build.
///
/// Nothing here installs a tool silently: <see cref="ProbeAsync"/> only reports what is missing, and
/// <see cref="InstallMissingToolsAsync"/> runs the exact winget / sdkmanager commands and streams their output.
/// </summary>
public sealed class SelfBuildUpdater
{
    public const string DefaultSourceUrl = "https://github.com/traydev0328/tray-control-deck/archive/refs/heads/main.zip";
    public const string SourceFileName = "tray-control-deck-source.zip";
    public const string CommandLineToolsUrl = "https://dl.google.com/android/repository/commandlinetools-win-13114758_latest.zip";
    public const long MaxSourceBytes = 256L * 1024 * 1024;
    public const long MaxExtractedBytes = 2L * 1024 * 1024 * 1024;
    public const int MaxEntries = 40_000;
    public const long MaxSingleEntryBytes = 128L * 1024 * 1024;

    /// <summary>winget ids tried in order when no .NET SDK is installed. The project targets net10.0, so 10 is tried first.</summary>
    public static readonly string[] DotnetWingetIds = ["Microsoft.DotNet.SDK.10", "Microsoft.DotNet.SDK.9"];
    public const string JdkWingetId = "EclipseAdoptium.Temurin.17.JDK";
    public static readonly string[] AndroidSdkPackages = ["platform-tools", "platforms;android-35", "build-tools;35.0.0"];

    private readonly HttpClient _http;
    private readonly ProcessRunner _run;
    private readonly object _gate = new();
    private CancellationTokenSource? _cts;

    public SelfBuildUpdater(string dataRoot, string nativeVersion, HttpClient? http = null, ProcessRunner? runner = null,
        string? localAppData = null, Func<string, string?>? env = null)
    {
        DataRoot = dataRoot;
        NativeVersion = nativeVersion;
        _http = http ?? CreateDefaultHttp(nativeVersion);
        _run = runner ?? RunProcessAsync;
        LocalAppData = localAppData ?? Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "";
        Env = env ?? Environment.GetEnvironmentVariable;
    }

    public string DataRoot { get; }
    public string NativeVersion { get; }
    public string LocalAppData { get; }
    public Func<string, string?> Env { get; }

    public string DownloadsDir => Path.Combine(DataRoot, "downloads");
    public string WorkDir => Path.Combine(DataRoot, "selfbuild");
    public string StageDir => Path.Combine(WorkDir, "stage");
    public string ExtractDir => Path.Combine(WorkDir, "src");
    public string ApkDir => Path.Combine(DataRoot, "updates");

    /// <summary>Raised for every line worth showing in the Studio card.</summary>
    public event Action<SelfBuildLog>? Logged;

    /// <summary>Raised when the stage/percent changes so the card can repaint without polling.</summary>
    public event Action<string>? StateChanged;

    // ───────────────────────── state ─────────────────────────

    public string Stage { get; private set; } = "idle";
    public int Percent { get; private set; }
    public string? Error { get; private set; }
    public DateTime? StartedAtUtc { get; private set; }
    public DateTime? FinishedAtUtc { get; private set; }
    public string? SourceZip { get; private set; }
    public string? ProjectRoot { get; private set; }
    public string? SwapScript { get; private set; }
    public bool RestartPending { get; private set; }
    public BuildTools? Tools { get; private set; }
    public JsonObject? LastResult { get; private set; }
    public bool Running => _cts is not null;

    public JsonObject StatusJson()
    {
        var files = new JsonArray();
        foreach (var (name, path) in LastArtifacts)
            files.Add(new JsonObject { ["name"] = name, ["path"] = path, ["bytes"] = SafeLength(path) });
        return new JsonObject
        {
            ["stage"] = Stage, ["percent"] = Percent, ["error"] = Error,
            ["running"] = Running, ["startedAt"] = StartedAtUtc?.ToString("O"), ["finishedAt"] = FinishedAtUtc?.ToString("O"),
            ["nativeVersion"] = NativeVersion, ["sourceUrl"] = DefaultSourceUrl, ["sourceZip"] = SourceZip,
            ["projectRoot"] = ProjectRoot, ["swapScript"] = SwapScript, ["restartPending"] = RestartPending,
            ["stageDir"] = StageDir, ["artifacts"] = files, ["tools"] = Tools?.ToJson(),
            ["last"] = LastResult?.DeepClone(),
        };
    }

    public List<(string name, string path)> LastArtifacts { get; } = [];

    private static long SafeLength(string path) { try { return File.Exists(path) ? new FileInfo(path).Length : 0; } catch { return 0; } }

    private static HttpClient CreateDefaultHttp(string nativeVersion)
    {
        var c = new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(10) }) { Timeout = TimeSpan.FromMinutes(15) };
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "TRAY-Control-Deck/" + nativeVersion + " (self-build)");
        return c;
    }

    private void SetStage(string stage, int percent, string? error = null)
    {
        lock (_gate) { Stage = stage; Percent = percent; Error = error; }
        StateChanged?.Invoke(stage);
    }

    private void Log(string level, string code, string message, JsonObject? data = null) =>
        Logged?.Invoke(new SelfBuildLog(level, code, message, data));

    // ───────────────────────── source download ─────────────────────────

    /// <summary>
    /// Streams the source ZIP into <c>downloads/</c>, hashing while it writes. The write handle is closed before the
    /// .part file is renamed — the same rule that caused the v2.0.0 OTA failure and the reason it is spelled out here.
    /// </summary>
    public async Task<(string? path, string? error)> DownloadSourceAsync(string? url, string? expectSha256, IProgress<int>? progress, CancellationToken ct)
    {
        var target = string.IsNullOrWhiteSpace(url) ? DefaultSourceUrl : url.Trim();
        if (!target.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return (null, "source URL must be https");
        Directory.CreateDirectory(DownloadsDir);
        var final = Path.Combine(DownloadsDir, SourceFileName);
        var part = final + ".part";
        try
        {
            using var resp = await _http.GetAsync(target, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return (null, $"HTTP {(int)resp.StatusCode}");
            var total = resp.Content.Headers.ContentLength ?? 0;
            if (total > MaxSourceBytes) return (null, "source archive is larger than the limit");
            await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            long done = 0;
            string hash;
            {
                await using var dst = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buf = new byte[81920];
                while (true)
                {
                    var n = await src.ReadAsync(buf, ct).ConfigureAwait(false);
                    if (n <= 0) break;
                    done += n;
                    if (done > MaxSourceBytes) return (null, "source archive is larger than the limit");
                    sha.AppendData(buf, 0, n);
                    await dst.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
                    if (total > 0) progress?.Report((int)Math.Clamp(done * 100 / total, 0, 100));
                }
                await dst.FlushAsync(ct).ConfigureAwait(false);
                hash = Convert.ToHexStringLower(sha.GetHashAndReset());
            }
            if (!string.IsNullOrWhiteSpace(expectSha256) && !string.Equals(hash, expectSha256, StringComparison.OrdinalIgnoreCase))
            {
                TryDelete(part);
                return (null, $"SHA-256 mismatch (got {hash[..12]}…, expected {expectSha256[..12]}…)");
            }
            BundleManager.MoveFileWithRetry(part, final);
            SourceZip = final;
            progress?.Report(100);
            return (final, null);
        }
        catch (OperationCanceledException) { TryDelete(part); return (null, "cancelled"); }
        catch (Exception ex) { TryDelete(part); return (null, ex.Message); }
    }

    /// <summary>The source archive the published manifest points at, or the default branch archive when it names none.</summary>
    public static string PickSourceUrl(string? manifestJson)
    {
        if (string.IsNullOrWhiteSpace(manifestJson)) return DefaultSourceUrl;
        try
        {
            if (JsonNode.Parse(manifestJson) is not JsonObject root) return DefaultSourceUrl;
            foreach (var node in new[] { root["sourceArchiveUrl"], root["source"]?["archiveUrl"] })
                if (node?.ToString() is { Length: > 8 } s && s.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return s;
            if (root["releases"] is JsonArray arr)
                foreach (var r in arr.OfType<JsonObject>())
                    if (r["sourceArchiveUrl"]?.ToString() is { Length: > 8 } s2 && s2.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return s2;
            return DefaultSourceUrl;
        }
        catch { return DefaultSourceUrl; }
    }

    /// <summary>Reads the public manifest for a source URL (never fails the build: the default archive is always used).</summary>
    public async Task<string> ResolveSourceUrlAsync(string manifestUrl, CancellationToken ct)
    {
        try
        {
            using var r = await _http.GetAsync(manifestUrl, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
            if (!r.IsSuccessStatusCode) return DefaultSourceUrl;
            var text = await r.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (text.Length is 0 or > 512 * 1024) return DefaultSourceUrl;
            return PickSourceUrl(text);
        }
        catch { return DefaultSourceUrl; }
    }

    // ───────────────────────── safe extraction ─────────────────────────

    /// <summary>Rejects absolute paths, drive letters, <c>..</c> segments and characters Windows cannot store.</summary>
    public static bool IsSafeEntry(string? name, out string normalized)
    {
        normalized = "";
        if (string.IsNullOrWhiteSpace(name)) return false;
        var p = name.Replace('\\', '/').Trim();
        if (p.Length > 240 || p.Contains('\0')) return false;
        if (p.StartsWith('/') || p.Contains(':')) return false;
        var parts = p.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;
        foreach (var part in parts)
        {
            if (part is "." or "..") return false;
            if (part.EndsWith(' ') || part.EndsWith('.')) return false;
            if (part.IndexOfAny(['<', '>', '"', '|', '?', '*']) >= 0) return false;
        }
        normalized = string.Join('/', parts);
        return true;
    }

    /// <summary>True for a zip entry that stores a symbolic link (the archive must not be able to write outside the folder).</summary>
    public static bool IsSymlink(ZipArchiveEntry entry)
    {
        var mode = (entry.ExternalAttributes >> 16) & 0xF000;
        return mode == 0xA000;
    }

    /// <summary>
    /// Extracts a ZIP under <paramref name="destDir"/>, refusing anything that could escape it. Limits are checked
    /// before a single byte is written (entry count, per-file size, total expanded size).
    /// </summary>
    public static (bool ok, int files, long bytes, string? error) ExtractSafe(string zipPath, string destDir)
    {
        try
        {
            if (!File.Exists(zipPath)) return (false, 0, 0, "zip not found");
            if (new FileInfo(zipPath).Length > MaxSourceBytes) return (false, 0, 0, "zip is larger than the limit");
            Directory.CreateDirectory(destDir);
            var root = Path.GetFullPath(destDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var files = 0;
            long bytes = 0;
            using var zip = ZipFile.OpenRead(zipPath);
            if (zip.Entries.Count > MaxEntries) return (false, 0, 0, "too many files in the archive");
            foreach (var entry in zip.Entries)
            {
                if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\')) continue;
                if (!IsSafeEntry(entry.FullName, out var rel)) return (false, files, bytes, "unsafe path in the archive: " + entry.FullName);
                if (IsSymlink(entry)) return (false, files, bytes, "symbolic link in the archive: " + entry.FullName);
                if (entry.Length > MaxSingleEntryBytes) return (false, files, bytes, "file too large: " + rel);
                bytes += entry.Length;
                if (bytes > MaxExtractedBytes) return (false, files, bytes, "archive expands past the limit");
                var target = Path.GetFullPath(Path.Combine(destDir, rel.Replace('/', Path.DirectorySeparatorChar)));
                if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return (false, files, bytes, "path escapes the folder: " + rel);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using (var input = entry.Open())
                using (var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
                    input.CopyTo(output);
                files++;
            }
            return (true, files, bytes, null);
        }
        catch (Exception ex) { return (false, 0, 0, ex.Message); }
    }

    /// <summary>GitHub archives wrap everything in one folder (<c>tray-control-deck-main/</c>); unwrap to the repo root.</summary>
    public static string? FindProjectRoot(string extractedDir, Func<string, bool>? fileExists = null)
    {
        fileExists ??= File.Exists;
        bool LooksLikeRoot(string dir) => fileExists(Path.Combine(dir, "windows", "TrayControlDeck.sln"))
            || (fileExists(Path.Combine(dir, "windows", "TrayDeck.sln")) && Directory.Exists(Path.Combine(dir, "android")));
        if (!Directory.Exists(extractedDir)) return null;
        if (LooksLikeRoot(extractedDir)) return extractedDir;
        var dirs = Directory.GetDirectories(extractedDir);
        if (dirs.Length == 1 && LooksLikeRoot(dirs[0])) return dirs[0];
        var hit = dirs.FirstOrDefault(LooksLikeRoot);
        return hit;
    }

    // ───────────────────────── tool detection ─────────────────────────

    public static ToolStatus ParseDotnetSdks(string? stdout, string? stderr, string? executablePath)
    {
        var text = (stdout ?? "").Trim();
        if (text.Length == 0) return ToolStatus.Missing((stderr ?? "").Trim());
        var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        var version = lines.Count == 0 ? null : lines[0].Split(' ')[0];
        return ToolStatus.Found(executablePath ?? "dotnet", version, text);
    }

    public static ToolStatus ParseJavaVersion(string? stdout, string? stderr, string? executablePath)
    {
        // `java -version` writes the banner to stderr on every JDK.
        var text = ((stdout ?? "") + "\n" + (stderr ?? "")).Trim();
        var m = System.Text.RegularExpressions.Regex.Match(text, "(?:version|openjdk)\\s+\"?([0-9][0-9._]*)");
        if (!m.Success) return ToolStatus.Missing(text);
        return ToolStatus.Found(executablePath ?? "java", m.Groups[1].Value, text.Split('\n')[0].Trim());
    }

    /// <summary>ANDROID_HOME / ANDROID_SDK_ROOT / %LOCALAPPDATA%\Android\Sdk, in that order, when it holds an SDK.</summary>
    public static string? PickAndroidSdk(string? androidHome, string? androidSdkRoot, string? localAppData, Func<string, bool>? dirExists = null)
    {
        dirExists ??= Directory.Exists;
        var candidates = new[] { androidHome, androidSdkRoot, string.IsNullOrWhiteSpace(localAppData) ? null : Path.Combine(localAppData, "Android", "Sdk") };
        foreach (var c in candidates)
        {
            if (string.IsNullOrWhiteSpace(c)) continue;
            var sdk = c.Trim().TrimEnd('"');
            if (!dirExists(sdk)) continue;
            if (dirExists(Path.Combine(sdk, "platform-tools")) || dirExists(Path.Combine(sdk, "platforms")) || dirExists(Path.Combine(sdk, "cmdline-tools"))) return sdk;
        }
        return null;
    }

    public static bool HasGradleWrapper(string projectRoot) =>
        File.Exists(Path.Combine(projectRoot, "android", "gradlew.bat")) || File.Exists(Path.Combine(projectRoot, "android", "gradlew"));

    /// <summary>Runs the three probes. Never throws: a missing tool is a reportable state, not a failure.</summary>
    public async Task<BuildTools> ProbeAsync(string? projectRoot, CancellationToken ct)
    {
        var dotnetPath = Which("dotnet.exe") ?? Which("dotnet");
        var dotnet = dotnetPath is null
            ? ToolStatus.Missing("dotnet not found on PATH")
            : ParseDotnetSdks(await TryRun(dotnetPath, ["--list-sdks"], ct), "", dotnetPath);

        var javaPath = Which("java.exe") ?? Which("java");
        ToolStatus java;
        if (javaPath is null) java = ToolStatus.Missing("java not found on PATH");
        else
        {
            var outcome = await TryRunOutcome(javaPath, ["-version"], ct);
            java = ParseJavaVersion(outcome.StdOut, outcome.StdErr, javaPath);
        }

        var sdkRoot = PickAndroidSdk(Env("ANDROID_HOME"), Env("ANDROID_SDK_ROOT"), LocalAppData);
        var sdk = sdkRoot is null
            ? ToolStatus.Missing("Android SDK not found (ANDROID_HOME or %LocalAppData%\\Android\\Sdk)")
            : ToolStatus.Found(sdkRoot, ReadSdkVersion(sdkRoot), "platform-tools / platforms found");
        var gradle = projectRoot is not null && HasGradleWrapper(projectRoot);
        var tools = new BuildTools(dotnet, java, sdk, gradle, sdkRoot);
        Tools = tools;
        StateChanged?.Invoke(Stage);
        return tools;
    }

    private static string? ReadSdkVersion(string sdkRoot)
    {
        try
        {
            var platforms = Path.Combine(sdkRoot, "platforms");
            if (!Directory.Exists(platforms)) return File.Exists(Path.Combine(sdkRoot, "cmdline-tools")) ? "cmdline-tools" : null;
            var best = Directory.GetDirectories(platforms).Select(Path.GetFileName).Where(n => n is not null).OrderByDescending(n => n).FirstOrDefault();
            return best;
        }
        catch { return null; }
    }

    private string? Which(string exe)
    {
        var path = Env("PATH");
        if (string.IsNullOrWhiteSpace(path)) return null;
        foreach (var dir in path.Split(Path.PathSeparator))
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            try { var full = Path.Combine(dir.Trim('"'), exe); if (File.Exists(full)) return full; } catch { }
        }
        return null;
    }

    private async Task<string> TryRun(string file, string[] args, CancellationToken ct)
    {
        var r = await _run(file, args, null, null, ct).ConfigureAwait(false);
        return r.StdOut;
    }

    private async Task<ProcessOutcome> TryRunOutcome(string file, string[] args, CancellationToken ct)
    {
        try { return await _run(file, args, null, null, ct).ConfigureAwait(false); }
        catch (Exception ex) { return new ProcessOutcome(-1, "", ex.Message); }
    }

    // ───────────────────────── automatic tool install ─────────────────────────

    /// <summary>
    /// Installs only what is missing, with the commands the user would type: winget for the .NET SDK and the Temurin
    /// JDK, then the Android command-line tools plus the platform/build-tools packages. Every line goes to the UI.
    /// </summary>
    public async Task<JsonObject> InstallMissingToolsAsync(string? projectRoot, bool allowElevation, CancellationToken ct)
    {
        var tools = await ProbeAsync(projectRoot, ct).ConfigureAwait(false);
        var done = new JsonArray();
        var errors = new JsonArray();
        if (!OperatingSystem.IsWindows())
        {
            return new JsonObject { ["ok"] = false, ["error"] = "tool installation runs on Windows only", ["tools"] = tools.ToJson() };
        }
        if (!tools.Dotnet.Present)
        {
            var ok = false;
            foreach (var id in DotnetWingetIds)
            {
                Log("info", "tool-install", $"winget install {id}", new JsonObject { ["tool"] = "dotnet", ["id"] = id });
                var r = await Winget(["install", "--accept-source-agreements", "--accept-package-agreements", "-e", "--id", id], allowElevation, ct).ConfigureAwait(false);
                if (r.Ok) { ok = true; done.Add(new JsonObject { ["tool"] = "dotnet", ["id"] = id }); break; }
                errors.Add(new JsonObject { ["tool"] = "dotnet", ["id"] = id, ["error"] = r.All.Split('\n').FirstOrDefault() ?? "winget failed" });
            }
            if (!ok) Log("warn", "tool-failed", "dotnet SDK install failed; install it from https://dotnet.microsoft.com/download", new JsonObject { ["tool"] = "dotnet" });
        }
        if (!tools.Java.Present)
        {
            Log("info", "tool-install", $"winget install {JdkWingetId}", new JsonObject { ["tool"] = "java", ["id"] = JdkWingetId });
            var r = await Winget(["install", "--accept-source-agreements", "--accept-package-agreements", "-e", "--id", JdkWingetId], allowElevation, ct).ConfigureAwait(false);
            if (r.Ok) done.Add(new JsonObject { ["tool"] = "java", ["id"] = JdkWingetId });
            else errors.Add(new JsonObject { ["tool"] = "java", ["id"] = JdkWingetId, ["error"] = r.All.Split('\n').FirstOrDefault() ?? "winget failed" });
        }
        if (!tools.AndroidSdk.Present)
        {
            Log("info", "tool-install", "Android command-line tools", new JsonObject { ["tool"] = "android-sdk" });
            var r = await InstallAndroidSdkAsync(allowElevation, ct).ConfigureAwait(false);
            if (r.ok) done.Add(new JsonObject { ["tool"] = "android-sdk", ["root"] = r.root });
            else errors.Add(new JsonObject { ["tool"] = "android-sdk", ["error"] = r.error });
        }
        var after = await ProbeAsync(projectRoot, ct).ConfigureAwait(false);
        var ok2 = errors.Count == 0;
        return new JsonObject
        {
            ["ok"] = ok2, ["installed"] = done, ["errors"] = errors, ["tools"] = after.ToJson(),
            ["note"] = ok2 ? null : "some tools still need a manual install; see errors",
        };
    }

    private async Task<ProcessOutcome> Winget(string[] args, bool allowElevation, CancellationToken ct)
    {
        var winget = Which("winget.exe") ?? Which("winget");
        if (winget is null) return new ProcessOutcome(-1, "", "winget is not available on this PC");
        if (!allowElevation) return await _run(winget, args, null, LogLine("publish"), ct).ConfigureAwait(false);
        // A machine-wide SDK install needs elevation; the OS shows its own UAC prompt, which the user must accept.
        var quoted = string.Join(",", args.Select(a => "'" + a.Replace("'", "''") + "'"));
        var psi = $"Start-Process -FilePath '{winget.Replace("'", "''")}' -ArgumentList {quoted} -Verb RunAs -Wait -WindowStyle Hidden";
        return await _run("powershell.exe", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", psi], null, LogLine("publish"), ct).ConfigureAwait(false);
    }

    private async Task<(bool ok, string? root, string? error)> InstallAndroidSdkAsync(bool allowElevation, CancellationToken ct)
    {
        try
        {
            var sdkRoot = PickAndroidSdk(Env("ANDROID_HOME"), Env("ANDROID_SDK_ROOT"), LocalAppData) ?? Path.Combine(LocalAppData, "Android", "Sdk");
            Directory.CreateDirectory(sdkRoot);
            var toolsDir = Path.Combine(sdkRoot, "cmdline-tools");
            var sdkManager = Path.Combine(toolsDir, "latest", "bin", "sdkmanager.bat");
            if (!File.Exists(sdkManager))
            {
                var zip = Path.Combine(WorkDir, "cmdline-tools.zip");
                Directory.CreateDirectory(WorkDir);
                Log("info", "tool-download", CommandLineToolsUrl, new JsonObject { ["tool"] = "android-sdk" });
                using (var resp = await _http.GetAsync(CommandLineToolsUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                {
                    if (!resp.IsSuccessStatusCode) return (false, null, $"HTTP {(int)resp.StatusCode}");
                    await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                    await using (var dst = new FileStream(zip, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                        await src.CopyToAsync(dst, ct).ConfigureAwait(false);
                }
                var tmp = Path.Combine(WorkDir, "cmdline-tools-extract");
                TryDeleteDir(tmp);
                var (ok, _, _, err) = ExtractSafe(zip, tmp);
                if (!ok) return (false, null, err);
                // The archive contains cmdline-tools/…; sdkmanager expects <sdk>/cmdline-tools/latest/…
                var inner = Path.Combine(tmp, "cmdline-tools");
                var source = Directory.Exists(inner) ? inner : tmp;
                Directory.CreateDirectory(toolsDir);
                TryDeleteDir(Path.Combine(toolsDir, "latest"));
                BundleManager.MoveDirectoryWithRetry(source, Path.Combine(toolsDir, "latest"));
            }
            var sdkManagerExe = File.Exists(sdkManager) ? sdkManager : Path.Combine(toolsDir, "latest", "bin", "sdkmanager.bat");
            if (!File.Exists(sdkManagerExe)) return (false, null, "sdkmanager.bat not found after extraction");

            // Licences: sdkmanager refuses to install anything until every licence is accepted. Answering "y" is what
            // the user would type; it grants no extra rights beyond the SDK itself.
            var yes = Path.Combine(WorkDir, "licenses.txt");
            File.WriteAllText(yes, string.Join("\n", Enumerable.Repeat("y", 30)));
            Log("info", "tool-licenses", "sdkmanager --licenses", new JsonObject { ["tool"] = "android-sdk" });
            await _run("cmd.exe", ["/c", $"\"{sdkManagerExe}\" --sdk_root=\"{sdkRoot}\" --licenses < \"{yes}\""], null, LogLine("publish"), ct).ConfigureAwait(false);

            foreach (var pkg in AndroidSdkPackages)
            {
                Log("info", "tool-install", "sdkmanager \"" + pkg + "\"", new JsonObject { ["tool"] = "android-sdk", ["package"] = pkg });
                var r = await _run("cmd.exe", ["/c", $"\"{sdkManagerExe}\" --sdk_root=\"{sdkRoot}\" \"{pkg}\""], null, LogLine("publish"), ct).ConfigureAwait(false);
                if (!r.Ok) Log("warn", "tool-failed", pkg + ": " + (r.All.Split('\n').LastOrDefault() ?? "sdkmanager failed"), new JsonObject { ["tool"] = "android-sdk", ["package"] = pkg });
            }
            return (true, sdkRoot, null);
        }
        catch (Exception ex) { return (false, null, ex.Message); }
    }

    // ───────────────────────── build ─────────────────────────

    /// <summary>publish commands for the three Windows projects, exactly like scripts/build-windows.ps1.</summary>
    public static List<(string project, string[] args)> WindowsPublishPlan(string projectRoot, string stageDir, string runtime = "win-x64")
    {
        var list = new List<(string, string[])>();
        foreach (var p in new[] { "TrayDeck.Engine", "TrayDeck.Studio", "TrayDeck.SensorHelper" })
        {
            var proj = Path.Combine(projectRoot, "windows", "src", p, p + ".csproj");
            list.Add((proj, ["publish", proj, "-c", "Release", "-r", runtime, "--self-contained", "true", "-p:DebugType=none", "-o", stageDir]));
        }
        return list;
    }

    /// <summary>gradle arguments for the APK flavours this build can produce.</summary>
    public static string[] GradlePlan(string projectRoot, string variant)
    {
        var wrapper = Path.Combine(projectRoot, "android", "gradlew.bat");
        return [wrapper, "assemble" + variant];
    }

    /// <summary>
    /// The script that finishes the update after this process exits: wait for the PID, close the engine, copy the fresh
    /// files over the install folder (no /MIR — PresentMon and the guides live there too) and start Studio again.
    /// </summary>
    public static string RestartScript(int pid, string stageDir, string installDir, string exeName, string logPath)
    {
        var sb = new StringBuilder();
        sb.AppendLine("@echo off");
        sb.AppendLine("setlocal enableextensions");
        sb.AppendLine("rem TRAY Control Deck self-build swap — written by the app, runs after it exits.");
        sb.AppendLine($"set \"SRC={stageDir}\"");
        sb.AppendLine($"set \"DST={installDir}\"");
        sb.AppendLine($"set \"LOG={logPath}\"");
        sb.AppendLine("echo [%date% %time%] waiting for PID " + pid + " > \"%LOG%\"");
        sb.AppendLine(":waitpid");
        sb.AppendLine($"tasklist /FI \"PID eq {pid}\" 2>nul | find \"{pid}\" >nul");
        sb.AppendLine("if not errorlevel 1 (");
        sb.AppendLine("  ping -n 2 127.0.0.1 >nul");
        sb.AppendLine("  goto waitpid");
        sb.AppendLine(")");
        sb.AppendLine("rem The engine holds its own exe and the served UI files; Studio starts it again.");
        sb.AppendLine("taskkill /IM TrayControlDeck.Engine.exe /F >nul 2>&1");
        sb.AppendLine("taskkill /IM TrayControlDeck.Studio.exe /F >nul 2>&1");
        sb.AppendLine("ping -n 3 127.0.0.1 >nul");
        sb.AppendLine("set TRIES=0");
        sb.AppendLine(":copy");
        sb.AppendLine("set /a TRIES+=1");
        sb.AppendLine("robocopy \"%SRC%\" \"%DST%\" /E /R:1 /W:1 /NFL /NDL /NP /NJH /NJS >> \"%LOG%\" 2>&1");
        sb.AppendLine("if errorlevel 8 if %TRIES% LSS 4 (");
        sb.AppendLine("  echo [%date% %time%] copy attempt %TRIES% failed, retrying >> \"%LOG%\"");
        sb.AppendLine("  ping -n 3 127.0.0.1 >nul");
        sb.AppendLine("  goto copy");
        sb.AppendLine(")");
        sb.AppendLine("echo [%date% %time%] copy finished after %TRIES% attempt(s) >> \"%LOG%\"");
        sb.AppendLine($"start \"\" \"%DST%\\{exeName}\"");
        sb.AppendLine("echo [%date% %time%] studio started >> \"%LOG%\"");
        sb.AppendLine("(goto) 2>nul & del \"%~f0\"");
        return sb.ToString();
    }

    /// <summary>Runs download → extract → (Windows publish) → (Android APK) and prepares the restart.</summary>
    public async Task<JsonObject> RunAsync(SelfBuildRequest request, string manifestUrl, CancellationToken outer)
    {
        if (Running) return new JsonObject { ["ok"] = false, ["error"] = "a build is already running" };
        var wantWindows = request.Mode is "all" or "windows" or "pc";
        var wantAndroid = request.Mode is "all" or "android" or "apk";
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(outer);
        _cts = cts;
        var ct = cts.Token;
        LastArtifacts.Clear();
        SwapScript = null; RestartPending = false; Error = null; LastResult = null;
        StartedAtUtc = DateTime.UtcNow; FinishedAtUtc = null;
        var result = new JsonObject { ["ok"] = false };
        try
        {
            SetStage("source", 0);
            Log("info", "start", "self build started", new JsonObject { ["mode"] = request.Mode });
            string? zip;
            if (!string.IsNullOrWhiteSpace(request.SourceZipPath))
            {
                zip = File.Exists(request.SourceZipPath) ? request.SourceZipPath : null;
                if (zip is null) return await FailAsync("source", "source zip not found", result).ConfigureAwait(false);
                SourceZip = zip;
                SetStage("source", 100);
                Log("info", "source-done", zip, new JsonObject { ["path"] = zip, ["bytes"] = SafeLength(zip), ["local"] = true });
            }
            else
            {
                var sourceUrl = request.SourceUrl ?? await ResolveSourceUrlAsync(manifestUrl, ct).ConfigureAwait(false);
                Log("info", "source-url", sourceUrl, new JsonObject { ["url"] = sourceUrl });
                var progress = new Progress<int>(p => SetStage("source", Math.Clamp(p, 0, 100)));
                var (downloaded, dlError) = await DownloadSourceAsync(sourceUrl, null, progress, ct).ConfigureAwait(false);
                if (downloaded is null) return await FailAsync("source", dlError ?? "download failed", result).ConfigureAwait(false);
                zip = downloaded;
                Log("info", "source-done", zip, new JsonObject { ["path"] = zip, ["bytes"] = SafeLength(zip) });
            }

            SetStage("extract", 100);
            TryDeleteDir(ExtractDir);
            var (ok, files, bytes, extractError) = ExtractSafe(zip!, ExtractDir);
            if (!ok) return await FailAsync("extract", extractError ?? "extract failed", result).ConfigureAwait(false);
            ProjectRoot = FindProjectRoot(ExtractDir);
            if (ProjectRoot is null) return await FailAsync("extract", "source archive has no windows/ project", result).ConfigureAwait(false);
            Log("info", "extracted", ProjectRoot, new JsonObject { ["files"] = files, ["bytes"] = bytes, ["root"] = ProjectRoot });

            SetStage("probe", 100);
            var tools = await ProbeAsync(ProjectRoot, ct).ConfigureAwait(false);
            Log(tools.CanBuildWindows ? "info" : "warn", "probe", string.Join(", ", tools.Missing), tools.ToJson());

            var artifacts = new JsonArray();
            if (wantWindows)
            {
                if (!tools.CanBuildWindows)
                    return await FailAsync("tool-missing", "dotnet SDK is not installed; install it and try again", result).ConfigureAwait(false);
                var (pubOk, pubError) = await PublishWindowsAsync(ProjectRoot, ct).ConfigureAwait(false);
                if (!pubOk) return await FailAsync("publish", pubError ?? "dotnet publish failed", result).ConfigureAwait(false);
                artifacts.Add(new JsonObject { ["name"] = "windows", ["path"] = StageDir });
            }
            if (wantAndroid)
            {
                if (!tools.CanBuildAndroid)
                {
                    Log("warn", "tool-missing", "APK skipped: " + string.Join(", ", tools.Missing), tools.ToJson());
                    result["apkError"] = "Android SDK/JDK/gradle missing";
                }
                else
                {
                    var (apkOk, apkError, apks) = await BuildApksAsync(ProjectRoot, ct).ConfigureAwait(false);
                    if (apkOk) foreach (var a in apks) artifacts.Add(new JsonObject { ["name"] = Path.GetFileName(a), ["path"] = a });
                    else { Log("warn", "apk-failed", apkError ?? "gradle failed", null); result["apkError"] = apkError; }
                }
            }

            if (wantWindows && request.Restart)
            {
                SetStage("script", 100);
                var installDir = string.IsNullOrWhiteSpace(request.InstallDir) ? AppContext.BaseDirectory : request.InstallDir!;
                var logPath = Path.Combine(Path.GetTempPath(), "TRAYControlDeck-selfupdate.log");
                var scriptPath = Path.Combine(Path.GetTempPath(), "TRAYControlDeck-selfupdate.cmd");
                SwapScript = scriptPath;
                File.WriteAllText(scriptPath, RestartScript(Environment.ProcessId, StageDir, installDir.TrimEnd('\\'), "TrayControlDeck.Studio.exe", logPath), Encoding.Default);
                RestartPending = true;
                Log("info", "script", scriptPath, new JsonObject { ["installDir"] = installDir });
            }

            FinishedAtUtc = DateTime.UtcNow;
            SetStage("ready", 100);
            result["ok"] = true;
            result["stage"] = Stage;
            result["artifacts"] = artifacts;
            result["tools"] = tools.ToJson();
            result["swapScript"] = SwapScript;
            result["restartPending"] = RestartPending;
            result["projectRoot"] = ProjectRoot;
            result["seconds"] = Math.Round((FinishedAtUtc.Value - StartedAtUtc!.Value).TotalSeconds, 1);
            LastResult = (JsonObject)result.DeepClone();
            Log("info", "done", "self build finished", new JsonObject { ["artifacts"] = artifacts.Count });
            return result;
        }
        catch (OperationCanceledException)
        {
            SetStage("cancelled", Percent);
            result["error"] = "cancelled";
            Log("warn", "cancelled", "self build cancelled");
            return result;
        }
        catch (Exception ex)
        {
            return await FailAsync("error", ex.Message, result).ConfigureAwait(false);
        }
        finally
        {
            FinishedAtUtc = DateTime.UtcNow;
            _cts = null;
            cts.Dispose();
        }
    }

    private async Task<JsonObject> FailAsync(string stage, string error, JsonObject result)
    {
        SetStage("failed", Percent, error);
        result["ok"] = false;
        result["stage"] = stage;
        result["error"] = error;
        LastResult = (JsonObject)result.DeepClone();
        Log("error", stage, error);
        await Task.CompletedTask;
        return result;
    }

    private async Task<(bool ok, string? error)> PublishWindowsAsync(string projectRoot, CancellationToken ct)
    {
        TryDeleteDir(StageDir);
        Directory.CreateDirectory(StageDir);
        var plan = WindowsPublishPlan(projectRoot, StageDir);
        var index = 0;
        foreach (var (project, args) in plan)
        {
            index++;
            var pct = (int)((index - 1) * 100.0 / plan.Count);
            SetStage("publish", pct);
            Log("info", "publish-start", Path.GetFileNameWithoutExtension(project), new JsonObject { ["project"] = Path.GetFileName(project) });
            var outcome = await _run("dotnet", args, Path.Combine(projectRoot, "windows"), LogLine("publish"), ct).ConfigureAwait(false);
            if (!outcome.Ok)
            {
                var tail = string.Join("\n", outcome.All.Split('\n').TakeLast(12)).Trim();
                return (false, "dotnet publish failed: " + tail);
            }
            Log("info", "publish-done", Path.GetFileName(project), new JsonObject { ["project"] = Path.GetFileName(project), ["percent"] = (int)(index * 100.0 / plan.Count) });
        }
        var studio = Path.Combine(StageDir, "TrayControlDeck.Studio.exe");
        if (!File.Exists(studio)) return (false, "publish finished but TrayControlDeck.Studio.exe is missing");
        SetStage("publish", 100);
        return (true, null);
    }

    /// <summary>Builds both flavours (tablet/phone) and copies the APKs where the deck server serves them.</summary>
    private async Task<(bool ok, string? error, List<string> apks)> BuildApksAsync(string projectRoot, CancellationToken ct)
    {
        SetStage("apk", 10);
        var androidDir = Path.Combine(projectRoot, "android");
        var wrapper = Path.Combine(androidDir, "gradlew.bat");
        var env = new Dictionary<string, string?>
        {
            ["ANDROID_HOME"] = Tools?.AndroidSdkRoot ?? Env("ANDROID_HOME"),
            ["ANDROID_SDK_ROOT"] = Tools?.AndroidSdkRoot ?? Env("ANDROID_SDK_ROOT"),
            ["JAVA_HOME"] = Env("JAVA_HOME"),
        };
        var apks = new List<string>();
        foreach (var (variant, file) in new[] { ("TabletRelease", "TRAY_Control_Deck_Tablet.apk"), ("PhoneRelease", "TRAY_Control_Deck_Phone.apk") })
        {
            Log("info", "apk-start", "assemble" + variant, new JsonObject { ["variant"] = variant });
            var outcome = await _run("cmd.exe", ["/c", $"\"{wrapper}\" :app:assemble{variant}"], androidDir, LogLine("apk"), ct, env).ConfigureAwait(false);
            if (!outcome.Ok)
            {
                var tail = string.Join("\n", outcome.All.Split('\n').TakeLast(8)).Trim();
                return (false, "gradle " + variant + " failed: " + tail, apks);
            }
            var produced = Path.Combine(androidDir, "app", "build", "outputs", "apk", variant.ToLowerInvariant(), "release", "app-" + variant.ToLowerInvariant() + "-release.apk");
            var candidate = File.Exists(produced) ? produced : Directory.Exists(Path.GetDirectoryName(produced))
                ? Directory.GetFiles(Path.GetDirectoryName(produced)!, "*.apk").FirstOrDefault()
                : null;
            if (candidate is null)
            {
                Log("warn", "apk-missing", produced, new JsonObject { ["variant"] = variant });
                continue;
            }
            Directory.CreateDirectory(ApkDir);
            var dest = Path.Combine(ApkDir, file);
            File.Copy(candidate, dest, overwrite: true);
            var sha = BundleManager.Sha256File(dest);
            File.WriteAllText(dest + ".sha256", sha + "  " + file);
            apks.Add(dest);
            LastArtifacts.Add((file, dest));
            Log("info", "apk-done", dest, new JsonObject { ["variant"] = variant, ["path"] = dest, ["sha256"] = sha, ["bytes"] = SafeLength(dest) });
        }
        SetStage("apk", 100);
        return (apks.Count > 0, apks.Count == 0 ? "no APK was produced" : null, apks);
    }

    public bool Cancel()
    {
        var cts = _cts;
        if (cts is null) return false;
        try { cts.Cancel(); } catch { }
        return true;
    }

    private Action<string> LogLine(string code) => line =>
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        Log("info", code, line.Trim(), new JsonObject { ["line"] = line.Trim() });
    };

    private static void TryDelete(string path) { try { if (File.Exists(path)) File.Delete(path); } catch { } }
    private static void TryDeleteDir(string path) { try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { } }

    /// <summary>Default runner: starts the program, forwards every output line, returns the full text.</summary>
    public static async Task<ProcessOutcome> RunProcessAsync(string file, string[] args, string? workingDir, Action<string>? onLine, CancellationToken ct,
        IReadOnlyDictionary<string, string?>? env = null)
    {
        var psi = new ProcessStartInfo(file)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            CreateNoWindow = true, WorkingDirectory = workingDir ?? Environment.CurrentDirectory,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        if (env is not null) foreach (var (k, v) in env) if (v is not null) psi.Environment[k] = v;
        using var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        proc.OutputDataReceived += (_, e) => { if (e.Data is null) return; stdout.AppendLine(e.Data); try { onLine?.Invoke(e.Data); } catch { } };
        proc.ErrorDataReceived += (_, e) => { if (e.Data is null) return; stderr.AppendLine(e.Data); try { onLine?.Invoke(e.Data); } catch { } };
        if (!proc.Start()) return new ProcessOutcome(-1, "", "could not start " + file);
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
        try { await proc.WaitForExitAsync(ct).ConfigureAwait(false); }
        catch (OperationCanceledException) { try { proc.Kill(true); } catch { } throw; }
        // Give the async readers a moment to drain the last lines.
        await Task.Delay(30, CancellationToken.None).ConfigureAwait(false);
        return new ProcessOutcome(proc.ExitCode, stdout.ToString(), stderr.ToString());
    }
}
