namespace ExploreMac.Platform;

/// <summary>ファイルのアイコン。どのスレッドからでも呼べる。</summary>
public static class FileIcons
{
    private static readonly nint IconForContentType = ObjC.Sel("iconForContentType:");
    private static readonly nint IconForFile = ObjC.Sel("iconForFile:");

    /// <summary>種類ごとの書類アイコン。空文字列なら無地の書類。</summary>
    public static IconPixels? ForExtension(string extension, int pixels)
    {
        ArgumentNullException.ThrowIfNull(extension);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixels);
        using var pool = AutoreleasePool.Push();

        var type = FileTypes.Declared(FileTypes.Normalize(extension));
        return Render(ObjC.Send(Workspace.Shared, IconForContentType, type != 0 ? type : FileTypes.PlainFile), pixels);
    }

    /// <summary>その項目自身のアイコン。項目がなければ null。</summary>
    public static IconPixels? ForPath(string path, int pixels)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixels);
        if (!Path.Exists(path)) return null;
        using var pool = AutoreleasePool.Push();

        return Render(ObjC.Send(Workspace.Shared, IconForFile, Foundation.String(path)), pixels);
    }

    private static IconPixels? Render(nint image, int pixels) =>
        image == 0 ? null : ImageRenderer.FromNSImage(image, pixels);
}
