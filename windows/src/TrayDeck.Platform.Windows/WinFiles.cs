using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using TrayDeck.Core.Platform;
using TrayDeck.Core.Protocol;

namespace TrayDeck.Platform.Windows;

/// <summary>
/// v2.1.0 remote file explorer. Read-only over the user's own folders (home, Desktop, Documents, Downloads and the
/// fixed drives); every path goes through <see cref="PathGuard"/>, so <c>..</c>, device namespaces and other users'
/// profiles are refused before the disk is touched.
/// </summary>
public sealed class WinFileBrowser : IFileBrowser
{
    public bool Supported => true;

    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public IReadOnlyList<FsRoot> Roots()
    {
        var list = new List<FsRoot>();
        void Add(Environment.SpecialFolder folder, string id, string fallbackName)
        {
            try
            {
                var p = Environment.GetFolderPath(folder);
                if (string.IsNullOrWhiteSpace(p) || !Directory.Exists(p)) return;
                list.Add(new FsRoot(id, fallbackName, p, "folder"));
            }
            catch { }
        }
        Add(Environment.SpecialFolder.UserProfile, "home", "Home");
        Add(Environment.SpecialFolder.DesktopDirectory, "desktop", "Desktop");
        Add(Environment.SpecialFolder.MyDocuments, "documents", "Documents");
        Add(Environment.SpecialFolder.MyPictures, "pictures", "Pictures");
        Add(Environment.SpecialFolder.MyVideos, "videos", "Videos");
        try
        {
            var downloads = Path.Combine(Home, "Downloads");
            if (Directory.Exists(downloads)) list.Add(new FsRoot("downloads", "Downloads", downloads, "folder"));
        }
        catch { }
        try
        {
            foreach (var d in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType is DriveType.Fixed or DriveType.Removable).Take(8))
            {
                var name = string.IsNullOrWhiteSpace(d.VolumeLabel) ? d.Name : $"{d.VolumeLabel} ({d.Name.TrimEnd('\\')})";
                list.Add(new FsRoot("drive-" + d.Name.Replace("\\", "").Replace(":", ""), name, d.RootDirectory.FullName, "drive",
                    SafeFree(d), SafeTotal(d)));
            }
        }
        catch { }
        return list;
    }

    private static long? SafeFree(DriveInfo d) { try { return d.AvailableFreeSpace; } catch { return null; } }
    private static long? SafeTotal(DriveInfo d) { try { return d.TotalSize; } catch { return null; } }

    private string? Resolve(string path) => PathGuard.Resolve(Roots().Select(r => r.Path), path).path;

    public OpResult List(string path, int offset, int limit, out FsListing? listing)
    {
        listing = null;
        var full = Resolve(path);
        if (full is null) return OpResult.Fail(ErrorCodes.PermissionDenied, "이 폴더는 공유 범위 밖입니다");
        if (!Directory.Exists(full)) return OpResult.Fail(ErrorCodes.TargetNotFound, "폴더를 찾을 수 없습니다");
        try
        {
            var dir = new DirectoryInfo(full);
            var entries = new List<FsEntry>();
            foreach (var d in dir.EnumerateDirectories())
            {
                try
                {
                    entries.Add(new FsEntry(d.Name, d.FullName, true, 0, d.LastWriteTimeUtc.Ticks / TimeSpan.TicksPerMillisecond, null,
                        d.Attributes.HasFlag(FileAttributes.Hidden)));
                }
                catch { }
                if (entries.Count >= IFileBrowser.MaxEntries) break;
            }
            foreach (var f in dir.EnumerateFiles())
            {
                try
                {
                    entries.Add(new FsEntry(f.Name, f.FullName, false, f.Length, f.LastWriteTimeUtc.Ticks / TimeSpan.TicksPerMillisecond,
                        string.IsNullOrEmpty(f.Extension) ? null : f.Extension.TrimStart('.').ToLowerInvariant(), f.Attributes.HasFlag(FileAttributes.Hidden)));
                }
                catch { }
                if (entries.Count >= IFileBrowser.MaxEntries) break;
            }
            var ordered = entries.OrderBy(e => e.IsDir ? 0 : 1).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            var page = ordered.Skip(Math.Max(0, offset)).Take(Math.Clamp(limit, 1, 300)).ToList();
            var parent = Directory.GetParent(full)?.FullName;
            // Only offer "up" while the parent is still inside an allowed root.
            if (parent is not null && Resolve(parent) is null) parent = null;
            listing = new FsListing(full, dir.Name, parent, page, ordered.Count, offset + page.Count < ordered.Count);
            return OpResult.Success;
        }
        catch (UnauthorizedAccessException) { return OpResult.Fail(ErrorCodes.PermissionDenied, "이 폴더에 접근할 수 없습니다"); }
        catch (IOException ex) { return OpResult.Fail(ErrorCodes.ActionFailed, ex.Message); }
    }

    public OpResult Open(string path)
    {
        var full = Resolve(path);
        if (full is null) return OpResult.Fail(ErrorCodes.PermissionDenied, "이 항목은 공유 범위 밖입니다");
        if (!File.Exists(full) && !Directory.Exists(full)) return OpResult.Fail(ErrorCodes.TargetNotFound, "파일을 찾을 수 없습니다");
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(full) { UseShellExecute = true });
            return OpResult.Success;
        }
        catch (System.ComponentModel.Win32Exception ex) { return OpResult.Fail(ErrorCodes.ActionFailed, ex.Message); }
    }

    public OpResult ReadChunk(string path, long offset, int maxBytes, out FsChunk? chunk)
    {
        chunk = null;
        var full = Resolve(path);
        if (full is null) return OpResult.Fail(ErrorCodes.PermissionDenied, "이 파일은 공유 범위 밖입니다");
        if (!File.Exists(full)) return OpResult.Fail(ErrorCodes.TargetNotFound, "파일을 찾을 수 없습니다");
        try
        {
            var info = new FileInfo(full);
            if (info.Length > IFileBrowser.MaxDownloadBytes) return OpResult.Fail(ErrorCodes.PayloadTooLarge, "파일이 너무 큽니다 (512MB 초과)");
            if (offset < 0 || offset > info.Length) return OpResult.Fail(ErrorCodes.InvalidMessage, "offset out of range");
            var want = Math.Clamp(maxBytes, 1, IFileBrowser.MaxChunkBytes);
            var count = (int)Math.Min(want, info.Length - offset);
            var bytes = new byte[count];
            using (var fs = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                fs.Seek(offset, SeekOrigin.Begin);
                var read = 0;
                while (read < count)
                {
                    var n = fs.Read(bytes, read, count - read);
                    if (n <= 0) break;
                    read += n;
                }
                if (read < count) Array.Resize(ref bytes, read);
            }
            chunk = new FsChunk(bytes, offset, info.Length, MimeOf(full));
            return OpResult.Success;
        }
        catch (UnauthorizedAccessException) { return OpResult.Fail(ErrorCodes.PermissionDenied, "이 파일을 읽을 수 없습니다"); }
        catch (IOException ex) { return OpResult.Fail(ErrorCodes.ActionFailed, ex.Message); }
    }

    public OpResult Stat(string path, out FsEntry? entry)
    {
        entry = null;
        var full = Resolve(path);
        if (full is null) return OpResult.Fail(ErrorCodes.PermissionDenied, "이 항목은 공유 범위 밖입니다");
        try
        {
            if (Directory.Exists(full))
            {
                var d = new DirectoryInfo(full);
                entry = new FsEntry(d.Name, d.FullName, true, 0, d.LastWriteTimeUtc.Ticks / TimeSpan.TicksPerMillisecond, null, d.Attributes.HasFlag(FileAttributes.Hidden));
                return OpResult.Success;
            }
            if (!File.Exists(full)) return OpResult.Fail(ErrorCodes.TargetNotFound, "파일을 찾을 수 없습니다");
            var f = new FileInfo(full);
            entry = new FsEntry(f.Name, f.FullName, false, f.Length, f.LastWriteTimeUtc.Ticks / TimeSpan.TicksPerMillisecond,
                string.IsNullOrEmpty(f.Extension) ? null : f.Extension.TrimStart('.').ToLowerInvariant(), f.Attributes.HasFlag(FileAttributes.Hidden));
            return OpResult.Success;
        }
        catch (Exception ex) { return OpResult.Fail(ErrorCodes.ActionFailed, ex.Message); }
    }

    /// <summary>Content type for the deck's preview/save dialog (extension only; never trusts file content).</summary>
    public static string MimeOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".gif" => "image/gif", ".webp" => "image/webp",
        ".pdf" => "application/pdf", ".txt" or ".md" or ".log" => "text/plain", ".json" => "application/json",
        ".mp4" => "video/mp4", ".mkv" => "video/x-matroska", ".mp3" => "audio/mpeg", ".wav" => "audio/wav",
        ".zip" => "application/zip", ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".pptx" => "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        _ => "application/octet-stream",
    };
}

/// <summary>
/// v2.1.0 laser pointer: a click-through red dot on its own top-most window. It never activates, never appears in the
/// taskbar and never blocks a click, so PowerPoint keeps the keyboard focus while the deck moves the dot.
/// </summary>
public sealed class WinLaserPointer : ILaserPointer, IDisposable
{
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    private sealed class DotForm : Form
    {
        public DotForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = System.Drawing.Color.Red;
            Size = new System.Drawing.Size(22, 22);
            Opacity = 0.9;
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        public void Paint(double x, double y, int size, string color)
        {
            try { BackColor = System.Drawing.ColorTranslator.FromHtml(color); } catch { }
            var bounds = Screen.PrimaryScreen?.Bounds ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);
            var s = Math.Clamp(size, 8, 80);
            Size = new System.Drawing.Size(s, s);
            using var path = new System.Drawing.Drawing2D.GraphicsPath();
            path.AddEllipse(0, 0, s, s);
            Region = new System.Drawing.Region(path);
            Location = new System.Drawing.Point(
                bounds.X + (int)Math.Round(Math.Clamp(x, 0, 1) * (bounds.Width - s)),
                bounds.Y + (int)Math.Round(Math.Clamp(y, 0, 1) * (bounds.Height - s)));
        }
    }

    private readonly object _sync = new();
    private Thread? _thread;
    private DotForm? _form;
    private bool _visible;
    public bool Supported => true;
    public bool Visible => _visible;

    private bool EnsureThread()
    {
        lock (_sync)
        {
            if (_thread is { IsAlive: true }) return true;
            var ready = new ManualResetEventSlim(false);
            _thread = new Thread(() =>
            {
                try
                {
                    _form = new DotForm();
                    _form.Show();
                    ready.Set();
                    Application.Run();
                }
                catch { ready.Set(); }
            })
            { IsBackground = true, Name = "traydeck-laser" };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
            return ready.Wait(1500);
        }
    }

    public OpResult Show(double x, double y, int size, string color)
    {
        if (!EnsureThread() || _form is null) return OpResult.Fail(Protocol.ErrorCodes.ActionFailed, "레이저 오버레이 창을 만들 수 없습니다");
        try
        {
            _form.Invoke(() => { _form.Paint(x, y, size, color); _form.Show(); _form.TopMost = true; });
            _visible = true;
            return OpResult.Success;
        }
        catch (Exception ex) { return OpResult.Fail(Protocol.ErrorCodes.ActionFailed, ex.Message); }
    }

    public OpResult Move(double x, double y)
    {
        if (!_visible || _form is null) return OpResult.Fail(Protocol.ErrorCodes.TargetNotFound, "레이저가 표시되어 있지 않습니다");
        try
        {
            _form.Invoke(() => _form.Paint(x, y, _form.Width, $"#{_form.BackColor.R:X2}{_form.BackColor.G:X2}{_form.BackColor.B:X2}"));
            _visible = true;
            return OpResult.Success;
        }
        catch (Exception ex) { return OpResult.Fail(Protocol.ErrorCodes.ActionFailed, ex.Message); }
    }

    public OpResult Hide()
    {
        try { _form?.Invoke(() => _form.Hide()); } catch { }
        _visible = false;
        return OpResult.Success;
    }

    public void Dispose()
    {
        try { _form?.Invoke(() => _form.Close()); } catch { }
        try { _form = null; } catch { }
        _visible = false;
    }
}
