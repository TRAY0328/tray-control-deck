using System.Diagnostics;
using System.Text.RegularExpressions;

namespace TrayDeck.Core.Network.Remote;

public enum TunnelStatus { Stopped, Missing, Starting, Running, Restarting, Failed }

/// <summary>
/// v2.2.0: an account-free Cloudflare Quick Tunnel (`cloudflared tunnel --url …`) as the fallback path when UDP
/// hole punching is blocked. cloudflared runs as a child of the engine, terminates TLS at Cloudflare's edge and
/// forwards to this PC's loopback listener; the deck still speaks E2EE inside, so Cloudflare only relays ciphertext.
///
/// Everything here is process life-cycle and URL handling: locate the binary, start it, read the assigned
/// <c>https://*.trycloudflare.com</c> name, probe readiness, restart with backoff if it dies, and never leave an
/// orphan process behind when the engine exits.
/// </summary>
public sealed class CloudflaredTunnel : IAsyncDisposable
{
    public const string DefaultDownloadBase = "https://github.com/cloudflare/cloudflared/releases/latest/download/";
    private static readonly Regex UrlRx = new(@"https://[a-z0-9][a-z0-9-]*\.trycloudflare\.com", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public int LocalPort { get; }
    public string ToolsDir { get; }
    public string? ConfiguredBinary { get; set; }
    public string? BinaryPath { get; private set; }
    public TunnelStatus Status { get; private set; } = TunnelStatus.Stopped;
    public string? PublicUrl { get; private set; }
    public string? LastError { get; private set; }
    public int Restarts { get; private set; }
    public string? LastLines { get; private set; }
    public DateTime? StartedUtc { get; private set; }
    public int? ProcessId { get; private set; }
    public TimeSpan StartupTimeout { get; set; } = TimeSpan.FromSeconds(30);
    public TimeSpan HealthInterval { get; set; } = TimeSpan.FromSeconds(30);
    public int MaxRestarts { get; set; } = 5;
    /// <summary>Called after the URL appears, disappears or the state changes (the remote card re-renders from it).</summary>
    public event Action? Changed;
    /// <summary>Test seam: the readiness probe (default: HTTPS GET {url}/v1/capabilities).</summary>
    public Func<string, CancellationToken, Task<bool>>? Probe { get; set; }

    private readonly object _lock = new();
    private Process? _process;
    private CancellationTokenSource? _cts;
    private Task? _pump, _monitor;
    private readonly List<string> _tail = [];
    private int _probeFailures;

    public CloudflaredTunnel(int localPort, string toolsDir)
    {
        LocalPort = localPort;
        ToolsDir = toolsDir;
    }

    public static string AssetName()
    {
        if (OperatingSystem.IsWindows()) return Environment.Is64BitOperatingSystem ? "cloudflared-windows-amd64.exe" : "cloudflared-windows-386.exe";
        if (OperatingSystem.IsMacOS()) return Environment.Is64BitProcess && System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "cloudflared-darwin-arm64.tgz" : "cloudflared-darwin-amd64.tgz";
        return System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "cloudflared-linux-arm64" : "cloudflared-linux-amd64";
    }

    public static string DownloadUrl() => DefaultDownloadBase + AssetName();

    /// <summary>Finds an installed cloudflared: the configured path, the engine's tools folder, then PATH.</summary>
    public string? LocateBinary()
    {
        var exe = OperatingSystem.IsWindows() ? "cloudflared.exe" : "cloudflared";
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(ConfiguredBinary)) candidates.Add(ConfiguredBinary!);
        candidates.Add(Path.Combine(ToolsDir, exe));
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            candidates.Add(Path.Combine(dir.Trim(), exe));
        foreach (var c in candidates)
        {
            try
            {
                if (!File.Exists(c)) continue;
                if (!OperatingSystem.IsWindows())
                {
                    // a downloaded asset may not carry the execute bit yet
                    var mode = File.GetUnixFileMode(c);
                    if ((mode & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) == 0)
                        File.SetUnixFileMode(c, mode | UnixFileMode.UserExecute | UnixFileMode.GroupExecute);
                }
                return Path.GetFullPath(c);
            }
            catch { }
        }
        return null;
    }

    public static string? ParseQuickTunnelUrl(string line)
    {
        var m = UrlRx.Match(line);
        return m.Success ? m.Value.ToLowerInvariant() : null;
    }

    public static IReadOnlyList<string> BuildArgs(int port, bool noTlsVerify = true)
    {
        // `tunnel --url` without a token creates a Quick Tunnel; --no-tls-verify is required because the engine's
        // certificate is self-signed; --no-autoupdate keeps a background service from replacing the binary mid-session.
        var args = new List<string> { "tunnel", "--url", $"https://127.0.0.1:{port}", "--no-autoupdate" };
        if (noTlsVerify) args.Add("--no-tls-verify");
        return args;
    }

    public async Task<bool> StartAsync(CancellationToken ct = default)
    {
        await StopAsync();
        var bin = LocateBinary();
        if (bin is null)
        {
            SetState(TunnelStatus.Missing, error: "cloudflared를 찾을 수 없습니다. 원격 카드에서 터널 엔진을 설치해 주세요.");
            return false;
        }
        BinaryPath = bin;
        var cts = new CancellationTokenSource();
        lock (_lock) { _cts = cts; PublicUrl = null; LastError = null; _tail.Clear(); }
        var psi = new ProcessStartInfo(bin)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in BuildArgs(LocalPort)) psi.ArgumentList.Add(a);
        try
        {
            var p = Process.Start(psi) ?? throw new InvalidOperationException("process did not start");
            lock (_lock) { _process = p; ProcessId = p.Id; }
            p.EnableRaisingEvents = true;
            p.Exited += (_, _) => OnProcessExited(p);
            SetState(TunnelStatus.Starting);
            _pump = Task.Run(() => PumpAsync(p, cts.Token));
        }
        catch (Exception ex)
        {
            SetState(TunnelStatus.Failed, error: "cloudflared 실행 실패: " + ex.Message);
            cts.Dispose();
            lock (_lock) _cts = null;
            return false;
        }

        // Wait for the public name (cloudflared prints it on stderr within a few seconds).
        var deadline = DateTime.UtcNow + StartupTimeout;
        while (DateTime.UtcNow < deadline && !cts.IsCancellationRequested)
        {
            if (PublicUrl is not null)
            {
                if (await WaitUntilReachableAsync(PublicUrl, cts.Token))
                {
                    StartedUtc = DateTime.UtcNow;
                    SetState(TunnelStatus.Running);
                    _monitor = Task.Run(() => MonitorAsync(cts.Token));
                    return true;
                }
            }
            if (Status is TunnelStatus.Failed or TunnelStatus.Stopped) return false;
            try { await Task.Delay(200, cts.Token); } catch { break; }
        }
        var reason = PublicUrl is null ? "cloudflared가 30초 안에 공개 주소를 주지 않았습니다." : "터널 주소가 응답하지 않습니다.";
        await StopAsync();
        SetState(TunnelStatus.Failed, reason);
        return false;
    }

    private async Task<bool> WaitUntilReachableAsync(string url, CancellationToken ct)
    {
        var probe = Probe ?? DefaultProbe;
        for (int i = 0; i < 10 && !ct.IsCancellationRequested; i++)
        {
            try { if (await probe(url, ct)) return true; } catch { }
            try { await Task.Delay(500, ct); } catch { return false; }
        }
        return false;
    }

    private async Task<bool> DefaultProbe(string url, CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        var r = await http.GetAsync(url.TrimEnd('/') + "/v1/capabilities", ct);
        return r.IsSuccessStatusCode;
    }

    private async Task PumpAsync(Process p, CancellationToken ct)
    {
        async Task Read(StreamReader r)
        {
            while (!ct.IsCancellationRequested)
            {
                string? line;
                try { line = await r.ReadLineAsync(ct); } catch { break; }
                if (line is null) break;
                lock (_lock)
                {
                    _tail.Add(line);
                    if (_tail.Count > 40) _tail.RemoveAt(0);
                    LastLines = string.Join('\n', _tail);
                }
                var url = ParseQuickTunnelUrl(line);
                if (url is not null && PublicUrl != url)
                {
                    PublicUrl = url;
                    Changed?.Invoke();
                }
            }
        }
        await Task.WhenAll(Read(p.StandardOutput), Read(p.StandardError));
    }

    private void OnProcessExited(Process p)
    {
        lock (_lock)
        {
            if (_process != p) return;
            _process = null;
            ProcessId = null;
        }
        var active = Status is TunnelStatus.Running or TunnelStatus.Starting;
        if (!active) return;
        LastError = $"cloudflared가 종료되었습니다 (code {SafeExitCode(p)}).";
        PublicUrl = null;
        SetState(TunnelStatus.Restarting);
        _ = Task.Run(RestartLoopAsync);
    }

    private static string SafeExitCode(Process p) { try { return p.ExitCode.ToString(); } catch { return "?"; } }

    private async Task RestartLoopAsync()
    {
        while (true)
        {
            var cts = _cts;
            if (cts is null || cts.IsCancellationRequested) return;
            if (Restarts >= MaxRestarts) { SetState(TunnelStatus.Failed, "터널이 반복해서 끊겨 자동 재시작을 멈췄습니다. 네트워크를 확인해 주세요."); return; }
            Restarts++;
            var wait = TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, Restarts)));
            try { await Task.Delay(wait, cts.Token); } catch { return; }
            var ok = await StartInnerAsync(cts.Token);
            if (ok) return;
        }
    }

    /// <summary>Restart without tearing down the cancellation source (the automatic path).</summary>
    private async Task<bool> StartInnerAsync(CancellationToken ct)
    {
        var bin = BinaryPath ?? LocateBinary();
        if (bin is null) { SetState(TunnelStatus.Missing, "cloudflared를 찾을 수 없습니다."); return false; }
        var psi = new ProcessStartInfo(bin) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in BuildArgs(LocalPort)) psi.ArgumentList.Add(a);
        try
        {
            var p = Process.Start(psi) ?? throw new InvalidOperationException("process did not start");
            lock (_lock) { _process = p; PublicUrl = null; ProcessId = p.Id; }
            p.EnableRaisingEvents = true;
            p.Exited += (_, _) => OnProcessExited(p);
            SetState(TunnelStatus.Starting);
            _ = Task.Run(() => PumpAsync(p, ct));
            var deadline = DateTime.UtcNow + StartupTimeout;
            while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
            {
                if (PublicUrl is { } url && await WaitUntilReachableAsync(url, ct))
                {
                    StartedUtc = DateTime.UtcNow;
                    SetState(TunnelStatus.Running);
                    return true;
                }
                await Task.Delay(250, ct);
            }
            LastError = "재시작한 터널이 응답하지 않습니다.";
            SetState(TunnelStatus.Restarting);
            return false;
        }
        catch (Exception ex)
        {
            LastError = "터널 재시작 실패: " + ex.Message;
            SetState(TunnelStatus.Restarting);
            return false;
        }
    }

    private async Task MonitorAsync(CancellationToken ct)
    {
        var probe = Probe ?? DefaultProbe;
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(HealthInterval, ct); } catch { return; }
            if (Status is not TunnelStatus.Running) return;
            var url = PublicUrl;
            if (url is null) continue;
            bool ok;
            try { ok = await probe(url, ct); } catch { ok = false; }
            if (ok) { _probeFailures = 0; continue; }
            if (++_probeFailures < 2) continue;
            _probeFailures = 0;
            LastError = "터널 응답이 끊겨 재시작합니다.";
            PublicUrl = null;
            SetState(TunnelStatus.Restarting);
            await KillProcessAsync();
            _ = Task.Run(RestartLoopAsync);
            return;
        }
    }

    public async Task StopAsync()
    {
        CancellationTokenSource? cts;
        lock (_lock) { cts = _cts; _cts = null; }
        try { cts?.Cancel(); } catch { }
        await KillProcessAsync();
        PublicUrl = null;
        ProcessId = null;
        StartedUtc = null;
        SetState(TunnelStatus.Stopped);
        cts?.Dispose();
        var m = _monitor; _monitor = null;
        if (m is not null) try { await m.WaitAsync(TimeSpan.FromSeconds(2)); } catch { }
    }

    private async Task KillProcessAsync()
    {
        Process? p;
        lock (_lock) { p = _process; _process = null; }
        if (p is null) return;
        try
        {
            if (!p.HasExited)
            {
                p.Kill(entireProcessTree: true);
                // give the OS a moment so the port is free for the next start
                try { await p.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(3)); } catch { }
            }
            p.Dispose();
        }
        catch { }
    }

    private void SetState(TunnelStatus status, string? error = null)
    {
        lock (_lock)
        {
            Status = status;
            if (error is not null) LastError = error;
        }
        Changed?.Invoke();
    }

    public async ValueTask DisposeAsync() => await StopAsync();
}
