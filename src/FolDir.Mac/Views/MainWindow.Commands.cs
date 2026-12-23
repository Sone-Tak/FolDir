using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ExploreMac.App.Controls;
using ExploreMac.App.Models;
using ExploreMac.App.Services;
using ExploreMac.Core;
using ExploreMac.Platform;

namespace ExploreMac.App.Views;

internal sealed partial class MainWindow
{
    // 切り取りはアプリ全体で 1 つ。クリップボードが他で書き換わったら無効になる。
    private static HashSet<string> _cutPaths = [];
    private static long _cutStamp;
    private static List<string>? _dragged;

    private bool InTrash => _tab.Location == Places.TrashPath || _tab.Location.StartsWith(Places.TrashPath + "/", StringComparison.Ordinal);
    private bool CanWriteHere => !_tab.IsHome && _tab.Query.Length == 0 && _tab.Error is null && !InTrash;

    // 開く ----------------------------------------------------------------

    /// <summary>フォルダなら移動し、ファイルなら親フォルダで選んで見せる。</summary>
    internal void OpenPath(string path)
    {
        if (path == Places.HomePage || Directory.Exists(path)) { _tab.Navigate(path); FocusContent(); }
        else if (File.Exists(path)) { _tab.Navigate(Path.GetDirectoryName(path)!, Path.GetFileName(path)); FocusContent(); }
        else _ = _dialogs.AskAsync("場所が見つかりません", $"「{path}」はありません。パスを確かめてください。", ["閉じる"]);
    }

    /// <summary>他のアプリや起動時の指定で開く。すでに開いているタブがあれば、そこへ切り替える。</summary>
    internal void OpenFromOutside(string path)
    {
        var folder = Directory.Exists(path) ? path : Path.GetDirectoryName(path)!;
        if (_tabs.Find(t => t.Location == folder) is { } open) Activate(open);
        else if (!_tab.IsHome || _tab.Query.Length > 0) AddTab(folder);
        if (_tab.Location != folder || folder != path) OpenPath(path);
        base.Activate();
    }

    private async void OpenSelection()
    {
        var items = _tab.Selected;
        if (items.Count > 15 && (await _dialogs.AskAsync($"{items.Count:N0} 個の項目を開きますか？", "一度にたくさん開くと、時間がかかることがあります。", ["開く", "キャンセル"])).Button != 0) return;
        var folders = items.Where(i => i.IsBrowsable).ToList();
        foreach (var file in items.Where(i => !i.IsBrowsable))
            if (!Workspace.Open(file.Path)) await _dialogs.AskAsync("開けませんでした", $"「{file.DisplayName}」を開けるアプリが見つかりません。右クリックの「このアプリで開く」から選べます。", ["閉じる"]);
        foreach (var folder in folders.Skip(1)) AddTab(folder.Path, false);
        if (folders.Count > 0) _tab.Navigate(folders[0].Path);
    }

    private void PreviewSelection(bool toggle)
    {
        var selected = _tab.Selected;
        if (selected.Count == 0) { if (toggle) QuickLook.Close(); return; }
        // 1 つだけ選んでいるときも、その項目だけを渡す。矢印キーは一覧側で動かす。
        var paths = selected.Select(i => i.Path).ToList();
        if (toggle) QuickLook.Toggle(paths, 0); else QuickLook.Update(paths, 0);
    }

    private void RefreshAll() { Drives.Refresh(); _sidebar.Rebuild(); _sidebar.Refresh(); if (_tab.IsHome && _tab.Query.Length == 0) _home.Rebuild(); _tab.Reload(); }

    private async void Eject(string path)
    {
        // 開いたままだと取り出せないため、先に離れておく。
        foreach (var tab in _tabs.Where(t => t.Location == path || t.Location.StartsWith(path + "/", StringComparison.Ordinal))) tab.Navigate(Places.HomePage);
        if (await Volumes.EjectAsync(path) is { } reason) await _dialogs.AskAsync("取り出せませんでした", reason, ["閉じる"]);
        RefreshAll();
    }

    // クリップボード ---------------------------------------------------------

    private void SyncClipboard()
    {
        if (_cutPaths.Count == 0 || FileClipboard.ChangeCount == _cutStamp) return;
        _cutPaths = [];
        _files.Redraw();
    }

    private void CopySelection(bool cut)
    {
        var paths = _tab.Selected.Select(i => i.Path).ToList();
        if (paths.Count == 0 || cut && InTrash) return;
        FileClipboard.SetFiles(paths, cut);
        _cutPaths = cut ? [.. paths] : [];
        _cutStamp = FileClipboard.ChangeCount;
        _files.Redraw();
        UpdateState();
    }

    private void Paste()
    {
        if (!CanWriteHere) return;
        var (paths, cut) = FileClipboard.GetFiles();
        if (paths.Count == 0) return;
        if (cut) { FileClipboard.Clear(); _cutPaths = []; }
        _ = Transfer(paths, _tab.Location, cut ? TransferMode.Move : TransferMode.Copy);
    }

    private void CopyPath()
    {
        var paths = _tab.Selection.Count > 0 ? _tab.Selected.Select(i => i.Path) : [_tab.Location];
        FileClipboard.SetText(string.Join("\n", paths));
        UpdateState();
    }

    // ファイル操作 ----------------------------------------------------------

    internal async Task Transfer(IReadOnlyList<string> sources, string directory, TransferMode mode)
    {
        var verb = mode == TransferMode.Move ? "移動" : "コピー";
        var operation = new FileOperation();
        var strip = new ProgressStrip(operation, verb);
        _progress.Children.Add(strip);
        ConflictChoice? always = null;
        ConflictChoice Resolve(string name)
        {
            if (always is { } fixedChoice) return fixedChoice;
            var (button, all) = Dispatcher.UIThread.InvokeAsync(() => _dialogs.AskAsync(
                $"「{name}」はすでにあります", $"「{Places.Name(directory)}」に同じ名前の項目があります。置き換えると、今ある項目はゴミ箱に入ります。",
                ["置き換える", "両方残す", "スキップ", "中止"], sources.Count > 1 ? "残りの項目にも同じ操作をする" : null)).GetAwaiter().GetResult();
            var choice = button switch { 0 => ConflictChoice.Replace, 1 => ConflictChoice.KeepBoth, 2 => ConflictChoice.Skip, _ => ConflictChoice.Cancel };
            if (all) always = choice;
            return choice;
        }
        var result = await Operations.Transfer(operation, sources, directory, mode, Resolve);
        strip.Stop();
        _progress.Children.Remove(strip);
        if (_tab.Location == directory) _tab.Reload(result.Steps.Select(s => Path.GetFileName(s.To)).ToList());
        await Report(result, $"一部の項目を{verb}できませんでした");
    }

    private async Task Report(OperationResult result, string title)
    {
        if (result.Failures.Count == 0) return;
        var lines = result.Failures.Take(6).Select(f => $"「{f.Name}」: {f.Reason}").ToList();
        if (result.Failures.Count > 6) lines.Add($"ほか {result.Failures.Count - 6:N0} 個");
        await _dialogs.AskAsync(title, string.Join("\n", lines), ["閉じる"]);
    }

    private async void DeleteSelection()
    {
        var paths = _tab.Selected.Select(i => i.Path).ToList();
        if (paths.Count == 0 || InTrash) return;
        var next = _tab.Selection.Indices.First();
        var result = await Operations.Trash(paths);
        // 続けて操作できるよう、消えた位置にある項目を選ぶ。
        var gone = result.Steps.Select(s => s.From).ToHashSet();
        var rest = _tab.Items.Where(i => !gone.Contains(i.Path)).ToList();
        if (_tab.Query.Length == 0 && rest.Count > 0) _tab.Reload([rest[Math.Min(next, rest.Count - 1)].Name]); else _tab.Reload();
        await Report(result, "ゴミ箱に入れられませんでした");
    }

    /// <summary>ゴミ箱に入れずに消す。元に戻せないため、必ず確かめる。</summary>
    private async void DeletePermanently()
    {
        var items = _tab.Selected;
        if (items.Count == 0) return;
        var what = items.Count == 1 ? $"「{items[0].DisplayName}」" : $"{items.Count:N0} 個の項目";
        if ((await _dialogs.AskAsync($"{what}を完全に削除しますか？", "ゴミ箱には入らず、すぐに消えます。この操作は取り消せません。", ["完全に削除", "キャンセル"], danger: true)).Button != 0) return;
        var strip = Busy("削除しています…");
        var result = await Operations.DeletePermanently(items.Select(i => i.Path).ToList());
        _progress.Children.Remove(strip);
        _tab.Reload();
        await Report(result, "削除できませんでした");
    }

    private void RenameSelection()
    {
        if (_tab.Selection.Count == 1 && !InTrash) _files.BeginRename(_tab.Selection.Indices.First());
    }

    private async void CommitRename(FileItem item, string name)
    {
        try
        {
            var target = await Operations.Rename(item.Path, name);
            // 検索結果の項目は一覧の作り直しで追えないため、検索をやめて場所を見せる。
            if (_tab.Query.Length > 0) _tab.Navigate(item.Directory, Path.GetFileName(target)); else _tab.Reload([Path.GetFileName(target)]);
        }
        catch (IOException e) { await _dialogs.AskAsync("名前を変更できませんでした", e.Message, ["閉じる"]); FocusContent(); }
    }

    private async void Create(bool folder)
    {
        if (!CanWriteHere) return;
        var tab = _tab;
        var directory = tab.Location;
        try
        {
            var path = await Operations.Create(() => folder ? FileOps.CreateFolder(directory) : FileOps.CreateFile(directory, "新しいテキスト.txt"), "作成");
            // 作った項目が一覧に出たら、そのまま名前を付けられるようにする。
            void Begin(int index)
            {
                tab.Reveal -= Begin;
                Dispatcher.UIThread.Post(() => { if (tab == _tab && index < tab.Items.Count && tab.Items[index].Path == path) _files.BeginRename(index); }, DispatcherPriority.Background);
            }
            tab.Reveal += Begin;
            tab.Reload([Path.GetFileName(path)]);
        }
        catch (IOException e) { await _dialogs.AskAsync("作成できませんでした", e.Message, ["閉じる"]); }
    }

    private async void Undo()
    {
        if (await Operations.Undo() is not { } result) return;
        _tab.Reload();
        await Report(result, "一部を元に戻せませんでした");
    }

    // ドラッグ -------------------------------------------------------------

    private async void StartDrag(PointerPressedEventArgs press)
    {
        var items = _tab.Selected;
        if (items.Count == 0) return;
        var data = new DataTransfer();
        foreach (var item in items)
        {
            IStorageItem? file = item.IsDirectory ? await StorageProvider.TryGetFolderFromPathAsync(item.Path) : await StorageProvider.TryGetFileFromPathAsync(item.Path);
            if (file is not null) data.Add(DataTransferItem.CreateFile(file));
        }
        _dragged = items.Select(i => i.Path).ToList();
        try { await DragDrop.DoDragDropAsync(press, data, DragDropEffects.Copy | DragDropEffects.Move); }
        finally { _dragged = null; _files.Canvas.SetDropTarget(-1); }
    }

    private static List<string> DraggedPaths(DragEventArgs e) =>
        _dragged ?? e.DataTransfer.TryGetFiles()?.Select(f => f.TryGetLocalPath()).OfType<string>().Select(p => p.Length > 1 ? p.TrimEnd('/') : p).ToList() ?? [];

    /// <summary>同じドライブなら移動、別のドライブならコピー。⌥ でコピー、⌘ で移動に固定する。</summary>
    private static DragDropEffects EffectFor(DragEventArgs e, IReadOnlyList<string> paths, string directory)
    {
        if (paths.Count == 0 || paths.Any(p => directory == p || directory.StartsWith(p + "/", StringComparison.Ordinal))) return DragDropEffects.None;
        var copy = e.KeyModifiers.HasFlag(KeyModifiers.Alt)
            || !e.KeyModifiers.HasFlag(KeyModifiers.Meta) && FileOps.Device(paths[0]) != FileOps.Device(directory);
        if (!copy && paths.All(p => Path.GetDirectoryName(p) == directory)) return DragDropEffects.None;
        return copy ? DragDropEffects.Copy : DragDropEffects.Move;
    }

    private void Drop(DragEventArgs e, string directory)
    {
        var paths = DraggedPaths(e);
        var effect = e.DragEffects = EffectFor(e, paths, directory);
        e.Handled = true;
        if (effect != DragDropEffects.None) _ = Transfer(paths, directory, effect == DragDropEffects.Copy ? TransferMode.Copy : TransferMode.Move);
    }

    private void RegisterDropTarget(Control control, string path)
    {
        DragDrop.SetAllowDrop(control, true);
        DragDrop.AddDragOverHandler(control, (_, e) =>
        {
            e.DragEffects = path == Places.TrashPath ? DragDropEffects.Move : EffectFor(e, DraggedPaths(e), path);
            control.Classes.Set("drop", e.DragEffects != DragDropEffects.None);
            e.Handled = true;
        });
        DragDrop.AddDragLeaveHandler(control, (_, _) => control.Classes.Remove("drop"));
        DragDrop.AddDropHandler(control, async (_, e) =>
        {
            control.Classes.Remove("drop");
            if (path != Places.TrashPath) { Drop(e, path); return; }
            e.Handled = true;
            var result = await Operations.Trash(DraggedPaths(e));
            _tab.Reload();
            await Report(result, "ゴミ箱に入れられませんでした");
        });
    }

    private void RegisterFileDrop()
    {
        string Target(DragEventArgs e, out int index)
        {
            index = _files.Canvas.FolderAt(e.GetPosition(_files.Canvas));
            return index >= 0 ? _tab.Items[index].Path : _tab.Location;
        }
        DragDrop.SetAllowDrop(_files, true);
        DragDrop.AddDragOverHandler(_files, (_, e) =>
        {
            var directory = Target(e, out var index);
            e.DragEffects = index < 0 && !CanWriteHere ? DragDropEffects.None : EffectFor(e, DraggedPaths(e), directory);
            _files.Canvas.SetDropTarget(e.DragEffects == DragDropEffects.None ? -1 : index);
            e.Handled = true;
        });
        DragDrop.AddDragLeaveHandler(_files, (_, _) => _files.Canvas.SetDropTarget(-1));
        DragDrop.AddDropHandler(_files, (_, e) =>
        {
            var directory = Target(e, out var index);
            _files.Canvas.SetDropTarget(-1);
            if (index >= 0 || CanWriteHere) Drop(e, directory);
        });
    }

    // メニュー -------------------------------------------------------------

    private IEnumerable<Control> NewItems() =>
    [
        Ui.Item("フォルダ", () => Create(true), "Cmd+Shift+N", Glyphs.Folder),
        Ui.Item("テキストファイル", () => Create(false), glyph: Glyphs.Document),
    ];

    private IEnumerable<Control> SortItems()
    {
        var order = _tab.Order;
        foreach (var (key, name) in new[] { (SortKey.Name, "名前"), (SortKey.Modified, "更新日時"), (SortKey.Kind, "種類"), (SortKey.Size, "サイズ"), (SortKey.Created, "作成日時") })
            yield return Ui.Check(name, order.Key == key, () => _tab.SetOrder(new SortOrder(key, key is SortKey.Name or SortKey.Kind)));
        yield return new Separator();
        yield return Ui.Check("昇順", order.Ascending, () => _tab.SetOrder(order with { Ascending = true }));
        yield return Ui.Check("降順", !order.Ascending, () => _tab.SetOrder(order with { Ascending = false }));
    }

    private IEnumerable<Control> ViewItems() =>
    [
        Ui.Check("詳細表示", _tab.View == ViewMode.Details, () => _tab.SetView(ViewMode.Details)),
        Ui.Check("中アイコン", _tab.View == ViewMode.Tiles && _tileSize.Value == MediumTile, () => ShowTiles(MediumTile)),
        Ui.Check("大アイコン", _tab.View == ViewMode.Tiles && _tileSize.Value == LargeTile, () => ShowTiles(LargeTile)),
        new Separator(),
        Ui.Check("詳細ペイン", Settings.Data.ShowDetails, ToggleDetails),
        Ui.Check("ファイル名の拡張子", Settings.Data.ShowExtensions, ToggleExtensions),
        Ui.Check("隠しファイル", Settings.Data.ShowHidden, ToggleHidden),
        new Separator(),
        Menus.Sub("テーマ", Glyphs.Theme, Themes.Select(t => (Control)Ui.Check(t.Name, Settings.Data.Theme == t.Theme, () => Settings.SetTheme(t.Theme)))),
    ];

    private const double MediumTile = 96, LargeTile = 176;

    private void ShowTiles(double size)
    {
        _tileSize.Value = size;
        _tab.SetView(ViewMode.Tiles);
    }

    private static readonly (string Name, ThemeChoice Theme)[] Themes = [("ライト", ThemeChoice.Light), ("ダーク", ThemeChoice.Dark), ("macOSの設定に合わせる", ThemeChoice.System)];
    private readonly List<(NativeMenuItem Item, ThemeChoice Theme)> _themeItems = [];

    /// <summary>メニューバーの印を合わせる。別のウィンドウで変えたときも呼ばれる。</summary>
    private void CheckTheme()
    {
        foreach (var (item, theme) in _themeItems) item.IsChecked = Settings.Data.Theme == theme;
    }

    private void ToggleExtensions()
    {
        Settings.Data.ShowExtensions = !Settings.Data.ShowExtensions;
        Settings.Save();
        _files.RedrawAll();
    }

    private void ToggleHidden()
    {
        Settings.Data.ShowHidden = !Settings.Data.ShowHidden;
        Settings.Save();
        _sidebar.Refresh();
        _tab.Rearrange();
    }

    private static readonly string[] EditorIds = ["com.microsoft.VSCode", "com.microsoft.VSCodeInsiders", "com.vscodium"];
    private const string FinderApp = "/System/Library/CoreServices/Finder.app", TerminalApp = "/System/Applications/Utilities/Terminal.app";

    private void ShowItemMenu(Control canvas, Point point)
    {
        var selected = _tab.Selected;
        Ui.Menu(selected.Count > 0 ? ItemMenu(selected) : BlankMenu(), PlacementMode.Pointer).ShowAt(canvas, true);
    }

    private IEnumerable<Control> ItemMenu(IReadOnlyList<FileItem> selected)
    {
        var first = selected[0];
        var paths = selected.Select(i => i.Path).ToList();
        var files = selected.Where(i => !i.IsBrowsable).Select(i => i.Path).ToList();
        yield return Menus.Strip(
            (Glyphs.Cut, "切り取り", "切り取り（⌘X）", () => CopySelection(true), !InTrash),
            (Glyphs.Copy, "コピー", "コピー（⌘C）", () => CopySelection(false), true),
            (Glyphs.Paste, "貼り付け", "貼り付け（⌘V）", Paste, CanWriteHere && FileClipboard.HasFiles),
            (Glyphs.Rename, "名前の変更", "名前の変更（F2）", RenameSelection, selected.Count == 1 && !InTrash),
            (Glyphs.Trash, "ゴミ箱", "ゴミ箱に入れる（⌘⌫）", DeleteSelection, !InTrash));
        yield return new Separator();

        yield return Ui.Item("開く", OpenSelection, "Enter", Glyphs.Open);
        if (files.Count == 0)
        {
            yield return Ui.Item("新しいタブで開く", () => { foreach (var path in paths) AddTab(path, false); }, glyph: Glyphs.NewTab);
            if (selected.Count == 1) yield return Ui.Item("新しいウィンドウで開く", () => new MainWindow(first.Path).Show(), glyph: Glyphs.Window);
        }
        else if (!first.IsBrowsable)
        {
            var apps = Workspace.AppsFor(first.Path).Take(20).Select(app => (Control)Menus.ForApp(app.Name, app.Path, () => Workspace.OpenWith(files, app.Path))).ToList();
            if (apps.Count > 0) yield return Menus.Sub("このアプリで開く", Glyphs.Apps, apps);
        }
        yield return Ui.Item("クイックルック", () => PreviewSelection(true), "Space", Glyphs.Eye);
        if (_tab.Query.Length > 0) yield return Ui.Item("入っているフォルダを開く", () => _tab.Navigate(first.Directory, first.Name), glyph: Glyphs.Folder);
        yield return new Separator();

        foreach (var item in OpenElsewhere(paths, first.IsBrowsable ? first.Path : first.Directory)) yield return item;
        yield return new Separator();

        if (!InTrash)
        {
            yield return Ui.Item("複製", DuplicateSelection, "Cmd+D", Glyphs.Duplicate);
            if (selected.All(i => i.Directory == first.Directory))
                yield return Ui.Item(selected.Count == 1 ? "圧縮" : $"{selected.Count:N0} 個の項目を圧縮", () => Archive("圧縮", first.Directory, stop => Archives.Compress(paths, stop)), glyph: Glyphs.Archive);
            if (selected.Count == 1 && first.Extension == "zip")
                yield return Ui.Item("ここに展開", () => Archive("展開", first.Directory, stop => Archives.Expand(first.Path, stop)), glyph: Glyphs.Open);
        }
        yield return Ui.Item("パスをコピー", CopyPath, "Cmd+Shift+C", Glyphs.Link);
        yield return Ui.Item("名前をコピー", () => { FileClipboard.SetText(string.Join("\n", selected.Select(i => i.Name))); UpdateState(); }, glyph: Glyphs.Copy);
        if (InTrash)
        {
            yield return new Separator();
            yield return Ui.Item("完全に削除…", DeletePermanently, "Cmd+Alt+Back", Glyphs.Trash);
        }
        if (selected.Count == 1 && first.IsBrowsable && !InTrash)
        {
            yield return new Separator();
            yield return PinItem(first.Path);
        }
    }

    private IEnumerable<Control> BlankMenu()
    {
        if (CanWriteHere)
        {
            yield return Ui.Item("新しいフォルダ", () => Create(true), "Cmd+Shift+N", Glyphs.Folder);
            yield return Ui.Item("新しいテキストファイル", () => Create(false), glyph: Glyphs.Document);
            yield return Ui.Item("貼り付け", Paste, "Cmd+V", Glyphs.Paste, FileClipboard.HasFiles);
            yield return new Separator();
        }
        yield return Menus.Sub("表示", Glyphs.Tiles, ViewItems());
        yield return Menus.Sub("並べ替え", Glyphs.Sort, SortItems());
        yield return Ui.Item("すべて選択", () => _tab.Selection.All(), "Cmd+A", Glyphs.SelectAll, _tab.Items.Count > 0);
        yield return Ui.Item("更新", RefreshAll, "Cmd+R", Glyphs.Refresh);
        yield return new Separator();
        foreach (var item in OpenElsewhere([_tab.Location], _tab.Location)) yield return item;
        yield return new Separator();
        yield return Ui.Item("パスをコピー", CopyPath, "Cmd+Shift+C", Glyphs.Link);
        if (!InTrash) yield return PinItem(_tab.Location);
    }

    private static Control PinItem(string folder) =>
        Ui.Item(Settings.IsPinned(folder) ? "クイックアクセスから外す" : "クイックアクセスに追加", () => Settings.TogglePin(folder), glyph: Glyphs.Pin);

    /// <summary>ほかのアプリで開く項目。エディターは入っているときだけ出す。</summary>
    private static IEnumerable<Control> OpenElsewhere(IReadOnlyList<string> paths, string folder)
    {
        if (EditorIds.Select(Workspace.AppPath).FirstOrDefault(p => p is not null) is { } editor)
            yield return Menus.ForApp("VSCodeで開く", editor, () => Workspace.OpenWith(paths, editor));
        yield return Menus.ForApp("ターミナルで開く", TerminalApp, () => Workspace.OpenTerminal(folder));
        yield return Menus.ForApp("Finderに表示", FinderApp, () => Workspace.RevealInFinder(paths));
    }

    private async void DuplicateSelection()
    {
        if (InTrash) return;
        foreach (var group in _tab.Selected.GroupBy(i => i.Directory).ToList())
            await Transfer(group.Select(i => i.Path).ToList(), group.Key, TransferMode.Copy);
    }

    /// <summary>圧縮や展開。終わるまで下に状況を出し、できた項目を選ぶ。</summary>
    private async void Archive(string verb, string directory, Func<CancellationToken, string> work)
    {
        using var stop = new CancellationTokenSource();
        var strip = Busy($"{verb}しています…", stop.Cancel);
        try
        {
            var made = await Operations.Create(() => work(stop.Token), verb);
            if (_tab.Location == directory && _tab.Query.Length == 0) _tab.Reload([Path.GetFileName(made)]);
        }
        catch (OperationCanceledException) { /* 利用者が中止した。作りかけは残っていない */ }
        catch (IOException e) { await _dialogs.AskAsync($"{verb}できませんでした", e.Message, ["閉じる"]); }
        finally { _progress.Children.Remove(strip); }
    }

    /// <summary>作業中であることを下に出す。終わったら _progress から外す。</summary>
    private Border Busy(string text, Action? stop = null)
    {
        var row = new DockPanel { MinHeight = 30 };
        if (stop is not null)
        {
            var cancel = new Button { Content = "中止", Focusable = false }.Class("plain");
            cancel.Click += (_, _) => { cancel.IsEnabled = false; stop(); };
            row.Children.Add(cancel.Dock(Dock.Right));
        }
        row.Children.Add(Ui.Text(text));
        var strip = new Border { Padding = new Thickness(16, 7, 12, 7), BorderThickness = new Thickness(0, 1, 0, 0), Child = row }.Res(Border.BorderBrushProperty, "Line");
        _progress.Children.Add(strip);
        return strip;
    }

    // キーボードとメニューバー -------------------------------------------------

    private readonly List<(KeyGesture Gesture, Action Run)> _shortcuts = [];

    private static bool _launched;

    private void BuildMenu()
    {
        var bar = new NativeMenu();
        NativeMenu Top(string title)
        {
            var menu = new NativeMenu();
            bar.Items.Add(new NativeMenuItem(title) { Menu = menu });
            return menu;
        }
        NativeMenuItem Add(NativeMenu menu, string header, Action run, string? gesture = null)
        {
            var item = new NativeMenuItem(header);
            if (gesture is not null)
            {
                item.Gesture = KeyGesture.Parse(gesture);
                _shortcuts.Add((item.Gesture, run));
            }
            item.Click += (_, _) => { if (!_dialogs.IsOpen) run(); };
            menu.Items.Add(item);
            return item;
        }
        static void Line(NativeMenu menu) => menu.Items.Add(new NativeMenuItemSeparator());
        // 文字の入力中は、同じショートカットを入力欄の編集に使う。
        Action Text(Action<TextBox> edit, Action files) => () =>
        {
            if (FocusManager?.GetFocusedElement() is TextBox box) edit(box); else files();
        };

        var file = Top("ファイル");
        Add(file, "新しいウィンドウ", () => new MainWindow(_tab.Location).Show(), "Cmd+N");
        Add(file, "新しいタブ", () => AddTab(Places.HomePage), "Cmd+T");
        Add(file, "新しいフォルダ", () => Create(true), "Cmd+Shift+N");
        Line(file);
        Add(file, "開く", OpenSelection, "Cmd+O");
        Add(file, "名前の変更", Text(_ => { }, RenameSelection), "F2");
        Add(file, "ゴミ箱に入れる", Text(_ => { }, DeleteSelection), "Cmd+Back");
        Add(file, "完全に削除…", Text(_ => { }, DeletePermanently), "Cmd+Alt+Back");
        Line(file);
        Add(file, "タブを閉じる", () => CloseTab(_tab), "Cmd+W");

        var edit = Top("編集");
        Add(edit, "取り消す", Text(b => b.Undo(), Undo), "Cmd+Z");
        Line(edit);
        Add(edit, "切り取り", Text(b => b.Cut(), () => CopySelection(true)), "Cmd+X");
        Add(edit, "コピー", Text(b => b.Copy(), () => CopySelection(false)), "Cmd+C");
        Add(edit, "貼り付け", Text(b => b.Paste(), Paste), "Cmd+V");
        Add(edit, "複製", Text(_ => { }, DuplicateSelection), "Cmd+D");
        Add(edit, "パスをコピー", CopyPath, "Cmd+Shift+C");
        Line(edit);
        Add(edit, "すべて選択", Text(b => b.SelectAll(), () => _tab.Selection.All()), "Cmd+A");
        Add(edit, "選択を反転", () => _tab.Selection.Invert());
        Line(edit);
        Add(edit, "検索", () => { _search.Focus(); _search.SelectAll(); }, "Cmd+F");

        var view = Top("表示");
        Add(view, "詳細表示", () => _tab.SetView(ViewMode.Details), "Cmd+D1");
        Add(view, "アイコン表示", () => _tab.SetView(ViewMode.Tiles), "Cmd+D2");
        Line(view);
        Add(view, "詳細ペインを切り替え", ToggleDetails, "Cmd+Alt+P");
        Add(view, "隠しファイルを切り替え", ToggleHidden, "Cmd+Shift+OemPeriod");
        Line(view);
        var themes = new NativeMenu();
        view.Items.Add(new NativeMenuItem("テーマ") { Menu = themes });
        foreach (var (name, theme) in Themes)
        {
            var item = Add(themes, name, () => Settings.SetTheme(theme));
            item.ToggleType = MenuItemToggleType.Radio;
            _themeItems.Add((item, theme));
        }
        CheckTheme();
        Line(view);
        Add(view, "更新", RefreshAll, "Cmd+R");
        Line(view);
        Add(view, "フルスクリーンを切り替え", () => WindowState = WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen, "Cmd+Ctrl+F");

        var go = Top("移動");
        Add(go, "戻る", () => _tab.GoBack(), "Cmd+OemOpenBrackets");
        Add(go, "進む", () => _tab.GoForward(), "Cmd+OemCloseBrackets");
        Add(go, "上のフォルダへ", () => _tab.GoUp(), "Cmd+Up");
        Line(go);
        Add(go, "場所を入力", _address.BeginEdit, "Cmd+L");
        Add(go, "ホーム", () => OpenPath(Places.HomePage), "Cmd+Shift+H");
        if (_launched) { NativeMenu.SetMenu(this, bar); return; }
        // 「編集」メニューがあると、macOS は起動中に作文ツールなどを読み込んで項目を足す。最初の画面を待たせないよう、描いた後に付ける。
        _launched = true;
        Opened += (_, _) => RequestAnimationFrame(_ => Dispatcher.UIThread.Post(() => NativeMenu.SetMenu(this, bar), DispatcherPriority.Background));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _dialogs.IsOpen) return;
        foreach (var (gesture, run) in _shortcuts)
            if (gesture.Matches(e)) { e.Handled = true; run(); return; }
        if (FocusManager?.GetFocusedElement() is TextBox) return;
        Action? action = (e.Key, e.KeyModifiers) switch
        {
            (Key.Enter, KeyModifiers.None) => OpenSelection,
            (Key.Down, KeyModifiers.Meta) => OpenSelection,
            (Key.Space, KeyModifiers.None) => () => PreviewSelection(true),
            (Key.F5, KeyModifiers.None) => RefreshAll,
            (Key.Delete, KeyModifiers.None) => DeleteSelection,
            (Key.Back, KeyModifiers.None) => () => _tab.GoBack(),
            (Key.Left, KeyModifiers.Alt) => () => _tab.GoBack(),
            (Key.Right, KeyModifiers.Alt) => () => _tab.GoForward(),
            (Key.Up, KeyModifiers.Alt) => () => _tab.GoUp(),
            (Key.Tab, KeyModifiers.Control) => () => StepTab(1),
            (Key.Tab, KeyModifiers.Control | KeyModifiers.Shift) => () => StepTab(-1),
            (Key.Escape, KeyModifiers.None) => () => { if (_tab.Query.Length > 0) { _tab.Search(""); ShowLocation(); } else _tab.Selection.Clear(); },
            _ => null,
        };
        if (action is null) return;
        e.Handled = true;
        action();
    }
}
