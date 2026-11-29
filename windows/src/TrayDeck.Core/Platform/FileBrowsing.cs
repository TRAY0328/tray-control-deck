namespace TrayDeck.Core.Platform;

/// <summary>One place the remote file explorer can start from (Home, Desktop, Documents, Downloads, each drive).</summary>
public sealed record FsRoot(string Id, string Name, string Path, string Kind, long? FreeBytes = null, long? TotalBytes = null);

/// <summary>One entry in a folder listing.</summary>
public sealed record FsEntry(string Name, string Path, bool IsDir, long Size, long ModifiedMs, string? Ext, bool Hidden);

/// <summary>A bounded folder listing: the deck asks page by page so a folder with 20 000 files cannot freeze the tablet.</summary>
public sealed record FsListing(string Path, string Name, string? Parent, IReadOnlyList<FsEntry> Entries, int Total, bool Truncated);

/// <summary>A chunk of a file for the deck's "save to phone" download.</summary>
public sealed record FsChunk(byte[] Bytes, long Offset, long Total, string Mime);

/// <summary>
/// v2.1.0 remote file explorer + PC control. Read-only browsing plus an explicit "open on the PC" and a chunked
/// download; nothing here deletes, renames or writes a file. Every path is resolved through <see cref="PathGuard"/>,
/// so a deck can never walk out of the user's own folders with <c>..</c> or a device path.
/// </summary>
public interface IFileBrowser
{
    bool Supported { get; }
    /// <summary>The allowed starting points. A path outside every root is refused.</summary>
    IReadOnlyList<FsRoot> Roots();
    OpResult List(string path, int offset, int limit, out FsListing? listing);
    /// <summary>Opens a file with its default program on the PC (the user asked for it; never silent).</summary>
    OpResult Open(string path);
    /// <summary>Reads one chunk. <paramref name="maxBytes"/> is clamped to <see cref="MaxChunkBytes"/>.</summary>
    OpResult ReadChunk(string path, long offset, int maxBytes, out FsChunk? chunk);
    OpResult Stat(string path, out FsEntry? entry);

    public const int MaxChunkBytes = 512 * 1024;
    public const int MaxEntries = 2000;
    /// <summary>Files larger than this are refused for download (the deck shows the size instead).</summary>
    public const long MaxDownloadBytes = 512L * 1024 * 1024;
}

public sealed class UnsupportedFileBrowser : IFileBrowser
{
    public bool Supported => false;
    public IReadOnlyList<FsRoot> Roots() => [];
    public OpResult List(string path, int offset, int limit, out FsListing? listing) { listing = null; return OpResult.Unsupported("This platform has no file browser"); }
    public OpResult Open(string path) => OpResult.Unsupported("This platform has no file browser");
    public OpResult ReadChunk(string path, long offset, int maxBytes, out FsChunk? chunk) { chunk = null; return OpResult.Unsupported("This platform has no file browser"); }
    public OpResult Stat(string path, out FsEntry? entry) { entry = null; return OpResult.Unsupported("This platform has no file browser"); }
}

/// <summary>
/// The path rule for the remote explorer, kept platform-neutral so it is unit-testable on Linux CI:
///   · a requested path must be absolute and already canonical (no <c>..</c>, no empty segments),
///   · it must sit under one of the allowed roots (the roots themselves included),
///   · device/UNC namespaces (<c>\\.\</c>, <c>\\?\</c>, <c>//</c>) are refused,
///   · symlinks are resolved by the caller's <see cref="Path.GetFullPath(string)"/> before this check.
/// </summary>
public static class PathGuard
{
    private static readonly char[] Separators = ['/', '\\'];

    public static string Trim(string path) => path.Trim().TrimEnd(Separators);

    /// <summary>True when <paramref name="path"/> is inside <paramref name="root"/> (or is the root itself).</summary>
    public static bool IsUnder(string path, string root, bool ignoreCase = true)
    {
        var p = Trim(path);
        var r = Trim(root);
        if (p.Length == 0 || r.Length == 0) return false;
        var cmp = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.Equals(p, r, cmp)) return true;
        if (!p.StartsWith(r, cmp)) return false;
        // "C:\Users\ab" must not accept "C:\Users\abc": the next character has to be a separator.
        return p.Length > r.Length && Separators.Contains(p[r.Length]);
    }

    /// <summary>Resolves a request against the allowed roots. Returns the canonical path or a refusal reason.</summary>
    public static (string? path, string? error) Resolve(IEnumerable<string> roots, string? requested, bool ignoreCase = true)
    {
        if (string.IsNullOrWhiteSpace(requested)) return (null, "path required");
        var raw = requested.Trim();
        if (raw.Contains('\0')) return (null, "invalid path");
        // \\.\ and \\?\ device namespaces, and UNC shares, are outside the user's own folders.
        if (raw.StartsWith(@"\\", StringComparison.Ordinal) || raw.StartsWith("//", StringComparison.Ordinal))
            return (null, "device paths are not allowed");
        foreach (var seg in raw.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
            if (seg == "..") return (null, "parent traversal is not allowed");

        string full;
        try { full = Path.GetFullPath(raw); }
        catch (Exception ex) { return (null, "invalid path: " + ex.Message); }

        foreach (var root in roots)
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            string canonicalRoot;
            try { canonicalRoot = Path.GetFullPath(root); } catch { continue; }
            if (IsUnder(full, canonicalRoot, ignoreCase)) return (full, null);
        }
        return (null, "path is outside the shared folders");
    }

    /// <summary>
    /// v2.1.1 (GHSA static-file read): resolves a <em>relative</em> request against a fixed root such as the Studio or
    /// web-deck folder. Unlike <see cref="Resolve"/>, nothing rooted is accepted — no leading slash, drive letter, UNC
    /// share, device namespace, <c>..</c> segment or URL-encoded escape — and the canonical result must still sit under
    /// the canonical root after symbolic links are resolved. Used by every static file route.
    /// </summary>
    public static (string? path, string? error) ResolveUnderRoot(string? root, string? requested)
    {
        if (string.IsNullOrWhiteSpace(root)) return (null, "no root");
        if (string.IsNullOrWhiteSpace(requested)) return (null, "path required");
        var raw = requested.Trim();
        if (raw.Contains('\0')) return (null, "invalid path");
        // A double-encoded escape (%252e%252e) reaches a route as the literal text "%2e%2e"; a remaining '%' can only
        // be an escape that survived decoding, so no static path in these bundles may carry one.
        if (raw.Contains('%')) return (null, "encoded characters are not allowed");
        if (raw.StartsWith("/", StringComparison.Ordinal) || raw.StartsWith("\\", StringComparison.Ordinal)) return (null, "absolute paths are not allowed");
        if (raw.Length >= 2 && raw[1] == ':') return (null, "drive paths are not allowed");
        if (raw.Contains(':')) return (null, "invalid path");
        var segments = raw.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0) return (null, "path required");
        foreach (var seg in segments)
            if (seg is ".." or ".") return (null, "parent traversal is not allowed");

        string canonicalRoot;
        try { canonicalRoot = Path.GetFullPath(root); } catch (Exception ex) { return (null, "invalid root: " + ex.Message); }
        var full = canonicalRoot;
        foreach (var seg in segments) full = Path.Combine(full, seg);
        try { full = Path.GetFullPath(full); } catch (Exception ex) { return (null, "invalid path: " + ex.Message); }
        var cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!IsUnder(full, canonicalRoot, cmp == StringComparison.OrdinalIgnoreCase)) return (null, "path is outside the folder");

        // A symlink inside the folder may still point anywhere: resolve the real target and check that too.
        var realRoot = RealPath(canonicalRoot);
        var real = RealPath(full);
        if (realRoot is not null && real is not null && !IsUnder(real, realRoot, cmp == StringComparison.OrdinalIgnoreCase))
            return (null, "path resolves outside the folder");
        return (full, null);
    }

    /// <summary>Symbolic links are resolved component by component so a link anywhere in the path counts, not just the last one.</summary>
    public static string? RealPath(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            var root = Path.GetPathRoot(full) ?? "";
            var current = root;
            var rest = full[root.Length..];
            foreach (var part in rest.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, part);
                FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
                string? link;
                try { link = info.LinkTarget; } catch { link = null; }
                if (string.IsNullOrEmpty(link)) continue;
                try
                {
                    var target = info.ResolveLinkTarget(returnFinalTarget: true);
                    if (target is not null) current = Path.GetFullPath(target.FullName);
                }
                catch { }
            }
            return Path.GetFullPath(current);
        }
        catch { return null; }
    }

    /// <summary>Human-readable breadcrumb parts for the deck (never the full private path of another user profile).</summary>
    public static IReadOnlyList<(string Name, string Path)> Breadcrumb(string path, string? root)
    {
        var parts = new List<(string, string)>();
        if (string.IsNullOrWhiteSpace(path)) return parts;
        var full = Path.GetFullPath(path);
        var cursor = full;
        while (!string.IsNullOrEmpty(cursor))
        {
            var name = Path.GetFileName(cursor);
            if (string.IsNullOrEmpty(name)) name = cursor;
            parts.Insert(0, (name, cursor));
            if (root is not null && string.Equals(Trim(cursor), Trim(root), StringComparison.OrdinalIgnoreCase)) break;
            var parent = Path.GetDirectoryName(cursor);
            if (string.IsNullOrEmpty(parent) || parent == cursor) break;
            cursor = parent;
        }
        return parts;
    }
}
