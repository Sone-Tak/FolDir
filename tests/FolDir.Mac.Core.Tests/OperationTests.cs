namespace ExploreMac.Core.Tests;

public sealed class OperationTests : IDisposable
{
    private readonly Sandbox _box = new();

    public void Dispose()
    {
        FakeServicesFixture.Services.AfterTrash = null;
        _box.Dispose();
    }

    private static OperationResult Run(string source, string directory, TransferMode mode, ConflictChoice choice,
        FileOperation? operation = null) =>
        (operation ?? new FileOperation()).Transfer([source], directory, mode, _ => choice);

    private static void AssertNoStaging(string directory) =>
        Assert.DoesNotContain(DirectoryReader.Read(directory), i => i.Name.StartsWith(".exploremac"));

    [Fact]
    public void PermanentDeleteKeepsLinkTargetsAndProtectedPlaces()
    {
        var kept = _box.File("kept/a.txt", "A");
        _box.File("gone/sub/b.txt");
        Directory.CreateSymbolicLink(_box.At("gone/link"), _box.At("kept"));
        var result = FileOps.DeletePermanently([_box.At("gone")]);
        Assert.Empty(result.Failures);
        Assert.False(Directory.Exists(_box.At("gone")));
        Assert.True(File.Exists(kept));
        // 本物の場所なので、消さずに判定だけを確かめる。
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.All(["/", "/Users", home, "/dev"], p => Assert.NotNull(FileOps.ProtectedReason(p)));
        Assert.Null(FileOps.ProtectedReason(kept));
    }

    [Fact]
    public void CopyIntoSameFolderKeepsBoth()
    {
        var a = _box.File("a.txt", "A");
        for (var i = 0; i < 2; i++) Run(a, _box.Root, TransferMode.Copy, ConflictChoice.Cancel);
        Assert.Equal("A", _box.Text("a - コピー.txt"));
        Assert.Equal("A", _box.Text("a - コピー (2).txt"));
    }

    [Fact]
    public void ConflictChoices()
    {
        var a = _box.File("a.txt", "new");
        var d = _box.Dir("d");
        _box.File("d/a.txt", "old");
        Assert.Empty(Run(a, d, TransferMode.Copy, ConflictChoice.Skip).Steps);
        Assert.Equal("old", _box.Text("d/a.txt"));
        Run(a, d, TransferMode.Copy, ConflictChoice.KeepBoth);
        Assert.Equal("new", _box.Text("d/a (2).txt"));
        Assert.Equal("old", _box.Text("d/a.txt"));
        var result = Run(a, d, TransferMode.Move, ConflictChoice.Replace);
        Assert.Equal("new", _box.Text("d/a.txt"));
        Assert.Null(_box.Text("a.txt"));
        Assert.Equal("old", File.ReadAllText(Assert.Single(result.Replaced).To));
        AssertNoStaging(d);
    }

    [Theory]
    [InlineData(TransferMode.Copy)]
    [InlineData(TransferMode.Move)]
    public void FailedReplaceRestoresOriginal(TransferMode mode)
    {
        var a = _box.File("a.txt", "new");
        var d = _box.Dir("d");
        var target = _box.File("d/a.txt", "old");
        // ゴミ箱に移した直後に入れる直前の元（移動元か一時ファイル）を消し、改名を失敗させる。
        FakeServicesFixture.Services.AfterTrash = _ =>
        {
            if (mode == TransferMode.Move) File.Move(a, _box.At("elsewhere"));
            else foreach (var s in Directory.GetFiles(d, ".exploremac-*")) File.Delete(s);
        };
        var result = Run(a, d, mode, ConflictChoice.Replace);
        Assert.Single(result.Failures);
        Assert.Empty(result.Steps);
        Assert.Empty(result.Replaced);
        Assert.Equal("old", File.ReadAllText(target));
        AssertNoStaging(d);
    }

    [Fact]
    public void FailedCopyKeepsExistingItem()
    {
        var a = _box.File("a.txt", "new");
        var d = _box.Dir("d");
        _box.File("d/a.txt", "old");
        File.SetUnixFileMode(a, UnixFileMode.None);
        var result = Run(a, d, TransferMode.Copy, ConflictChoice.Replace);
        File.SetUnixFileMode(a, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        // クローンは読み取り権限を要するので失敗し、置き換え先はそのまま残る。
        Assert.Single(result.Failures);
        Assert.Empty(result.Replaced);
        Assert.Equal("old", _box.Text("d/a.txt"));
        AssertNoStaging(d);
    }

    [Fact]
    public void RefusesFolderIntoItself()
    {
        var d = _box.Dir("d");
        var inner = _box.Dir("d/inner");
        foreach (var mode in new[] { TransferMode.Copy, TransferMode.Move })
            Assert.Single(Run(d, inner, mode, ConflictChoice.Replace).Failures);
        Assert.Single(Run(d, _box.At("D/Inner"), TransferMode.Copy, ConflictChoice.Replace).Failures);
        Assert.True(FileOps.Exists(inner));
    }

    [Fact]
    public void CopiesTreesAndLinks()
    {
        _box.File("src/x/y.txt", "deep");
        File.CreateSymbolicLink(_box.At("src/l"), "x/y.txt");
        var output = _box.Dir("out");
        var result = Run(_box.At("src"), output, TransferMode.Copy, ConflictChoice.Cancel);
        Assert.Empty(result.Failures);
        Assert.Equal("deep", _box.Text("out/src/x/y.txt"));
        Assert.Equal("x/y.txt", new FileInfo(output + "/src/l").LinkTarget);
    }

    [Fact]
    public void RenameRules()
    {
        var a = _box.File("a.txt", "A");
        _box.File("b.txt", "B");
        Assert.Throws<OperationException>(() => FileOps.Rename(a, "b.txt"));
        Assert.Equal("B", _box.Text("b.txt"));
        Assert.Throws<OperationException>(() => FileOps.Rename(a, "x/y"));
        var upper = FileOps.Rename(a, "A.txt");
        Assert.Contains(DirectoryReader.Read(_box.Root), i => i.Name == "A.txt");
        FileOps.MoveBack([new(a, upper)]);
        Assert.NotNull(FileOps.InvalidNameReason("  "));
        Assert.NotNull(FileOps.InvalidNameReason(new string('あ', 86)));
        Assert.Null(FileOps.InvalidNameReason("ok"));
    }

    [Fact]
    public void CreateFolderAndFileAvoidExistingNames()
    {
        Assert.EndsWith("/新しいフォルダ", FileOps.CreateFolder(_box.Root));
        Assert.EndsWith("/新しいフォルダ (2)", FileOps.CreateFolder(_box.Root));
        Assert.EndsWith("/n.txt", FileOps.CreateFile(_box.Root, "n.txt"));
        Assert.EndsWith("/n (2).txt", FileOps.CreateFile(_box.Root, "n.txt"));
        Assert.Throws<OperationException>(() => FileOps.CreateFile(_box.At("missing"), "n.txt"));
    }

    [Fact]
    public void MoveAndUndo()
    {
        var a = _box.File("a.txt", "A");
        var d = _box.Dir("d");
        var result = Run(a, d, TransferMode.Move, ConflictChoice.Cancel);
        Assert.Equal("A", _box.Text("d/a.txt"));
        Assert.Empty(FileOps.MoveBack(result.Steps).Failures);
        Assert.Equal("A", _box.Text("a.txt"));
    }

    [Fact]
    public void TrashAndUndo()
    {
        var a = _box.File("a.txt", "A");
        var result = FileOps.Trash([a, _box.At("missing")]);
        Assert.Single(result.Steps);
        Assert.Single(result.Failures);
        Assert.Empty(FileOps.MoveBack(result.Steps).Failures);
        Assert.Equal("A", _box.Text("a.txt"));
    }

    [Fact]
    public void CancelFromConflictStopsTheLoop()
    {
        var a = _box.File("a.txt");
        var b = _box.File("b.txt");
        var d = _box.Dir("d");
        _box.File("d/a.txt");
        var result = new FileOperation().Transfer([a, b], d, TransferMode.Copy, _ => ConflictChoice.Cancel);
        Assert.True(result.Cancelled);
        Assert.Null(_box.Text("d/b.txt"));
    }

    [Fact]
    public void CrossVolumePathMovesAndUndoes()
    {
        _box.File("src/x", "X");
        var d = _box.Dir("d");
        var operation = new FileOperation { AssumeCrossVolume = true };
        var result = Run(_box.At("src"), d, TransferMode.Move, ConflictChoice.Cancel, operation);
        Assert.Empty(result.Failures);
        Assert.Equal("X", _box.Text("d/src/x"));
        Assert.False(FileOps.Exists(_box.At("src")));
        Assert.Equal(1, operation.Progress.TotalBytes);
        Assert.Empty(FileOps.MoveBack(result.Steps).Failures);
        Assert.Equal("X", _box.Text("src/x"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedSourceRemovalIsRecordedAndUndoable(bool partlyRemoved)
    {
        var locked = _box.Dir("locked");
        _box.File("locked/src/x", "X");
        var d = _box.Dir("d");
        File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        var result = Run(_box.At("locked/src"), d, TransferMode.Move, ConflictChoice.Cancel,
            new FileOperation { AssumeCrossVolume = true });
        File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Assert.Single(result.Failures);
        Assert.Single(result.Steps);
        // 途中まで削除された状態も再現する。
        if (partlyRemoved) File.Delete(_box.At("locked/src/x"));

        var undo = FileOps.MoveBack(result.Steps);
        Assert.Empty(undo.Failures);
        Assert.Equal("X", _box.Text("locked/src/x"));
        Assert.False(FileOps.Exists(_box.At("d/src")));
    }

    [Fact]
    public void FolderSize()
    {
        _box.File("a/b", "123");
        _box.File("a/c/d", "12345");
        Assert.Equal(8, FileOps.SizeOf(_box.Root));
    }
}
