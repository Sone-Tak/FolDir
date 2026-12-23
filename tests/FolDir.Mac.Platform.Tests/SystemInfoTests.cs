using Xunit;

namespace ExploreMac.Platform.Tests;

public class SystemInfoTests
{
    [Fact]
    public void 表示名から拡張子appを外す()
    {
        using var temp = new TempFolder();
        Assert.Equal("か\u3099 メモ🎉.txt", SystemInfo.DisplayName(temp.File("か\u3099 メモ🎉.txt")));
        Assert.Equal("試し", SystemInfo.DisplayName(temp.Folder("試し.app")));
        Assert.DoesNotContain(".app", SystemInfo.DisplayName("/System/Applications/Calendar.app"));
        Assert.NotEmpty(SystemInfo.DisplayName("/"));
    }

    [Fact]
    public void 種類の名前()
    {
        Assert.Equal("ファイル", SystemInfo.KindLabel(""));
        Assert.Equal("ZZQQ ファイル", SystemInfo.KindLabel("zzqq"));
        Assert.Equal(SystemInfo.KindLabel("png"), SystemInfo.KindLabel(".PNG"));
        Assert.NotEqual("PNG ファイル", SystemInfo.KindLabel("png"));
    }

    [Theory]
    [InlineData("app", true)]
    [InlineData("RTFD", true)]
    [InlineData("png", false)]
    [InlineData("zzqq", false)]
    [InlineData("", false)]
    public void パッケージの判定(string extension, bool expected) =>
        Assert.Equal(expected, SystemInfo.IsPackageExtension(extension));
}
