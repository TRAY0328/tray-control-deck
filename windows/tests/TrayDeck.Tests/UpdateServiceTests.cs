using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using TrayDeck.Core.Update;

namespace TrayDeck.Tests;

/// <summary>
/// The in-app updater must pick the right file, never report an update when there is none, and never keep a file whose
/// SHA-256 does not match the manifest. These tests run the real parsing, selection and hashing code with a fake HTTP
/// handler, so the rules are checked without a network.
/// </summary>
public class UpdateServiceTests
{
    private const string Manifest = """
    {
      "ok": true, "schemaVersion": 1, "product": "TRAY Control Deck", "version": "1.5.0", "tag": "v1.5.0",
      "releaseUrl": "https://github.com/traydev0328/tray-control-deck/releases/tag/v1.5.0",
      "releaseNotesUrl": "https://github.com/traydev0328/tray-control-deck/releases/tag/v1.5.0",
      "targets": [
        { "id": "windows", "edition": "ko", "appName": "PC", "platform": "Windows", "packageId": null, "updateMode": "in_place",
          "version": "1.5.0", "fileName": "TRAY_Control_Deck_Setup.exe", "size": 10, "sha256": "aa", "downloadUrl": "https://example.invalid/ko.exe" },
        { "id": "windows-en", "edition": "en", "appName": "PC", "platform": "Windows", "packageId": null, "updateMode": "in_place",
          "version": "1.5.0", "fileName": "TRAY_Control_Deck_Setup_EN.exe", "size": 10, "sha256": "bb", "downloadUrl": "https://example.invalid/en.exe" },
        { "id": "tablet", "edition": "ko", "appName": "Tablet", "platform": "Android", "packageId": "com.tray.controldeck", "updateMode": "in_place",
          "version": "1.5.0", "fileName": "TRAY_Control_Deck_Tablet.apk", "size": 10, "sha256": "cc", "downloadUrl": "https://example.invalid/tablet.apk" },
        { "id": "phone", "edition": "ko", "appName": "Phone", "platform": "Android", "packageId": "com.tray.controldeck.phone", "updateMode": "separate_app",
          "version": "1.5.0", "fileName": "TRAY_Control_Deck_Phone.apk", "size": 10, "sha256": "dd", "downloadUrl": "https://example.invalid/phone.apk" }
      ]
    }
    """;

    [Fact]
    public void Parses_the_manifest_and_keeps_every_target()
    {
        var (m, err) = UpdateService.ParseManifest(Manifest);
        Assert.Null(err);
        Assert.NotNull(m);
        Assert.Equal("1.5.0", m!.Version);
        Assert.Equal(4, m.Targets.Count);
        Assert.True(m.Targets.Single(t => t.FileName.EndsWith("_EN.exe")).IsEnglishEdition);
        Assert.False(m.Targets.Single(t => t.FileName.EndsWith("Setup.exe")).IsEnglishEdition);
    }

    [Theory]
    [InlineData("1.4.0", "1.5.0", true)]
    [InlineData("1.5.0", "1.5.0", false)]
    [InlineData("1.5.1", "1.5.0", false)]
    [InlineData("v1.4.9", "v1.5.0", true)]
    public void Version_comparison_is_numeric(string current, string latest, bool newer) =>
        Assert.Equal(newer, UpdateService.IsNewer(current, latest));

    [Fact]
    public void Windows_edition_is_chosen_by_language()
    {
        var (m, _) = UpdateService.ParseManifest(Manifest);
        var (ko, en) = UpdateService.ChooseTarget(m!, "Windows", null, english: false);
        Assert.Equal("TRAY_Control_Deck_Setup.exe", ko!.FileName);
        Assert.Equal("TRAY_Control_Deck_Setup_EN.exe", en!.FileName);
        var (en2, ko2) = UpdateService.ChooseTarget(m!, "Windows", null, english: true);
        Assert.True(en2!.IsEnglishEdition);
        Assert.False(ko2!.IsEnglishEdition);
    }

    [Fact]
    public void Android_target_matches_the_package_id_of_the_installed_app()
    {
        var (m, _) = UpdateService.ParseManifest(Manifest);
        var (tablet, _) = UpdateService.ChooseTarget(m!, "Android", "com.tray.controldeck", english: false);
        var (phone, _) = UpdateService.ChooseTarget(m!, "Android", "com.tray.controldeck.phone", english: false);
        Assert.Equal("TRAY_Control_Deck_Tablet.apk", tablet!.FileName);
        Assert.Equal("TRAY_Control_Deck_Phone.apk", phone!.FileName);
    }

    [Fact]
    public async Task Check_reports_available_only_when_the_manifest_is_newer()
    {
        var svc = new UpdateService(new HttpClient(new FakeHandler(req =>
            req.RequestUri!.AbsolutePath.EndsWith("api/version")
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Manifest) }
                : new HttpResponseMessage(HttpStatusCode.NotFound))));
        var r = await svc.CheckAsync("1.4.0", "Windows", null, english: false, "https://example.invalid/api/version", CancellationToken.None);
        Assert.True(r.Ok);
        Assert.True(r.Available);
        Assert.Equal("TRAY_Control_Deck_Setup.exe", r.Target!.FileName);

        var same = await svc.CheckAsync("1.5.0", "Windows", null, english: false, "https://example.invalid/api/version", CancellationToken.None);
        Assert.True(same.Ok);
        Assert.False(same.Available);

    }

    [Fact]
    public async Task Download_verifies_the_hash_and_rejects_a_mismatch()
    {
        var bytes = Encoding.UTF8.GetBytes("this is the installer payload");
        var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var svc = new UpdateService(new HttpClient(new FakeHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) })));
        var dir = Path.Combine(Path.GetTempPath(), "traydeck-update-" + Guid.NewGuid().ToString("N"));
        try
        {
            var target = new UpdateTarget("windows", "ko", "PC", "Windows", null, "in_place", "1.5.0", "Setup.exe", bytes.Length, sha, "https://example.invalid/Setup.exe");
            var ok = await svc.DownloadAsync(target, dir, null, CancellationToken.None);
            Assert.True(ok.Ok, ok.Error);
            Assert.True(ok.Verified);
            Assert.Equal(sha, ok.Sha256);
            Assert.True(File.Exists(ok.Path));

            var bad = target with { Sha256 = new string('0', 64), FileName = "Bad.exe" };
            var res = await svc.DownloadAsync(bad, dir, null, CancellationToken.None);
            Assert.False(res.Ok);
            Assert.False(res.Verified);
            Assert.False(File.Exists(Path.Combine(dir, "Bad.exe")));
            Assert.False(File.Exists(Path.Combine(dir, "Bad.exe.part")));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public async Task Offline_manifest_is_reported_as_an_error_not_as_up_to_date()
    {
        var svc = new UpdateService(new HttpClient(new FakeHandler(_ => throw new HttpRequestException("no network"))));
        var r = await svc.CheckAsync("1.4.0", "Windows", null, english: false, "https://example.invalid/api/version", CancellationToken.None);
        Assert.False(r.Ok);
        Assert.False(r.Available);
        Assert.NotNull(r.Error);
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(respond(request));
    }
}
