using FolDir.Core;
using Xunit;

public sealed class CoreTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("foldir-test-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static FileEntry Entry(string name, long size = 0, bool dir = false, int day = 1) =>
        new(name, "C:\\x", dir ? FileAttributes.Directory : FileAttributes.Normal, size, new DateTime(2026, 1, day, 0, 0, 0, DateTimeKind.Utc), default);

    private static string[] Names(IEnumerable<FileEntry> e) => e.Select(x => x.Name).ToArray();

    [Fact]
    public void Sorts_naturally_with_folders_first()
    {
        var sorted = EntrySorter.Sort([Entry("file10"), Entry("File2"), Entry("z", dir: true), Entry("file1")], SortColumn.Name, false, _ => "");
        Assert.Equal(["z", "file1", "File2", "file10"], Names(sorted));
        Assert.Equal(["z", "file10", "File2", "file1"], Names(EntrySorter.Sort(sorted, SortColumn.Name, true, _ => "")));
    }

    [Fact]
    public void Sorts_by_size_then_name()
    {
        var sorted = EntrySorter.Sort([Entry("b", 5), Entry("a", 5), Entry("c", 9)], SortColumn.Size, true, _ => "");
        Assert.Equal(["c", "a", "b"], Names(sorted));
    }

    [Fact]
    public void Reads_files_and_hides_hidden()
    {
        File.WriteAllText(Path.Join(_dir, "a.txt"), "hello");
        File.WriteAllText(Path.Join(_dir, "h.txt"), "");
        File.SetAttributes(Path.Join(_dir, "h.txt"), FileAttributes.Hidden);
        Directory.CreateDirectory(Path.Join(_dir, "sub"));

        var items = DirectoryReader.Read(_dir, includeHidden: false);
        Assert.Equal(["a.txt", "sub"], Names(items).Order());
        Assert.Equal(5, items.Single(i => i.Name == "a.txt").Size);
        Assert.Equal(3, DirectoryReader.Read(_dir, includeHidden: true).Count);
        Assert.Equal(["sub"], DirectoryReader.ReadFolderNames(_dir, false));
    }

    [Theory]
    [InlineData("REPORT", 2)]
    [InlineData("*.txt", 1)]
    public async Task Searches_recursively(string query, int expected)
    {
        Directory.CreateDirectory(Path.Join(_dir, "a", "b"));
        File.WriteAllText(Path.Join(_dir, "a", "b", "report.txt"), "");
        File.WriteAllText(Path.Join(_dir, "Report.md"), "");
        var found = new List<FileEntry>();
        await foreach (var batch in DirectoryReader.SearchAsync(_dir, query, false)) found.AddRange(batch);
        Assert.Equal(expected, found.Count);
        Assert.All(found, f => Assert.True(File.Exists(f.FullPath)));
    }

    [Fact]
    public async Task Search_finds_every_file_in_a_deep_tree()
    {
        var expected = new List<string>();
        void Fill(string dir, int depth)
        {
            for (int i = 0; i < 4; i++)
            {
                string sub = Directory.CreateDirectory(Path.Join(dir, "d" + i)).FullName;
                File.WriteAllText(Path.Join(sub, "hit.txt"), "");
                expected.Add(Path.Join(sub, "hit.txt"));
                if (depth > 0) Fill(sub, depth - 1);
            }
        }
        Fill(_dir, 3);
        var found = new List<string>();
        await foreach (var batch in DirectoryReader.SearchAsync(_dir, "hit", false)) found.AddRange(batch.Select(b => b.FullPath));
        Assert.Equal(expected.Order(), found.Order());
    }

    [Fact]
    public async Task Search_reports_a_missing_root() =>
        await Assert.ThrowsAsync<DirectoryNotFoundException>(async () =>
        {
            await foreach (var _ in DirectoryReader.SearchAsync(Path.Join(_dir, "none"), "a", false)) { }
        });

    [Fact]
    public void Reconcile_matches_random_target_and_keeps_instances()
    {
        var random = new Random(1);
        for (int round = 0; round < 300; round++)
        {
            List<FileEntry> Make() => Enumerable.Range(0, 30).OrderBy(_ => random.Next()).Take(random.Next(30))
                .Select(i => Entry("f" + i, random.Next(3))).ToList();
            var current = Make();
            var before = current.ToDictionary(e => e.Name);
            var next = Make();
            Assert.True(ListReconciler.TryApply(current, next, 1000, _ => { }));
            Assert.Equal(next.Select(e => (e.Name, e.Size)), current.Select(e => (e.Name, e.Size)));
            Assert.All(current, e => Assert.True(!before.TryGetValue(e.Name, out var old) || ReferenceEquals(old, e)));
        }
    }

    [Fact]
    public void Reconcile_gives_up_on_large_changes() =>
        Assert.False(ListReconciler.TryApply(new List<FileEntry>(), [Entry("a"), Entry("b")], 1, _ => { }));

    [Fact]
    public void Splits_paths()
    {
        Assert.Equal(["C:", "a", "b"], PathText.Segments("C:\\a\\b").Select(s => s.Name));
        Assert.Equal("C:\\", PathText.Segments("C:\\a")[0].Path);
        Assert.Equal(["\\\\srv\\share", "x"], PathText.Segments("\\\\srv\\share\\x").Select(s => s.Name));
        Assert.Equal("D:", PathText.DisplayName("D:\\"));
    }

    [Fact]
    public void Formats_and_validates()
    {
        Assert.Equal("1.5 KB", PathText.Size(1536));
        Assert.Equal("0 B", PathText.Size(0));
        Assert.NotNull(PathText.ValidateName("a?b"));
        Assert.Null(PathText.ValidateName("資料.txt"));
        Directory.CreateDirectory(Path.Join(_dir, "新しいフォルダー"));
        Assert.Equal("新しいフォルダー (2)", PathText.UniqueName(_dir, "新しいフォルダー"));
    }

    [Fact]
    public void History_drops_forward_entries()
    {
        var h = new NavigationHistory();
        h.Push("a"); h.Push("b"); h.Push("c");
        Assert.Equal("b", h.GoBack());
        h.Push("d");
        Assert.False(h.CanGoForward);
        Assert.Equal("b", h.GoBack());
    }

    [Fact]
    public void Finds_git_branch()
    {
        string repo = Path.Join(_dir, "repo"), sub = Path.Join(repo, "a", "b"), tree = Path.Join(_dir, "tree");
        Directory.CreateDirectory(sub);
        Directory.CreateDirectory(tree);
        Assert.Null(Git.At(repo));
        string git = Directory.CreateDirectory(Path.Join(repo, ".git")).FullName;
        File.WriteAllText(Path.Join(git, "HEAD"), "ref: refs/heads/feature/x\n");
        Assert.Equal(new GitBranch(repo, git, "feature/x", false), Git.Find(sub));
        Assert.Null(Git.At(sub));
        File.WriteAllText(Path.Join(git, "HEAD"), new string('a', 40));
        Assert.Equal("aaaaaaa", Git.At(repo)!.Name);
        File.WriteAllText(Path.Join(tree, ".git"), "gitdir: ../repo/.git");
        Assert.True(Git.At(tree)!.IsDetached);
    }

    [Theory]
    [InlineData("report", "Monthly_REPORT.xlsx", true)]
    [InlineData("ポケット", "ﾎﾟｹｯﾄ.txt", true)]
    [InlineData("ﾒﾓ", "めも.txt", true)]
    [InlineData("ＡＢＣ", "abc.txt", true)]
    [InlineData("か", "が.txt", false)]
    [InlineData("*.txt", "メモ.TXT", true)]
    [InlineData("メモ", "memo.txt", false)]
    public void Matches_names(string query, string name, bool expected) => Assert.Equal(expected, new NameMatcher(query).Matches(name));

    [Fact]
    public void Zips_and_unzips()
    {
        string folder = Directory.CreateDirectory(Path.Join(_dir, "資料", "空")).Parent!.FullName, file = Path.Join(_dir, "メモ.txt");
        File.WriteAllText(Path.Join(folder, "中身.txt"), "abc");
        File.WriteAllText(file, "memo");

        string zip = Archives.Compress([folder]);
        Assert.Equal("資料.zip", Path.GetFileName(zip));
        string copy = Archives.Extract(zip);
        Assert.Equal("資料 (2)", Path.GetFileName(copy));
        Assert.Equal("abc", File.ReadAllText(Path.Join(copy, "中身.txt")));
        Assert.True(Directory.Exists(Path.Join(copy, "空")));

        string both = Archives.Compress([folder, file]);
        string all = Archives.Extract(both);
        Assert.Equal("アーカイブ", Path.GetFileName(all));
        Assert.Equal("memo", File.ReadAllText(Path.Join(all, "メモ.txt")));
        Assert.Equal("メモ (2).txt", Path.GetFileName(Archives.Extract(Archives.Compress([file]))));
        Assert.Empty(Directory.GetFileSystemEntries(_dir, ".foldir-*"));
    }

    [Fact]
    public void Unzip_rejects_escaping_names_and_reads_shift_jis()
    {
        string evil = Path.Join(_dir, "evil.zip"), old = Path.Join(_dir, "old.zip");
        using (var zip = System.IO.Compression.ZipFile.Open(evil, System.IO.Compression.ZipArchiveMode.Create)) zip.CreateEntry("../../out.txt");
        Assert.Throws<InvalidDataException>(() => Archives.Extract(evil));

        // 文字コードの印を付けない、古い Windows の ZIP を作る。
        using (var zip = System.IO.Compression.ZipFile.Open(old, System.IO.Compression.ZipArchiveMode.Create)) zip.CreateEntry("AAAA.txt");
        var bytes = File.ReadAllBytes(old);
        byte[] name = TextDecoder.ShiftJis.GetBytes("資料");
        for (int i; (i = bytes.AsSpan().IndexOf("AAAA"u8)) >= 0;) name.CopyTo(bytes, i);
        File.WriteAllBytes(old, bytes);
        Assert.Equal("資料.txt", Path.GetFileName(Archives.Extract(old)));

        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => Archives.Compress([old], stop.Token));
        Assert.Empty(Directory.GetFileSystemEntries(_dir, ".foldir-*"));
    }

    [Fact]
    public void Decodes_text()
    {
        Assert.Equal("・日本語", TextDecoder.Decode("・日本語"u8));
        Assert.Equal("・日本語", TextDecoder.Decode(TextDecoder.ShiftJis.GetBytes("・日本語")));
        Assert.Equal("日本", TextDecoder.Decode("日本語"u8[..^1], truncated: true));
        Assert.Null(TextDecoder.Decode([0x89, 0x50, 0x4E, 0x47, 0, 0]));
    }

    [Fact]
    public void Measures_folder_size()
    {
        Directory.CreateDirectory(Path.Join(_dir, "m", "n"));
        File.WriteAllText(Path.Join(_dir, "m", "a"), "123");
        File.WriteAllText(Path.Join(_dir, "m", "n", "b"), "45");
        Assert.Equal(5, DirectoryReader.Measure(Path.Join(_dir, "m")));
    }
}
