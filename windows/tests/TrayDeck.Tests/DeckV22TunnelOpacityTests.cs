using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;
using TrayDeck.Core.Engine;
using TrayDeck.Core.Protocol;
using TrayDeck.Core.Security;

namespace TrayDeck.Tests;

/// <summary>
/// The security claim of v2.2.0, tested rather than asserted: a relay that terminates TLS — exactly what a tunnel
/// provider does at its edge — still sees only e2ee.data frames with a counter and ciphertext. The proxy below accepts
/// TLS from the deck, opens TLS to the engine, forwards bytes verbatim, and records everything it can read in between.
/// The run fails if a message type, a tile id or the host name appears in that plaintext.
/// </summary>
public sealed class DeckV22TunnelOpacityTests : IAsyncLifetime
{
    private readonly TempDir _dir = new();
    private RecordingPlatform _plat = null!;
    private EngineHost _e = null!;
    private int _port;
    private RelayProxy _proxy = null!;

    public async Task InitializeAsync()
    {
        _plat = new RecordingPlatform(_dir.Path);
        _port = DeckV22RemoteTests.FreePort();
        _e = new EngineHost(_plat, new EngineOptions { DataRoot = _dir.Path, Port = _port, LoopbackOnly = true, EnableMdns = false });
        _e.Server.HeartbeatInterval = TimeSpan.FromSeconds(1);
        await _e.StartAsync();
        _proxy = new RelayProxy(_port);
        await _proxy.StartAsync();
    }

    public async Task DisposeAsync()
    {
        await _proxy.DisposeAsync();
        await _e.DisposeAsync();
        _dir.Dispose();
    }

    [Fact(DisplayName = "V22 E2EE — TLS를 종료하는 중계자(=터널 제공자)는 명령 내용을 볼 수 없다")]
    public async Task RelaySeesOnlyCiphertext()
    {
        var client = new TestDeckClient(_proxy.Port, _proxy.Pin);
        await using var _c = client;
        var deviceId = "dev-opaque-1";
        var t = _e.Pairing.Start();
        var claim = await client.PostAsync("/v1/pair/claim", new JsonObject { ["pairingId"] = t.PairingId, ["nonce"] = t.Nonce, ["deviceId"] = deviceId, ["deviceName"] = "Opaque Tab" });
        Assert.True(_e.Pairing.Decide(claim["claimId"]!.ToString(), true));
        var st = await client.PostAsync("/v1/pair/status", new JsonObject { ["claimId"] = claim["claimId"]!.ToString(), ["claimSecret"] = claim["claimSecret"]!.ToString() });
        var token = st["deviceToken"]!.ToString();
        await client.ConnectAsync(deviceId, token, e2ee: true, salt: st["e2eeSalt"]?.ToString());
        await client.WaitFor(MessageTypes.ProfileManifest, timeoutMs: 10000);
        await client.SendAsync(MessageTypes.PageSelect, new JsonObject { ["pageId"] = "main" });
        await Task.Delay(300);

        var seen = _proxy.CapturedText();
        Assert.Contains("e2ee.data", seen);                       // the relay does see that encrypted frames exist
        Assert.DoesNotContain("profile.manifest", seen);          // …but not which messages they are
        Assert.DoesNotContain("page.select", seen);
        Assert.DoesNotContain("main-mic", seen);
        Assert.DoesNotContain("\"tileId\"", seen);
        Assert.DoesNotContain("TRAY Control Deck", seen);
        // Pairing itself is a short TLS exchange before any session key exists, so the relay does see the device name
        // there (documented in docs/threat-model.md; pairing on the LAN avoids it). After the handshake the only
        // readable JSON is the ephemeral public keys, which carry no session key.

        Assert.True(_proxy.BytesIn > 1000 && _proxy.BytesOut > 1000, $"relay forwarded {_proxy.BytesIn}/{_proxy.BytesOut} bytes");
    }

    /// <summary>A TLS-terminating relay: the deck sees it as the server, it sees the engine as the client, and it records the plaintext in between.</summary>
    private sealed class RelayProxy : IAsyncDisposable
    {
        private readonly int _upstreamPort;
        private readonly TcpListener _listener;
        private readonly X509Certificate2 _cert;
        private readonly CancellationTokenSource _cts = new();
        private readonly List<byte> _captured = [];
        private readonly object _lock = new();
        private Task? _loop;
        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
        public string Pin { get; }
        public long BytesIn, BytesOut;

        public RelayProxy(int upstreamPort)
        {
            _upstreamPort = upstreamPort;
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            using var rsa = RSA.Create(2048);
            var req = new CertificateRequest("CN=tunnel-relay.local", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var san = new SubjectAlternativeNameBuilder();
            san.AddDnsName("tunnel-relay.local");
            req.CertificateExtensions.Add(san.Build());
            _cert = X509CertificateLoader.LoadPkcs12(
                req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(2)).Export(X509ContentType.Pfx),
                null,
                X509KeyStorageFlags.Exportable);
            Pin = Convert.ToBase64String(SHA256.HashData(_cert.PublicKey.ExportSubjectPublicKeyInfo()));
        }

        public Task StartAsync() { _loop = Task.Run(AcceptLoopAsync); return Task.CompletedTask; }

        public string CapturedText() { lock (_lock) return Encoding.UTF8.GetString(_captured.ToArray()); }

        private async Task AcceptLoopAsync()
        {
            while (!_cts.IsCancellationRequested)
            {
                TcpClient c;
                try { c = await _listener.AcceptTcpClientAsync(_cts.Token); } catch { return; }
                _ = Task.Run(() => HandleAsync(c));
            }
        }

        private async Task HandleAsync(TcpClient down)
        {
            using var _d = down;
            var up = new TcpClient();
            try
            {
                await up.ConnectAsync(IPAddress.Loopback, _upstreamPort);
                using var downSsl = new SslStream(down.GetStream(), false);
                using var upSsl = new SslStream(up.GetStream(), false, (_, _, _, _) => true);
                await downSsl.AuthenticateAsServerAsync(_cert, false, System.Security.Authentication.SslProtocols.Tls12 | System.Security.Authentication.SslProtocols.Tls13, false);
                await upSsl.AuthenticateAsClientAsync("traydeck.local");
                var a = PumpAsync(downSsl, upSsl, up: false);
                var b = PumpAsync(upSsl, downSsl, up: true);
                await Task.WhenAny(a, b);
                try { downSsl.Close(); } catch { }
            }
            catch { }
            finally { try { up.Dispose(); } catch { } }
        }

        private async Task PumpAsync(Stream from, Stream to, bool up)
        {
            var buf = new byte[16 * 1024];
            try
            {
                while (true)
                {
                    int n = await from.ReadAsync(buf, _cts.Token);
                    if (n <= 0) break;
                    lock (_lock)
                    {
                        _captured.AddRange(buf.AsSpan(0, n).ToArray());
                        if (up) BytesOut += n; else BytesIn += n;
                    }
                    await to.WriteAsync(buf.AsMemory(0, n), _cts.Token);
                }
            }
            catch { }
        }

        public async ValueTask DisposeAsync()
        {
            try { _cts.Cancel(); } catch { }
            try { _listener.Stop(); } catch { }
            var l = _loop; if (l is not null) try { await l.WaitAsync(TimeSpan.FromSeconds(1)); } catch { }
            _cert.Dispose();
        }
    }
}
