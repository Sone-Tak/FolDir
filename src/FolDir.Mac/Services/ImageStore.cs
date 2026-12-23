using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using ExploreMac.App.Controls;
using ExploreMac.Core;
using ExploreMac.Platform;

namespace ExploreMac.App.Services;

/// <summary>アイコンとサムネイル。UI スレッドでは手元にある画像だけを返し、足りないものは裏で作って通知する。</summary>
internal static class ImageStore
{
    // 枚数ではなく大きさで抑える。大きいアイコンでは 1 枚が 1 MB 近くになる。
    private const long ThumbnailLimit = 160L << 20;
    private static long _thumbnailBytes;
    private static readonly Dictionary<(string, int), Bitmap?> Icons = [];
    private static readonly HashSet<(string, int)> Pending = [];
    private static readonly Dictionary<(string Path, double Stamp, int Pixels), LinkedListNode<Thumb>> Thumbs = [];
    private static readonly LinkedList<Thumb> Recent = [];
    private static readonly SemaphoreSlim Gate = new(Math.Clamp(Environment.ProcessorCount / 2, 2, 6));
    private static bool _notifying;

    private sealed record Thumb((string, double, int) Key, Bitmap? Image);

    /// <summary>新しい画像が使えるようになった。1 フレームにつき 1 度だけ届く。</summary>
    public static event Action? Changed;

    private static readonly HashSet<string> Visual =
    [
        "jpg", "jpeg", "png", "gif", "heic", "heif", "webp", "tif", "tiff", "bmp", "svg", "avif", "ico", "psd", "ai",
        "raw", "dng", "cr2", "cr3", "nef", "arw", "pdf", "mp4", "mov", "m4v", "avi", "mkv", "webm",
        "pages", "numbers", "key", "docx", "xlsx", "pptx", "usdz", "stl", "ttf", "otf",
    ];

    public static bool HasThumbnail(FileItem item) => !item.IsDirectory && Visual.Contains(item.Extension) && item.Size > 0;

    public static Bitmap? Icon(FileItem item, int pixels)
    {
        if (item.IsBrowsable) return FolderArt.Get(pixels, Places.SpecialGlyph(item));
        // アプリなどは項目ごと、ほかは拡張子ごとに同じ絵を使う。
        var own = item.IsPackage || item.Extension is "app" or "icns";
        return own ? IconForPath(item.Path, pixels) ?? Shared(item.Extension, pixels) : Shared(item.Extension, pixels);
    }

    public static Bitmap? IconForPath(string path, int pixels) => Lookup("path:" + path, pixels, () => FileIcons.ForPath(path, pixels));

    private static Bitmap? Shared(string extension, int pixels) => Lookup("ext:" + extension, pixels, () => FileIcons.ForExtension(extension, pixels));

    private static Bitmap? Lookup(string key, int pixels, Func<IconPixels?> make)
    {
        var id = (key, pixels);
        if (Icons.TryGetValue(id, out var hit)) return hit;
        if (Pending.Add(id))
            Task.Run(() =>
            {
                Bitmap? image = null;
                try { image = ToBitmap(make()); } catch (Exception) { /* 絵が作れない項目は空白のまま表示する */ }
                Dispatcher.UIThread.Post(() =>
                {
                    if (Icons.Count > 4000) Icons.Clear();
                    Icons[id] = image;
                    Pending.Remove(id);
                    Notify();
                });
            });
        return null;
    }

    /// <param name="stillNeeded">順番が来たときに、まだ画面に見えているかを答える。UI スレッドで呼ばれる。</param>
    public static Bitmap? Thumbnail(FileItem item, int pixels, Func<bool> stillNeeded)
    {
        var key = (item.Path, item.Modified, pixels);
        if (Thumbs.TryGetValue(key, out var node))
        {
            Recent.Remove(node);
            Recent.AddFirst(node);
            return node.Value.Image;
        }
        var id = ("thumb:" + item.Path, pixels);
        if (Pending.Add(id)) _ = LoadThumbnail(key, id, stillNeeded);
        return null;
    }

    private static async Task LoadThumbnail((string Path, double, int Pixels) key, (string, int) id, Func<bool> stillNeeded)
    {
        await Gate.WaitAsync();
        try
        {
            if (!stillNeeded()) return;
            var image = await Task.Run(async () => ToBitmap(await Thumbnails.CreateAsync(key.Path, key.Pixels, CancellationToken.None)));
            Thumbs[key] = Recent.AddFirst(new Thumb(key, image));
            _thumbnailBytes += Bytes(image);
            while (_thumbnailBytes > ThumbnailLimit && Recent.Last is { } oldest)
            {
                _thumbnailBytes -= Bytes(oldest.Value.Image);
                Thumbs.Remove(oldest.Value.Key);
                Recent.RemoveLast();
            }
            Notify();
        }
        catch (Exception)
        {
            // 壊れたファイルなど。種類のアイコンを表示し続け、作り直しは試みない。
            Thumbs[key] = Recent.AddFirst(new Thumb(key, null));
        }
        finally
        {
            Pending.Remove(id);
            Gate.Release();
        }
    }

    private static long Bytes(Bitmap? image) => image is null ? 0 : 4L * image.PixelSize.Width * image.PixelSize.Height;

    private static void Notify()
    {
        if (_notifying) return;
        _notifying = true;
        Dispatcher.UIThread.Post(() => { _notifying = false; Changed?.Invoke(); }, DispatcherPriority.Render);
    }

    public static unsafe Bitmap? ToBitmap(IconPixels? icon)
    {
        if (icon is null) return null;
        fixed (byte* p = icon.Bgra)
            return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Premul, (nint)p, new PixelSize(icon.Width, icon.Height), new Vector(96, 96), icon.Width * 4);
    }
}
