namespace ExploreMac.Core.Tests;

public sealed class GitAndArchiveTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("exploremac-git-").FullName;
    public void Dispose() => Directory.Delete(_root, true);

    private static CancellationToken Stop => TestContext.Current.CancellationToken;

    private string Write(string name, string text)
    {
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void Finds_branch_from_nested_folder()
    {
        Write("r/.git/HEAD", "ref: refs/heads/feature/a\n");
        Write("r/x/y/f", "");
        var found = Git.Find(Path.Combine(_root, "r/x/y"));
        Assert.Equal(("feature/a", false, Path.Combine(_root, "r")), (found!.Name, found.IsDetached, found.Root));
        Assert.Null(Git.At(Path.Combine(_root, "r/x")));
        Assert.Null(Git.At(_root));
    }

    [Fact]
    public void Detached_worktree_and_broken_heads()
    {
        Write("d/.git/HEAD", "0123456789abcdef0123456789abcdef01234567\n");
        Assert.Equal(("0123456", true), (Git.At(Path.Combine(_root, "d"))!.Name, Git.At(Path.Combine(_root, "d"))!.IsDetached));
        Write("d/.git/worktrees/w/HEAD", "ref: refs/heads/w\n");
        Write("w/.git", "gitdir: ../d/.git/worktrees/w\n");
        Assert.Equal("w", Git.At(Path.Combine(_root, "w"))!.Name);
        Write("b/.git/HEAD", "");
        Directory.CreateDirectory(Path.Combine(_root, "n/.git"));
        Write("t/.git/HEAD", "ref: refs/heads/.invalid\n");
        foreach (var name in new[] { "b", "n", "t" }) Assert.Null(Git.At(Path.Combine(_root, name)));
    }

    [Fact]
    public void Compresses_and_expands_without_overwriting()
    {
        var one = Write("-メモ.txt", "1");
        Write("フォルダ/中.txt", "2");
        var zip = Archives.Compress([one, Path.Combine(_root, "フォルダ")], Stop);
        Assert.Equal("アーカイブ.zip", Path.GetFileName(zip));
        var many = Archives.Expand(zip, Stop);
        Assert.Equal("アーカイブ", Path.GetFileName(many));
        Assert.Equal("1", File.ReadAllText(Path.Combine(many, "-メモ.txt")));
        Assert.Equal("2", File.ReadAllText(Path.Combine(many, "フォルダ/中.txt")));
        var single = Archives.Expand(Archives.Compress([Path.Combine(_root, "フォルダ")], Stop), Stop);
        Assert.Equal("フォルダ (2)", Path.GetFileName(single));
        Assert.Equal("2", File.ReadAllText(Path.Combine(single, "中.txt")));
        var file = Archives.Expand(Archives.Compress([one], Stop), Stop);
        Assert.Equal("-メモ (2).txt", Path.GetFileName(file));
        Assert.DoesNotContain(Directory.GetFileSystemEntries(_root), p => Path.GetFileName(p).StartsWith(".exploremac"));
    }

    [Fact]
    public void Broken_archive_and_cancel_leave_nothing()
    {
        var bad = Write("bad.zip", "zip ではない");
        Assert.Throws<OperationException>(() => Archives.Expand(bad, Stop));
        Assert.Throws<OperationCanceledException>(() => Archives.Compress([bad], new CancellationToken(true)));
        Assert.Single(Directory.GetFileSystemEntries(_root));
    }
}
