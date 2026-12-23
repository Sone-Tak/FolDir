namespace ExploreMac.Platform;

/// <summary>1 つの NSPasteboard に対するファイルの読み書き。テストは専用の名前のものを使う。</summary>
internal sealed class FilePasteboard
{
    private const string CutType = "com.exploremac.pasteboard.cut";

    private static readonly nint NSPasteboard = ObjC.Class("NSPasteboard");
    private static readonly nint NSUrl = ObjC.Class("NSURL");
    private static readonly nint FileUrlType = ObjC.Constant("AppKit", "NSPasteboardTypeFileURL");
    private static readonly nint StringType = ObjC.Constant("AppKit", "NSPasteboardTypeString");
    private static readonly nint FileUrlsOnly = ObjC.Constant("AppKit", "NSPasteboardURLReadingFileURLsOnlyKey");

    private static readonly nint ClearContents = ObjC.Sel("clearContents");
    private static readonly nint WriteObjects = ObjC.Sel("writeObjects:");
    private static readonly nint AddTypes = ObjC.Sel("addTypes:owner:");
    private static readonly nint SetStringForType = ObjC.Sel("setString:forType:");
    private static readonly nint AvailableType = ObjC.Sel("availableTypeFromArray:");
    private static readonly nint ReadObjects = ObjC.Sel("readObjectsForClasses:options:");
    private static readonly nint FilePathUrl = ObjC.Sel("filePathURL");
    private static readonly nint GetChangeCount = ObjC.Sel("changeCount");

    private readonly nint _pasteboard;

    private FilePasteboard(nint pasteboard) => _pasteboard = ObjC.Retain(pasteboard);

    internal static FilePasteboard General()
    {
        using var pool = AutoreleasePool.Push();
        return new FilePasteboard(ObjC.Send(NSPasteboard, ObjC.Sel("generalPasteboard")));
    }

    internal static FilePasteboard Named(string name)
    {
        using var pool = AutoreleasePool.Push();
        return new FilePasteboard(ObjC.Send(NSPasteboard, ObjC.Sel("pasteboardWithName:"), Foundation.String(name)));
    }

    /// <summary>名前付きのペーストボードをシステムから消す。一般のペーストボードには使わない。</summary>
    internal void ReleaseGlobally()
    {
        using var pool = AutoreleasePool.Push();
        ObjC.Send(_pasteboard, ObjC.Sel("releaseGlobally"));
        ObjC.Release(_pasteboard);
    }

    internal long ChangeCount => ObjC.SendInt64(_pasteboard, GetChangeCount);

    // 中身を読むと macOS が貼り付けの許可を求めることがあるので、型の一覧だけで判断する。
    internal bool HasFiles
    {
        get
        {
            using var pool = AutoreleasePool.Push();
            return HasType(FileUrlType);
        }
    }

    internal void SetFiles(IReadOnlyList<string> paths, bool cut)
    {
        using var pool = AutoreleasePool.Push();
        var urls = Foundation.Urls(paths);
        ObjC.Send(_pasteboard, ClearContents);
        if (paths.Count == 0) return;

        if (!ObjC.SendBool(_pasteboard, WriteObjects, urls))
            throw new IOException("クリップボードに書き込めませんでした。");
        if (!cut) return;

        // 印は次に何かがコピーされた時点で中身ごと消えるので、古い「切り取り」が残ることはない。
        var type = Foundation.String(CutType);
        ObjC.Send(_pasteboard, AddTypes, Foundation.ArrayOf(type), 0);
        ObjC.SendBool(_pasteboard, SetStringForType, Foundation.String("1"), type);
    }

    internal (IReadOnlyList<string> Paths, bool IsCut) GetFiles()
    {
        using var pool = AutoreleasePool.Push();
        if (!HasType(FileUrlType)) return ([], false);

        var yes = ObjC.SendWithBool(ObjC.Class("NSNumber"), ObjC.Sel("numberWithBool:"), 1);
        var options = ObjC.Send(ObjC.Class("NSDictionary"), ObjC.Sel("dictionaryWithObject:forKey:"), yes, FileUrlsOnly);
        var urls = ObjC.Send(_pasteboard, ReadObjects, Foundation.ArrayOf(NSUrl), options);
        var paths = Foundation.Items(urls)
            .Select(PathOf)
            .OfType<string>()
            .ToList();
        return (paths, paths.Count > 0 && HasType(Foundation.String(CutType)));
    }

    internal void SetText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        using var pool = AutoreleasePool.Push();
        ObjC.Send(_pasteboard, ClearContents);
        ObjC.SendBool(_pasteboard, SetStringForType, Foundation.String(text), StringType);
    }

    internal void Clear()
    {
        using var pool = AutoreleasePool.Push();
        ObjC.Send(_pasteboard, ClearContents);
    }

    internal string? GetText()
    {
        using var pool = AutoreleasePool.Push();
        return Foundation.String(ObjC.Send(_pasteboard, ObjC.Sel("stringForType:"), StringType));
    }

    // Finder は場所ではなくファイル番号で指す URL を渡すことがある。
    private static string? PathOf(nint url) => Foundation.PathOf(ObjC.Send(url, FilePathUrl));

    private bool HasType(nint type) => ObjC.Send(_pasteboard, AvailableType, Foundation.ArrayOf(type)) != 0;
}
