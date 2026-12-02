using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace TrayDeck.Core.Network.Remote;

public sealed record StunMapping(IPEndPoint Mapped, IPEndPoint Local, int RttMs, string? Software);

/// <summary>
/// Minimal STUN (RFC 5389) client: one binding request, one response, the XOR-MAPPED-ADDRESS attribute decoded.
/// v2.2.0 uses it to (a) learn this PC's public mapping so the deck can try UDP hole punching, and (b) tell the user
/// whether P2P has a chance before falling back to the tunnel. No TURN, no relay, no account.
/// </summary>
public static class StunClient
{
    public static readonly (string Host, int Port)[] DefaultServers =
    [
        ("stun.cloudflare.com", 3478),
        ("stun.l.google.com", 19302),
    ];

    private const uint MagicCookie = 0x2112A442;
    private static readonly byte[] Magic = [0x21, 0x12, 0xA4, 0x42];

    public static byte[] BuildRequest(out byte[] transactionId)
    {
        transactionId = new byte[12];
        Random.Shared.NextBytes(transactionId);
        var msg = new byte[20];
        BinaryPrimitives.WriteUInt16BigEndian(msg.AsSpan(0), 0x0001);   // Binding request
        BinaryPrimitives.WriteUInt16BigEndian(msg.AsSpan(2), 0);        // no attributes
        BinaryPrimitives.WriteUInt32BigEndian(msg.AsSpan(4), MagicCookie);
        transactionId.CopyTo(msg, 8);
        return msg;
    }

    /// <summary>Sends one binding request and parses the success response. Returns null when nothing valid came back.</summary>
    public static async Task<StunMapping?> QueryAsync(string host, int port, TimeSpan timeout, UdpClient? client = null, CancellationToken ct = default)
    {
        var own = client is null;
        var udp = client ?? new UdpClient(AddressFamily.InterNetwork);
        try
        {
            if (own) udp.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
            IPAddress[] addresses;
            try { addresses = IPAddress.TryParse(host, out var literal) ? [literal] : await Dns.GetHostAddressesAsync(host, ct); }
            catch { return null; }
            var target = addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
            if (target is null) return null;
            var request = BuildRequest(out var txid);
            var started = Environment.TickCount64;
            await udp.SendAsync(request, new IPEndPoint(target, port), ct);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeout);
            while (true)
            {
                UdpReceiveResult r;
                try { r = await udp.ReceiveAsync(cts.Token); }
                catch (OperationCanceledException) { return null; }
                catch (SocketException) { return null; }
                if (!r.RemoteEndPoint.Address.Equals(target) || r.RemoteEndPoint.Port != port) continue;
                var parsed = Parse(r.Buffer, txid, udp.Client.LocalEndPoint as IPEndPoint, (int)(Environment.TickCount64 - started));
                if (parsed is not null) return parsed;
            }
        }
        finally
        {
            if (own) udp.Dispose();
        }
    }

    public static StunMapping? Parse(ReadOnlySpan<byte> msg, ReadOnlySpan<byte> expectedTxId, IPEndPoint? local, int rttMs)
    {
        if (msg.Length < 20) return null;
        if (BinaryPrimitives.ReadUInt32BigEndian(msg[4..8]) != MagicCookie) return null;
        if (!msg[8..20].SequenceEqual(expectedTxId)) return null;
        int type = BinaryPrimitives.ReadUInt16BigEndian(msg[0..2]);
        if (type != 0x0101) return null; // not a success response
        int length = BinaryPrimitives.ReadUInt16BigEndian(msg[2..4]);
        length = Math.Min(length, msg.Length - 20);
        IPEndPoint? mapped = null;
        string? software = null;
        int off = 20, end = 20 + length;
        while (off + 4 <= end)
        {
            int at = BinaryPrimitives.ReadUInt16BigEndian(msg[off..]);
            int len = BinaryPrimitives.ReadUInt16BigEndian(msg[(off + 2)..]);
            var value = msg.Slice(off + 4, Math.Min(len, end - off - 4));
            switch (at)
            {
                case 0x0020: mapped = DecodeAddress(value, xor: true, msg[8..20]); break;
                case 0x0001 when mapped is null: mapped = DecodeAddress(value, xor: false, default); break;
                case 0x0009: return null; // error response
                case 0x8022: software = System.Text.Encoding.UTF8.GetString(value).TrimEnd('\0'); break;
            }
            off += 4 + ((len + 3) & ~3);
        }
        if (mapped is null || local is null) return null;
        return new StunMapping(mapped, local, rttMs, software);
    }

    private static IPEndPoint? DecodeAddress(ReadOnlySpan<byte> v, bool xor, ReadOnlySpan<byte> txid)
    {
        if (v.Length < 8) return null;
        int family = v[1];
        int port = BinaryPrimitives.ReadUInt16BigEndian(v[2..4]);
        if (xor) port ^= 0x2112;
        if (family == 0x01)
        {
            var addr = v.Slice(4, 4).ToArray();
            if (xor) for (int i = 0; i < 4; i++) addr[i] ^= Magic[i];
            return new IPEndPoint(new IPAddress(addr), port);
        }
        if (family == 0x02 && v.Length >= 20)
        {
            var addr = v.Slice(4, 16).ToArray();
            if (xor) { for (int i = 0; i < 4; i++) addr[i] ^= Magic[i]; for (int i = 0; i < 12; i++) addr[4 + i] ^= txid[i]; }
            return new IPEndPoint(new IPAddress(addr), port);
        }
        return null;
    }
}

public enum NatType { Blocked, OpenInternet, ConeNat, SymmetricNat, Unknown }

public sealed record NatProfile(NatType Kind, string Details, int RttMs, bool P2pViable)
{
    public string KindId => Kind switch
    {
        NatType.Blocked => "blocked",
        NatType.OpenInternet => "open",
        NatType.ConeNat => "cone",
        NatType.SymmetricNat => "symmetric",
        _ => "unknown",
    };
}

/// <summary>
/// Classifies the local NAT by comparing the mappings one socket gets toward two different STUN servers and the
/// mapping a second socket gets toward the first server: a mapping that changes with the destination (or with the
/// local port) is a symmetric NAT, where UDP hole punching needs a relay and the cloudflared fallback is the honest
/// answer. Only compares mappings — it never contacts the peer.
/// </summary>
public static class NatProbe
{
    public static async Task<NatProfile> ProbeAsync(IReadOnlyList<(string Host, int Port)>? servers = null, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        servers ??= StunClient.DefaultServers;
        var to = timeout ?? TimeSpan.FromSeconds(2);
        if (servers.Count == 0) return new NatProfile(NatType.Unknown, "STUN 서버가 설정되지 않았습니다.", 0, false);
        using var a = new UdpClient(AddressFamily.InterNetwork);
        a.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
        var first = await StunClient.QueryAsync(servers[0].Host, servers[0].Port, to, a, ct);
        if (first is null) return new NatProfile(NatType.Blocked, $"STUN 응답 없음 ({servers[0].Host}). UDP가 막혀 있을 수 있습니다.", 0, false);
        var sameLocal = new List<IPEndPoint> { first.Mapped };
        if (servers.Count > 1)
        {
            // Same socket, different destination: a cone NAT keeps one mapping, an endpoint-dependent (symmetric) NAT
            // gives a different public port for each destination. A different local socket always maps differently, so
            // it says nothing about the NAT type and is not compared here.
            var other = await StunClient.QueryAsync(servers[1].Host, servers[1].Port, to, a, ct);
            if (other is not null) sameLocal.Add(other.Mapped);
        }

        if (sameLocal[0].Address.Equals(first.Local.Address) && sameLocal[0].Port == first.Local.Port)
            return new NatProfile(NatType.OpenInternet, "공인 IP가 PC에 직접 할당되어 있습니다.", first.RttMs, true);
        var distinct = sameLocal.Select(m => m.Port).Distinct().Count();
        if (distinct > 1)
            return new NatProfile(NatType.SymmetricNat,
                $"목적지/포트에 따라 공인 매핑이 달라집니다({string.Join(" → ", sameLocal.Select(m => m.ToString()))}). UDP 홀펀칭이 실패할 가능성이 높아 터널로 전환합니다.",
                first.RttMs, false);
        return new NatProfile(NatType.ConeNat,
            $"공인 매핑이 일정합니다({sameLocal[0]}). UDP 홀펀칭을 시도할 수 있습니다.", first.RttMs, true);
    }
}
