namespace FolDir.Mac.Core;

/// <summary>
/// 指定フォルダ以下の名前を検索する。コールバックは専用の 1 スレッドから順に呼ぶので重ならない。
/// コールバックの中で、<see cref="Cancel"/> を呼ぶスレッドを同期的に待たないこと。
/// </summary>
public sealed class FolderSearch
{
    public const int Limit = 50_000;

    private volatile Session? _session;

    public void Start(string root, string query, bool includeHidden,
        Action<List<FileItem>> onBatch, Action<bool> onFinish)
    {
        _session?.Cancel();
        var session = new Session();
        _session = session;
        new Thread(() => session.Run(root, query, includeHidden, onBatch, onFinish))
        {
            IsBackground = true, Name = "FolderSearch",
        }.Start();
    }

    public void Cancel() => _session?.Cancel();

    private sealed class Session
    {
        private readonly FolderWalker _walker = new();
        private readonly object _found = new();
        private readonly object _delivery = new();
        private List<FileItem> _batch = [];
        private int _total;
        private bool _limited;

        public void Cancel()
        {
            _walker.Cancel();
            // 実行中のコールバックが終わるのを待つ。同期的に呼び返された場合に固まらないよう上限を置く。
            if (Monitor.TryEnter(_delivery, TimeSpan.FromSeconds(1))) Monitor.Exit(_delivery);
        }

        public void Run(string root, string query, bool includeHidden,
            Action<List<FileItem>> onBatch, Action<bool> onFinish)
        {
            using var done = new ManualResetEventSlim();
            var matcher = new NameMatcher(query);
            var walk = new Thread(() =>
            {
                try
                {
                    _walker.Walk(root,
                        items => Collect(items, matcher, includeHidden),
                        item => (includeHidden || !item.IsHidden) && !item.IsPackage);
                }
                catch (Exception e)
                {
                    // 検索の失敗でアプリを落とさない。
                    System.Diagnostics.Trace.TraceError(e.ToString());
                }
                finally
                {
                    done.Set();
                }
            }) { IsBackground = true, Name = "FolderSearch.walk" };
            walk.Start();

            var wait = 50;
            while (!done.Wait(wait))
            {
                Flush(onBatch);
                wait = 100;
            }
            walk.Join();
            Flush(onBatch);
            lock (_delivery)
                if (!_walker.IsCancelled) onFinish(_limited);
        }

        private void Collect(List<FileItem> items, NameMatcher matcher, bool includeHidden)
        {
            List<FileItem>? hits = null;
            foreach (var item in items)
                if ((includeHidden || !item.IsHidden) && matcher.Matches(item.Name)) (hits ??= []).Add(item);
            if (hits is null) return;
            bool full;
            lock (_found)
            {
                _batch.AddRange(hits);
                _total += hits.Count;
                full = _total >= Limit;
                if (full) _limited = true;
            }
            if (full) _walker.FinishEarly();
        }

        private void Flush(Action<List<FileItem>> onBatch)
        {
            List<FileItem> batch;
            lock (_found)
            {
                if (_batch.Count == 0) return;
                batch = _batch;
                _batch = [];
            }
            lock (_delivery)
                if (!_walker.IsCancelled) onBatch(batch);
        }
    }
}
