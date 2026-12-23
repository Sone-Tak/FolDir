using System.Collections.Concurrent;

namespace FolDir.Mac.Core.Tests;

public sealed class BackgroundTests : IDisposable
{
    private readonly Sandbox _box = new();
    public void Dispose() => _box.Dispose();

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public void WatcherReportsChangesUntilDisposed()
    {
        using var changed = new SemaphoreSlim(0);
        var watcher = new FolderWatcher(_box.Root, () => changed.Release());
        Thread.Sleep(300);
        _box.File("new.txt");
        Assert.True(changed.Wait(Timeout, TestContext.Current.CancellationToken));
        watcher.Dispose();
        watcher.Dispose();
        while (changed.Wait(0, TestContext.Current.CancellationToken)) { }
        _box.File("later.txt");
        Assert.False(changed.Wait(700, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void WatcherCanBeDisposedFromItsCallback()
    {
        using var done = new ManualResetEventSlim();
        FolderWatcher? watcher = null;
        watcher = new FolderWatcher(_box.Root, () => { watcher!.Dispose(); done.Set(); });
        _box.File("new.txt");
        Assert.True(done.Wait(Timeout, TestContext.Current.CancellationToken));
    }

    private (List<FileItem> Found, bool Limited) Search(string query, bool hidden)
    {
        var found = new List<FileItem>();
        var limited = false;
        using var done = new ManualResetEventSlim();
        new FolderSearch().Start(_box.Root, query, hidden, found.AddRange, hit => { limited = hit; done.Set(); });
        Assert.True(done.Wait(Timeout, TestContext.Current.CancellationToken));
        return (found, limited);
    }

    [Fact]
    public void SearchFindsNestedNames()
    {
        _box.File("a/b/report.txt");
        _box.File("a/.hidden/report2.txt");
        _box.File("a/Thing.app/report3.txt");
        _box.Dir("Reports");
        Directory.CreateSymbolicLink(_box.At("loop"), _box.Root);
        var (found, limited) = Search("report", false);
        Assert.False(limited);
        Assert.Equal(["Reports", "report.txt"], found.Select(i => i.Name).Order(StringComparer.Ordinal));
        Assert.Equal(3, Search("report", true).Found.Count);
    }

    [Fact]
    public void CancelledSearchStaysSilent()
    {
        for (var i = 0; i < 300; i++) _box.File($"d{i}/hit");
        var calls = new ConcurrentQueue<string>();
        using var entered = new ManualResetEventSlim();
        var search = new FolderSearch();
        search.Start(_box.Root, "hit", false, _ =>
        {
            calls.Enqueue("batch");
            entered.Set();
        }, _ => calls.Enqueue("finish"));
        search.Cancel();
        var after = calls.Count;
        Thread.Sleep(300);
        Assert.Equal(after, calls.Count);
    }

    [Fact]
    public void WalkerRethrowsVisitorExceptions()
    {
        for (var i = 0; i < 100; i++) _box.File($"d{i}/e/f");
        Assert.Throws<InvalidOperationException>(() =>
            new FolderWalker().Walk(_box.Root, _ => throw new InvalidOperationException(), _ => true));
        Assert.Throws<InvalidOperationException>(() =>
            new FolderWalker().Walk(_box.Root, _ => { }, _ => throw new InvalidOperationException()));
    }

    [Fact]
    public void CancelledWalkerVisitsNothing()
    {
        var walker = new FolderWalker();
        walker.Cancel();
        walker.Walk(_box.Root, _ => Assert.Fail("visited"), _ => true);
        Assert.True(walker.IsCancelled);
    }
}
