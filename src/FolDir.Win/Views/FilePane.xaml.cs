using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using FolDir.Core;
using FolDir.Win.Services;
using FolDir.Win.Shell;
using FolDir.Win.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.ApplicationModel.DataTransfer.DragDrop;
using Windows.Foundation;
using Windows.Storage;
using Windows.System;
using Windows.UI.Core;

namespace FolDir.Win.Views;

/// <summary>1 つのタブの中身。ファイル一覧の表示と、選択した項目への操作を受け持つ。</summary>
public sealed partial class FilePane : UserControl
{
    private static readonly HashSet<string> CutPaths = new(StringComparer.OrdinalIgnoreCase);
    private static List<string> _dragPaths = [];

    private readonly AppSettings _settings = AppSettings.Current;
    private ListViewBase _list;
    private HashSet<string> _keptSelection = [];
    private FileEntry? _renaming;
    private string _typed = "";
    private long _typedAt;

    public TabViewModel Tab { get; }

    public event Action? SelectionChanged;
    public event Action<string>? OpenInNewTab;
    public event Action? PinnedChanged;
    public event Action<string>? Failed;

    public FilePane(TabViewModel tab)
    {
        Tab = tab;
        InitializeComponent();
        _list = DetailsList;
        foreach (var list in new ListViewBase[] { DetailsList, TileGrid })
        {
            list.ContainerContentChanging += OnContainerContentChanging;
            list.DoubleTapped += OnDoubleTapped;
            list.PreviewKeyDown += OnPreviewKeyDown;
            list.CharacterReceived += OnCharacterReceived;
            list.ContextRequested += OnContextRequested;
            list.DragItemsStarting += OnDragItemsStarting;
            list.DragItemsCompleted += (_, _) => _dragPaths = [];
            list.DragOver += OnDragOver;
            list.Drop += OnDrop;
            list.AddHandler(PointerPressedEvent, new PointerEventHandler(OnPointerPressed), handledEventsToo: true);
        }
        ModifiedSplitter.Dragged += d => ResizeColumns(() => _settings.ModifiedWidth = Math.Clamp(_settings.ModifiedWidth - d, 80, 400));
        TypeSplitter.Dragged += d => ResizeColumns(() => _settings.TypeWidth = Math.Clamp(_settings.TypeWidth - d, 60, 400));
        SizeSplitter.Dragged += d => ResizeColumns(() => _settings.SizeWidth = Math.Clamp(_settings.SizeWidth - d, 70, 300));
        SizeChanged += (_, _) => ApplyColumnWidths();
        RenameBox.LostFocus += (_, _) => EndRename(commit: true);
        RenameBox.KeyDown += OnRenameKeyDown;

        Tab.PropertyChanged += OnTabPropertyChanged;
        Tab.Loaded += OnLoaded;
        Tab.Items.SelectionChanged += () => SelectionChanged?.Invoke();
        Tab.EntryUpdated += entry => Rebind(entry);
        Tab.Resetting += () => _keptSelection = Selection.Select(e => e.Name).ToHashSet();
        Tab.ResetDone += () => SelectNames(_keptSelection);
        UpdateHeaders();
        ApplyView();
    }

    public List<FileEntry> Selection => Tab.Items.SelectedEntries();

    public bool CanModify => !Tab.IsHome;

    public void FocusList() => _list.Focus(FocusState.Programmatic);

    // ---- 表示 ----

    private double PixelScale => XamlRoot?.RasterizationScale ?? 1;

    private int TileImageSize => _settings.View == ViewMode.LargeIcons ? 128 : 64;

    public void ApplyView()
    {
        bool details = _settings.View == ViewMode.Details;
        var next = details ? (ListViewBase)DetailsList : TileGrid;
        var selected = Selection.Select(e => e.Name).ToHashSet();
        if (_list != next) _list.ItemsSource = null;
        _list = next;
        Header.Visibility = details ? Visibility.Visible : Visibility.Collapsed;
        DetailsList.Visibility = details ? Visibility.Visible : Visibility.Collapsed;
        TileGrid.Visibility = details ? Visibility.Collapsed : Visibility.Visible;
        ApplyTileSize();
        // 拡張子の表示を切り替えたときにも、すべての行を作り直す。
        _list.ItemsSource = null;
        _list.ItemsSource = Tab.Items;
        SelectNames(selected);
        ApplyHome();
    }

    private void ApplyTileSize()
    {
        if (TileGrid.ItemsPanelRoot is not ItemsWrapGrid panel)
        {
            TileGrid.Loaded -= OnTileGridLoaded;
            TileGrid.Loaded += OnTileGridLoaded;
            TileGrid.LayoutUpdated -= OnTileGridLayout;
            TileGrid.LayoutUpdated += OnTileGridLayout;
            return;
        }
        panel.ItemWidth = TileImageSize + 44;
        panel.ItemHeight = TileImageSize + 62;
    }

    private void OnTileGridLoaded(object sender, RoutedEventArgs e) => ApplyTileSize();

    private void OnTileGridLayout(object? sender, object e)
    {
        if (TileGrid.ItemsPanelRoot is null) return;
        TileGrid.LayoutUpdated -= OnTileGridLayout;
        ApplyTileSize();
    }

    private void OnTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TabViewModel.Query)) ApplyColumnWidths();
        if (e.PropertyName == nameof(TabViewModel.Path))
        {
            EndRename(commit: false);
            ApplyHome();
        }
    }

    private void ApplyHome()
    {
        if (Tab.IsHome)
        {
            if (HomePanel is null)
            {
                FindName(nameof(HomePanel));
                HomePanel!.FolderInvoked += (path, newTab) =>
                {
                    if (newTab) OpenInNewTab?.Invoke(path);
                    else _ = Tab.NavigateAsync(path);
                };
            }
            HomePanel.Visibility = Visibility.Visible;
            HomePanel.Refresh();
        }
        else if (HomePanel is not null)
        {
            HomePanel.Visibility = Visibility.Collapsed;
        }
        bool home = Tab.IsHome;
        Header.Visibility = !home && _list == DetailsList ? Visibility.Visible : Visibility.Collapsed;
        _list.Visibility = home ? Visibility.Collapsed : Visibility.Visible;
    }

    public void RefreshHome()
    {
        if (Tab.IsHome) HomePanel?.Refresh();
    }

    private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        args.Handled = true;
        var root = (Grid)args.ItemContainer.ContentTemplateRoot;
        (root.Tag as IconRequest)?.Cancel();
        root.Tag = null;
        if (args.InRecycleQueue)
        {
            ((Image)root.Children[0]).Source = null;
            return;
        }
        Bind(root, args.ItemContainer, (FileEntry)args.Item);
    }

    private void Rebind(FileEntry entry)
    {
        if (_list.ContainerFromItem(entry) is SelectorItem { ContentTemplateRoot: Grid root } container)
        {
            (root.Tag as IconRequest)?.Cancel();
            root.Tag = null;
            Bind(root, container, entry);
        }
    }

    private void Bind(Grid root, SelectorItem container, FileEntry entry)
    {
        bool details = _list == DetailsList;
        string name = DisplayName(entry);
        ((TextBlock)root.Children[1]).Text = name;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(container, name);
        root.Opacity = entry.IsHidden || CutPaths.Count > 0 && CutPaths.Contains(entry.FullPath) ? 0.5 : 1;
        if (details)
        {
            ApplyWidths(root);
            ((TextBlock)root.Children[2]).Text = Tab.IsSearch && entry.Directory != Tab.Path ? Path.GetRelativePath(Tab.Path, entry.Directory) : "";
            ((TextBlock)root.Children[3]).Text = PathText.Date(entry.ModifiedUtc);
            ((TextBlock)root.Children[4]).Text = ShellInfo.TypeName(entry);
            ((TextBlock)root.Children[5]).Text = entry.IsDirectory ? "" : PathText.Size(entry.Size);
        }

        var image = (Image)root.Children[0];
        int size = details ? 20 : TileImageSize;
        root.Tag = IconService.Instance.Load(entry, (int)Math.Round(size * PixelScale), !details, source =>
        {
            // 小さな画像を引き伸ばしてぼやけさせない。
            if (!details && source is Microsoft.UI.Xaml.Media.Imaging.BitmapSource bitmap)
            {
                image.MaxWidth = Math.Min(size + 20, bitmap.PixelWidth / PixelScale);
                image.MaxHeight = Math.Min(size, bitmap.PixelHeight / PixelScale);
            }
            image.Source = source;
        });
    }

    private string DisplayName(FileEntry entry)
    {
        if (_settings.ShowExtensions || entry.IsDirectory) return entry.Name;
        string stem = Path.GetFileNameWithoutExtension(entry.Name);
        return stem.Length > 0 ? stem : entry.Name;
    }

    // ---- 列 ----

    private void ResizeColumns(Action change)
    {
        change();
        ApplyColumnWidths();
    }

    private void ApplyColumnWidths()
    {
        ApplyWidths(Header);
        if (_list != DetailsList || DetailsList.ItemsPanelRoot is not { } panel) return;
        foreach (var child in panel.Children)
        {
            if (child is ListViewItem { ContentTemplateRoot: Grid root }) ApplyWidths(root);
        }
    }

    private void ApplyWidths(Grid grid)
    {
        // 狭いときは、重要でない列から隠して名前の幅を確保する。
        double available = ActualWidth > 0 ? ActualWidth : double.MaxValue;
        double location = Tab.IsSearch ? 220 : 0;
        double size = _settings.SizeWidth, modified = _settings.ModifiedWidth, type = _settings.TypeWidth;
        const double minName = 240;
        if (available < minName + location + size + modified + type) type = 0;
        if (available < minName + location + size + modified) size = 0;
        if (available < minName + location + modified) modified = 0;
        Set(2, location);
        Set(3, modified);
        Set(4, type);
        Set(5, size);

        void Set(int column, double width)
        {
            var definition = grid.ColumnDefinitions[column];
            if (definition.Width.Value != width) definition.Width = new GridLength(width);
        }
    }

    private async void OnHeaderClick(object sender, RoutedEventArgs e)
    {
        var column = Enum.Parse<SortColumn>((string)((Button)sender).Tag);
        _settings.SortDescending = _settings.SortColumn == column && !_settings.SortDescending;
        _settings.SortColumn = column;
        await ResortAsync();
    }

    public Task ResortAsync()
    {
        UpdateHeaders();
        return Tab.ResortAsync();
    }

    private void UpdateHeaders()
    {
        Set(NameHeader, SortColumn.Name, "名前");
        Set(ModifiedHeader, SortColumn.Modified, "更新日時");
        Set(TypeHeader, SortColumn.Type, "種類");
        Set(SizeHeader, SortColumn.Size, "サイズ");

        void Set(Button button, SortColumn column, string text) =>
            button.Content = _settings.SortColumn == column ? $"{text}  {(_settings.SortDescending ? "↓" : "↑")}" : text;
    }

    // ---- 選択 ----

    private void OnLoaded(string? select)
    {
        UpdateHeaders();
        if (select is not null) Select(select);
        else if (Tab.Items.Count > 0) _list.ScrollIntoView(Tab.Items[0]);
        // 入力中の検索欄からはフォーカスを奪わない。
        if (select is null && XamlRoot is not null && FocusManager.GetFocusedElement(XamlRoot) is not TextBox) FocusList();
        SelectionChanged?.Invoke();
    }

    private FileEntry? Select(string name)
    {
        for (int i = 0; i < Tab.Items.Count; i++)
        {
            if (!string.Equals(Tab.Items[i].Name, name, StringComparison.OrdinalIgnoreCase)) continue;
            SelectIndex(i);
            return Tab.Items[i];
        }
        return null;
    }

    private void SelectIndex(int index)
    {
        ClearSelection();
        _list.SelectRange(new ItemIndexRange(index, 1));
        _list.ScrollIntoView(Tab.Items[index]);
        _list.UpdateLayout();
        // キーボード操作の起点も、選択した項目に合わせる。
        (_list.ContainerFromIndex(index) as Control)?.Focus(FocusState.Programmatic);
    }

    private void SelectNames(HashSet<string> names)
    {
        if (names.Count == 0) return;
        // 連続する範囲ごとにまとめて選択する。
        int start = -1;
        for (int i = 0; i <= Tab.Items.Count; i++)
        {
            bool selected = i < Tab.Items.Count && names.Contains(Tab.Items[i].Name);
            if (selected && start < 0) start = i;
            if (selected || start < 0) continue;
            _list.SelectRange(new ItemIndexRange(start, (uint)(i - start)));
            start = -1;
        }
    }

    public void SelectAll() => _list.SelectAll();

    private void ClearSelection()
    {
        if (Tab.Items.Count > 0) _list.DeselectRange(new ItemIndexRange(0, (uint)Tab.Items.Count));
    }

    private SelectorItem? ContainerAt(DependencyObject? source)
    {
        for (var node = source; node is not null && node != _list; node = VisualTreeHelper.GetParent(node))
        {
            if (node is SelectorItem item) return item;
        }
        return null;
    }

    private FileEntry? EntryAt(DependencyObject? source) =>
        ContainerAt(source) is { } container ? _list.ItemFromContainer(container) as FileEntry : null;

    // ---- 入力 ----

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var properties = e.GetCurrentPoint(_list).Properties;
        var entry = EntryAt(e.OriginalSource as DependencyObject);
        if (properties.IsMiddleButtonPressed && entry is { IsDirectory: true })
        {
            OpenInNewTab?.Invoke(entry.FullPath);
        }
        else if (entry is null && !IsDown(VirtualKey.Control) && !IsDown(VirtualKey.Shift) && !IsScrollBar(e.OriginalSource as DependencyObject))
        {
            ClearSelection();
            FocusList();
        }
    }

    private static bool IsScrollBar(DependencyObject? node)
    {
        for (; node is not null; node = VisualTreeHelper.GetParent(node)) if (node is ScrollBar) return true;
        return false;
    }

    private void OnDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (EntryAt(e.OriginalSource as DependencyObject) is { } entry) Open([entry]);
    }

    private static bool IsDown(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    private void OnPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        bool ctrl = IsDown(VirtualKey.Control), shift = IsDown(VirtualKey.Shift), alt = IsDown(VirtualKey.Menu);
        e.Handled = true;
        switch (e.Key)
        {
            case VirtualKey.Enter when alt: ShowProperties(); break;
            case VirtualKey.Enter when !ctrl: Open(Selection); break;
            case VirtualKey.F2: StartRename(); break;
            case VirtualKey.Delete: _ = DeleteAsync(permanently: shift); break;
            case VirtualKey.C when ctrl && shift: CopyPath(); break;
            case VirtualKey.C when ctrl: SetClipboard(cut: false); break;
            case VirtualKey.X when ctrl: SetClipboard(cut: true); break;
            case VirtualKey.V when ctrl: _ = PasteAsync(); break;
            case VirtualKey.Back: _ = Tab.GoBackAsync(); break;
            default: e.Handled = false; break;
        }
    }

    /// <summary>文字を打つと、その文字で始まる項目へ移動する。</summary>
    private void OnCharacterReceived(UIElement sender, CharacterReceivedRoutedEventArgs e)
    {
        if (char.IsControl(e.Character) || Tab.Items.Count == 0 || (e.Character == ' ' && _typed.Length == 0)) return;
        long now = Environment.TickCount64;
        if (now - _typedAt > 1000) _typed = "";
        _typedAt = now;
        // 同じ文字の連打は、その文字で始まる項目を順に巡る。
        bool cycling = _typed.Length > 0 && _typed.All(c => c == e.Character);
        _typed += e.Character;
        string prefix = cycling ? e.Character.ToString() : _typed;
        int from = Math.Max(Tab.Items.FirstSelectedIndex, 0) + (cycling || _typed.Length == 1 ? 1 : 0);
        for (int i = 0; i < Tab.Items.Count; i++)
        {
            int index = (from + i) % Tab.Items.Count;
            if (!Tab.Items[index].Name.StartsWith(prefix, StringComparison.CurrentCultureIgnoreCase)) continue;
            SelectIndex(index);
            break;
        }
        e.Handled = true;
    }

    // ---- 右クリックメニュー ----

    private void OnContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        e.Handled = true;
        FrameworkElement anchor = _list;
        var entry = EntryAt(e.OriginalSource as DependencyObject);
        if (!e.TryGetPosition(_list, out Point position))
        {
            // キーボードから開いたとき。
            int first = Tab.Items.FirstSelectedIndex;
            if (first >= 0 && _list.ContainerFromIndex(first) is FrameworkElement container)
            {
                anchor = container;
                entry = Tab.Items[first];
            }
            position = new Point(24, 24);
        }
        if (entry is not null)
        {
            int index = Tab.Items.IndexOf(entry);
            if (!Tab.Items.IsSelected(index))
            {
                ClearSelection();
                _list.SelectRange(new ItemIndexRange(index, 1));
            }
        }
        var menu = (MenuFlyout)Resources[entry is null ? "FolderMenu" : "ItemMenu"];
        menu.ShowAt(anchor, new FlyoutShowOptions { Position = position });
    }

    private void OnItemMenuOpening(object? sender, object e)
    {
        var selection = Selection;
        bool single = selection.Count == 1;
        bool folders = selection.Count > 0 && selection.All(s => s.IsDirectory);
        OpenTabItem.Visibility = Show(folders);
        OpenLocationItem.Visibility = Show(Tab.IsSearch && single);
        RenameItem.IsEnabled = single;
        PropertiesItem.IsEnabled = single;
        PinItem.Visibility = Show(folders && single);
        if (single) PinItem.Text = _settings.Pinned.Contains(selection[0].FullPath) ? "クイック アクセスから外す" : "クイック アクセスにピン留めする";

        static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnFolderMenuOpening(object? sender, object e) => PasteItem.IsEnabled = FileClipboard.HasFiles;

    private void OnOpen(object sender, RoutedEventArgs e) => Open(Selection);
    private void OnOpenInNewTab(object sender, RoutedEventArgs e) => Selection.ForEach(s => OpenInNewTab?.Invoke(s.FullPath));
    private void OnOpenLocation(object sender, RoutedEventArgs e)
    {
        if (Selection is [var entry]) _ = Tab.NavigateAsync(entry.Directory, entry.Name);
    }
    private void OnCut(object sender, RoutedEventArgs e) => SetClipboard(cut: true);
    private void OnCopy(object sender, RoutedEventArgs e) => SetClipboard(cut: false);
    private void OnCopyPath(object sender, RoutedEventArgs e) => CopyPath();
    private void OnRename(object sender, RoutedEventArgs e) => StartRename();
    private void OnDelete(object sender, RoutedEventArgs e) => _ = DeleteAsync(permanently: IsDown(VirtualKey.Shift));
    private void OnProperties(object sender, RoutedEventArgs e) => ShowProperties();
    private void OnNewFolder(object sender, RoutedEventArgs e) => _ = CreateAsync(folder: true);
    private void OnNewTextFile(object sender, RoutedEventArgs e) => _ = CreateAsync(folder: false);
    private void OnPaste(object sender, RoutedEventArgs e) => _ = PasteAsync();
    private void OnRefresh(object sender, RoutedEventArgs e) => _ = Tab.RefreshAsync();
    private void OnTerminal(object sender, RoutedEventArgs e) => Try(() => FileOperations.OpenTerminal(Tab.Path));
    private void OnFolderProperties(object sender, RoutedEventArgs e) => FileOperations.ShowProperties(Tab.Path);

    private void OnPin(object sender, RoutedEventArgs e)
    {
        if (Selection is not [var entry]) return;
        if (!_settings.Pinned.Remove(entry.FullPath)) _settings.Pinned.Add(entry.FullPath);
        _settings.Save();
        PinnedChanged?.Invoke();
    }

    private void OnShellMenu(object sender, RoutedEventArgs e)
    {
        var selection = Selection;
        if (selection.Count == 0) return;
        // シェルのメニューは、同じフォルダーの項目しかまとめて扱えない。
        var paths = selection.Where(s => s.Directory == selection[0].Directory).Select(s => s.FullPath).ToList();
        // 先に自分のメニューが閉じ終わるのを待つ。
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => Try(() => ShellContextMenu.Show(paths)));
    }

    // ---- 操作 ----

    public void Open(List<FileEntry> entries)
    {
        if (entries.Count == 1 && entries[0].IsDirectory)
        {
            _ = Tab.NavigateAsync(entries[0].FullPath);
            return;
        }
        // 大量に選んだまま Enter を押しても、アプリが際限なく起動しないようにする。
        if (entries.Count > 15)
        {
            Failed?.Invoke("一度に開けるのは 15 個までです。");
            return;
        }
        foreach (var entry in entries)
        {
            if (entry.IsDirectory) OpenInNewTab?.Invoke(entry.FullPath);
            else _ = TryAsync(() => FileOperations.OpenAsync(entry.FullPath));
        }
    }

    public void SetClipboard(bool cut)
    {
        var paths = SelectedPaths();
        if (paths.Count == 0) return;
        if (!FileClipboard.Set(paths, cut))
        {
            Failed?.Invoke("クリップボードを使用できませんでした。もう一度お試しください。");
            return;
        }
        CutPaths.Clear();
        if (cut) CutPaths.UnionWith(paths);
        RebindVisible();
    }

    private void RebindVisible()
    {
        if (_list.ItemsPanelRoot is not { } panel) return;
        foreach (var child in panel.Children)
        {
            if (child is SelectorItem item && _list.ItemFromContainer(item) is FileEntry entry) Rebind(entry);
        }
    }

    public void CopyPath()
    {
        var paths = SelectedPaths();
        if (paths.Count == 0) return;
        var data = new DataPackage();
        data.SetText(string.Join(Environment.NewLine, paths.Select(p => $"\"{p}\"")));
        Try(() => Clipboard.SetContent(data));
    }

    public async Task PasteAsync()
    {
        if (!CanModify || Tab.IsSearch) return;
        var (paths, cut) = FileClipboard.Get();
        if (paths.Count == 0) return;
        string target = Tab.Path;
        bool done = await TryAsync(() => cut ? FileOperations.MoveAsync(paths, target) : FileOperations.CopyAsync(paths, target));
        if (done && cut)
        {
            FileClipboard.Clear();
            CutPaths.Clear();
        }
        await Tab.RefreshQuietlyAsync();
        if (done && Tab.Path == target) SelectNames(paths.Select(p => Path.GetFileName(p)).ToHashSet());
    }

    public async Task DeleteAsync(bool permanently)
    {
        var paths = SelectedPaths();
        if (paths.Count == 0) return;
        int index = Tab.Items.FirstSelectedIndex;
        await TryAsync(() => FileOperations.DeleteAsync(paths, permanently));
        if (Tab.IsSearch)
        {
            for (int i = Tab.Items.Count - 1; i >= 0; i--) if (!Path.Exists(Tab.Items[i].FullPath)) Tab.Items.RemoveAt(i);
        }
        else
        {
            await Tab.RefreshQuietlyAsync();
        }
        if (Tab.Items.Count > 0 && Tab.Items.FirstSelectedIndex < 0 && index >= 0) SelectIndex(Math.Min(index, Tab.Items.Count - 1));
    }

    public async Task CreateAsync(bool folder)
    {
        if (!CanModify || Tab.IsSearch) return;
        string directory = Tab.Path;
        string name = folder ? PathText.UniqueName(directory, "新しいフォルダー") : PathText.UniqueName(directory, "新しいテキスト", ".txt");
        if (!await TryAsync(() => FileOperations.CreateAsync(directory, name, folder))) return;
        await Tab.RefreshQuietlyAsync();
        if (Tab.Path == directory && Select(name) is not null) StartRename();
    }

    public void ShowProperties()
    {
        if (Selection is [var entry]) FileOperations.ShowProperties(entry.FullPath);
    }

    private List<string> SelectedPaths() => Selection.ConvertAll(e => e.FullPath);

    private void Try(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is Win32Exception or COMException or IOException or UnauthorizedAccessException) { Failed?.Invoke(ex.Message); }
    }

    private async Task<bool> TryAsync(Func<Task<bool>> action)
    {
        try
        {
            return await action();
        }
        catch (Exception ex) when (ex is Win32Exception or COMException or IOException or UnauthorizedAccessException)
        {
            Failed?.Invoke(ex.Message);
            return false;
        }
    }

    private Task<bool> TryAsync(Func<Task> action) => TryAsync(async () => { await action(); return true; });

    // ---- 名前の変更 ----

    public void StartRename()
    {
        if (Selection is not [var entry]) return;
        _list.ScrollIntoView(entry);
        _list.UpdateLayout();
        if (_list.ContainerFromItem(entry) is not SelectorItem { ContentTemplateRoot: Grid root }) return;

        var label = (TextBlock)root.Children[1];
        bool details = _list == DetailsList;
        var column = details ? new Point(0, 2) : label.TransformToVisual(root).TransformPoint(new Point(0, -4));
        var origin = root.TransformToVisual((UIElement)RenameBox.Parent).TransformPoint(details ? new Point(36, 2) : new Point(0, column.Y));
        Canvas.SetLeft(RenameBox, origin.X);
        Canvas.SetTop(RenameBox, origin.Y);
        RenameBox.Width = details ? Math.Max(160, root.ColumnDefinitions[1].ActualWidth) : root.ActualWidth;
        RenameBox.Text = entry.Name;
        RenameBox.Visibility = Visibility.Visible;
        _renaming = entry;
        RenameBox.Focus(FocusState.Programmatic);
        RenameBox.Select(0, entry.IsDirectory ? entry.Name.Length : Path.GetFileNameWithoutExtension(entry.Name).Length);
    }

    private void OnRenameKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is not (VirtualKey.Enter or VirtualKey.Escape)) return;
        e.Handled = true;
        EndRename(commit: e.Key == VirtualKey.Enter);
        FocusList();
    }

    private async void EndRename(bool commit)
    {
        if (_renaming is not { } entry) return;
        _renaming = null;
        string name = RenameBox.Text;
        RenameBox.Visibility = Visibility.Collapsed;
        if (!commit || name == entry.Name) return;
        if (PathText.ValidateName(name) is { } error)
        {
            Failed?.Invoke(error);
            return;
        }
        if (!await TryAsync(() => FileOperations.RenameAsync(entry.FullPath, name))) return;
        if (Tab.IsSearch)
        {
            await Tab.RefreshAsync();
            return;
        }
        await Tab.RefreshQuietlyAsync();
        if (Tab.Path == entry.Directory) Select(name);
    }

    // ---- ドラッグ アンド ドロップ ----

    private void OnDragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        // 選択に含まれない項目をつかんだときは、その項目だけを運ぶ。
        var grabbed = e.Items.OfType<FileEntry>().ToList();
        bool selected = grabbed.Count == 0 || Tab.Items.IsSelected(Tab.Items.IndexOf(grabbed[0]));
        var paths = (selected ? Selection : grabbed).ConvertAll(i => i.FullPath);
        if (paths.Count == 0)
        {
            e.Cancel = true;
            return;
        }
        _dragPaths = paths;
        e.Data.RequestedOperation = DataPackageOperation.Copy | DataPackageOperation.Move | DataPackageOperation.Link;
        // ほかのアプリが受け取るときに初めて StorageFile を作る。
        e.Data.SetDataProvider(StandardDataFormats.StorageItems, async request =>
        {
            var deferral = request.GetDeferral();
            try
            {
                var items = new List<IStorageItem>();
                foreach (var path in paths)
                {
                    items.Add(Directory.Exists(path) ? await StorageFolder.GetFolderFromPathAsync(path) : await StorageFile.GetFileFromPathAsync(path));
                }
                request.SetData(items);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException or ArgumentException)
            {
                Debug.WriteLine(ex);
            }
            finally
            {
                deferral.Complete();
            }
        });
    }

    private string DropTarget(DragEventArgs e)
    {
        foreach (var element in VisualTreeHelper.FindElementsInHostCoordinates(e.GetPosition(null), _list))
        {
            if (element is SelectorItem item)
            {
                return _list.ItemFromContainer(item) is FileEntry { IsDirectory: true } folder ? folder.FullPath : Tab.Path;
            }
        }
        return Tab.Path;
    }

    private static bool IsMove(DragEventArgs e, string target)
    {
        if (e.Modifiers.HasFlag(DragDropModifiers.Control)) return false;
        if (e.Modifiers.HasFlag(DragDropModifiers.Shift)) return true;
        // エクスプローラーと同じく、同じドライブなら移動、違うドライブならコピー。
        return _dragPaths.Count > 0 && string.Equals(Path.GetPathRoot(_dragPaths[0]), Path.GetPathRoot(target), StringComparison.OrdinalIgnoreCase);
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        string target = DropTarget(e);
        bool internalDrag = _dragPaths.Count > 0;
        bool intoSelf = _dragPaths.Any(p => IsSameOrInside(target, p));
        bool move = IsMove(e, target);
        bool sameFolder = internalDrag && move && string.Equals(Path.GetDirectoryName(_dragPaths[0]), Path.TrimEndingDirectorySeparator(target), StringComparison.OrdinalIgnoreCase);
        if (Tab.IsHome || (Tab.IsSearch && target == Tab.Path) || intoSelf || sameFolder || !(internalDrag || e.DataView.Contains(StandardDataFormats.StorageItems)))
        {
            e.AcceptedOperation = DataPackageOperation.None;
            return;
        }
        e.AcceptedOperation = move ? DataPackageOperation.Move : DataPackageOperation.Copy;
        e.DragUIOverride.Caption = $"{PathText.DisplayName(target)} へ{(move ? "移動" : "コピー")}";
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        string target = DropTarget(e);
        bool move = IsMove(e, target);
        var paths = _dragPaths;
        if (paths.Count == 0)
        {
            var deferral = e.GetDeferral();
            try
            {
                paths = (await e.DataView.GetStorageItemsAsync()).Select(i => i.Path).Where(p => p.Length > 0).ToList();
            }
            catch (COMException ex)
            {
                Failed?.Invoke(ex.Message);
            }
            finally
            {
                deferral.Complete();
            }
        }
        if (paths.Count == 0) return;
        await TryAsync(() => move ? FileOperations.MoveAsync(paths, target) : FileOperations.CopyAsync(paths, target));
        await Tab.RefreshQuietlyAsync();
    }

    private static bool IsSameOrInside(string path, string folder) =>
        string.Equals(path, folder, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
