using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

namespace TrayDeck.Core.Network;

/// <summary>
/// Browser surfaces served by the engine itself (v1.5.0): the Studio page and the installable web deck used by
/// iPhone/iPad (Safari "add to home screen") and by any desktop browser on Linux/macOS.
/// Both live under the same HTTPS listener as the deck protocol; the pages are read from
/// <c>{bin}/studio</c> and <c>{bin}/webdeck</c> that the build copies there.
/// </summary>
public sealed partial class DeckServer
{
    public static string StudioRoot { get; set; } = Path.Combine(AppContext.BaseDirectory, "studio");
    public static string WebDeckRoot { get; set; } = Path.Combine(AppContext.BaseDirectory, "webdeck");
    /// <summary>Enable the browser surfaces (on by default on non-Windows hosts; the Windows Studio is a WPF app).</summary>
    public bool ServeBrowserUi { get; set; } = OperatingSystem.IsLinux() || OperatingSystem.IsMacOS();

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
            Results.Text(I18n.I18nCatalog.Text(lang), "application/json; charset=utf-8"));

        // ── browser Studio: the same HTML as the Windows Studio, served with connect-src 'self' so it can reach /api
        app.MapGet("/studio", () => Results.Redirect("/studio/"));
        app.MapGet("/studio/", () => ServePage(System.IO.Path.Combine(StudioRoot, "index.html"), types, browserStudio: true));
        app.MapGet("/studio/{**file}", (string file) =>
        {
            var safe = file.Replace('\\', '/');
            if (safe.Contains("..", StringComparison.Ordinal)) return Results.NotFound();
            var full = System.IO.Path.Combine(StudioRoot, safe);
            return System.IO.File.Exists(full) ? ServeFile(full, types) : Results.NotFound();
        });

        app.MapPost("/api/studio", async ctx =>
        {
            if (ctx.Connection.RemoteIpAddress is { } ip && !System.Net.IPAddress.IsLoopback(ip))
            {
                // The Studio can change everything on this PC; only this machine may talk to it.
                ctx.Response.StatusCode = 403;
                await ctx.Response.WriteAsJsonAsync(new { ok = false, error = "studio API is local only" });
                return;
            }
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

        // Server-sent events: the same engine events the Windows host pushes to the page
        app.MapGet("/api/studio/events", async ctx =>
        {
            if (ctx.Connection.RemoteIpAddress is { } ip && !System.Net.IPAddress.IsLoopback(ip)) { ctx.Response.StatusCode = 403; return; }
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
        app.MapGet("/deck", () => Results.Redirect("/deck/"));
        app.MapGet("/deck/", () => ServePage(System.IO.Path.Combine(WebDeckRoot, "index.html"), types, browserStudio: false));
        app.MapGet("/deck/{**file}", (string file) =>
        {
            var safe = file.Replace('\\', '/');
            if (safe.Contains("..", StringComparison.Ordinal)) return Results.NotFound();
            var full = System.IO.Path.Combine(WebDeckRoot, safe);
            return System.IO.File.Exists(full) ? ServeFile(full, types) : Results.NotFound();
        });
    }

    /// <summary>Serves a page; for the browser Studio the CSP is relaxed to allow same-origin XHR/SSE (the file itself is unchanged).</summary>
    private static IResult ServePage(string path, FileExtensionContentTypeProvider types, bool browserStudio)
    {
        if (!System.IO.File.Exists(path)) return Results.NotFound();
        if (!browserStudio) return ServeFile(path, types);
        var html = System.IO.File.ReadAllText(path)
            .Replace("connect-src 'none'", "connect-src 'self'")
            .Replace("form-action 'none'", "form-action 'self'");
        return Results.Text(html, "text/html; charset=utf-8", Encoding.UTF8);
    }

    private static IResult ServeFile(string path, FileExtensionContentTypeProvider types)
    {
        if (!types.TryGetContentType(path, out var mime)) mime = "application/octet-stream";
        return Results.File(path, mime, enableRangeProcessing: true);
    }
}
