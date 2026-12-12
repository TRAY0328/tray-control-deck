using System.Text.Json.Nodes;
using TrayDeck.Core.Diagnostics;
using TrayDeck.Core.Engine;
using TrayDeck.Core.Protocol;
using TrayDeck.Core.Security;
using TrayDeck.Core.Storage;

namespace TrayDeck.Core.Network.Remote;

/// <summary>
/// v2.2.0: decides how a deck that is not on the LAN reaches this PC, and keeps the status the Studio, the tray menu
/// and the deck all read. Three paths, in the order the deck prefers them:
/// <list type="number">
/// <item><b>LAN</b> — direct TLS to the engine (unchanged, lowest latency).</item>
/// <item><b>P2P</b> — a UDP invite (QR / copy-paste, no server) the deck punches toward; E2EE inside.</item>
/// <item><b>Tunnel</b> — an account-free cloudflared Quick Tunnel; E2EE inside, so Cloudflare relays ciphertext only.</item>
/// </list>
/// Nothing here contacts a service that belongs to this product: STUN is public infrastructure, the tunnel is
/// account-free Cloudflare, and the invite is exchanged by the two devices themselves.
/// </summary>
public sealed class RemoteAccessManager : IAsyncDisposable
{
    public const string SettingEnabled = "remote.enabled";
    public const string SettingPolicy = "remote.policy";
    public const string SettingCloudflared = "remote.cloudflaredPath";
    public const string SettingTunnelAuto = "remote.tunnel.auto";

    private readonly EngineHost _engine;
    private readonly SettingsStore _settings;
    private readonly Logger _log;
    private readonly AuditLog _audit;
    private readonly string _toolsDir;
    private readonly Func<int> _port;
    private readonly object _lock = new();
    private readonly CancellationTokenSource _cts = new();

    public CloudflaredTunnel Tunnel { get; private set; }
    public NatProfile? Nat { get; private set; }
    public string Policy { get; private set; } = "auto";
    public bool Enabled { get; private set; }
    public DateTime? EnabledUtc { get; private set; }
    public P2pInvite? Invite { get; private set; }
    public bool P2pListening => _p2p is not null;
    public string? LastError { get; private set; }
    public event Action? Changed;

    private P2pLink? _p2p;
    private byte[]? _p2pKey;
    private Task? _p2pWait;
    private Task? _natTask;
    private DateTime _inviteIssuedUtc;
    private static readonly TimeSpan DefaultInviteLifetime = TimeSpan.FromHours(12);

    public RemoteAccessManager(EngineHost engine)
    {
        _engine = engine;
        _settings = engine.Settings;
        _log = engine.Log;
        _audit = engine.Audit;
        _toolsDir = Path.Combine(engine.Options.DataRoot, "tools");
        _port = () => engine.Server.Port;
        Policy = _settings.Get(SettingPolicy, "auto");
        Enabled = _settings.Get(SettingEnabled, false);
        Tunnel = new CloudflaredTunnel(engine.Server.Port, _toolsDir) { ConfiguredBinary = _settings.Get<string?>(SettingCloudflared, null) };
        Tunnel.Changed += Raise;
    }

    private void Raise() { try { Changed?.Invoke(); } catch { } }

    /// <summary>The engine's port is only known after the listener starts; the tunnel must target that exact port.</summary>
    public void AttachPort(int port)
    {
        if (Tunnel.LocalPort == port) return;
        var previous = Tunnel;
        Tunnel = new CloudflaredTunnel(port, _toolsDir) { ConfiguredBinary = _settings.Get<string?>(SettingCloudflared, null) };
        Tunnel.Changed += Raise;
        if (previous.Status == TunnelStatus.Running) _ = RestartTunnelAsync();
    }

    public async Task StartAsync()
    {
        if (!Enabled) { Raise(); return; }
        EnabledUtc ??= DateTime.UtcNow;
        _natTask = Task.Run(ProbeNatAsync);
        var auto = _settings.Get(SettingTunnelAuto, true);
        if (auto) await EnsureTunnelAsync();
        Raise();
    }

    public async Task ProbeNatAsync()
    {
        try
        {
            Nat = await NatProbe.ProbeAsync(null, TimeSpan.FromSeconds(2), _cts.Token);
            _log.Info("remote", "NAT_PROBED", $"{Nat.KindId} p2pViable={Nat.P2pViable} rtt={Nat.RttMs}ms");
        }
        catch (Exception ex) { _log.Warn("remote", "NAT_PROBE_FAILED", ex.Message); }
        Raise();
    }

    public async Task<bool> EnsureTunnelAsync()
    {
        var bin = _settings.Get<string?>(SettingCloudflared, null);
        if (!string.IsNullOrEmpty(bin)) Tunnel.ConfiguredBinary = bin;
        if (Tunnel.Status is TunnelStatus.Running or TunnelStatus.Starting) return true;
        _log.Info("remote", "TUNNEL_START", $"port={_port()}");
        var ok = await Tunnel.StartAsync(_cts.Token);
        if (ok) _audit.Add("remote", "TUNNEL_RUNNING", "info", Tunnel.PublicUrl ?? "");
        else { LastError = Tunnel.LastError; _audit.Add("remote", "TUNNEL_FAILED", "warn", Tunnel.LastError ?? ""); }
        Raise();
        return ok;
    }

    public async Task RestartTunnelAsync()
    {
        await Tunnel.StopAsync();
        await EnsureTunnelAsync();
    }

    public async Task SetEnabledAsync(bool enabled)
    {
        Enabled = enabled;
        _settings.Set(SettingEnabled, enabled);
        EnabledUtc = enabled ? DateTime.UtcNow : null;
        _audit.Add("remote", enabled ? "REMOTE_ENABLED" : "REMOTE_DISABLED", "info", $"policy={Policy}");
        if (enabled) await StartAsync();
        else
        {
            await Tunnel.StopAsync();
            await RevokeInviteAsync();
            Nat = null;
        }
        Raise();
    }

    public void SetTunnelAutoStart(bool auto)
    {
        _settings.Set(SettingTunnelAuto, auto);
        Raise();
    }

    // ── P2P invite ─────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Opens a fresh punch socket, asks STUN for the public mapping, and returns the invite blob for a QR code. The
    /// invite carries its own one-use link key; the deck still has to pass device auth and the E2EE handshake, so the
    /// QR alone never grants control.
    /// </summary>
    public async Task<P2pInvite?> CreateInviteAsync(string? deviceId = null, TimeSpan? lifetime = null, CancellationToken ct = default)
    {
        await RevokeInviteAsync();
        var nonce = CryptoUtil.Random(16);
        var key = CryptoUtil.Random(32);
        var link = await P2pLink.BindAsync(nonce, key, 0, null, 0);
        try { await link.AddServerReflexiveAsync(null, 3478, TimeSpan.FromSeconds(2), ct); } catch { }
        var invite = link.Invite(_engine.Identity.HostId, deviceId ?? "", lifetime ?? DefaultInviteLifetime, StunClient.DefaultServers[0].Host);
        if (P2pSignaling.Encode(invite).Length > P2pSignaling.MaxEncodedLength)
            _log.Warn("remote", "INVITE_TOO_LARGE", "candidate list exceeds the QR budget");
        lock (_lock) { _p2p = link; _p2pKey = key; Invite = invite; _inviteIssuedUtc = DateTime.UtcNow; }
        _p2pWait = Task.Run(() => AcceptP2pPeerAsync(link, invite, ct));
        _audit.Add("remote", "P2P_INVITE_ISSUED", "info", $"candidates={invite.Candidates.Count} expires={invite.ExpiresUtc:O}");
        _log.Info("remote", "P2P_INVITE", $"candidates={string.Join(",", invite.Candidates.Select(c => c.Address + ":" + c.Port))}");
        Raise();
        return invite;
    }

    private async Task AcceptP2pPeerAsync(P2pLink link, P2pInvite invite, CancellationToken outer)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(outer, _cts.Token);
        try
        {
            var deadline = invite.ExpiresUtc;
            while (!cts.IsCancellationRequested && DateTime.UtcNow < deadline && ReferenceEquals(_p2p, link))
            {
                var remaining = deadline - DateTime.UtcNow;
                var waitFor = remaining < TimeSpan.FromSeconds(30) ? remaining : TimeSpan.FromSeconds(30);
                if (await link.WaitForPeerAsync(waitFor, cts.Token))
                {
                    // single use: the invite is spent the moment a peer completes the punch
                    lock (_lock) { if (ReferenceEquals(_p2p, link)) { _p2p = null; Invite = null; } }
                    _audit.Add("remote", "P2P_CONNECTED", "info", $"peer={link.PeerAddress}");
                    _log.Info("remote", "P2P_CONNECTED", link.PeerAddress ?? "?");
                    Raise();
                    await _engine.Server.AcceptLinkAsync(link, null, "p2p");
                    return;
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _log.Warn("remote", "P2P_ACCEPT_FAILED", ex.Message); }
        if (ReferenceEquals(_p2p, link)) await RevokeInviteAsync();
    }

    public async Task RevokeInviteAsync()
    {
        P2pLink? link;
        lock (_lock) { link = _p2p; _p2p = null; Invite = null; _p2pKey = null; }
        if (link is not null) await link.DisposeAsync();
        Raise();
    }

    public async Task StopAsync()
    {
        try { _cts.Cancel(); } catch { }
        await Tunnel.StopAsync();
        await RevokeInviteAsync();
        var t = _natTask; _natTask = null;
        if (t is not null) try { await t.WaitAsync(TimeSpan.FromSeconds(2)); } catch { }
    }

    // ── status for Studio / tray / deck ───────────────────────────────────────────────────────────────────────

    public JsonObject StatusJson()
    {
        var sessions = _engine.Server.Sessions.Where(s => s.Authenticated).ToList();
        var remoteSessions = sessions.Where(s => s.IsRemote).ToList();
        var invite = Invite;
        return new JsonObject
        {
            ["enabled"] = Enabled,
            ["policy"] = Policy,
            ["mode"] = ModeId,
            ["enabledAt"] = EnabledUtc?.ToString("O"),
            ["lastError"] = LastError,
            ["tunnel"] = new JsonObject
            {
                ["status"] = Tunnel.Status.ToString().ToLowerInvariant(),
                ["url"] = Tunnel.PublicUrl,
                ["restarts"] = Tunnel.Restarts,
                ["error"] = Tunnel.LastError,
                ["pid"] = Tunnel.ProcessId,
                ["binary"] = Tunnel.BinaryPath,
                ["downloadUrl"] = CloudflaredTunnel.DownloadUrl(),
                ["startedAt"] = Tunnel.StartedUtc?.ToString("O"),
            },
            ["p2p"] = new JsonObject
            {
                ["listening"] = P2pListening,
                ["invite"] = invite is null ? null : P2pSignaling.Encode(invite),
                ["candidates"] = invite is null ? 0 : invite.Candidates.Count,
                ["expiresAt"] = invite?.ExpiresUtc.ToString("O"),
                ["issuedAt"] = invite is null ? null : _inviteIssuedUtc.ToString("O"),
            },
            ["nat"] = Nat is null ? null : new JsonObject
            {
                ["kind"] = Nat.KindId, ["details"] = Nat.Details, ["rttMs"] = Nat.RttMs, ["p2pViable"] = Nat.P2pViable,
            },
            ["e2ee"] = new JsonObject
            {
                ["required"] = true,
                // v2.2.1: report the suite the last encrypted session actually negotiated, not the engine's preference.
                ["suite"] = sessions.LastOrDefault(s => s.E2ee is not null)?.E2ee?.Suite ?? E2eeSuite.Name,
                ["supported"] = new JsonArray(E2eeSuite.Supported.Select(x => (JsonNode)x).ToArray()),
                ["remoteSessions"] = remoteSessions.Count,
                ["encryptedSessions"] = sessions.Count(s => s.E2ee is not null),
                ["fingerprint"] = sessions.LastOrDefault(s => s.E2ee is not null)?.E2ee?.Fingerprint,
                ["sas"] = sessions.LastOrDefault(s => s.E2ee is not null)?.E2ee?.Sas,
                // same eight digits the deck shows — the value a person compares across the two screens
                ["code"] = sessions.LastOrDefault(s => s.E2ee is not null)?.E2ee?.ConfirmationCode(),
            },
            ["sessions"] = new JsonArray(sessions.Select(s => (JsonNode)new JsonObject
            {
                ["device"] = s.DeviceName, ["link"] = s.LinkMode, ["e2ee"] = s.E2ee is not null, ["suite"] = s.E2ee?.Suite,
                ["fingerprint"] = s.E2ee?.Fingerprint, ["code"] = s.E2ee?.ConfirmationCode(), ["encryptedSent"] = s.E2ee?.Sent, ["encryptedReceived"] = s.E2ee?.Received,
                ["replayRejected"] = s.E2ee?.ReplayRejected, ["tamperRejected"] = s.E2ee?.TamperRejected,
            }).ToArray()),
        };
    }

    public string ModeId => !Enabled ? "off" : Tunnel.Status == TunnelStatus.Running ? (P2pListening ? "p2p+tunnel" : "tunnel") : P2pListening ? "p2p" : Tunnel.Status is TunnelStatus.Failed or TunnelStatus.Missing ? "error" : "starting";

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        await Tunnel.DisposeAsync();
        _cts.Dispose();
    }
}
