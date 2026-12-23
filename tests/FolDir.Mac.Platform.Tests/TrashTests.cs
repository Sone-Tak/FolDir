using Xunit;

namespace ExploreMac.Platform.Tests;

public class TrashTests
{
    [Fact]
    public void ゴミ箱に入れて移動後のパスを返す()
    {
        using var temp = new TempFolder();
        var id = Guid.NewGuid().ToString("N");
        var path = temp.File($"か\u3099 テスト🎉-{id}.txt", id);

        var trashed = Trash.Move(path);

        Assert.Contains(id, Path.GetFileName(trashed));
        Assert.False(File.Exists(path));
        Assert.Equal(id, File.ReadAllText(trashed));
        File.Delete(trashed);
        Assert.False(File.Exists(trashed));
    }

    [Fact]
    public void ない項目は理由つきの例外になる()
    {
        using var temp = new TempFolder();
        var error = Assert.Throws<IOException>(() => Trash.Move(Path.Combine(temp.Path, "ない.txt")));
        Assert.NotEmpty(error.Message);
    }
}
