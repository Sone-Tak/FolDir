using Xunit;

namespace ExploreMac.Platform.Tests;

public class WorkspaceTests
{
    [Fact]
    public void 開けるアプリを重複なく返す()
    {
        using var temp = new TempFolder();
        var apps = Workspace.AppsFor(temp.File("メモ 🎉.txt"));
        Assert.NotEmpty(apps);
        Assert.Equal(apps.Count, apps.Select(a => a.Path).Distinct().Count());
        Assert.All(apps, app =>
        {
            Assert.True(Directory.Exists(app.Path));
            Assert.DoesNotContain(".app", app.Name);
        });
    }

    [Fact]
    public void アクセントカラーを読める() => Assert.NotEqual((0, 0, 0), Accent.Current);
}
