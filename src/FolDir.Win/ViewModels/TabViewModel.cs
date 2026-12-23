using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using FolDir.Core;
using FolDir.Win.Services;
using FolDir.Win.Shell;
using Microsoft.UI.Dispatching;

namespace FolDir.Win.ViewModels;

/// <summary>1 つのタブ。開いている場所・履歴・一覧の内容を持つ。</summary>
public sealed partial class TabViewModel : ObservableObject, IDisposable
{
    public const string Home = "home:";

    private const int MaxIncrementalEdits = 200;

    private readonly NavigationHistory _history = new();
    private readonly DispatcherQueueTimer _refreshTimer;
    private CancellationTokenSource _load = new();
    private FileSystemWatcher? _watcher;
    private FileSystemWatcher? _headWatcher;
    private int _branchReads;
    private bool _disposed;

    [ObservableProperty] public partial string Path { get; private set; } = "";
    [ObservableProperty] public partial string Title { get; private set; } = "";
    [ObservableProperty] public partial bool IsLoading { get; private set; }
    /// <summary>一覧の代わりに中央へ表示する説明。空なら表示しない。</summary>
    [ObservableProperty] public partial string Message { get; private set; } = "";
    /// <summary>検索中の語句。空なら通常のフォルダー表示。</summary>
    [ObservableProperty] public partial string Query { get; private set; } = "";

    public EntryCollection Items { get; } = [];
    public bool IsHome => Path == Home;
    public bool IsSearch => Query.Length > 0;
    public bool CanGoBack => _history.CanGoBack;
    public bool CanGoForward => _history.CanGoForward;
    public bool CanGoUp => !IsHome;

    /// <summary>一覧を読み込み終えた。引数は選択すべき項目名（なければ null）。</summary>
    public event Action<string?>? Loaded;
    /// <summary>並び順を変えずに、項目のサイズや日時だけが変わった。</summary>
    public event Action<FileEntry>? EntryUpdated;
    /// <summary>自動更新で全件を入れ替える直前と直後。選択を保つために使う。</summary>
    public event Action? Resetting;
    public event Action? ResetDone;
    /// <summary>この場所か、中にあるフォルダーの Git ブランチが変わった。</summary>
    public event Action? BranchesChanged;

    /// <summary>開いているフォルダーを含むリポジトリのブランチ。なければ null。</summary>
    public GitBranch? Branch { get; private set; }
    /// <summary>一覧の中で、それ自身がリポジトリであるフォルダーのブランチ名。パスで引く。</summary>
    public Dictionary<string, string> Branches { get; private set; } = [];

    public TabViewModel()
    {
        _refreshTimer = App.DispatcherQueue.CreateTimer();
        _refreshTimer.IsRepeating = false;
        _refreshTimer.Tick += async (_, _) => await RefreshQuietlyAsync();
    }

    public Task NavigateAsync(string path, string? select = null)
    {
        _history.Push(path);
        return LoadAsync(path, select);
    }

    public Task GoBackAsync() => CanGoBack ? LoadAsync(_history.GoBack(), CurrentFolderName()) : Task.CompletedTask;
    public Task GoForwardAsync() => CanGoForward ? LoadAsync(_history.GoForward(), null) : Task.CompletedTask;

    public Task GoUpAsync()
    {
        if (IsHome) return Task.CompletedTask;
        string? parent = System.IO.Path.GetDirectoryName(Path);
        return NavigateAsync(parent ?? Home, CurrentFolderName());
    }

    public Task RefreshAsync() => IsSearch ? SearchAsync(Query) : LoadAsync(Path, null, reload: true);

    private string? CurrentFolderName() => IsHome ? null : PathText.DisplayName(Path);

    private async Task LoadAsync(string path, string? select, bool reload = false)
    {
        var ct = Restart();
        StopWatching();
        if (path != Path)
        {
            // 別のリポジトリの名前を、読み終わるまで出したままにしない。同じリポジトリの中の移動では、そのまま使える。
            _branchReads++;
            Branches = [];
            SetBranch(Branch is { } b && (path == b.Root || path.StartsWith(b.Root + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) ? b : null);
        }
        Path = path;
        Query = "";
        Title = path == Home ? "ホーム" : PathText.DisplayName(path);
        OnPropertyChanged(nameof(CanGoBack));
        Message = "";
        if (path == Home)
        {
            Items.ReplaceAll([]);
            IsLoading = false;
            Loaded?.Invoke(null);
            return;
        }

        var started = Stopwatch.GetTimestamp();
        var work = Task.Run(() => ReadSorted(path, ct), ct);
        // 速く終わるときは前の表示のまま切り替え、ちらつきを避ける。
        if (await Task.WhenAny(work, Task.Delay(150)) != work && !ct.IsCancellationRequested)
        {
            IsLoading = true;
            if (!reload) Items.ReplaceAll([]);
        }

        List<FileEntry> entries = [];
        string message = "";
        try
        {
            entries = await work;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            message = Describe(ex);
        }
        if (ct.IsCancellationRequested) return;

        IsLoading = false;
        Items.ReplaceAll(entries);
        Message = message.Length > 0 ? message : entries.Count == 0 ? "このフォルダーは空です。" : "";
        Debug.WriteLine($"Loaded {entries.Count} items in {Stopwatch.GetElapsedTime(started).TotalMilliseconds:0} ms: {path}");
        Loaded?.Invoke(select);
        MemoryTrimmer.Request();
        if (message.Length > 0) return;
        _ = ReadBranchesAsync();
        await WatchAsync(path, ct);
    }

    public async Task SearchAsync(string query)
    {
        query = query.Trim();
        if (IsHome) return;
        if (query.Length == 0)
        {
            if (IsSearch) await LoadAsync(Path, null);
            return;
        }

        var ct = Restart();
        StopWatching();
        Query = query;
        Message = "";
        IsLoading = true;
        Items.ReplaceAll([]);
        Loaded?.Invoke(null);
        try
        {
            await foreach (var batch in DirectoryReader.SearchAsync(Path, query, AppSettings.Current.ShowHidden, ct))
            {
                if (ct.IsCancellationRequested) return;
                foreach (var entry in batch) Items.Add(entry);
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!ct.IsCancellationRequested) Message = Describe(ex);
        }
        if (ct.IsCancellationRequested) return;
        IsLoading = false;
        if (Items.Count == 0 && Message.Length == 0) Message = $"「{query}」に一致する項目はありません。";
    }

    public async Task ResortAsync()
    {
        var entries = Items.ToList();
        var ct = _load.Token;
        var sorted = await Task.Run(() => Sort(entries, ct));
        // 並べ替えの間に内容が変わっていたら、古い一覧で上書きしない。
        if (ct.IsCancellationRequested || entries.Count != Items.Count) return;
        ReplaceKeepingSelection(sorted);
    }

    private void ReplaceKeepingSelection(List<FileEntry> entries)
    {
        Resetting?.Invoke();
        Items.ReplaceAll(entries);
        ResetDone?.Invoke();
    }

    private static List<FileEntry> ReadSorted(string path, CancellationToken ct) =>
        Sort(DirectoryReader.Read(path, AppSettings.Current.ShowHidden, ct), ct);

    private static List<FileEntry> Sort(List<FileEntry> entries, CancellationToken ct) =>
        EntrySorter.Sort(entries, AppSettings.Current.SortColumn, AppSettings.Current.SortDescending, ShellInfo.TypeName, ct);

    private CancellationToken Restart()
    {
        _load.Cancel();
        _load = new();
        return _load.Token;
    }

    // ---- 外部での変更の反映 ----

    private async Task WatchAsync(string path, CancellationToken ct)
    {
        // ネットワーク上のフォルダーでは開始に時間がかかる。
        var watcher = await Task.Run(() =>
        {
            FileSystemWatcher? w = null;
            try
            {
                w = new FileSystemWatcher(path)
                {
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite | NotifyFilters.Attributes,
                };
                void Notify() => App.DispatcherQueue.TryEnqueue(() => { if (_watcher == w && !_refreshTimer.IsRunning) _refreshTimer.Start(); });
                w.Created += (_, _) => Notify();
                w.Deleted += (_, _) => Notify();
                w.Changed += (_, _) => Notify();
                w.Renamed += (_, _) => Notify();
                w.Error += (_, _) => Notify();
                w.EnableRaisingEvents = true;
                return w;
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
            {
                w?.Dispose();
                return null; // 監視できない場所でも、F5 で更新できる。
            }
        });
        if (ct.IsCancellationRequested || _disposed) watcher?.Dispose();
        else _watcher = watcher;
        _refreshTimer.Interval = TimeSpan.FromMilliseconds(300);
    }

    private void StopWatching()
    {
        _refreshTimer.Stop();
        _watcher?.Dispose();
        _watcher = null;
    }

    /// <summary>選択とスクロール位置を保ったまま、最新の内容に合わせる。</summary>
    public async Task RefreshQuietlyAsync()
    {
        if (IsHome || IsSearch || IsLoading) return;
        var ct = _load.Token;
        string path = Path;
        var started = Stopwatch.GetTimestamp();
        List<FileEntry> latest;
        try
        {
            latest = await Task.Run(() => ReadSorted(path, ct), ct);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (ct.IsCancellationRequested) return;
            Items.ReplaceAll([]);
            Message = Describe(ex);
            return;
        }
        if (ct.IsCancellationRequested) return;
        // 巨大なフォルダーが変わり続けても、読み直しばかりにならないようにする。
        _refreshTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(300, Stopwatch.GetElapsedTime(started).TotalMilliseconds * 5));

        int folders = Items.Count(e => e.IsDirectory);
        if (!ListReconciler.TryApply(Items, latest, MaxIncrementalEdits, e => EntryUpdated?.Invoke(e))) ReplaceKeepingSelection(latest);
        Message = Items.Count == 0 ? "このフォルダーは空です。" : "";
        if (Items.Count(e => e.IsDirectory) != folders) _ = ReadBranchesAsync();
    }

    // ---- Git ----

    /// <summary>一覧の表示を待たせないよう、読み込みの後に別スレッドで調べる。</summary>
    public async Task ReadBranchesAsync()
    {
        if (IsHome || IsSearch || _disposed) return;
        int read = ++_branchReads;
        string path = Path;
        var folders = Items.Where(e => e.IsDirectory).Select(e => e.FullPath).ToList();
        var (branch, inside) = await Task.Run(() =>
        {
            var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var folder in folders)
            {
                if (Volatile.Read(ref _branchReads) != read) break;
                if (Git.At(folder) is { } inner) found[folder] = inner.Name;
            }
            return (Git.Find(path), found);
        });
        if (read != _branchReads || _disposed) return;
        if (branch == Branch && inside.Count == Branches.Count && inside.All(p => Branches.GetValueOrDefault(p.Key) == p.Value)) return;
        Branches = inside;
        SetBranch(branch);
    }

    private void SetBranch(GitBranch? branch)
    {
        if (branch?.Directory != Branch?.Directory)
        {
            _headWatcher?.Dispose();
            _headWatcher = branch is null ? null : WatchHead(branch.Directory);
        }
        Branch = branch;
        BranchesChanged?.Invoke();
    }

    // ブランチを切り替えると、Git は HEAD を新しいファイルに置き換える。
    private FileSystemWatcher? WatchHead(string directory)
    {
        try
        {
            var watcher = new FileSystemWatcher(directory, "HEAD");
            void Notify() => App.DispatcherQueue.TryEnqueue(() => _ = ReadBranchesAsync());
            watcher.Changed += (_, _) => Notify();
            watcher.Created += (_, _) => Notify();
            watcher.Renamed += (_, _) => Notify();
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException)
        {
            return null; // 監視できなくても、ウィンドウに戻ったときに読み直す。
        }
    }

    private static string Describe(Exception ex) => ex switch
    {
        UnauthorizedAccessException => "このフォルダーを開く権限がありません。",
        DirectoryNotFoundException => "フォルダーが見つかりません。移動または削除された可能性があります。",
        _ => "フォルダーを開けませんでした。" + Environment.NewLine + ex.Message,
    };

    public void Dispose()
    {
        _disposed = true;
        _load.Cancel();
        StopWatching();
        _headWatcher?.Dispose();
        MemoryTrimmer.Request();
    }
}
