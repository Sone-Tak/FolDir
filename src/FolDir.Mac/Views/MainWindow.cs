using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Platform;
using FolDir.Mac.Controls;
using FolDir.Mac.Models;
using FolDir.Mac.Services;
using FolDir.Mac.Core;
using FolDir.Mac.Platform;

namespace FolDir.Mac.Views;

/// <summary>ウィンドウ全体の組み立てとタブの管理。操作の中身は MainWindow.Commands.cs にある。</summary>
internal sealed partial class MainWindow : Window
{
    private readonly List<BrowserTab> _tabs = [];
    private BrowserTab _tab = null!;
    private readonly TabStrip _strip = new();
    private readonly AddressBar _address = new();
    private readonly TextBox _search = new TextBox { FontSize = 13, PlaceholderText = "検索" }.Class("bare");
    private readonly Sidebar _sidebar = new();
    private readonly HomeView _home = new();
    private readonly FileView _files;
    private readonly DetailsPane _details = new() { Width = 268 };
    private readonly DialogHost _dialogs = new();
    private readonly StackPanel _progress = new();
    private readonly TextBlock _status = Ui.Text("", 12, "TextSub");
    private readonly Slider _tileSize = new()
    {
        Minimum = 48, Maximum = 224, Width = 110, Focusable = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0),
        // Fluent テーマは上下に余白を足すため、細いステータスバーでは中央からずれる。
        Resources = { ["SliderPreContentMargin"] = new GridLength(0), ["SliderPostContentMargin"] = new GridLength(0), ["SliderHorizontalHeight"] = 24.0 },
    };
    private readonly Button _back, _forward, _up, _cut, _copy, _paste, _rename, _delete, _new, _sort, _view, _pane, _asDetails, _asTiles;

    internal BrowserTab ActiveTab => _tab;
    internal IReadOnlyList<BrowserTab> Tabs => _tabs;
    internal FileView Files => _files;
    internal DialogHost Dialogs => _dialogs;
    internal TextBox SearchBox => _search;

    public MainWindow(string? location = null)
    {
        Title = "FolDir";
        Width = Settings.Data.Width;
        Height = Settings.Data.Height;
        MinWidth = 720;
        MinHeight = 420;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaTitleBarHeightHint = TabStrip.BarHeight;
        this.Res(BackgroundProperty, "Bar");

        _files = new FileView(item => _cutPaths.Count > 0 && _cutPaths.Contains(item.Path));
        _back = Ui.IconButton(Glyphs.Back, "戻る（⌘[）", () => _tab.GoBack());
        _forward = Ui.IconButton(Glyphs.Forward, "進む（⌘]）", () => _tab.GoForward());
        _up = Ui.IconButton(Glyphs.Up, "上のフォルダへ（⌘↑）", () => _tab.GoUp());
        _cut = Ui.IconButton(Glyphs.Cut, "切り取り（⌘X）", () => CopySelection(true));
        _copy = Ui.IconButton(Glyphs.Copy, "コピー（⌘C）", () => CopySelection(false));
        _paste = Ui.IconButton(Glyphs.Paste, "貼り付け（⌘V）", Paste);
        _rename = Ui.IconButton(Glyphs.Rename, "名前の変更（F2）", RenameSelection);
        _delete = Ui.IconButton(Glyphs.Trash, "ゴミ箱に入れる（⌘⌫）", DeleteSelection);
        _new = Ui.LabelButton(Glyphs.NewItem, "新規作成", true);
        _sort = Ui.LabelButton(Glyphs.Sort, "並べ替え", true);
        _view = Ui.LabelButton(Glyphs.Tiles, "表示", true);
        _pane = Ui.LabelButton(Glyphs.Pane, "詳細");
        _asDetails = Ui.IconButton(Glyphs.Details, "詳細表示（⌘1）", () => _tab.SetView(ViewMode.Details), 16);
        _asTiles = Ui.IconButton(Glyphs.Tiles, "アイコン表示（⌘2）", () => _tab.SetView(ViewMode.Tiles), 16);
        _new.Click += (_, _) => Ui.Menu(NewItems()).ShowAt(_new);
        _sort.Click += (_, _) => Ui.Menu(SortItems()).ShowAt(_sort);
        _view.Click += (_, _) => Ui.Menu(ViewItems()).ShowAt(_view);
        _pane.Click += (_, _) => ToggleDetails();

        Content = new Panel { Children = { Layout_(), _dialogs } };
        Wire();
        BuildMenu();
        ApplyDetails();
        Drives.Refresh();
        _sidebar.Rebuild();
        AddTab(location ?? Places.HomePage);
    }

    private Control Layout_()
    {
        var navigation = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(0, 0, 8, 0), Children = { _back, _forward, _up, Ui.IconButton(Glyphs.Refresh, "更新（F5）", RefreshAll) } };
        var searchField = new Border
        {
            Width = 230, Height = 32, Margin = new Thickness(8, 0, 0, 0),
            Child = new DockPanel { Children = { new Glyph(Glyphs.Search, 16) { Margin = new Thickness(10, 0, 0, 0) }.Res(TextBlock.ForegroundProperty, "TextSub").Dock(Dock.Left), _search } },
        }.Class("field");
        var navRow = new DockPanel { Margin = new Thickness(10, 8, 12, 6), Children = { navigation.Dock(Dock.Left), searchField.Dock(Dock.Right), _address } };

        var commands = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        foreach (var c in new[] { _new, Ui.Separator(), _cut, _copy, _paste, _rename, _delete, Ui.Separator(), _sort, _view }) commands.Children.Add(c);
        var commandRow = new Border
        {
            BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(10, 2, 12, 7),
            Child = new DockPanel { Children = { _pane.Dock(Dock.Right), commands } },
        }.Res(Border.BorderBrushProperty, "Line");

        var status = new Border
        {
            BorderThickness = new Thickness(0, 1, 0, 0), Height = 30, Padding = new Thickness(16, 0, 8, 0),
            Child = new DockPanel { Children = { new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { _tileSize, _asDetails, _asTiles } }.Dock(Dock.Right), _status } },
        }.Res(Border.BorderBrushProperty, "Line").Res(Border.BackgroundProperty, "Bar");
        _asDetails.Classes.Add("small");
        _asTiles.Classes.Add("small");

        var content = new DockPanel { Children = { _details.Dock(Dock.Right), new Panel { Children = { _files, _home } } } };
        var split = new Grid { ColumnDefinitions = new ColumnDefinitions { new(Settings.Data.SidebarWidth, GridUnitType.Pixel) { MinWidth = 150, MaxWidth = 420 }, new(GridLength.Auto), new(1, GridUnitType.Star) { MinWidth = 300 } } };
        var splitter = new GridSplitter { Width = 1, MinWidth = 1, Focusable = false }.Res(BackgroundProperty, "Line");
        splitter.DragCompleted += (_, _) => { Settings.Data.SidebarWidth = split.ColumnDefinitions[0].ActualWidth; Settings.Save(); };
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(content, 2);
        split.Children.AddRange([_sidebar, splitter, content]);

        return new DockPanel { Children = { _strip.Dock(Dock.Top), navRow.Dock(Dock.Top), commandRow.Dock(Dock.Top), status.Dock(Dock.Bottom), _progress.Dock(Dock.Bottom), split } };
    }

    private void Wire()
    {
        _strip.Selected += Activate;
        _strip.CloseRequested += CloseTab;
        _strip.MoveRequested += MoveTab;
        _strip.NewRequested += () => AddTab(Places.HomePage);
        _strip.SizeChanged += (_, _) => _strip.Update(_tabs, _tab);

        _address.RegisterDropTarget = _sidebar.RegisterDropTarget = _home.RegisterDropTarget = RegisterDropTarget;
        _address.NavigateRequested += OpenPath;
        _address.EditEnded += FocusContent;
        _sidebar.NavigateRequested += OpenPath;
        _home.NavigateRequested += OpenPath;
        _sidebar.NewTabRequested += p => AddTab(p);
        _home.NewTabRequested += p => AddTab(p);
        _sidebar.NewWindowRequested += p => new MainWindow(p).Show();
        _sidebar.EjectRequested += Eject;

        _files.OpenRequested += OpenSelection;
        _files.MenuRequested += ShowItemMenu;
        _files.DragRequested += StartDrag;
        _files.OrderRequested += o => _tab.SetOrder(o);
        _files.RenameRequested += CommitRename;
        RegisterFileDrop();
        // 一覧や見出しが普通のクリックとして扱う前に受け取る。
        AddHandler(PointerPressedEvent, OnSideButton, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        var typing = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        typing.Tick += (_, _) => { typing.Stop(); _tab.Search(_search.Text ?? ""); };
        _search.TextChanged += (_, _) => { if (_syncingSearch) return; typing.Stop(); typing.Start(); };
        _search.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { _search.Text = ""; typing.Stop(); _tab.Search(""); FocusContent(); e.Handled = true; }
            else if (e.Key is Key.Enter or Key.Down) { typing.Stop(); _tab.Search(_search.Text ?? ""); FocusContent(); e.Handled = true; }
        };
        _tileSize.Value = Settings.Data.TileSize;
        _tileSize.PropertyChanged += (_, e) => { if (e.Property == Avalonia.Controls.Primitives.RangeBase.ValueProperty) _files.SetTileSize(_tileSize.Value); };

        ActualThemeVariantChanged += (_, _) => _files.RedrawAll();
        Activated += (_, _) => { SyncClipboard(); Drives.Refresh(); _sidebar.Refresh(); _tab.ReadBranches(); UpdateState(); };
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty) _strip.SetFullScreen(WindowState == WindowState.FullScreen);
        };
        Opened += (_, _) =>
        {
            if (TryGetPlatformHandle() is IMacOSTopLevelPlatformHandle mac) WindowStyle.Apply(mac.NSWindow, TabStrip.BarHeight);
            FocusContent();
            VerifyNames();
            if (Probe.Folder is not null) Probe.Run(this);
        };
        Closing += (_, _) =>
        {
            if (WindowState == WindowState.Normal) { Settings.Data.Width = Width; Settings.Data.Height = Height; }
            Settings.Save();
        };
        Settings.ThemeChanged += CheckTheme;
        Closed += (_, _) => { Settings.ThemeChanged -= CheckTheme; foreach (var tab in _tabs) tab.Dispose(); };
    }

    /// <summary>マウスの側面にある「戻る」「進む」ボタン。</summary>
    private void OnSideButton(object? sender, PointerPressedEventArgs e)
    {
        var properties = e.GetCurrentPoint(this).Properties;
        if (properties.PointerUpdateKind is not (PointerUpdateKind.XButton1Pressed or PointerUpdateKind.XButton2Pressed)) return;
        e.Handled = true;
        // 確認画面の表示中と、左ボタンで囲んだりドラッグしたりしている間は、場所を変えない。
        if (_dialogs.IsOpen || properties.IsLeftButtonPressed) return;
        if (properties.PointerUpdateKind == PointerUpdateKind.XButton1Pressed) _tab.GoBack(); else _tab.GoForward();
    }

    private async void VerifyNames()
    {
        if (!await Places.VerifyNames()) return;
        Settings.Save();
        _sidebar.Rebuild();
        ShowLocation();
    }

    // タブ ----------------------------------------------------------------

    private bool _syncingSearch;

    internal BrowserTab AddTab(string location, bool activate = true)
    {
        var tab = new BrowserTab();
        tab.Navigated += () => { if (tab == _tab) ShowLocation(); else _strip.Update(_tabs, _tab); };
        tab.Updated += () => { if (tab == _tab) ShowItems(); };
        tab.BranchChanged += () => { if (tab == _tab) { _address.ShowBranch(tab.Branch); _files.RedrawAll(); _details.Show(tab); } };
        tab.Selection.Changed += () => { if (tab == _tab) UpdateState(); };
        _tabs.Insert(_tab is null ? 0 : _tabs.IndexOf(_tab) + 1, tab);
        if (activate) Activate(tab);
        if (location != Places.HomePage) tab.Navigate(location);
        if (!activate) _strip.Update(_tabs, _tab!);
        return tab;
    }

    private void Activate(BrowserTab tab)
    {
        _tab = tab;
        _files.Attach(tab);
        ShowLocation();
        ShowItems();
        FocusContent();
    }

    internal void CloseTab(BrowserTab tab)
    {
        if (_tabs.Count == 1) { Close(); return; }
        var index = _tabs.IndexOf(tab);
        _tabs.Remove(tab);
        tab.Dispose();
        if (tab == _tab) Activate(_tabs[Math.Min(index, _tabs.Count - 1)]); else _strip.Update(_tabs, _tab);
    }

    private void MoveTab(BrowserTab tab, int index)
    {
        _tabs.Remove(tab);
        _tabs.Insert(Math.Clamp(index, 0, _tabs.Count), tab);
        _strip.Update(_tabs, _tab);
    }

    private void StepTab(int by) => Activate(_tabs[(_tabs.IndexOf(_tab) + by + _tabs.Count) % _tabs.Count]);

    private void ShowLocation()
    {
        _files.CancelRename();
        _address.Show(_tab.Location);
        _address.ShowBranch(_tab.Branch);
        _sidebar.SetLocation(_tab.Location);
        _syncingSearch = true;
        _search.Text = _tab.Query;
        _search.PlaceholderText = $"{_tab.Title}を検索";
        _syncingSearch = false;
        Title = _tab.Title;
        var home = _tab.IsHome && _tab.Query.Length == 0;
        if (home) _home.Rebuild();
        ShowItems();
    }

    private void ShowItems()
    {
        var home = _tab.IsHome && _tab.Query.Length == 0;
        _home.IsVisible = home;
        _files.IsVisible = !home;
        ApplyDetails();
        _files.Refresh();
        _strip.Update(_tabs, _tab);
        UpdateState();
    }

    private void FocusContent() { if (_files.IsVisible) _files.FocusItems(); }

    private bool _stateQueued;

    /// <summary>ボタンの有効・無効、件数、詳細ペインをまとめて直す。続けて呼ばれても 1 度で済ませる。</summary>
    private void UpdateState()
    {
        if (_stateQueued) return;
        _stateQueued = true;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            _stateQueued = false;
            var any = _tab.Selection.Count > 0;
            var writable = CanWriteHere;
            _back.IsEnabled = _tab.CanGoBack;
            _forward.IsEnabled = _tab.CanGoForward;
            _up.IsEnabled = _tab.CanGoUp;
            _cut.IsEnabled = _delete.IsEnabled = any && !InTrash;
            _copy.IsEnabled = any;
            _rename.IsEnabled = _tab.Selection.Count == 1 && !InTrash;
            _paste.IsEnabled = writable && FileClipboard.HasFiles;
            _new.IsEnabled = writable;
            _sort.IsEnabled = _pane.IsEnabled = _files.IsVisible;
            _asDetails.IsVisible = _asTiles.IsVisible = _files.IsVisible;
            _asDetails.Classes.Set("on", _tab.View == ViewMode.Details);
            _asTiles.Classes.Set("on", _tab.View == ViewMode.Tiles);
            _tileSize.IsVisible = _tab.View == ViewMode.Tiles && _files.IsVisible;
            _status.Text = StatusText();
            _details.Show(_tab);
            if (QuickLook.IsVisible && _tab.Selection.Count > 0) PreviewSelection(false);
        }, Avalonia.Threading.DispatcherPriority.Render);
    }

    private string StatusText()
    {
        if (_tab.IsHome && _tab.Query.Length == 0) return "";
        if (_tab.IsLoading && _tab.Items.Count == 0) return "読み込み中…";
        var text = $"{_tab.Items.Count:N0} 個の項目";
        if (_tab.IsSearching) text = $"検索中… {_tab.Items.Count:N0} 個見つかりました";
        else if (_tab.HitSearchLimit) text += $"（多すぎるため {FolderSearch.Limit:N0} 個で打ち切りました）";
        if (_tab.Selection.Count == 0) return text;
        text += $"　{_tab.Selection.Count:N0} 個を選択";
        var (size, files) = _tab.SelectedFileSize();
        return files ? text + $"　{Format.Size(size)}" : text;
    }

    private void ToggleDetails()
    {
        Settings.Data.ShowDetails = !Settings.Data.ShowDetails;
        Settings.Save();
        ApplyDetails();
    }

    private void ApplyDetails()
    {
        // ホーム画面には説明する対象が無いため、広さを優先する。
        _details.IsVisible = Settings.Data.ShowDetails && !_home.IsVisible;
        _pane.Classes.Set("on", Settings.Data.ShowDetails);
        if (_tab is not null) _details.Show(_tab);
    }
}
