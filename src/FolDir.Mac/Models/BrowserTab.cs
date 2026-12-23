using Avalonia.Threading;
using ExploreMac.App.Services;
using ExploreMac.Core;

namespace ExploreMac.App.Models;

/// <summary>1 つのタブ。場所、履歴、一覧の中身、選択を持つ。すべて UI スレッドで使う。</summary>
internal sealed class BrowserTab : IDisposable
{
    private sealed record Visit(string Location, double Offset, string? Focused);

    private readonly Stack<Visit> _back = new();
    private readonly Stack<Visit> _forward = new();
    private List<FileItem> _all = [];
    private int _generation;
    private FolderWatcher? _watcher;
    private FolderSearch? _search;
    private bool _reloading, _reloadAgain, _disposed;

    public string Location { get; private set; } = Places.HomePage;
    public string Title { get; private set; } = Places.Name(Places.HomePage);
    public IReadOnlyList<FileItem> Items { get; private set; } = [];
    public Selection Selection { get; } = new();
    public SortOrder Order { get; private set; } = new(Settings.Data.SortKey, Settings.Data.SortAscending);
    public ViewMode View { get; private set; } = Settings.Data.View;
    public double Offset { get; set; }
    public string Query { get; private set; } = "";
    public bool IsSearching { get; private set; }
    public bool HitSearchLimit { get; private set; }
    public bool IsLoading { get; private set; }
    internal bool IsReloading => _reloading;
    /// <summary>並べ替えの途中かどうか。測定に使う。</summary>
    internal bool IsArranging { get; private set; }
    public ReadException? Error { get; private set; }

    /// <summary>今の場所を含むリポジトリのブランチ。</summary>
    public GitBranch? Branch { get; private set; }
    /// <summary>一覧の中にあるリポジトリのブランチ名。パスで引く。</summary>
    public IReadOnlyDictionary<string, string> Branches { get; private set; } = new Dictionary<string, string>();
    private FolderWatcher? _headWatcher;
    private int _branchReading;
    /// <summary>リポジトリでないと分かっているフォルダ。読み直しのたびに調べ直さない。</summary>
    private HashSet<FileItem> _plain = [];

    public bool IsHome => Location == Places.HomePage;
    public bool CanGoBack => _back.Count > 0;
    public bool CanGoForward => _forward.Count > 0;
    public bool CanGoUp => Places.Parent(Location) is not null;

    /// <summary>場所が変わった。</summary>
    public event Action? Navigated;
    /// <summary>一覧の中身や状態が変わった。</summary>
    public event Action? Updated;
    /// <summary>ブランチの表示を直す必要がある。</summary>
    public event Action? BranchChanged;
    /// <summary>この項目を画面内に表示してほしい。</summary>
    public event Action<int>? Reveal;

    public IReadOnlyList<FileItem> Selected => Selection.Count == 0 ? [] : Selection.Indices.Select(i => Items[i]).ToList();

    /// <summary>選んだファイルの合計。フォルダは含めない。</summary>
    public (long Size, bool Any) SelectedFileSize()
    {
        var items = Items;
        long size = 0;
        var any = false;
        Selection.Each(i => { if (!items[i].IsDirectory) { size += items[i].Size; any = true; } });
        return (size, any);
    }

    public void Navigate(string location, string? select = null)
    {
        if (location == Location && Query.Length == 0)
        {
            Reload(select is null ? null : [select]);
            return;
        }
        if (location != Location)
        {
            _back.Push(Snapshot());
            _forward.Clear();
        }
        Open(new Visit(location, 0, select), select is not null);
    }

    private Visit Snapshot() => new(Location, Offset, Selection.Focus >= 0 && Selection.Focus < Items.Count ? Items[Selection.Focus].Name : null);

    public void GoBack()
    {
        if (!_back.TryPop(out var visit)) return;
        _forward.Push(Snapshot());
        Open(visit, false);
    }

    public void GoForward()
    {
        if (!_forward.TryPop(out var visit)) return;
        _back.Push(Snapshot());
        Open(visit, false);
    }

    /// <summary>親へ移動し、いま居たフォルダを選んだ状態にする。</summary>
    public void GoUp()
    {
        if (Places.Parent(Location) is { } parent) Navigate(parent, Path.GetFileName(Location) is { Length: > 0 } name ? name : null);
    }

    private void Open(Visit visit, bool reveal)
    {
        StopSearch();
        Query = "";
        _watcher?.Dispose();
        _watcher = null;
        Location = visit.Location;
        Branches = new Dictionary<string, string>();
        SetBranch(null);
        Title = Places.Name(Location);
        Error = null;
        _plain = [];
        _arranging++;
        _branchReading++;
        var generation = ++_generation;
        Navigated?.Invoke();
        if (IsHome)
        {
            IsLoading = false;
            Show([], null);
            return;
        }
        var path = Location;
        _watcher = new FolderWatcher(path, () => Dispatcher.UIThread.Post(() =>
        {
            if (path == Location) Reload();
        }));
        IsLoading = true;
        Updated?.Invoke();
        _reloading = false;
        Load(path, generation, items =>
        {
            Items = items;
            Offset = visit.Offset;
            var focus = visit.Focused is null ? -1 : IndexOf(visit.Focused);
            Selection.Reset(Items.Count, focus >= 0 ? [focus] : null, focus);
            if (reveal && focus >= 0) Reveal?.Invoke(focus);
        });
    }

    private void Load(string path, int generation, Action<List<FileItem>> apply)
    {
        var order = Order;
        var hidden = Settings.Data.ShowHidden;
        var previous = _reloading ? _all : null;
        Task.Run(() =>
        {
            List<FileItem> all = [];
            ReadException? error = null;
            try { all = FolderLoader.Load(path, default, previous); }
            catch (ReadException e) { error = e; }
            var visible = Arrange(all, order, hidden);
            Dispatcher.UIThread.Post(() =>
            {
                if (generation != _generation) return;
                _all = all;
                _arranging++;
                IsArranging = false;
                Error = error;
                IsLoading = false;
                // 読み込み中に並び順が変えられていたら、ここで合わせ直す。
                apply(order == Order && hidden == Settings.Data.ShowHidden ? visible : Arrange(all, Order, Settings.Data.ShowHidden));
                Updated?.Invoke();
                ReadBranches();
            });
        });
    }

    /// <summary>ブランチを裏で読み直し、変わっていたら知らせる。</summary>
    public void ReadBranches()
    {
        if (IsHome) return;
        var location = Location;
        // デスクトップや書類などは、中を見ようとしただけで macOS が許可を求めるため、開くまで触れない。
        var all = location == "/Volumes" ? [] : _all.ToArray();
        var reading = ++_branchReading;
        var plain = _plain;
        Task.Run(() =>
        {
            var branch = Git.Find(location);
            var inside = new Dictionary<string, string>();
            var checkedPlain = new HashSet<FileItem>();
            foreach (var item in all)
            {
                if (!item.IsBrowsable) continue;
                // 新しい依頼が来ていたら、結果は使われないのでやめる。
                if (reading != Volatile.Read(ref _branchReading)) return;
                // .git が増えればフォルダの更新日時が変わり、別のインスタンスになる。
                if (plain.Contains(item)) { checkedPlain.Add(item); continue; }
                if (Places.SpecialGlyph(item) is not null) continue;
                var folder = item.Path;
                if (folder == Places.Library) continue;
                if (Git.At(folder) is { } found) inside[folder] = found.Name;
                else if (!item.IsSymlink && !File.Exists(folder + "/.git") && !Directory.Exists(folder + "/.git")) checkedPlain.Add(item);
            }
            Dispatcher.UIThread.Post(() =>
            {
                if (reading != _branchReading || location != Location || _disposed) return;
                _plain = checkedPlain;
                if (branch == Branch && inside.Count == Branches.Count && inside.All(p => Branches.GetValueOrDefault(p.Key) == p.Value)) return;
                Branches = inside;
                SetBranch(branch);
                BranchChanged?.Invoke();
            });
        });
    }

    private void SetBranch(GitBranch? branch)
    {
        if (branch?.Directory != Branch?.Directory)
        {
            _headWatcher?.Dispose();
            _headWatcher = branch is null ? null : new FolderWatcher(branch.Directory, () => Dispatcher.UIThread.Post(ReadBranches));
        }
        Branch = branch;
    }

    private static List<FileItem> Arrange(List<FileItem> all, SortOrder order, bool hidden) =>
        ItemSorter.Sort(hidden ? all : all.FindAll(i => !i.IsHidden), order);

    /// <summary>選択と位置を保ったまま読み直す。</summary>
    /// <param name="select">読み直した後に選ぶ名前。null なら今の選択を保つ。</param>
    public void Reload(IReadOnlyCollection<string>? select = null)
    {
        if (IsHome) { Updated?.Invoke(); return; }
        if (Query.Length > 0)
        {
            // 検索結果は消えた項目だけを取り除く。
            var gone = Items.Where(i => !FileOps.Exists(i.Path)).ToHashSet();
            if (gone.Count > 0)
            {
                _arranging++;
                _all.RemoveAll(gone.Contains);
                Show(Items.Where(i => !gone.Contains(i)).ToList(), null);
            }
            return;
        }
        // 変更が続く間は、読み直しを重ねず終わってからもう一度だけ行う。
        if (_reloading && select is null) { _reloadAgain = true; return; }
        _reloading = true;
        Load(Location, ++_generation, items =>
        {
            _reloading = false;
            Replace(items, select);
            if (!_reloadAgain) return;
            _reloadAgain = false;
            Reload();
        });
    }

    private int IndexOf(string name)
    {
        for (var i = 0; i < Items.Count; i++) if (Items[i].Name == name) return i;
        return -1;
    }

    private void Show(IReadOnlyList<FileItem> items, IReadOnlyCollection<string>? select)
    {
        Replace(items, select);
        Updated?.Invoke();
    }

    /// <summary>一覧を差し替え、同じ項目の選択を引き継ぐ。</summary>
    private void Replace(IReadOnlyList<FileItem> items, IReadOnlyCollection<string>? select)
    {
        var old = Items;
        var focusPath = Selection.Focus >= 0 && Selection.Focus < old.Count ? old[Selection.Focus].Path : null;
        Items = items;
        List<int> selected = [];
        var focus = -1;
        if (select is null)
        {
            // ほとんどの項目は同じインスタンスなので、まずそれで探し、変わった分だけパスで探す。
            var focused = focusPath is null ? null : old[Selection.Focus];
            var wanted = new HashSet<FileItem>(Selection.Count, ReferenceEqualityComparer.Instance);
            foreach (var i in Selection.Indices) if (i < old.Count) wanted.Add(old[i]);
            if (wanted.Count > 0 || focused is not null)
                for (var i = 0; i < items.Count; i++)
                {
                    if (wanted.Remove(items[i])) selected.Add(i);
                    if (ReferenceEquals(items[i], focused)) focus = i;
                }
            var paths = wanted.Select(i => i.Path).ToHashSet();
            if (paths.Count > 0 || focus < 0 && focusPath is not null)
                for (var i = 0; i < items.Count; i++)
                {
                    var path = items[i].Path;
                    if (paths.Contains(path)) selected.Add(i);
                    if (path == focusPath) focus = i;
                }
        }
        else
        {
            var names = select.ToHashSet();
            for (var i = 0; i < items.Count; i++)
            {
                if (names.Contains(items[i].Name) && items[i].Directory == Location) selected.Add(i);
                if (focusPath is not null && items[i].Path == focusPath) focus = i;
            }
        }
        if (select is not null) focus = selected.Count > 0 ? selected[0] : focus;
        Selection.Reset(items.Count, selected, focus);
        if (select is not null && focus >= 0) Reveal?.Invoke(focus);
    }

    public void SetOrder(SortOrder order)
    {
        Order = order;
        Settings.Data.SortKey = order.Key;
        Settings.Data.SortAscending = order.Ascending;
        Settings.Save();
        Rearrange();
    }

    public void SetView(ViewMode view)
    {
        View = Settings.Data.View = view;
        Settings.Save();
        Offset = 0;
        Updated?.Invoke();
        if (Selection.Focus >= 0) Reveal?.Invoke(Selection.Focus);
    }

    /// <summary>並び順や隠しファイルの設定を今の中身に適用し直す。</summary>
    public void Rearrange()
    {
        var (all, order, hidden) = (_all, Order, Settings.Data.ShowHidden || Query.Length > 0);
        var arranging = ++_arranging;
        IsArranging = false;
        if (all.Count < 5000 || IsSearching) { Show(Arrange(all, order, hidden), null); return; }
        // 件数が多いときは裏で並べ、画面を止めない。見出しの矢印だけ先に変える。
        IsArranging = true;
        Updated?.Invoke();
        Task.Run(() =>
        {
            var items = Arrange(all, order, hidden);
            // 途中で並び順や中身が変わっていたら、新しいほうに任せる。
            Dispatcher.UIThread.Post(() => { if (arranging != _arranging || _disposed) return; IsArranging = false; Show(items, null); });
        });
    }

    private int _arranging;

    // 検索 --------------------------------------------------------------

    public void Search(string query)
    {
        query = query.Trim();
        if (query == Query) return;
        StopSearch();
        if (query.Length == 0)
        {
            Query = "";
            Offset = 0;
            if (IsHome) Navigated?.Invoke(); else { Items = []; Selection.Reset(0); Reload(); }
            return;
        }
        Query = query;
        _generation++;
        _arranging++;
        _reloading = false;
        IsSearching = true;
        IsLoading = false;
        HitSearchLimit = false;
        Error = null;
        Offset = 0;
        _all = [];
        Show([], []);
        var search = _search = new FolderSearch();
        search.Start(IsHome ? Places.Home : Location, query, Settings.Data.ShowHidden,
            batch => Dispatcher.UIThread.Post(() => { if (_search == search) AddResults(batch); }),
            limited => Dispatcher.UIThread.Post(() =>
            {
                if (_search != search) return;
                IsSearching = false;
                HitSearchLimit = limited;
                NameOrder.AssignRanks(_all);
                Rearrange();
            }));
    }

    private void AddResults(List<FileItem> batch)
    {
        _all.AddRange(batch);
        // 途中は届いた順に足すだけにし、読んでいる行が動かないようにする。並べ替えは完了時に行う。
        var items = new List<FileItem>(_all);
        var focus = Selection.Focus;
        var selected = Selection.Indices.ToList();
        Items = items;
        Selection.Reset(items.Count, selected, focus);
        Updated?.Invoke();
    }

    private void StopSearch()
    {
        _search?.Cancel();
        _search = null;
        IsSearching = false;
        HitSearchLimit = false;
    }

    public void Dispose()
    {
        _generation++;
        StopSearch();
        _watcher?.Dispose();
        _headWatcher?.Dispose();
        _disposed = true;
    }
}
