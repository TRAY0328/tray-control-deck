using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using TrayDeck.Core.Engine;
using TrayDeck.Core.Platform;
using TrayDeck.Core.Security;

namespace TrayDeck.Core.Network;

/// <summary>
/// Browser surfaces served by the engine itself (v1.5.0): the Studio page and the installable web deck used by
/// iPhone/iPad (Safari "add to home screen") and by any desktop browser on Linux/macOS.
/// Both live under the same HTTPS listener as the deck protocol; the pages are read from
/// <c>{bin}/studio</c> and <c>{bin}/webdeck</c> that the build copies there.
///
/// v2.1.1 hardening (GHSA /deck/ file read, GHSA-fh2c-vcjp-wrmf):
///   · every static path goes through <see cref="PathGuard.ResolveUnderRoot"/>, so a rooted, UNC, drive-letter,
///     percent-encoded or <c>..</c> path — or a symlink pointing out of the folder — is a 404;
///   · <c>/api/studio</c> runs programs on this PC, so it is no longer "loopback IP means allowed": it needs the
///     per-boot studio token (injected into the page it served), a Host header naming this machine and a same-machine
///     Origin/Referer. A page from another site — or reached through DNS rebinding — fails all three.
/// </summary>
public sealed partial class DeckServer
{
    public static string StudioRoot { get; set; } = Path.Combine(AppContext.BaseDirectory, "studio");
    public static string WebDeckRoot { get; set; } = Path.Combine(AppContext.BaseDirectory, "webdeck");
    /// <summary>Enable the browser surfaces (on by default on non-Windows hosts; the Windows Studio is a WPF app).</summary>
    public bool ServeBrowserUi { get; set; } = OperatingSystem.IsLinux() || OperatingSystem.IsMacOS();

    /// <summary>Per-boot secret for <c>/api/studio</c>; never persisted, rotated by <see cref="RotateStudioToken"/>.</summary>
    public string StudioToken { get; private set; } = StudioGuard.NewToken();
    public void RotateStudioToken() => StudioToken = StudioGuard.NewToken();

    private static readonly string[] LanguageIds = ["ko", "en", "ja", "zh-CN"];

    private void MapWeb(WebApplication app, EngineHost host)
    {
        if (!ServeBrowserUi) return;
        var bridge = new StudioBridge(host);
        var types = new FileExtensionContentTypeProvider();
        types.Mappings[".webmanifest"] = "application/manifest+json; charset=utf-8";
        types.Mappings[".js"] = "text/javascript; charset=utf-8";
        types.Mappings[".css"] = "text/css; charset=utf-8";

        app.MapGet("/", () => Results.Redirect("/studio/"));

        // The web deck loads the same catalogue the apps use (keys, not sentences, travel).
        app.MapGet("/api/i18n/{lang}", (string lang) =>
            LanguageIds.Contains(lang, StringComparer.OrdinalIgnoreCase)
                ? Results.Text(I18n.I18nCatalog.Text(lang), "application/json; charset=utf-8")
                : Results.NotFound());

        // ── browser Studio: the same HTML as the Windows Studio, served with connect-src 'self' so it can reach /api
        // One handler for "/studio" and "/studio/" (routing treats a trailing slash as the same template, and a second
        // literal template would make the match ambiguous): no slash redirects so the page's relative URLs stay correct.
        app.MapGet("/studio", (HttpContext ctx) =>
        {
            if (ctx.Request.Path.Value?.EndsWith('/') != true) return Results.Redirect("/studio/");
            var path = Path.Combine(StudioRoot, "index.html");
            if (!File.Exists(path)) return Results.NotFound();
            // HttpOnly + SameSite=Strict ride along on same-origin XHR; the meta tag feeds the explicit header.
            ctx.Response.Headers.SetCookie = StudioGuard.CookieValue(StudioToken);
            return ServePage(path, types, browserStudio: true, StudioToken);
        });
        app.MapGet("/studio/{**file}", (string file) => ServeStaticUnder(StudioRoot, file, types));

        app.MapPost("/api/studio", async ctx =>
        {
            var refusal = CheckStudioRequest(ctx, allowQueryToken: false);
            if (refusal is not null) { await Deny(ctx, refusal); return; }
            if (!ctx.Request.HasJsonContentType()) { await Deny(ctx, "application/json required", 415); return; }
            JsonObject? body = null;
            try { body = await System.Text.Json.JsonSerializer.DeserializeAsync<JsonObject>(ctx.Request.Body); } catch { }
            if (body is null) { ctx.Response.StatusCode = 400; await ctx.Response.WriteAsJsonAsync(new { ok = false, error = "invalid JSON" }); return; }
            var id = body["id"]?.ToString() ?? "";
            var op = body["op"]?.ToString() ?? "";
            var args = body["args"] as JsonObject ?? new JsonObject();
            try
            {
                var result = await bridge.Handle(op, args, ctx.RequestAborted);
                await ctx.Response.WriteAsJsonAsync(new { id, ok = true, result });
            }
            catch (Exception ex)
            {
                await ctx.Response.WriteAsJsonAsync(new { id, ok = false, error = ex.Message });
            }
        });

        // Server-sent events: the same engine events the Windows host pushes to the page. EventSource cannot set a
        // header, so the page passes the token in the query string and the same Host/Origin rules still apply.
        app.MapGet("/api/studio/events", async ctx =>
        {
            var refusal = CheckStudioRequest(ctx, allowQueryToken: true);
            if (refusal is not null) { await Deny(ctx, refusal); return; }
            ctx.Response.Headers.ContentType = "text/event-stream";
            ctx.Response.Headers.CacheControl = "no-store";
            var queue = System.Threading.Channels.Channel.CreateBounded<JsonObject>(256);
            void OnEvent(EngineEvent ev) => queue.Writer.TryWrite(new JsonObject { ["event"] = ev.Type, ["body"] = ev.Body.DeepClone() });
            host.Events += OnEvent;
            try
            {
                while (!ctx.RequestAborted.IsCancellationRequested)
                {
                    var read = queue.Reader.ReadAsync(ctx.RequestAborted).AsTask();
                    var winner = await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(15), ctx.RequestAborted));
                    if (winner != read)
                    {
                        await ctx.Response.WriteAsync(": ping\n\n", ctx.RequestAborted);
                        await ctx.Response.Body.FlushAsync(ctx.RequestAborted);
                        continue;
                    }
                    var msg = await read;
                    await ctx.Response.WriteAsync("data: " + msg.ToJsonString() + "\n\n", ctx.RequestAborted);
                    await ctx.Response.Body.FlushAsync(ctx.RequestAborted);
                }
            }
            catch (OperationCanceledException) { }
            finally { host.Events -= OnEvent; }
        });

        // ── installable web deck (iOS/iPadOS PWA, desktop browsers)
        app.MapGet("/deck", (HttpContext ctx) =>
            ctx.Request.Path.Value?.EndsWith('/') == true
                ? ServePage(Path.Combine(WebDeckRoot, "index.html"), types, browserStudio: false, StudioToken)
                : Results.Redirect("/deck/"));
        app.MapGet("/deck/{**file}", (string file) => ServeStaticUnder(WebDeckRoot, file, types));
    }

    /// <summary>
    /// The gate for <c>/api/studio</c>. Peer address, Host header, token and Origin/Referer must all agree; returns the
    /// refusal reason or null when the request may be handled.
    /// </summary>
    private string? CheckStudioRequest(HttpContext ctx, bool allowQueryToken)
    {
        var peer = ctx.Connection.RemoteIpAddress;
        var isLoopback = peer is not null && (IPAddress.IsLoopback(peer) || (peer.IsIPv4MappedToIPv6 && IPAddress.IsLoopback(peer.MapToIPv4())));
        var locals = NetUtil.LanAddresses();
        return StudioGuard.Check(
            isLoopback,
            ctx.Request.Headers.Host.ToString(),
            ctx.Request.Headers.Origin.ToString(),
            ctx.Request.Headers.Referer.ToString(),
            ctx.Request.Headers[StudioGuard.HeaderName].ToString(),
            StudioGuard.ReadCookie(ctx.Request.Headers.Cookie.ToString()),
            allowQueryToken ? ctx.Request.Query[StudioGuard.QueryName].ToString() : null,
            StudioToken, Port, locals, allowQueryToken);
    }

    private static async Task Deny(HttpContext ctx, string reason, int status = 403)
    {
        ctx.Response.StatusCode = status;
        ctx.Response.Headers.CacheControl = "no-store";
        await ctx.Response.WriteAsJsonAsync(new { ok = false, error = reason });
    }

    /// <summary>A static file under <paramref name="root"/> only; anything else is a plain 404 (no path echoed back).</summary>
    private static IResult ServeStaticUnder(string root, string file, FileExtensionContentTypeProvider types)
    {
        var (full, error) = PathGuard.ResolveUnderRoot(root, file);
        if (full is null || error is not null) return Results.NotFound();
        return File.Exists(full) ? ServeFile(full, types) : Results.NotFound();
    }

    /// <summary>
    /// Serves a page; for the browser Studio the CSP is relaxed to allow same-origin XHR/SSE (the file itself is
    /// unchanged) and the studio token is injected as a meta tag — not an inline script, which the CSP would block.
    /// </summary>
    private static IResult ServePage(string path, FileExtensionContentTypeProvider types, bool browserStudio, string studioToken)
    {
        if (!File.Exists(path)) return Results.NotFound();
        if (!browserStudio) return ServeFile(path, types);
        var html = File.ReadAllText(path)
            .Replace("connect-src 'none'", "connect-src 'self'")
            .Replace("form-action 'none'", "form-action 'self'");
        const string head = "<head>";
        var meta = $"<meta name=\"tray-studio-token\" content=\"{studioToken}\">";
        var i = html.IndexOf(head, StringComparison.OrdinalIgnoreCase);
        html = i >= 0 ? html[..(i + head.Length)] + "\n" + meta + html[(i + head.Length)..] : meta + html;
        return Results.Text(html, "text/html; charset=utf-8", Encoding.UTF8);
    }

    private static IResult ServeFile(string path, FileExtensionContentTypeProvider types)
    {
        if (!types.TryGetContentType(path, out var mime)) mime = "application/octet-stream";
        return Results.File(path, mime, enableRangeProcessing: true);
    }
}
