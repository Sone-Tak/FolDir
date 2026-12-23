using System.Diagnostics;
using Xunit;

namespace ExploreMac.Platform.Tests;

public class FileIconsTests
{
    [Theory]
    [InlineData("")]
    [InlineData("png")]
    [InlineData(".PDF")]
    [InlineData("app")]
    [InlineData("zzqq")]
    [InlineData("日本 語")]
    public void 拡張子のアイコンを描ける(string extension) => AssertDrawn(FileIcons.ForExtension(extension, 32), 32);

    [Fact]
    public void 種類ごとに違うアイコンになる() =>
        Assert.NotEqual(FileIcons.ForExtension("", 64)!.Bgra, FileIcons.ForExtension("zip", 64)!.Bgra);

    [Fact]
    public void パスのアイコンを描ける()
    {
        using var temp = new TempFolder();
        AssertDrawn(FileIcons.ForPath("/", 64), 64);
        AssertDrawn(FileIcons.ForPath("/System/Applications/Utilities/Terminal.app", 64), 64);
        AssertDrawn(FileIcons.ForPath(temp.Folder("か\u3099 フォルダ 🎉"), 64), 64);
        Assert.Null(FileIcons.ForPath(Path.Combine(temp.Path, "ない"), 64));
    }

    [Fact]
    public void 並列に1万回呼んでも結果が同じでメモリが増え続けない()
    {
        string[] extensions = ["png", "pdf", "txt", "zip", "mp4", ""];
        var expected = extensions.Select(e => FileIcons.ForExtension(e, 32)!.Bgra).ToArray();
        void Load() => Parallel.For(0, 5000, i =>
        {
            var n = i % extensions.Length;
            Assert.Equal(expected[n], FileIcons.ForExtension(extensions[n], 32)!.Bgra);
            Assert.NotNull(FileIcons.ForPath("/Applications", 32));
        });

        Load();
        var before = WorkingSet();
        Load();
        Assert.InRange(WorkingSet() - before, long.MinValue, 50L << 20);
    }

    private static long WorkingSet()
    {
        GC.Collect();
        using var process = Process.GetCurrentProcess();
        return process.WorkingSet64;
    }

    private static void AssertDrawn(IconPixels? icon, int pixels)
    {
        Assert.NotNull(icon);
        Assert.Equal((pixels, pixels, pixels * pixels * 4), (icon.Width, icon.Height, icon.Bgra.Length));
        Assert.Contains(icon.Bgra.Chunk(4), p => p[3] == 255);
        Assert.All(icon.Bgra.Chunk(4), p => Assert.True(p[0] <= p[3] && p[1] <= p[3] && p[2] <= p[3]));
    }
}
