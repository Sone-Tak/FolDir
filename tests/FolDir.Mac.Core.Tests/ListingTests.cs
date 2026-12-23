using System.Runtime.InteropServices;

namespace ExploreMac.Core.Tests;

public sealed partial class ListingTests : IDisposable
{
    private readonly Sandbox _box = new();
    public void Dispose() => _box.Dispose();

    [Fact]
    public void ReadsAttributes()
    {
        _box.File("レポート.TXT", "hello");
        _box.File(".secret");
        _box.Dir("folder");
        _box.Dir("Thing.app");
        Directory.CreateSymbolicLink(_box.At("link"), _box.At("folder"));
        var items = DirectoryReader.Read(_box.Root).ToDictionary(i => i.Name);
        Assert.Equal(5, items.Count);
        var report = items["レポート.TXT"];
        Assert.Equal((5L, "txt", false, false), (report.Size, report.Extension, report.IsDirectory, report.IsHidden));
        Assert.InRange(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - report.Modified, -60, 60);
        Assert.InRange(report.Created, report.Modified - 60, report.Modified + 60);
        Assert.NotEqual(0ul, report.FileId);
        Assert.Equal(_box.Root + "/レポート.TXT", report.Path);
        Assert.True(items[".secret"].IsHidden);
        Assert.True(items["folder"].IsBrowsable);
        Assert.True(items["Thing.app"].IsPackage);
        Assert.True(items["link"] is { IsSymlink: true, IsDirectory: true });
        Assert.Equal("フォルダのリンク", Kinds.LabelFor(items["link"]));
        Assert.Equal("txt 書類", Kinds.LabelFor(report));
        Assert.Same(items["folder"].Directory, report.Directory);
    }

    [Fact]
    public void ReadsMoreThanOneBuffer()
    {
        for (var i = 0; i < 5000; i++) _box.File($"some-rather-long-file-name-{i}.dat");
        var items = DirectoryReader.Read(_box.Root);
        Assert.Equal(5000, items.Count);
        Assert.Equal(5000, items.Select(i => i.Name).Distinct().Count());
    }

    [Fact]
    public void MissingFolderThrows()
    {
        var error = Assert.Throws<ReadException>(() => DirectoryReader.Read("/no/such/folder"));
        Assert.Equal((2, "/no/such/folder", false), (error.Code, error.Path, error.IsPermission));
        Assert.Equal("項目が見つかりません。", error.Message);
    }

    [Fact]
    public void FoldersStayFirst()
    {
        _box.File("a.txt", "12345");
        _box.File("b.txt", "1");
        _box.Dir("z");
        var items = FolderLoader.Load(_box.Root, TestContext.Current.CancellationToken);
        Assert.Equal(["z", "b.txt", "a.txt"], Names(items, new(SortKey.Name, false)));
        Assert.Equal(["z", "b.txt", "a.txt"], Names(items, new(SortKey.Size, true)));
        Assert.Equal(["z", "a.txt", "b.txt"], Names(items, new(SortKey.Size, false)));
        Assert.Equal(["z", "a.txt", "b.txt"], Names(items, new(SortKey.Kind, false)));
    }

    private static string[] Names(List<FileItem> items, SortOrder order) =>
        ItemSorter.Sort(items, order).Select(i => i.Name).ToArray();

    [Fact]
    public void LoadCanBeCancelled()
    {
#pragma warning disable xUnit1051 // 中止済みのトークンを渡すことが目的
        Assert.ThrowsAny<OperationCanceledException>(
            () => FolderLoader.Load(_box.Root, new CancellationToken(canceled: true)));
#pragma warning restore xUnit1051
    }

    [Fact]
    public void NameOrderMatchesFinder()
    {
        List<string> names = ["file10", "file2", "File1", "file1b", "あ", "ア", "い", "漢字", "亜", "_x", "-a", "a b", "ab",
            "é", "e", "f", "2", "10", "001", "IMG_9.jpg", "IMG_10.jpg", "第2章", "第10章", "メモ", "ﾒﾓ2", "Zebra", "apple",
            "(1)", "~tmp"];
        // 併合が何段も走る件数にする。
        for (var i = 0; i < 20000; i++) names.Add($"item {i * 7919 % 20011} v{i % 13}");
        var order = NameOrder.SortedIndices(names);
        Assert.Equal(names.Count, order.Distinct().Count());
        var sorted = order.Select(i => names[i]).ToArray();
        var wrong = sorted.Zip(sorted.Skip(1))
            .Where(p => FinderCompare(p.First, p.Second) > 0)
            .Select(p => $"{p.First} > {p.Second}").Take(10).ToArray();
        Assert.Empty(wrong);
    }

    [Fact]
    public void Matcher()
    {
        Assert.True(new NameMatcher("rep").Matches("My REPORT.pdf"));
        Assert.True(new NameMatcher("レポ").Matches("月次ﾚﾎﾟｰﾄ.pdf"));
        Assert.True(new NameMatcher("ガ").Matches("カ\u3099イド")); // 分解形
        Assert.True(new NameMatcher("cafe").Matches("Café.txt"));
        Assert.True(new NameMatcher("abc").Matches("ＡＢＣ.txt"));
        Assert.False(new NameMatcher("カ").Matches("ガイド"));
        Assert.True(new NameMatcher("れぽーと").Matches("月次ﾚﾎﾟｰﾄ.pdf"));
        Assert.True(new NameMatcher("ヴァイオリン").Matches("ゔぁいおりん.mp3"));
        Assert.True(new NameMatcher("ぶんしょ").Matches("ﾌﾞﾝｼｮ"));
        Assert.False(new NameMatcher("xyz").Matches("report"));
    }

    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    [LibraryImport(ObjC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Selector(string name);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector, nint argument);
    [LibraryImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static unsafe partial nint CFStringCreateWithCharacters(nint allocator, char* characters, nint length);
    [LibraryImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static partial void CFRelease(nint handle);

    private static unsafe nint Text(string value)
    {
        fixed (char* p = value) return CFStringCreateWithCharacters(0, p, value.Length);
    }

    private static long FinderCompare(string a, string b)
    {
        NativeLibrary.Load("/System/Library/Frameworks/Foundation.framework/Foundation");
        nint x = Text(a), y = Text(b);
        var result = Send(x, Selector("localizedStandardCompare:"), y);
        CFRelease(x);
        CFRelease(y);
        return result;
    }
}

/// <summary>読み直しで、変わっていない項目を使い回す動き。</summary>
public sealed class ReloadTests : IDisposable
{
    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "exploremac-reload-" + Guid.NewGuid().ToString("N"))).FullName;
    public void Dispose() => Directory.Delete(_root, true);

    private string Write(string name, string text = "x")
    {
        var path = Path.Combine(_root, name);
        File.WriteAllText(path, text);
        return path;
    }

    private List<FileItem> Load(List<FileItem>? previous = null) => FolderLoader.Load(_root, TestContext.Current.CancellationToken, previous);
    private static string[] Sorted(List<FileItem> items) => ItemSorter.Sort(items, new SortOrder(SortKey.Name, true)).Select(i => i.Name).ToArray();

    [Fact]
    public void Unchanged_items_are_reused_and_changes_are_seen()
    {
        for (var i = 0; i < 300; i++) Write($"file{i}.txt");
        var first = Load();
        var ranks = first.ToDictionary(i => i, i => i.NameRank);
        Write("file7.txt", "longer");
        File.Delete(Path.Combine(_root, "file20.txt"));
        Write("file100a.txt");
        Write("あ.txt");
        Write("0.txt");

        var second = Load(first);

        Assert.Equal(302, second.Count);
        Assert.Equal(298, second.Count(ranks.ContainsKey));
        Assert.Equal(6, second.Single(i => i.Name == "file7.txt").Size);
        // 画面側も見ている古いインスタンスは書き換えない。
        Assert.All(ranks, p => Assert.Equal(p.Value, p.Key.NameRank));
        Assert.Equal(Sorted(Load()), Sorted(second));
    }

    [Fact]
    public void Order_stays_right_after_many_insertions_at_one_place()
    {
        for (var i = 0; i < 40; i++) Write($"a{i}.txt");
        Write("z.txt");
        var items = Load();
        // 毎回同じすき間に足して、順位の間を使い切らせる。
        for (var i = 0; i < 60; i++)
        {
            Write("b" + new string('b', i) + ".txt");
            items = Load(items);
        }
        Assert.Equal(Sorted(Load()), Sorted(items));
        Assert.Equal(items.Count, items.Select(i => i.NameRank).Distinct().Count());
    }

    [Fact]
    public void Replaced_contents_fall_back_to_a_full_read()
    {
        for (var i = 0; i < 600; i++) Write($"old{i}");
        var first = Load();
        foreach (var file in Directory.GetFiles(_root)) File.Delete(file);
        for (var i = 0; i < 500; i++) Write($"new{i}");
        Assert.Equal(Sorted(Load()), Sorted(Load(first)));
    }

    [Fact]
    public void Clock_matches_the_system_time_zone()
    {
        foreach (var seconds in new[] { 1d, 951782400, 1709164799.9, 1798000000, 4102444800 })
            Assert.Equal(DateTimeOffset.FromUnixTimeSeconds((long)seconds).LocalDateTime.ToString("yyyy/MM/dd HH:mm", System.Globalization.CultureInfo.InvariantCulture), LocalClock.Minute(seconds));
        Assert.Equal("", LocalClock.Minute(0));
        Assert.Equal("", LocalClock.Minute(double.NaN));
    }
}
