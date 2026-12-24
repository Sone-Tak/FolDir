using Xunit;

namespace FolDir.Mac.Platform.Tests;

public class VolumesTests
{
    [Fact]
    public void 起動ディスクが先頭で隠しボリュームは出ない()
    {
        var volumes = Volumes.List();
        var startup = volumes[0];
        Assert.Equal("/", startup.Path);
        Assert.NotEmpty(startup.Name);
        Assert.InRange(startup.FreeBytes, 1, startup.TotalBytes);
        Assert.True(startup is { IsInternal: true, IsEjectable: false, IsNetwork: false });
        Assert.DoesNotContain(volumes, v => v.Path.StartsWith("/System/Volumes/"));
    }

    // 実際の取り出しは行わず、取り出しに進む前に断る場合だけを確かめる。
    [Fact]
    public async Task 取り出せないものは理由を返す()
    {
        using var temp = new TempFolder();
        Assert.Equal("起動ディスクは取り出せません。", await Volumes.EjectAsync("/"));
        Assert.Equal("ドライブが見つかりません。", await Volumes.EjectAsync(temp.Path));
    }
}
