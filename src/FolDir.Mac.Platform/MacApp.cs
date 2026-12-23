namespace FolDir.Mac.Platform;

/// <summary>アプリメニューの標準の操作。メインスレッドから呼ぶ。</summary>
public static class MacApp
{
    public static void ShowAbout() => Perform("orderFrontStandardAboutPanel:");
    public static void Hide() => Perform("hide:");
    public static void HideOthers() => Perform("hideOtherApplications:");
    public static void ShowAll() => Perform("unhideAllApplications:");

    /// <summary>クイックルックなど、macOS が描く部分の明暗。null ならシステムの設定に従う。</summary>
    public static void SetAppearance(bool? dark)
    {
        using var pool = AutoreleasePool.Push();
        var appearance = dark is null ? 0 : ObjC.Send(ObjC.Class("NSAppearance"), ObjC.Sel("appearanceNamed:"), Foundation.String(dark.Value ? "NSAppearanceNameDarkAqua" : "NSAppearanceNameAqua"));
        ObjC.Send(ObjC.Send(ObjC.Class("NSApplication"), ObjC.Sel("sharedApplication")), ObjC.Sel("setAppearance:"), appearance);
    }

    private static void Perform(string action)
    {
        using var pool = AutoreleasePool.Push();
        ObjC.Send(ObjC.Send(ObjC.Class("NSApplication"), ObjC.Sel("sharedApplication")), ObjC.Sel(action), 0);
    }
}
