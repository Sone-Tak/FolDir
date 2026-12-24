using Xunit;

namespace FolDir.Mac.Platform.Tests;

/// <summary>画面が開くため実行できない呼び出しについて、相手のメソッドがあることだけを確かめる。</summary>
public class NativeApiTests
{
    [Theory]
    [InlineData("NSWorkspace", "openURL:")]
    [InlineData("NSWorkspace", "activateFileViewerSelectingURLs:")]
    [InlineData("NSWorkspace", "URLForApplicationWithBundleIdentifier:")]
    [InlineData("NSWorkspace", "openURLs:withApplicationAtURL:configuration:completionHandler:")]
    [InlineData("NSFileManager", "unmountVolumeAtURL:options:completionHandler:")]
    [InlineData("NSRunLoop", "performInModes:block:")]
    [InlineData("NSWindow", "standardWindowButton:")]
    [InlineData("NSWindow", "firstResponder")]
    [InlineData("NSView", "setPostsFrameChangedNotifications:")]
    [InlineData("QLPreviewPanel", "updateController")]
    [InlineData("QLPreviewPanel", "setDataSource:")]
    [InlineData("QLPreviewPanel", "setDelegate:")]
    [InlineData("QLPreviewPanel", "reloadData")]
    [InlineData("QLPreviewPanel", "setCurrentPreviewItemIndex:")]
    [InlineData("QLPreviewPanel", "makeKeyAndOrderFront:")]
    public void インスタンスメソッドがある(string className, string selector)
    {
        ObjC.Load("QuickLookUI");
        Assert.True(ObjC.SendBool(
            ObjC.Class(className), ObjC.Sel("instancesRespondToSelector:"), ObjC.Sel(selector)));
    }

    [Theory]
    [InlineData("QLPreviewPanel", "sharedPreviewPanel")]
    [InlineData("QLPreviewPanel", "sharedPreviewPanelExists")]
    [InlineData("NSWorkspaceOpenConfiguration", "configuration")]
    public void クラスメソッドがある(string className, string selector)
    {
        ObjC.Load("QuickLookUI");
        Assert.True(ObjC.SendBool(ObjC.Class(className), ObjC.Sel("respondsToSelector:"), ObjC.Sel(selector)));
    }

    [Fact]
    public void クイックルックに渡す項目を答えられる()
    {
        string[] paths = ["/tmp/か\u3099 1.txt", "/tmp/🎉.txt"];
        using var pool = AutoreleasePool.Push();
        QuickLook.SetItems(paths);

        var count = ObjC.Send(QuickLook.Source, ObjC.Sel("numberOfPreviewItemsInPreviewPanel:"), 0);
        nint Item(nint index) => ObjC.Send(QuickLook.Source, ObjC.Sel("previewPanel:previewItemAtIndex:"), 0, index);

        Assert.Equal(2, count);
        Assert.Equal(paths[0], Foundation.PathOf(Item(0)));
        Assert.Equal(paths[1], Foundation.PathOf(Item(1)));
        Assert.Equal(0, Item(2));
        Assert.False(QuickLook.IsVisible);
    }
}
