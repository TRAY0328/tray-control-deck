using System.Security.Cryptography;
using System.Text;

namespace TrayDeck.Core.Security;

/// <summary>
/// v2.1.1 (GHSA-fh2c-vcjp-wrmf): the rule set that keeps the browser Studio API (<c>/api/studio</c>) reachable only by the
/// browser window the engine itself opened, and unusable from a page that is not that window.
///
/// Three independent checks, all of which must pass for a state-changing call:
///   · the TCP peer is loopback,
///   · the <c>Host</c> header names this machine and this port (a DNS-rebinding page arrives with its own host name),
///   · the call carries the per-boot studio token (header or HttpOnly SameSite=Strict cookie), and an <c>Origin</c> /
///     <c>Referer</c>, when present, names this machine too.
/// The token is created once per engine process and never written to disk.
/// </summary>
public static class StudioGuard
{
    public const string HeaderName = "X-Tray-Studio-Token";
    public const string CookieName = "tray_studio_session";
    public const string QueryName = "t";

    private static readonly HashSet<string> LoopbackNames = new(StringComparer.OrdinalIgnoreCase) { "localhost", "127.0.0.1", "::1", "[::1]" };

    /// <summary>A 32-byte random token in base64url (43 chars).</summary>
    public static string NewToken() => CryptoUtil.RandomB64Url(32);

    /// <summary>Length-independent, allocation-free compare so a wrong token learns nothing from timing.</summary>
    public static bool FixEquals(string? a, string? b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
        var x = Encoding.UTF8.GetBytes(a);
        var y = Encoding.UTF8.GetBytes(b);
        return x.Length == y.Length && CryptographicOperations.FixedTimeEquals(x, y);
    }

    /// <summary>Host names this engine answers to: loopback, the machine name, and its LAN addresses. Port must match.</summary>
    public static bool IsAllowedHost(string? hostHeader, int port, IEnumerable<string>? localAddresses = null)
    {
        if (string.IsNullOrWhiteSpace(hostHeader)) return false;
        var host = hostHeader.Trim();
        var hostPort = -1;
        if (host.StartsWith("[", StringComparison.Ordinal))
        {
            var end = host.IndexOf(']');
            if (end < 0) return false;
            var tail = host[(end + 1)..];
            if (tail.StartsWith(':') && int.TryParse(tail[1..], out var p)) hostPort = p;
            host = host[..(end + 1)];
        }
        else
        {
            var colon = host.LastIndexOf(':');
            if (colon > 0 && host.IndexOf(':') == colon)
            {
                if (int.TryParse(host[(colon + 1)..], out var p)) hostPort = p;
                host = host[..colon];
            }
        }
        if (hostPort != port) return false;
        if (LoopbackNames.Contains(host)) return true;
        var names = new List<string>();
        try { names.Add(Environment.MachineName); } catch { }
        try { names.Add(System.Net.Dns.GetHostName()); } catch { }
        if (localAddresses is not null)
            foreach (var a in localAddresses) names.Add(a.StartsWith('[') ? a : (a.Contains(':') ? "[" + a + "]" : a));
        return names.Any(n => !string.IsNullOrWhiteSpace(n) && string.Equals(n, host, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>An <c>Origin</c>/<c>Referer</c> from this machine (any scheme the local listener uses) and this port.</summary>
    public static bool IsAllowedOrigin(string? origin, int port, IEnumerable<string>? localAddresses = null)
    {
        if (string.IsNullOrWhiteSpace(origin)) return false;
        if (!Uri.TryCreate(origin.Trim(), UriKind.Absolute, out var u)) return false;
        if (u.Scheme is not ("https" or "http" or "wss" or "ws")) return false;
        if (u.Port != port) return false;
        var host = u.Host;
        if (LoopbackNames.Contains(host) || LoopbackNames.Contains("[" + host + "]")) return true;
        var names = new List<string>();
        try { names.Add(Environment.MachineName); } catch { }
        try { names.Add(System.Net.Dns.GetHostName()); } catch { }
        if (localAddresses is not null) names.AddRange(localAddresses);
        return names.Any(n => !string.IsNullOrWhiteSpace(n) && string.Equals(n, host, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Host of an absolute URL without parsing failures (used for the Referer fallback).</summary>
    public static string? OriginOf(string? url) =>
        Uri.TryCreate(url ?? "", UriKind.Absolute, out var u) ? u.GetLeftPart(UriPartial.Authority) : null;

    /// <summary>
    /// The full gate for one Studio request. <paramref name="isLoopbackPeer"/> comes from the TCP connection.
    /// Returns null when the call may proceed, otherwise the refusal reason (for the log, not the response body).
    /// </summary>
    public static string? Check(
        bool isLoopbackPeer, string? hostHeader, string? origin, string? referer,
        string? headerToken, string? cookieToken, string? queryToken, string expectedToken,
        int port, IEnumerable<string>? localAddresses, bool allowQueryToken)
    {
        if (!isLoopbackPeer) return "studio API is local only";
        if (!IsAllowedHost(hostHeader, port, localAddresses)) return "host header is not this machine";
        static string? NonEmpty(string? v) => string.IsNullOrWhiteSpace(v) ? null : v;
        var brought = NonEmpty(headerToken) ?? NonEmpty(cookieToken) ?? (allowQueryToken ? NonEmpty(queryToken) : null);
        if (!FixEquals(brought, expectedToken)) return "studio token missing or wrong";
        if (!string.IsNullOrWhiteSpace(origin) && !IsAllowedOrigin(origin, port, localAddresses)) return "cross-site origin refused";
        if (string.IsNullOrWhiteSpace(origin) && !string.IsNullOrWhiteSpace(referer) && !IsAllowedOrigin(referer, port, localAddresses))
            return "cross-site referer refused";
        return null;
    }

    /// <summary>A cookie value pulled out of the request's Cookie header without a full parser.</summary>
    public static string? ReadCookie(string? cookieHeader)
    {
        if (string.IsNullOrWhiteSpace(cookieHeader)) return null;
        foreach (var part in cookieHeader.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = part.IndexOf('=');
            if (eq <= 0) continue;
            if (string.Equals(part[..eq].Trim(), CookieName, StringComparison.Ordinal)) return part[(eq + 1)..].Trim();
        }
        return null;
    }

    public static string CookieValue(string token, int maxAgeSeconds = 12 * 3600) =>
        $"{CookieName}={token}; Path=/; HttpOnly; SameSite=Strict; Max-Age={maxAgeSeconds}";
}
