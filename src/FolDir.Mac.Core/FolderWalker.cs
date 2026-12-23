using System.Runtime.ExceptionServices;

namespace ExploreMac.Core;

/// <summary>数本のスレッドで木を歩く。検索とフォルダサイズで使う。</summary>
public sealed class FolderWalker
{
    // フォルダの読み取りは OS の中で互いに待ち合うため、増やしすぎると遅くなる。
    // 10 コア（高性能 4）の Mac での実測は、2 本 304 ms、4 本 208 ms、6 本 344 ms、10 本 600 ms。
    private static readonly int Workers = Math.Clamp(Environment.ProcessorCount, 2, 4);

    private readonly object _gate = new();
    private readonly Stack<string> _pending = new();
    private int _active;
    private bool _exhausted;
    private volatile bool _stopped;
    private ExceptionDispatchInfo? _failure;

    public void Cancel()
    {
        lock (_gate)
        {
            _stopped = true;
            Monitor.PulseAll(_gate);
        }
    }

    public bool IsCancelled => _stopped;

    /// <summary>
    /// 終わるまで戻らない。<paramref name="visit"/> はワーカースレッドで並行に呼ばれる。
    /// シンボリックリンクはたどらない。コールバックの例外は呼び出し元に投げ直す。
    /// </summary>
    public void Walk(string root, Action<List<FileItem>> visit, Func<FileItem, bool> enter)
    {
        lock (_gate)
        {
            _pending.Clear();
            _pending.Push(root);
            _exhausted = false;
            _failure = null;
        }
        var threads = new Thread[Workers - 1];
        for (var i = 0; i < threads.Length; i++)
        {
            threads[i] = new Thread(() => Work(visit, enter)) { IsBackground = true, Name = "FolderWalker" };
            threads[i].Start();
        }
        Work(visit, enter);
        foreach (var thread in threads) thread.Join();
        _failure?.Throw();
    }

    /// <summary>中止扱いにせず、残りの作業を捨てる。</summary>
    internal void FinishEarly()
    {
        lock (_gate)
        {
            _pending.Clear();
            _exhausted = true;
            Monitor.PulseAll(_gate);
        }
    }

    private void Work(Action<List<FileItem>> visit, Func<FileItem, bool> enter)
    {
        using var context = new ReadContext();
        while (Next() is { } folder)
        {
            List<string>? folders = null;
            try
            {
                var items = new List<FileItem>();
                try { context.Read(folder, items, default, this); }
                catch (ReadException) { }
                foreach (var item in items)
                    if (item.IsDirectory && !item.IsSymlink && enter(item)) (folders ??= []).Add(item.Path);
                visit(items);
            }
            catch (Exception e)
            {
                lock (_gate)
                {
                    _failure ??= ExceptionDispatchInfo.Capture(e);
                    _pending.Clear();
                    _exhausted = true;
                }
            }
            finally
            {
                Finish(folders);
            }
        }
    }

    private string? Next()
    {
        lock (_gate)
        {
            while (_pending.Count == 0 && _active > 0 && !_stopped) Monitor.Wait(_gate);
            if (_stopped || !_pending.TryPop(out var folder)) return null;
            _active++;
            return folder;
        }
    }

    private void Finish(List<string>? folders)
    {
        lock (_gate)
        {
            if (!_exhausted && folders is not null)
                foreach (var folder in folders) _pending.Push(folder);
            _active--;
            Monitor.PulseAll(_gate);
        }
    }
}
