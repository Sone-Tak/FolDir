using Xunit;

namespace ExploreMac.Platform.Tests;

public class ThumbnailsTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(400, 200, 100, 50)]
    [InlineData(200, 400, 50, 100)]
    public async Task 縦横比を保ち上の行から並ぶ(int width, int height, int expectedWidth, int expectedHeight)
    {
        using var temp = new TempFolder();
        var thumbnail = await Thumbnails.CreateAsync(temp.Image("写真 か\u3099🎉.bmp", width, height), 100, Ct);

        Assert.NotNull(thumbnail);
        Assert.Equal((expectedWidth, expectedHeight), (thumbnail.Width, thumbnail.Height));
        Assert.Equal(expectedWidth * expectedHeight * 4, thumbnail.Bgra.Length);
        var first = thumbnail.Bgra.AsSpan(0, 4);
        var last = thumbnail.Bgra.AsSpan(^4);
        Assert.True(first[2] > 200 && first[0] < 100 && first[3] == 255, "左上は赤");
        Assert.True(last[0] > 200 && last[2] < 100 && last[3] == 255, "右下は青");
    }

    [Fact]
    public async Task 作れない項目はnull()
    {
        using var temp = new TempFolder();
        Assert.Null(await Thumbnails.CreateAsync(temp.File("a.zzqq"), 64, Ct));
        Assert.Null(await Thumbnails.CreateAsync(temp.Folder("フォルダ"), 64, Ct));
        Assert.Null(await Thumbnails.CreateAsync(Path.Combine(temp.Path, "ない.png"), 64, Ct));
    }

    [Fact]
    public async Task 並列に作って途中で取り消せる()
    {
        using var temp = new TempFolder();
        var path = temp.Image("a.bmp", 300, 300);
        using var cancel = new CancellationTokenSource();
        var kept = Enumerable.Range(0, 50).Select(i => Thumbnails.CreateAsync(path, 40 + i, Ct)).ToList();
        var canceled = Enumerable.Range(0, 50).Select(i => Thumbnails.CreateAsync(path, 200 + i, cancel.Token)).ToList();
        await cancel.CancelAsync();

        Assert.All(await Task.WhenAll(kept), Assert.NotNull);
        foreach (var task in canceled)
        {
            try { await task; }
            catch (OperationCanceledException) { }
        }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Thumbnails.CreateAsync(path, 64, cancel.Token));
    }
}
