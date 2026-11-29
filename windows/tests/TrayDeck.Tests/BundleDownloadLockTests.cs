using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using TrayDeck.Core.Update;

namespace TrayDeck.Tests;

/// <summary>
/// Regression tests for the v2.0.0 OTA failure ("The process cannot access the file because it is being used by another
/// process") and for the v2.1.1 PC self-build updater.
///
/// The Windows bug was an ordering bug: the download stream was still open when <c>File.Move</c> renamed the .part file.
/// A test cannot reproduce Windows' sharing rules on Linux, so the invariant is checked on the running platform instead —
/// with FileShare.None (Windows) or /proc/self/fd (Linux) — and by asserting the file is finished and renameable.
/// </summary>
public class BundleDownloadLockTests
{
    private static BundleOffer Offer(byte[] payload, string name = "tray-deck-web-bundle-2.1.0.zip") => new(
        true, null, "2.0.0", "2.1.0", "2.0.0", true, false, name, payload.Length,
        Convert.ToHexStringLower(SHA256.HashData(payload)), "https://example.invalid/bundle.zip", 1, null);

    private sealed class HttpStub(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(respond(request));
    }

    private static HttpClient Client(byte[] payload, HttpStatusCode code = HttpStatusCode.OK) =>
        new(new HttpStub(_ => new HttpResponseMessage(code) { Content = new ByteArrayContent(payload) }));

    /// <summary>True when nobody in this process holds the file open (the state the rename needs).</summary>
    private static bool NoOpenHandle(string path)
    {
        if (OperatingSystem.IsLinux())
        {
            var target = Path.GetFullPath(path);
            try
            {
                foreach (var fd in Directory.EnumerateFiles("/proc/self/fd"))
                {
                    try { if (new FileInfo(fd).LinkTarget is { } link && Path.GetFullPath(link) == target) return false; }
                    catch { }
                }
            }
            catch { return true; }
            return true;
        }
        try
        {
            using var probe = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return true;
        }
        catch (IOException) { return false; }
    }

    [Fact]
    public async Task CopyHashedAsync_returns_with_the_write_handle_closed()
    {
        var dir = Path.Combine(Path.GetTempPath(), "traydeck-bundle-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            var payload = Encoding.UTF8.GetBytes(new string('a', 50_000));
            var part = Path.Combine(dir, "x.zip.part");
            await using var src = new MemoryStream(payload);
            var (hash, bytes) = await BundleManager.CopyHashedAsync(src, part, BundleManager.MaxBundleBytes, payload.Length, null, CancellationToken.None);
            Assert.Equal(payload.Length, bytes);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(payload)), hash);
            Assert.True(File.Exists(part));
            Assert.True(NoOpenHandle(part), "the .part file is still open, so File.Move would fail on Windows");
            // The rename the updater performs immediately afterwards must work.
            var final = Path.Combine(dir, "x.zip");
            BundleManager.MoveFileWithRetry(part, final);
            Assert.True(File.Exists(final));
            Assert.False(File.Exists(part));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public async Task CopyHashedAsync_closes_the_file_when_the_limit_is_hit()
    {
        var dir = Path.Combine(Path.GetTempPath(), "traydeck-bundle-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            var part = Path.Combine(dir, "big.zip.part");
            await using var src = new MemoryStream(new byte[4096]);
            await Assert.ThrowsAsync<InvalidDataException>(() => BundleManager.CopyHashedAsync(src, part, 1024, 0, null, CancellationToken.None));
            Assert.True(NoOpenHandle(part), "the stream must be released even when the download is aborted");
            File.Delete(part);   // would throw on Windows if the handle were still open
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public async Task Download_writes_the_final_file_and_leaves_no_part_file()
    {
        var payload = Encoding.UTF8.GetBytes("bundle payload");
        var mgr = new BundleManager(Path.Combine(Path.GetTempPath(), "traydeck-b-" + Guid.NewGuid().ToString("N")[..8]), "2.0.0", Client(payload));
        try
        {
            var (path, error) = await mgr.DownloadAsync(Offer(payload));
            Assert.Null(error);
            Assert.NotNull(path);
            Assert.Equal(payload, await File.ReadAllBytesAsync(path!));
            Assert.False(File.Exists(path + ".part"));
            Assert.True(NoOpenHandle(path!));
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(payload)), BundleManager.Sha256File(path!));
            // Renaming the downloaded file straight away is what Stage() does next.
            var moved = path + ".moved";
            BundleManager.MoveFileWithRetry(path!, moved);
            Assert.True(File.Exists(moved));
        }
        finally { try { Directory.Delete(mgr.Root, true); } catch { } }
    }

    [Fact]
    public async Task Download_replaces_an_existing_bundle_of_the_same_name()
    {
        var first = Encoding.UTF8.GetBytes("first payload");
        var second = Encoding.UTF8.GetBytes("second payload, longer");
        var root = Path.Combine(Path.GetTempPath(), "traydeck-b-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var a = new BundleManager(root, "2.0.0", Client(first));
            Assert.Null((await a.DownloadAsync(Offer(first))).error);
            var b = new BundleManager(root, "2.0.0", Client(second));
            var (path, error) = await b.DownloadAsync(Offer(second));
            Assert.Null(error);
            Assert.Equal(second, await File.ReadAllBytesAsync(path!));
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public async Task Download_reports_a_hash_mismatch_and_keeps_nothing()
    {
        var payload = Encoding.UTF8.GetBytes("payload");
        var mgr = new BundleManager(Path.Combine(Path.GetTempPath(), "traydeck-b-" + Guid.NewGuid().ToString("N")[..8]), "2.0.0", Client(payload));
        try
        {
            var (path, error) = await mgr.DownloadAsync(Offer(payload) with { Sha256 = new string('0', 64) });
            Assert.Null(path);
            Assert.Contains("SHA-256", error);
            Assert.False(File.Exists(Path.Combine(mgr.DownloadsDir, "tray-deck-web-bundle-2.1.0.zip")));
            Assert.False(File.Exists(Path.Combine(mgr.DownloadsDir, "tray-deck-web-bundle-2.1.0.zip.part")));
        }
        finally { try { Directory.Delete(mgr.Root, true); } catch { } }
    }

    [Fact]
    public async Task Stage_can_be_re_applied_over_the_same_version()
    {
        var dir = Path.Combine(Path.GetTempPath(), "traydeck-stage-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            var zip = Path.Combine(dir, "bundle.zip");
            WriteBundle(zip, "2.1.0");
            var mgr = new BundleManager(Path.Combine(dir, "root"), "2.0.0");
            var first = mgr.Stage(zip, "2.1.0");
            Assert.True(first.Ok, first.Error);
            var second = mgr.Stage(zip, "2.1.0");
            Assert.True(second.Ok, second.Error);
            Assert.True(Directory.Exists(Path.Combine(mgr.BundlesDir, "2.1.0")));
            Assert.Empty(new DirectoryInfo(mgr.BundlesDir).GetDirectories().Where(d => d.Name.StartsWith('.')));
            // Nothing of the previous copy may keep the folder locked or half-visible.
            Assert.True(File.Exists(Path.Combine(mgr.BundlesDir, "2.1.0", BundleManager.ManifestName)));
            Assert.True(mgr.Activate("2.1.0"));
            Assert.Equal("2.1.0", mgr.ActiveVersion);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    internal static void WriteBundle(string path, string version)
    {
        var files = new Dictionary<string, string>
        {
            ["bundle.json"] = "", ["deck/index.html"] = "<!doctype html><title>deck</title>",
        };
        var entries = new List<(string path, string sha, int bytes)>();
        foreach (var (name, text) in files.Where(f => f.Key != "bundle.json"))
            entries.Add((name, BundleManager.Sha256Bytes(Encoding.UTF8.GetBytes(text)), Encoding.UTF8.GetByteCount(text)));
        var manifest = new JsonObject
        {
            ["schemaVersion"] = 1, ["bundleId"] = "test-" + version, ["version"] = version, ["minNativeVersion"] = "2.0.0",
            ["createdAt"] = "2026-01-01T00:00:00Z", ["entry"] = "deck/index.html",
            ["files"] = new JsonArray(entries.Select(e => (JsonNode)new JsonObject { ["path"] = e.path, ["sha256"] = e.sha, ["bytes"] = e.bytes }).ToArray()),
        };
        files["bundle.json"] = manifest.ToJsonString();
        using var zipStream = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var zip = new ZipArchive(zipStream, ZipArchiveMode.Create);
        foreach (var (name, text) in files)
        {
            var entry = zip.CreateEntry(name);
            using var w = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            w.Write(text);
        }
    }
}
