using Xunit;

namespace ExploreMac.Platform.Tests;

/// <summary>利用者のクリップボードには触れず、専用の名前のペーストボードだけを使う。</summary>
public sealed class FilePasteboardTests : IDisposable
{
    private readonly string _name = $"ExploreMac.Tests.{Guid.NewGuid():N}";
    private readonly FilePasteboard _pasteboard;
    private readonly TempFolder _temp = new();

    public FilePasteboardTests() => _pasteboard = FilePasteboard.Named(_name);

    public void Dispose()
    {
        _pasteboard.ReleaseGlobally();
        _temp.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ファイルを書いて読める(bool cut)
    {
        string[] paths =
        [
            _temp.File("が.txt"), _temp.File("か\u3099 分解.txt"), _temp.File("100% #🎉.txt"), _temp.Folder("フォルダ"),
        ];
        var before = _pasteboard.ChangeCount;
        _pasteboard.SetFiles(paths, cut);

        Assert.True(_pasteboard.HasFiles);
        Assert.True(_pasteboard.ChangeCount > before);
        var (actual, isCut) = _pasteboard.GetFiles();
        Assert.Equal(paths, actual);
        Assert.Equal(cut, isCut);
    }

    [Fact]
    public void コピーし直すと切り取りの印が消える()
    {
        var path = _temp.File("a.txt");
        _pasteboard.SetFiles([path], cut: true);
        _pasteboard.SetFiles([path], cut: false);
        Assert.False(_pasteboard.GetFiles().IsCut);
    }

    [Fact]
    public void 文字列と消去()
    {
        _pasteboard.SetFiles([_temp.File("a.txt")], cut: true);
        _pasteboard.SetText("/パス/🎉");
        Assert.Equal("/パス/🎉", _pasteboard.GetText());
        Assert.False(_pasteboard.HasFiles);
        Assert.Equal(([], false), (_pasteboard.GetFiles().Paths.ToArray(), _pasteboard.GetFiles().IsCut));

        _pasteboard.SetFiles([_temp.File("a.txt")], cut: false);
        _pasteboard.Clear();
        Assert.False(_pasteboard.HasFiles);
        Assert.Null(_pasteboard.GetText());
    }

    [Fact]
    public void Finderが渡すファイル番号のURLをパスとして読める()
    {
        var path = _temp.File("Finder が.txt");
        using var pool = AutoreleasePool.Push();
        var native = Native();
        var reference = ObjC.Send(Foundation.Url(path), ObjC.Sel("fileReferenceURL"));
        Assert.NotEqual(0, reference);
        ObjC.Send(native, ObjC.Sel("clearContents"));
        Assert.True(ObjC.SendBool(native, ObjC.Sel("writeObjects:"), Foundation.ArrayOf(reference)));

        var read = Assert.Single(_pasteboard.GetFiles().Paths);
        Assert.Equal(Path.GetFileName(path), Path.GetFileName(read));
        Assert.True(File.Exists(read));
    }

    [Fact]
    public void Finderが読む型で書き込まれる()
    {
        _pasteboard.SetFiles([_temp.File("a.txt"), _temp.File("b.txt")], cut: true);
        using var pool = AutoreleasePool.Push();
        var items = Foundation.Items(ObjC.Send(Native(), ObjC.Sel("pasteboardItems")));
        Assert.Equal(2, items.Count);
        Assert.All(items, item => Assert.Contains("public.file-url",
            Foundation.Items(ObjC.Send(item, ObjC.Sel("types"))).Select(Foundation.String)));
    }

    private nint Native() =>
        ObjC.Send(ObjC.Class("NSPasteboard"), ObjC.Sel("pasteboardWithName:"), Foundation.String(_name));
}
