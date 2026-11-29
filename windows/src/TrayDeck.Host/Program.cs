// TRAY Control Deck — HOST for Linux and macOS (v1.5.0). Ships the same cross-platform engine core as the Windows
// build, serves the Studio page and the installable web deck over HTTPS, and keeps everything else identical:
// pairing, profiles, assets, actions, macros, automation and the deck protocol.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using TrayDeck.Core.Engine;
using TrayDeck.Core.Network;
using TrayDeck.Core.Protocol;
using TrayDeck.Platform.Unix;

var map = args.Select(a => a.Split('=', 2)).ToDictionary(a => a[0].TrimStart('-'), a => a.Length > 1 ? a[1] : "true");
if (map.ContainsKey("help") || map.ContainsKey("h"))
{
    Console.WriteLine("""
TRAY Control Deck host (Linux/macOS)

  --data=<dir>        data folder (default: ~/.local/share/tray-control-deck)
  --port=<port>       deck/Studio HTTPS port (default: 43728)
  --no-mdns           do not advertise _traydeck._tcp
  --no-browser        do not open the Studio page
  --auto-approve      auto-approve pairing (development only)
  --print-qr          print the pairing payload as JSON
""");
    return;
}

var data = map.GetValueOrDefault("data", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "tray-control-deck"));
Directory.CreateDirectory(data);
var port = int.Parse(map.GetValueOrDefault("port", ProtocolInfo.DefaultPort.ToString()));
var platform = new UnixPlatform(data);

// The engine's own folders hold the browser surfaces that the build copies next to the binary.
Directory.CreateDirectory(DeckServer.StudioRoot);
Directory.CreateDirectory(DeckServer.WebDeckRoot);

await using var engine = new EngineHost(platform, new EngineOptions
{
    DataRoot = data,
    Port = port,
    EnableMdns = !map.ContainsKey("no-mdns"),
    AutoApprovePairing = map.ContainsKey("auto-approve") ? _ => true : null,
});
await engine.StartAsync();

var os = RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? "macOS" : "Linux";
var addrs = NetUtil.LanAddresses().ToList();
Console.WriteLine($"TRAY Control Deck {ProtocolInfo.AppVersion} on {os} — engine listening on port {engine.Server.Port} ({engine.Server.StartError ?? "ok"})");
Console.WriteLine($"  Studio : https://{(addrs.FirstOrDefault() ?? "127.0.0.1")}:{engine.Server.Port}/studio/");
Console.WriteLine($"  Web deck: https://{(addrs.FirstOrDefault() ?? "127.0.0.1")}:{engine.Server.Port}/deck/   (iPhone/iPad: add to home screen)");
Console.WriteLine($"  Data    : {data}");

var ticket = engine.Pairing.Start();
Console.WriteLine($"  Pairing code: {ticket.ShortCode[..5]}-{ticket.ShortCode[5..]}  (expires {ticket.ExpiresAtUtc.ToLocalTime():HH:mm})");
if (map.ContainsKey("print-qr")) Console.WriteLine("QR_PAYLOAD " + EngineIpc.QrPayload(engine, ticket).ToJsonString());

if (!map.ContainsKey("no-browser") && !OperatingSystem.IsWindows())
    try
    {
        var url = $"https://127.0.0.1:{engine.Server.Port}/studio/";
        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) Process.Start("open", url);
        else Process.Start(new ProcessStartInfo("xdg-open", url) { UseShellExecute = false });
    }
    catch (Exception ex) { Console.WriteLine($"  (open the Studio URL in a browser: {ex.Message})"); }

var done = new TaskCompletionSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; done.TrySetResult(); };
AppDomain.CurrentDomain.ProcessExit += (_, _) => done.TrySetResult();
AppDomain.CurrentDomain.UnhandledException += (_, e) => Console.Error.WriteLine(e.ExceptionObject);
await done.Task;
Console.WriteLine("stopping…");
