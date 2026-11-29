using System.Text.Json;
using System.Text.Json.Nodes;
using TrayDeck.Core.Ipc;
using TrayDeck.Core.Model;
using TrayDeck.Core.Protocol;

namespace TrayDeck.Core.Engine;

/// <summary>
/// The Studio's request surface without WebView2. On Windows the Studio page talks to its WPF host over
/// <c>chrome.webview.postMessage</c>; on Linux/macOS (and any browser) the same page talks to these methods over HTTP.
/// The operation names and result shapes are identical to <c>TrayDeck.Studio.WebStudio.Handle</c>, and every engine call
/// goes through the very same IPC method table, so there is no second implementation of an operation.
/// File-picker operations are explicitly unavailable in browser mode (reported as such, never faked).
/// </summary>
public sealed class StudioBridge(EngineHost engine)
{
    private readonly Dictionary<string, IpcServer.Handler> _methods = EngineIpc.Build(engine);

    public JsonObject InitInfo() => new()
    {
        ["studioVersion"] = ProtocolInfo.AppVersion, ["protocol"] = ProtocolInfo.Version, ["defaultPort"] = ProtocolInfo.DefaultPort,
        ["startPage"] = "home", ["connected"] = true, ["browserMode"] = true,
        ["catalog"] = new JsonObject
        {
            ["actions"] = JsonSerializer.SerializeToNode(ActionCatalog.All, Json.Options),
            ["themes"] = JsonSerializer.SerializeToNode(BuiltinThemes.All(), Json.Options),
            ["themeIds"] = JsonSerializer.SerializeToNode(BuiltinThemes.Ids),
            ["tileKinds"] = JsonSerializer.SerializeToNode(TileKinds.All), ["controls"] = JsonSerializer.SerializeToNode(TileKinds.Controls),
        },
    };

    /// <summary>One Studio request. Throws for unknown ops; the HTTP layer turns that into {ok:false,error}.</summary>
    public async Task<JsonNode?> Handle(string op, JsonObject a, CancellationToken ct)
    {
        switch (op)
        {
            case "init": return InitInfo();
            case "engine.connect": return true;
            case "engine":
            {
                var method = a["method"]?.ToString() ?? throw new ArgumentException("method");
                if (!_methods.TryGetValue(method, out var handler)) throw new InvalidOperationException("unknown engine method " + method);
                return await handler(a["params"]?.DeepClone() as JsonObject ?? new JsonObject());
            }
            case "profile.validate":
            {
                var p = System.Text.Json.JsonSerializer.Deserialize<Profile>(a["profile"]!.ToJsonString(), Json.Options)!;
                return System.Text.Json.JsonSerializer.SerializeToNode(ProfileValidator.Validate(p), Json.Options);
            }
            case "qr":
            {
                using var gen = new QRCoder.QRCodeGenerator();
                using var data = gen.CreateQrCode(a["text"]!.ToString(), QRCoder.QRCodeGenerator.ECCLevel.M);
                var png = new QRCoder.PngByteQRCode(data).GetGraphic(12, [10, 14, 26], [255, 255, 255], true);
                return "data:image/png;base64," + Convert.ToBase64String(png);
            }
            case "dialog.open" or "dialog.save":
                throw new InvalidOperationException("file dialogs are only available in the Windows Studio; type the path instead");
            case "diag.export": return await ExportDiagnostics(a["path"]?.ToString(), a["mask"]?.GetValue<bool>() != false);
            case "shell.reveal": return null; // only the Windows host opens Explorer
            case "flush.done": return null;
            case "window.flash": return null;
            default: throw new InvalidOperationException("unknown request: " + op);
        }
    }

    private async Task<JsonNode?> ExportDiagnostics(string? path, bool mask)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("path");
        var status = await _methods["status.get"](new JsonObject());
        var doc = new JsonObject
        {
            ["exportedAt"] = DateTime.UtcNow.ToString("O"),
            ["status"] = status?.DeepClone(),
            ["sensors"] = (await _methods["sensors.health"](new JsonObject()))?.DeepClone(),
            ["devices"] = (await _methods["devices.list"](new JsonObject()))?.DeepClone(),
            ["logs"] = (await _methods["logs.tail"](new JsonObject { ["lines"] = 500 }))?.DeepClone(),
        };
        var text = doc.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        if (mask)
        {
            text = System.Text.RegularExpressions.Regex.Replace(text, @"\b(\d{1,3}\.){3}\d{1,3}\b", "x.x.x.x");
            text = System.Text.RegularExpressions.Regex.Replace(text, @"[A-Za-z0-9+/=]{32,}", "***");
        }
        await File.WriteAllTextAsync(path, text);
        return JsonValue.Create(true);
    }
}
