using System.Runtime.InteropServices.WindowsRuntime;
using FolDir.Core;
using FolDir.Win.Shell;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace FolDir.Win.Services;

internal sealed class IconRequest
{
    private volatile bool _cancelled;
    public bool IsCancelled => _cancelled;
    public void Cancel() => _cancelled = true;
}

/// <summary>
/// アイコンとサムネイルを別スレッドで読み込む。
/// 後から頼まれたもの（＝いま画面に見えているもの）を先に処理し、画面外に出たものは読み込まずに捨てる。
/// </summary>
internal sealed class IconService
{
    public static IconService Instance { get; } = new();

    private const int MaxCached = 1500;
    // これより大きな画像は 1 枚で数 MB になるので、覚えておかない。
    private const int MaxCachedPixels = 512;

    private static readonly HashSet<string> ThumbnailExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".heic", ".avif", ".tif", ".tiff", ".svg", ".psd", ".raw", ".cr2", ".nef", ".arw", ".dng",
        ".mp4", ".mov", ".mkv", ".avi", ".wmv", ".webm", ".m4v", ".pdf", ".docx", ".xlsx", ".pptx", ".mp3", ".flac", ".m4a",
    };

    // 拡張子が同じでも、ファイルごとに絵柄が違うもの。
    private static readonly HashSet<string> UniqueIconExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".lnk", ".ico", ".url", ".cur", ".scr", ".appref-ms",
    };

    private readonly record struct Job(string Key, string Path, int Pixels, bool Thumbnail, IconRequest Request, Action<ImageSource> Done);

    // 以下の 2 つは UI スレッドからのみ触る。
    private readonly Dictionary<string, ImageSource> _shared = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ImageSource> _perFile = new(StringComparer.OrdinalIgnoreCase);

    private readonly Stack<Job> _jobs = new();

    private IconService()
    {
        for (int i = 0; i < Math.Clamp(Environment.ProcessorCount / 2, 2, 4); i++)
        {
            var thread = new Thread(Work) { IsBackground = true, Name = "Icon loader", Priority = ThreadPriority.BelowNormal };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
    }

    /// <summary>絵柄ではなく、中身の縮小画像を見せられる種類かどうか。</summary>
    public static bool HasThumbnail(FileEntry entry) => !entry.IsCloudOnly && ThumbnailExtensions.Contains(entry.Extension);

    /// <summary>キャッシュにあればその場で <paramref name="done"/> を呼び、null を返す。</summary>
    public IconRequest? Load(FileEntry entry, int pixels, bool thumbnail, Action<ImageSource> done)
    {
        string extension = entry.Extension;
        thumbnail &= HasThumbnail(entry);
        // desktop.ini で絵柄を変えたフォルダーには、ReadOnly か System 属性が付いている。
        bool perFile = thumbnail
            || (!entry.IsCloudOnly && UniqueIconExtensions.Contains(extension))
            || (entry.IsDirectory && (entry.Attributes & (FileAttributes.ReadOnly | FileAttributes.System)) != 0);
        string key = perFile
            ? $"{pixels}|{thumbnail}|{entry.ModifiedUtc.Ticks}|{entry.FullPath}"
            : $"{pixels}|{(entry.IsDirectory ? "\\" : extension)}";
        return Load(key, entry.FullPath, pixels, thumbnail, perFile, done);
    }

    public IconRequest? LoadPath(string path, int pixels, Action<ImageSource> done) =>
        Load($"{pixels}|path|{path}", path, pixels, thumbnail: false, perFile: true, done);

    private IconRequest? Load(string key, string path, int pixels, bool thumbnail, bool perFile, Action<ImageSource> done)
    {
        var cache = perFile ? _perFile : _shared;
        if (cache.TryGetValue(key, out var cached))
        {
            done(cached);
            return null;
        }
        var request = new IconRequest();
        var job = new Job(key, path, pixels, thumbnail, request, image =>
        {
            if (pixels <= MaxCachedPixels)
            {
                if (cache.Count >= MaxCached) cache.Clear();
                if (!cache.TryAdd(key, image)) image = cache[key];
            }
            if (!request.IsCancelled) done(image);
        });
        lock (_jobs)
        {
            _jobs.Push(job);
            Monitor.Pulse(_jobs);
        }
        return request;
    }

    private void Work()
    {
        while (true)
        {
            Job job;
            lock (_jobs)
            {
                while (_jobs.Count == 0) Monitor.Wait(_jobs);
                job = _jobs.Pop();
            }
            if (job.Request.IsCancelled || ReadPixels(job) is not { } pixels) continue;

            App.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                var bitmap = new WriteableBitmap(pixels.Width, pixels.Height);
                pixels.Data.CopyTo(0, bitmap.PixelBuffer, 0, pixels.Data.Length);
                bitmap.Invalidate();
                job.Done(bitmap);
            });
        }
    }

    private static unsafe (byte[] Data, int Width, int Height)? ReadPixels(Job job)
    {
        const int biggerSizeOk = 1, iconOnly = 4;
        IShellItemImageFactory? factory = null;
        nint bitmap = 0;
        try
        {
            if (NativeMethods.SHCreateItemFromParsingName(job.Path, 0, typeof(IShellItemImageFactory).GUID, out nint pointer) < 0) return null;
            factory = NativeMethods.Wrap<IShellItemImageFactory>(pointer);
            var size = new NativeMethods.SIZE { Width = job.Pixels, Height = job.Pixels };
            // 初回はシェル側の準備が間に合わず失敗することがある。
            int tries = 0;
            while (factory.GetImage(size, job.Thumbnail ? biggerSizeOk : iconOnly, out bitmap) < 0)
            {
                if (++tries == 4 || job.Request.IsCancelled) return null;
                Thread.Sleep(50 * tries);
            }

            NativeMethods.BITMAP info;
            if (NativeMethods.GetObject(bitmap, sizeof(NativeMethods.BITMAP), &info) == 0) return null;
            int height = Math.Abs(info.Height);
            var data = new byte[info.Width * height * 4];
            var header = new NativeMethods.BITMAPINFOHEADER
            {
                Size = (uint)sizeof(NativeMethods.BITMAPINFOHEADER),
                Width = info.Width,
                Height = -height, // 負の値で、上から下の順に受け取る。
                Planes = 1,
                BitCount = 32,
            };
            nint dc = NativeMethods.GetDC(0);
            int lines;
            fixed (byte* p = data) lines = NativeMethods.GetDIBits(dc, bitmap, 0, (uint)height, p, &header, 0);
            NativeMethods.ReleaseDC(0, dc);
            if (lines == 0) return null;

            // アルファを持たない画像は全画素が 0 で返るので、不透明として扱う。
            bool hasAlpha = false;
            for (int i = 3; i < data.Length && !hasAlpha; i += 4) hasAlpha = data[i] != 0;
            if (!hasAlpha) for (int i = 3; i < data.Length; i += 4) data[i] = 255;
            return (data, info.Width, height);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return null;
        }
        finally
        {
            if (bitmap != 0) NativeMethods.DeleteObject(bitmap);
            NativeMethods.Release(factory);
        }
    }
}
