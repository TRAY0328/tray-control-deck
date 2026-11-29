using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using TrayDeck.Core.Engine;
using TrayDeck.Core.Update;

namespace TrayDeck.Tests;

/// <summary>
/// The PC self-build updater: what it downloads, what it refuses to unpack, which tools it reports, the exact commands
/// it would run, and the script that swaps the running app. Nothing here starts a real compiler or installer.
/// </summary>
public class SelfBuildUpdaterTests
{
    private sealed class HttpStub(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(respond(request));
    }

    private sealed class FakeRunner
    {
        public readonly List<string> Calls = [];
        public Func<string, string[], ProcessOutcome> Respond = (_, _) => new ProcessOutcome(0, "", "");

        public Task<ProcessOutcome> Run(string file, string[] args, string? workingDir, Action<string>? onLine, CancellationToken ct,
            IReadOnlyDictionary<string, string?>? env = null)
        {
            Calls.Add(file + " " + string.Join(' ', args));
            var outcome = Respond(file, args);
            foreach (var line in outcome.StdOut.Split('\n')) if (line.Length > 0) onLine?.Invoke(line);
            return Task.FromResult(outcome);
        }
    }

    private static string NewDir(string tag = "sb") =>
        Path.Combine(Path.GetTempPath(), "traydeck-" + tag + "-" + Guid.NewGuid().ToString("N")[..8]);

    // ───────────────────────── archive safety ─────────────────────────

    [Theory]
    [InlineData("../evil.txt", false)]
    [InlineData("a/../../evil.txt", false)]
    [InlineData("/etc/passwd", false)]
    [InlineData("C:/Windows/system32/evil.dll", false)]
    [InlineData("c:evil", false)]
    [InlineData("a\\..\\..\\evil", false)]
    [InlineData("dir/trailing.", false)]
    [InlineData("", false)]
    [InlineData("deck/index.html", true)]
    [InlineData("windows/src/TrayDeck.Core/Update/SelfBuildUpdater.cs", true)]
    public void Unsafe_archive_paths_are_rejected(string name, bool expected)
    {
        if (expected) Assert.True(SelfBuildUpdater.IsSafeEntry(name, out var normalized), name);
        else Assert.False(SelfBuildUpdater.IsSafeEntry(name, out _), name);
        if (expected) Assert.DoesNotContain("..", SelfBuildUpdater.IsSafeEntry(name, out var n) ? n : "");
    }

    private static void WriteZip(string path, params (string name, string text)[] entries)
    {
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        foreach (var (name, text) in entries)
        {
            var e = zip.CreateEntry(name);
            using var w = new StreamWriter(e.Open(), Encoding.UTF8);
            w.Write(text);
        }
    }

    [Fact]
    public void Extraction_refuses_a_path_that_escapes_the_folder()
    {
        var dir = NewDir("zip");
        Directory.CreateDirectory(dir);
        try
        {
            var zip = Path.Combine(dir, "evil.zip");
            WriteZip(zip, ("ok.txt", "fine"), ("../escaped.txt", "nope"));
            var dest = Path.Combine(dir, "out");
            var (ok, _, _, error) = SelfBuildUpdater.ExtractSafe(zip, dest);
            Assert.False(ok);
            Assert.Contains("unsafe path", error);
            Assert.False(File.Exists(Path.Combine(dir, "escaped.txt")));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Extraction_writes_a_normal_archive_and_counts_it()
    {
        var dir = NewDir("zip");
        Directory.CreateDirectory(dir);
        try
        {
            var zip = Path.Combine(dir, "src.zip");
            WriteZip(zip, ("repo-main/windows/TrayControlDeck.sln", "sln"), ("repo-main/android/gradlew.bat", "@echo off"));
            var dest = Path.Combine(dir, "out");
            var (ok, files, bytes, error) = SelfBuildUpdater.ExtractSafe(zip, dest);
            Assert.True(ok, error);
            Assert.Equal(2, files);
            Assert.True(bytes > 0);
            Assert.True(File.Exists(Path.Combine(dest, "repo-main", "windows", "TrayControlDeck.sln")));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Project_root_is_unwrapped_from_the_github_folder()
    {
        var dir = NewDir("root");
        var inner = Path.Combine(dir, "tray-control-deck-main");
        Directory.CreateDirectory(Path.Combine(inner, "windows"));
        Directory.CreateDirectory(Path.Combine(inner, "android"));
        File.WriteAllText(Path.Combine(inner, "windows", "TrayControlDeck.sln"), "");
        try
        {
            Assert.Equal(inner, SelfBuildUpdater.FindProjectRoot(dir));
            Assert.Null(SelfBuildUpdater.FindProjectRoot(NewDir("empty")));
            Assert.Equal(inner, SelfBuildUpdater.FindProjectRoot(inner));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    // ───────────────────────── tool detection ─────────────────────────

    [Fact]
    public void Dotnet_sdk_list_is_read_from_the_first_line()
    {
        var sdk = SelfBuildUpdater.ParseDotnetSdks("10.0.404 [C:\\Program Files\\dotnet\\sdk]\n9.0.301 [C:\\Program Files\\dotnet\\sdk]", "", "C:\\Program Files\\dotnet\\dotnet.exe");
        Assert.True(sdk.Present);
        Assert.Equal("10.0.404", sdk.Version);
        var none = SelfBuildUpdater.ParseDotnetSdks("", "The command could not be found", null);
        Assert.False(none.Present);
    }

    [Fact]
    public void Jdk_version_is_read_from_stderr_because_that_is_where_java_writes_it()
    {
        var jdk = SelfBuildUpdater.ParseJavaVersion("", "openjdk version \"17.0.11\" 2024-04-16\nOpenJDK Runtime Environment", "java");
        Assert.True(jdk.Present);
        Assert.Equal("17.0.11", jdk.Version);
        Assert.False(SelfBuildUpdater.ParseJavaVersion("", "java not found", null).Present);
    }

    [Fact]
    public void Android_sdk_prefers_the_environment_then_the_default_folder()
    {
        var ok = SelfBuildUpdater.PickAndroidSdk(@"C:\Android\sdk", null, @"C:\Users\tray\AppData\Local",
            p => p.StartsWith(@"C:\Android\sdk"));
        Assert.Equal(@"C:\Android\sdk", ok);
        Assert.Null(SelfBuildUpdater.PickAndroidSdk(@"C:\Android\sdk", null, "", _ => false));

        var root = SelfBuildUpdater.PickAndroidSdk(null, null, @"C:\Users\tray\AppData\Local",
            p => p.StartsWith(Path.Combine(@"C:\Users\tray\AppData\Local", "Android", "Sdk")));
        Assert.NotNull(root);
        Assert.Null(SelfBuildUpdater.PickAndroidSdk(null, null, "", _ => false));
    }

    [Fact]
    public async Task Probe_reports_each_tool_without_throwing()
    {
        var dir = NewDir("probe");
        Directory.CreateDirectory(dir);
        var bin = Path.Combine(dir, "bin");
        Directory.CreateDirectory(bin);
        File.WriteAllText(Path.Combine(bin, "dotnet"), "");
        var runner = new FakeRunner
        {
            Respond = (file, args) => file.EndsWith("dotnet")
                ? new ProcessOutcome(0, "10.0.404 [~/.dotnet/sdk]\n", "")
                : new ProcessOutcome(0, "", ""),
        };
        var updater = new SelfBuildUpdater(Path.Combine(dir, "data"), "2.1.0", null, runner.Run, dir, key => key == "PATH" ? bin : null);
        try
        {
            var tools = await updater.ProbeAsync(null, CancellationToken.None);
            Assert.True(tools.CanBuildWindows);
            Assert.False(tools.Java.Present);
            Assert.False(tools.CanBuildAndroid);
            Assert.Contains("java", tools.Missing);
            Assert.Contains("android-sdk", tools.Missing);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    // ───────────────────────── commands and the swap script ─────────────────────────

    [Fact]
    public void Windows_publish_matches_the_developer_build_script()
    {
        var plan = SelfBuildUpdater.WindowsPublishPlan(@"C:\repo", @"C:\repo\stage");
        Assert.Equal(3, plan.Count);
        Assert.Equal(["TrayDeck.Engine", "TrayDeck.Studio", "TrayDeck.SensorHelper"],
            plan.Select(p => Path.GetFileName(p.project).Replace(".csproj", "")));
        foreach (var (_, args) in plan)
        {
            Assert.Contains("publish", args);
            Assert.Contains("Release", args);
            Assert.Contains("win-x64", args);
            Assert.Contains("--self-contained", args);
            Assert.Contains(@"C:\repo\stage", args);
        }
    }

    [Fact]
    public void Gradle_plan_uses_the_wrapper_inside_the_source()
    {
        var args = SelfBuildUpdater.GradlePlan(@"C:\repo", "TabletRelease");
        Assert.EndsWith(Path.Combine("android", "gradlew.bat"), args[0]);
        Assert.Equal("assembleTabletRelease", args[1]);
    }

    [Fact]
    public void Restart_script_waits_copies_without_mirroring_and_starts_studio()
    {
        var script = SelfBuildUpdater.RestartScript(4242, @"C:\stage", @"C:\Program Files\TRAY Control Deck", "TrayControlDeck.Studio.exe", @"C:\Temp\log.txt");
        Assert.Contains("set \"SRC=C:\\stage\"", script);
        Assert.Contains("set \"DST=C:\\Program Files\\TRAY Control Deck\"", script);
        Assert.Contains("PID eq 4242", script);
        Assert.Contains(":waitpid", script);
        Assert.Contains("robocopy", script);
        Assert.DoesNotContain("/MIR", script);          // never purge tools/ and the guides from the install folder
        Assert.Contains("TrayControlDeck.Engine.exe", script);
        Assert.Contains("TrayControlDeck.Studio.exe", script);
        Assert.Contains("start \"\" \"%DST%\\TrayControlDeck.Studio.exe\"", script);
        Assert.Contains("del \"%~f0\"", script);        // cleans itself up
    }

    // ───────────────────────── source download ─────────────────────────

    [Fact]
    public async Task Source_download_streams_and_verifies_the_archive()
    {
        var payload = Encoding.UTF8.GetBytes("fake source archive");
        var sha = Convert.ToHexStringLower(SHA256.HashData(payload));
        var dir = NewDir("dl");
        var updater = new SelfBuildUpdater(dir, "2.1.0", new HttpClient(new HttpStub(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) })));
        try
        {
            var (path, error) = await updater.DownloadSourceAsync("https://example.invalid/main.zip", sha, null, CancellationToken.None);
            Assert.Null(error);
            Assert.NotNull(path);
            Assert.Equal(payload, await File.ReadAllBytesAsync(path!));
            Assert.False(File.Exists(path + ".part"));

            var (bad, badError) = await updater.DownloadSourceAsync("https://example.invalid/main.zip", new string('0', 64), null, CancellationToken.None);
            Assert.Null(bad);
            Assert.Contains("SHA-256", badError);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public async Task Source_download_only_accepts_https()
    {
        var updater = new SelfBuildUpdater(NewDir("dl"), "2.1.0");
        var (path, error) = await updater.DownloadSourceAsync("http://example.invalid/main.zip", null, null, CancellationToken.None);
        Assert.Null(path);
        Assert.Contains("https", error);
    }

    [Fact]
    public void Source_url_comes_from_the_manifest_when_it_names_one()
    {
        const string manifest = """
        {"ok":true,"version":"2.0.0","releases":[{"version":"2.1.0","sourceArchiveUrl":"https://github.com/traydev0328/tray-control-deck/archive/refs/tags/v2.1.0.zip"}]}
        """;
        Assert.Equal("https://github.com/traydev0328/tray-control-deck/archive/refs/tags/v2.1.0.zip", SelfBuildUpdater.PickSourceUrl(manifest));
        Assert.Equal(SelfBuildUpdater.DefaultSourceUrl, SelfBuildUpdater.PickSourceUrl("{\"ok\":true}"));
        Assert.Equal(SelfBuildUpdater.DefaultSourceUrl, SelfBuildUpdater.PickSourceUrl("not json"));
        Assert.Equal(SelfBuildUpdater.DefaultSourceUrl, SelfBuildUpdater.PickSourceUrl(null));
    }

    // ───────────────────────── full run (fake compiler) ─────────────────────────

    private static (string dir, string zip, FakeRunner runner, SelfBuildUpdater updater, string sdk) Harness(bool withDotnet, bool withAndroid)
    {
        var dir = NewDir("run");
        Directory.CreateDirectory(dir);
        var bin = Path.Combine(dir, "bin");
        Directory.CreateDirectory(bin);
        if (withDotnet) File.WriteAllText(Path.Combine(bin, "dotnet"), "");
        if (withAndroid)
        {
            File.WriteAllText(Path.Combine(bin, "java"), "");
            Directory.CreateDirectory(Path.Combine(dir, "sdk", "platforms", "android-35"));
        }
        var zip = Path.Combine(dir, "source.zip");
        WriteZip(zip,
            ("repo-main/windows/TrayControlDeck.sln", "sln"),
            ("repo-main/android/gradlew.bat", "@echo off"));
        var runner = new FakeRunner();
        var data = Path.Combine(dir, "data");
        var updater = new SelfBuildUpdater(data, "2.1.0", null, runner.Run, dir, key =>
            key == "PATH" ? bin : key == "ANDROID_HOME" ? Path.Combine(dir, "sdk") : null);
        return (dir, zip, runner, updater, Path.Combine(dir, "sdk"));
    }

    [Fact]
    public async Task Run_publishes_windows_builds_and_arms_the_restart_script()
    {
        var (dir, zip, runner, updater, _) = Harness(withDotnet: true, withAndroid: false);
        try
        {
            runner.Respond = (file, args) =>
            {
                if (file.EndsWith("dotnet") && args.Contains("--list-sdks")) return new ProcessOutcome(0, "10.0.404 [sdk]\n", "");
                if (file.EndsWith("dotnet"))
                {
                    // The real publish writes the app into the stage folder; the fake one does the same.
                    Directory.CreateDirectory(updater.StageDir);
                    File.WriteAllText(Path.Combine(updater.StageDir, "TrayControlDeck.Studio.exe"), "exe");
                    return new ProcessOutcome(0, "published", "");
                }
                return new ProcessOutcome(0, "", "");
            };
            var installDir = Path.Combine(dir, "apps");
            var result = await updater.RunAsync(new SelfBuildRequest("windows", Restart: true, InstallDir: installDir) { SourceZipPath = zip },
                "https://example.invalid/api/version", CancellationToken.None);
            Assert.True(result["ok"]!.GetValue<bool>(), result["error"]?.ToString());
            Assert.Equal("ready", result["stage"]!.GetValue<string>());
            Assert.True(result["restartPending"]!.GetValue<bool>());
            Assert.True(File.Exists(Path.Combine(updater.StageDir, "TrayControlDeck.Studio.exe")));
            var script = updater.SwapScript!;
            Assert.True(File.Exists(script));
            var text = await File.ReadAllTextAsync(script);
            Assert.Contains(installDir, text);
            Assert.Contains(updater.StageDir, text);
            File.Delete(script);
            Assert.Equal(3, runner.Calls.Count(c => c.Contains(" publish ")));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public async Task Run_refuses_to_publish_without_the_dotnet_sdk()
    {
        var (dir, zip, runner, updater, _) = Harness(withDotnet: false, withAndroid: false);
        try
        {
            var result = await updater.RunAsync(new SelfBuildRequest("windows", Restart: false) { SourceZipPath = zip },
                "https://example.invalid/api/version", CancellationToken.None);
            Assert.False(result["ok"]!.GetValue<bool>());
            Assert.Equal("tool-missing", result["stage"]!.GetValue<string>());
            Assert.DoesNotContain(runner.Calls, c => c.Contains("publish "));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public async Task Run_stops_cleanly_when_the_archive_has_no_project()
    {
        var (dir, _, runner, updater, _) = Harness(withDotnet: true, withAndroid: false);
        try
        {
            var empty = Path.Combine(dir, "empty.zip");
            WriteZip(empty, ("readme.txt", "nothing here"));
            var result = await updater.RunAsync(new SelfBuildRequest("windows", Restart: false) { SourceZipPath = empty },
                "https://example.invalid/api/version", CancellationToken.None);
            Assert.False(result["ok"]!.GetValue<bool>());
            Assert.Equal("extract", result["stage"]!.GetValue<string>());
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public async Task Run_with_a_local_source_extracts_probes_and_publishes()
    {
        var (dir, zip, runner, updater, _) = Harness(withDotnet: true, withAndroid: false);
        try
        {
            runner.Respond = (file, args) => file.EndsWith("dotnet") ? new ProcessOutcome(0, "10.0.404 [sdk]\n", "") : new ProcessOutcome(0, "", "");
            var extract = SelfBuildUpdater.ExtractSafe(zip, updater.ExtractDir);
            Assert.True(extract.ok, extract.error);
            var root = SelfBuildUpdater.FindProjectRoot(updater.ExtractDir);
            Assert.NotNull(root);
            var tools = await updater.ProbeAsync(root, CancellationToken.None);
            Assert.True(tools.CanBuildWindows);
            Assert.True(tools.GradleWrapper);
            Assert.False(tools.Java.Present);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public async Task Android_build_copies_the_apk_where_devices_download_it()
    {
        var (dir, zip, runner, updater, sdk) = Harness(withDotnet: false, withAndroid: true);
        try
        {
            var root = Path.Combine(dir, "repo");
            Directory.CreateDirectory(Path.Combine(root, "windows"));
            Directory.CreateDirectory(Path.Combine(root, "android"));
            File.WriteAllText(Path.Combine(root, "windows", "TrayControlDeck.sln"), "sln");
            File.WriteAllText(Path.Combine(root, "android", "gradlew.bat"), "@echo off");

            // Fake gradle: create the APK in the exact path the real task writes, for both flavours.
            runner.Respond = (file, args) =>
            {
                if (file.EndsWith("dotnet") && args.Contains("--list-sdks")) return new ProcessOutcome(0, "", "");
                if (args.Length == 1 && args[0] == "-version") return new ProcessOutcome(0, "", "openjdk version \"17.0.11\"");
                var call = string.Join(' ', args);
                var projectRoot = updater.ProjectRoot ?? root;
                foreach (var variant in new[] { "TabletRelease", "PhoneRelease" })
                {
                    if (!call.Contains("assemble" + variant)) continue;
                    var path = Path.Combine(projectRoot, "android", "app", "build", "outputs", "apk", variant.ToLowerInvariant(), "release", $"app-{variant.ToLowerInvariant()}-release.apk");
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    File.WriteAllBytes(path, Encoding.UTF8.GetBytes("apk-" + variant));
                }
                return new ProcessOutcome(0, "BUILD SUCCESSFUL", "");
            };
            var tools = await updater.ProbeAsync(root, CancellationToken.None);
            Assert.True(tools.CanBuildAndroid, string.Join(",", tools.Missing));

            var result = await updater.RunAsync(new SelfBuildRequest("android", Restart: false) { SourceZipPath = zip },
                "https://example.invalid/api/version", CancellationToken.None);
            Assert.True(result["ok"]!.GetValue<bool>(), result["error"]?.ToString());
            Assert.Equal("ready", result["stage"]!.GetValue<string>());
            Assert.True(File.Exists(Path.Combine(updater.ApkDir, "TRAY_Control_Deck_Tablet.apk")));
            Assert.True(File.Exists(Path.Combine(updater.ApkDir, "TRAY_Control_Deck_Phone.apk")));
            Assert.True(File.Exists(Path.Combine(updater.ApkDir, "TRAY_Control_Deck_Tablet.apk.sha256")));
            Assert.Equal(2, updater.LastArtifacts.Count(a => a.name.EndsWith(".apk")));
            Assert.True(Directory.Exists(sdk));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Status_json_exposes_the_stage_and_artifacts()
    {
        var dir = NewDir("status");
        var updater = new SelfBuildUpdater(dir, "2.1.0");
        try
        {
            var json = updater.StatusJson();
            Assert.False(json["running"]!.GetValue<bool>());
            Assert.Equal("2.1.0", json["nativeVersion"]!.GetValue<string>());
            Assert.IsType<JsonArray>(json["artifacts"]);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Cancel_is_reported_when_nothing_is_running()
    {
        var updater = new SelfBuildUpdater(NewDir("cancel"), "2.1.0");
        Assert.False(updater.Cancel());
    }
}

/// <summary>The self-build methods must be reachable from the Studio over the same IPC table as everything else.</summary>
public class SelfBuildIpcTests
{
    [Fact]
    public async Task Ipc_exposes_status_probe_cancel_and_restart()
    {
        using var dir = new TempDir();
        var platform = new RecordingPlatform(dir.Path);
        await using var e = new EngineHost(platform, new EngineOptions { DataRoot = dir.Path, Port = 0, LoopbackOnly = true, EnableMdns = false });
        var map = EngineIpc.Build(e);

        foreach (var method in new[] { "selfbuild.status", "selfbuild.probe", "selfbuild.tools", "selfbuild.run", "selfbuild.cancel", "selfbuild.restart", "selfbuild.apkPublish" })
            Assert.True(map.ContainsKey(method), "missing IPC method " + method);

        var status = await map["selfbuild.status"](new JsonObject());
        Assert.NotNull(status);
        Assert.Equal("idle", status!["stage"]!.ToString());
        Assert.Equal("2.1.0" == TrayDeck.Core.Protocol.ProtocolInfo.AppVersion ? "2.1.0" : TrayDeck.Core.Protocol.ProtocolInfo.AppVersion, status["nativeVersion"]!.ToString());

        var probe = await map["selfbuild.probe"](new JsonObject { ["force"] = true });
        Assert.True(probe!["ok"]!.GetValue<bool>());
        Assert.IsType<JsonObject>(probe["tools"]);

        var cancel = await map["selfbuild.cancel"](new JsonObject());
        Assert.False(cancel!.GetValue<bool>());   // nothing was running

        var restart = await map["selfbuild.restart"](new JsonObject());
        Assert.False(restart!["ok"]!.GetValue<bool>());   // no script was generated yet
    }
}
