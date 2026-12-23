using System.Text;
using Xunit;

namespace ExploreMac.Platform.Tests;

public class FoundationTests
{
    [Theory]
    [InlineData("が ぱ.txt", NormalizationForm.FormC)]
    [InlineData("が ぱ.txt", NormalizationForm.FormD)]
    [InlineData("100% #?;🎉👨‍👩‍👧.txt", NormalizationForm.FormC)]
    public void パスの表記を変えずに往復できる(string name, NormalizationForm form)
    {
        using var pool = AutoreleasePool.Push();
        var path = "/tmp/" + name.Normalize(form);
        Assert.Equal(path, Foundation.PathOf(Foundation.Url(path)));
    }

    [Fact]
    public void シンボリックリンクはリンク先のフォルダとして扱わない()
    {
        using var temp = new TempFolder();
        var folder = temp.Folder("実体");
        var link = Path.Combine(temp.Path, "リンク");
        Directory.CreateSymbolicLink(link, folder);

        using var pool = AutoreleasePool.Push();
        var hasDirectoryPath = ObjC.Sel("hasDirectoryPath");
        Assert.True(ObjC.SendBool(Foundation.Url(folder), hasDirectoryPath));
        Assert.False(ObjC.SendBool(Foundation.Url(link), hasDirectoryPath));
        Assert.False(ObjC.SendBool(Foundation.Url(link + "/"), hasDirectoryPath));
    }

    [Fact]
    public void 使えないパスは例外になる()
    {
        Assert.Throws<ArgumentException>(() => Foundation.Url(""));
        Assert.Throws<ArgumentException>(() => Foundation.Url("/a\0b"));
    }
}
