namespace FolDir.Mac.Platform;

/// <summary>ほかのアプリや Finder との連携。</summary>
public static class Workspace
{
    private const string TerminalBundleId = "com.apple.Terminal";
    private const string FullDiskAccessPane =
        "x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension?Privacy_AllFiles";

    internal static readonly nint Shared = ObjC.Send(ObjC.Class("NSWorkspace"), ObjC.Sel("sharedWorkspace"));

    private static readonly nint OpenUrl = ObjC.Sel("openURL:");
    private static readonly nint SelectFiles = ObjC.Sel("activateFileViewerSelectingURLs:");
    private static readonly nint DefaultApp = ObjC.Sel("URLForApplicationToOpenURL:");
    private static readonly nint AllApps = ObjC.Sel("URLsForApplicationsToOpenURL:");
    private static readonly nint AppWithBundleId = ObjC.Sel("URLForApplicationWithBundleIdentifier:");
    private static readonly nint OpenUrlsWithApp =
        ObjC.Sel("openURLs:withApplicationAtURL:configuration:completionHandler:");

    /// <summary>既定のアプリで開く。開けるアプリがなければ false。</summary>
    public static bool Open(string path)
    {
        using var pool = AutoreleasePool.Push();
        return ObjC.SendBool(Shared, OpenUrl, Foundation.Url(path));
    }

    public static void RevealInFinder(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        using var pool = AutoreleasePool.Push();
        ObjC.Send(Shared, SelectFiles, Foundation.Urls(paths));
    }

    /// <summary>項目を開けるアプリ。既定のアプリが先頭。</summary>
    public static IReadOnlyList<AppInfo> AppsFor(string path)
    {
        using var pool = AutoreleasePool.Push();
        var url = Foundation.Url(path);
        return Foundation.Items(ObjC.Send(Shared, AllApps, url))
            .Prepend(ObjC.Send(Shared, DefaultApp, url))
            .Select(Foundation.PathOf)
            .OfType<string>()
            .Distinct()
            .Select(app => new AppInfo(SystemInfo.DisplayName(app), app))
            .ToList();
    }

    public static void OpenWith(IReadOnlyList<string> paths, string appPath)
    {
        if (paths.Count == 0) return;
        using var pool = AutoreleasePool.Push();
        OpenWith(Foundation.Urls(paths), Foundation.Url(appPath));
    }

    /// <summary>入っているアプリの場所。なければ null。</summary>
    public static string? AppPath(string bundleId)
    {
        using var pool = AutoreleasePool.Push();
        var url = ObjC.Send(Shared, AppWithBundleId, Foundation.String(bundleId));
        return url == 0 ? null : Foundation.PathOf(url);
    }

    /// <summary>ターミナルをそのフォルダで開く。</summary>
    public static void OpenTerminal(string folder)
    {
        using var pool = AutoreleasePool.Push();
        var terminal = ObjC.Send(Shared, AppWithBundleId, Foundation.String(TerminalBundleId));
        if (terminal == 0) return;
        OpenWith(Foundation.Urls([folder]), terminal);
    }

    /// <summary>システム設定の「フルディスクアクセス」を開く。</summary>
    public static void OpenPrivacySettings()
    {
        using var pool = AutoreleasePool.Push();
        var url = ObjC.Send(ObjC.Class("NSURL"), ObjC.Sel("URLWithString:"), Foundation.String(FullDiskAccessPane));
        ObjC.Send(Shared, OpenUrl, url);
    }

    private static void OpenWith(nint urls, nint app)
    {
        var configuration = ObjC.Send(ObjC.Class("NSWorkspaceOpenConfiguration"), ObjC.Sel("configuration"));
        ObjC.Send(Shared, OpenUrlsWithApp, urls, app, configuration, 0);
    }
}
