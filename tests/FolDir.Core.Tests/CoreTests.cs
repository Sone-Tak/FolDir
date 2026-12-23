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
}
