using System.Collections.ObjectModel;
using System.ComponentModel;
using FolDir.Core;
using FolDir.Win.Services;
using FolDir.Win.Shell;
using FolDir.Win.ViewModels;
using FolDir.Win.Views;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using DispatcherQueueTimer = Microsoft.UI.Dispatching.DispatcherQueueTimer;

namespace FolDir.Win
{
    /// <summary>タブ・ツールバー・ナビゲーションをまとめる画面。ツールバーは常に選択中のタブに作用する。</summary>
    public sealed partial class MainPage : Page
    {
        private readonly AppSettings _settings = AppSettings.Current;
        private readonly ObservableCollection<NavNode> _navigation = [];
        private readonly DispatcherQueueTimer _searchTimer;
        private readonly DispatcherQueueTimer _statusTimer;
        private FilePane? _pane;
        private string _driveNames = "";
        private bool _syncing;

        public MainPage()
        {
            InitializeComponent();
            _searchTimer = DispatcherQueue.CreateTimer();
            _searchTimer.Interval = TimeSpan.FromMilliseconds(250);
            _searchTimer.IsRepeating = false;
            _searchTimer.Tick += (_, _) => StartSearch();
            // 選択や件数は短時間に何度も変わるので、まとめて表示に反映する。
            _statusTimer = DispatcherQueue.CreateTimer();
            _statusTimer.Interval = TimeSpan.FromMilliseconds(30);
            _statusTimer.IsRepeating = false;
            _statusTimer.Tick += (_, _) => UpdateStatus();

            SidebarColumn.Width = new GridLength(_settings.SidebarWidth);
            SidebarSplitter.Dragged += d =>
            {
                _settings.SidebarWidth = Math.Clamp(_settings.SidebarWidth + d, 140, 480);
                SidebarColumn.Width = new GridLength(_settings.SidebarWidth);
            };
            DetailsToggle.IsChecked = _settings.ShowDetailsPane;
            DetailsHost.Visibility = _settings.ShowDetailsPane ? Visibility.Visible : Visibility.Collapsed;
            // 範囲を決めた時点で値が動き、保存してある大きさを上書きしてしまうので、先に控えておく。
            double iconSize = _settings.IconSize;
            IconSizeSlider.Maximum = AppSettings.MaxIconSize;
            IconSizeSlider.Minimum = AppSettings.MinIconSize;
            IconSizeSlider.Value = iconSize;
            UpdateViewSwitch();
            Sidebar.ItemsSource = _navigation;
            // TreeView は中クリックを処理済みにするので、処理済みのイベントも受け取る。
            Sidebar.AddHandler(PointerPressedEvent, new PointerEventHandler(OnSidebarPointerPressed), handledEventsToo: true);
            // 一覧やボタンが処理済みにしたものも含めて、マウスの「戻る」「進む」ボタンを受け取る。
            AddHandler(PointerPressedEvent, new PointerEventHandler(OnSideButton), handledEventsToo: true);
            Loaded += OnPageLoaded;
        }

        private TabViewModel? Current => _pane?.Tab;

        private async void OnPageLoaded(object sender, RoutedEventArgs e)
        {
            Loaded -= OnPageLoaded;
            var window = (MainWindow)App.Window;
            window.UseTitleBar(DragRegion);
            NavNode.IconPixels = (int)Math.Round(16 * XamlRoot.RasterizationScale);
            string? start = Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(Directory.Exists);
            AddTab(start is null ? TabViewModel.Home : Path.GetFullPath(start));
            await BuildSidebarAsync();
            // USB メモリの抜き差しは、ウィンドウに戻ってきたときに反映する。
            window.Activated += async (_, args) =>
            {
                if (args.WindowActivationState == WindowActivationState.Deactivated) return;
                UpdateCommands();
                _pane?.SyncClipboard();
                _ = Current?.ReadBranchesAsync();
                if (DriveNames() == _driveNames) return;
                await BuildSidebarAsync();
                _pane?.RefreshHome();
            };
        }

        // ---- タブ ----

        private FilePane AddTab(string path)
        {
            var tab = new TabViewModel();
            var pane = new FilePane(tab);
            var item = new TabViewItem { Header = "", Tag = pane };
            tab.PropertyChanged += (_, e) => OnTabPropertyChanged(item, pane, e);
            tab.Loaded += _ => { if (pane == _pane) UpdateAddress(); };
            tab.Items.CollectionChanged += (_, _) => { if (pane == _pane) _statusTimer.Start(); };
            pane.SelectionChanged += () => { if (pane == _pane) _statusTimer.Start(); };
            pane.OpenInNewTab += p => AddTab(p);
            pane.PinnedChanged += async () => await BuildSidebarAsync();
            pane.Failed += ShowError;
            pane.PreviewRequested += TogglePreview;
            pane.Escaping = ClosePreview;
            pane.RunWithProgress = RunWithProgressAsync;
            tab.BranchesChanged += () => { if (pane == _pane) { UpdateBranch(); _statusTimer.Start(); } };
            Tabs.TabItems.Add(item);
            Tabs.SelectedItem = item;
            _ = tab.NavigateAsync(path);
            return pane;
        }

        private void CloseTab(TabViewItem item)
        {
            ((FilePane)item.Tag).Tab.Dispose();
            Tabs.TabItems.Remove(item);
            if (Tabs.TabItems.Count == 0) App.Window.Close();
        }

        private void OnTabPropertyChanged(TabViewItem item, FilePane pane, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(TabViewModel.Title))
            {
                item.Header = pane.Tab.Title;
                ToolTipService.SetToolTip(item, pane.Tab.IsHome ? "ホーム" : pane.Tab.Path);
            }
            if (pane != _pane) return;
            if (e.PropertyName == nameof(TabViewModel.Path))
            {
                ErrorBar.IsOpen = false;
                ClosePreview();
            }
            if (e.PropertyName is nameof(TabViewModel.Path) or nameof(TabViewModel.CanGoBack)) UpdateAddress();
            if (e.PropertyName == nameof(TabViewModel.IsLoading)) _statusTimer.Start();
        }

        private void OnTabSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var next = (Tabs.SelectedItem as TabViewItem)?.Tag as FilePane;
            if (next is null || next == _pane) return;
            // タブを切り替えても、スクロール位置と選択は各タブの画面がそのまま持つ。
            _pane = next;
            ClosePreview();
            PaneHost.Children.Clear();
            PaneHost.Children.Add(next);
            UpdateAddress();
            _statusTimer.Start();
            next.FocusList();
        }

        private void MoveTab(int offset)
        {
            int count = Tabs.TabItems.Count;
            if (count > 1) Tabs.SelectedIndex = (Tabs.SelectedIndex + offset + count) % count;
        }

        private void OnAddTabClick(TabView sender, object args) => AddTab(TabViewModel.Home);
        private void OnTabCloseRequested(TabView sender, TabViewTabCloseRequestedEventArgs args) => CloseTab(args.Tab);

        // ---- 表示の更新 ----

        private void UpdateAddress()
        {
            if (Current is not { } tab) return;
            BackButton.IsEnabled = tab.CanGoBack;
            ForwardButton.IsEnabled = tab.CanGoForward;
            UpButton.IsEnabled = tab.CanGoUp;
            var names = new List<string> { "ホーム" };
            if (!tab.IsHome)
            {
                names.Clear();
                names.AddRange(PathText.Segments(tab.Path).Select(s => s.Name));
            }
            Breadcrumb.ItemsSource = names;
            EndAddressEdit();
            _syncing = true;
            SearchBox.Text = tab.Query;
            _syncing = false;
            SearchBox.IsEnabled = !tab.IsHome;
            SearchBox.PlaceholderText = tab.IsHome ? "検索" : $"{tab.Title} の検索";
            SyncSidebar();
            UpdateBranch();
            UpdateCommands();
        }

        private void UpdateBranch()
        {
            var branch = Current?.Branch;
            BranchButton.Visibility = branch is null ? Visibility.Collapsed : Visibility.Visible;
            if (branch is null) return;
            BranchText.Text = branch.Name;
            string kind = branch.IsDetached ? "コミット" : "ブランチ";
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(BranchButton, $"{kind} {branch.Name}");
            ToolTipService.SetToolTip(BranchButton, $"{kind}: {branch.Name}");
        }

        private void OnBranchMenuOpening(object? sender, object e)
        {
            if (Current is not { Branch: { } branch } tab) return;
            CopyBranchItem.Text = branch.IsDetached ? "コミットをコピー" : "ブランチ名をコピー";
            RepositoryItem.IsEnabled = !string.Equals(branch.Root, tab.Path, StringComparison.OrdinalIgnoreCase);
        }

        private void OnCopyBranch(object sender, RoutedEventArgs e)
        {
            if (Current?.Branch is { } branch) _pane?.CopyText([branch.Name]);
        }

        private void OnGoToRepository(object sender, RoutedEventArgs e)
        {
            if (Current is { Branch: { } branch } tab) _ = tab.NavigateAsync(branch.Root);
        }

        private void UpdateStatus()
        {
            if (_pane is not { } pane) return;
            var selection = pane.Selection;
            string text = "";
            ViewSwitch.Visibility = pane.Tab.IsHome ? Visibility.Collapsed : Visibility.Visible;
            if (!pane.Tab.IsHome)
            {
                text = $"{pane.Tab.Items.Count:N0} 個の項目";
                if (selection.Count > 0) text += $"    {selection.Count:N0} 個を選択";
                if (selection.Any(e => !e.IsDirectory)) text += $"  {PathText.Size(selection.Sum(e => e.Size))}";
                if (pane.Tab.IsSearch && pane.Tab.IsLoading) text = "検索中…  " + text;
            }
            StatusText.Text = text;
            if (_settings.ShowDetailsPane) Details.Show(selection, pane.Tab);
            if (Preview.IsOpen)
            {
                if (selection.Count > 0) Preview.Show(selection[0]);
                else ClosePreview();
            }
            UpdateCommands(selection.Count);
        }

        private void UpdateCommands(int? selected = null)
        {
            if (_pane is null) return;
            int count = selected ?? _pane.Selection.Count;
            bool editable = _pane.CanModify && !_pane.Tab.IsSearch;
            CutButton.IsEnabled = CopyButton.IsEnabled = DeleteButton.IsEnabled = count > 0;
            RenameButton.IsEnabled = count == 1;
            NewButton.IsEnabled = editable;
            PasteButton.IsEnabled = editable && FileClipboard.HasFiles;
        }

        private void ShowError(string message)
        {
            ErrorBar.Message = message;
            ErrorBar.IsOpen = true;
        }

        // ---- プレビュー ----

        private void TogglePreview()
        {
            if (!ClosePreview() && _pane?.Selection is [var entry, ..]) Preview.Show(entry);
        }

        private bool ClosePreview()
        {
            if (!Preview.IsOpen) return false;
            Preview.Close();
            return true;
        }

        private void OnPreviewOpen()
        {
            if (_pane is { } pane) pane.Open(pane.Selection);
        }

        // ---- 時間のかかる処理 ----

        private async Task RunWithProgressAsync(string message, Func<CancellationToken, Task> work)
        {
            using var stop = new CancellationTokenSource();
            var cancel = new Button { Content = "中止" };
            var bar = new InfoBar { Message = message, IsClosable = false, ActionButton = cancel, Content = new ProgressBar { IsIndeterminate = true, Margin = new Thickness(0, 0, 0, 12) } };
            cancel.Click += (_, _) => { cancel.IsEnabled = false; stop.Cancel(); };
            var running = work(stop.Token);
            // すぐに終わる処理では、一瞬だけ出て消えるのを避ける。
            if (await Task.WhenAny(running, Task.Delay(300)) != running)
            {
                ProgressHost.Children.Add(bar);
                bar.IsOpen = true;
            }
            try { await running; }
            finally { ProgressHost.Children.Remove(bar); }
        }

        // ---- ナビゲーション ----

        private static string DriveNames() => string.Concat(DriveInfo.GetDrives().Select(d => d.Name));

        private async Task BuildSidebarAsync()
        {
            _driveNames = DriveNames();
            var drives = await Task.Run(Places.Drives);
            _navigation.Clear();
            Add(new NavNode { Name = "ホーム", Path = TabViewModel.Home });
            foreach (var (name, path, pinned) in Places.QuickAccess())
            {
                Add(new NavNode { Name = name, Path = path, IsPinned = pinned });
            }
            foreach (var drive in drives)
            {
                Add(new NavNode { Name = drive.Name, Path = drive.Path, HasUnrealizedChildren = true });
            }
            SyncSidebar();

            void Add(NavNode node)
            {
                node.LoadIcon(NavNode.IconPixels);
                _navigation.Add(node);
            }
        }

        private void SyncSidebar()
        {
            if (Current is not { } tab) return;
            var match = _navigation.FirstOrDefault(n => string.Equals(n.Path, tab.Path, StringComparison.OrdinalIgnoreCase));
            if (match is not null) Sidebar.SelectedItem = match;
            else if (Sidebar.SelectedItem is NavNode selected && !string.Equals(selected.Path, tab.Path, StringComparison.OrdinalIgnoreCase)) Sidebar.SelectedItem = null;
        }

        private async void OnSidebarExpanding(TreeView sender, TreeViewExpandingEventArgs args)
        {
            if (args.Item is NavNode node) await node.LoadChildrenAsync();
        }

        private void OnSidebarCollapsed(TreeView sender, TreeViewCollapsedEventArgs args) => (args.Item as NavNode)?.Collapse();

        private void OnSidebarInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
        {
            if (args.InvokedItem is NavNode node) _ = Current?.NavigateAsync(node.Path);
        }

        private static NavNode? NodeAt(object source)
        {
            for (var node = source as DependencyObject; node is not null; node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
            {
                if (node is FrameworkElement { Tag: NavNode place }) return place;
                if (node is TreeViewItem { Content: FrameworkElement { Tag: NavNode inner } }) return inner;
            }
            return null;
        }

        private void OnSidebarPointerPressed(object sender, PointerRoutedEventArgs e)
        {
            if (e.GetCurrentPoint(Sidebar).Properties.IsMiddleButtonPressed && NodeAt(e.OriginalSource) is { } node) AddTab(node.Path);
        }

        private void OnSidebarContextRequested(UIElement sender, ContextRequestedEventArgs e)
        {
            if (NodeAt(e.OriginalSource) is not { } node) return;
            e.Handled = true;
            var menu = new MenuFlyout();
            Add("開く", "\uE8E5", () => _ = Current?.NavigateAsync(node.Path));
            Add("新しいタブで開く", "\uE8A7", () => AddTab(node.Path));
            if (node.Path != TabViewModel.Home)
            {
                Add("新しいウィンドウで開く", "\uE737", () => FileOperations.OpenNewWindow(node.Path));
                if (node.IsPinned) Add("クイック アクセスから外す", "\uE77A", Unpin);
                menu.Items.Add(new MenuFlyoutSeparator());
                Add("プロパティ", "\uE90F", () => FileOperations.ShowProperties(node.Path));
            }
            if (e.TryGetPosition(Sidebar, out var position)) menu.ShowAt(Sidebar, position);
            else menu.ShowAt((FrameworkElement)e.OriginalSource);

            void Add(string text, string glyph, Action run)
            {
                var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
                item.Click += (_, _) => run();
                menu.Items.Add(item);
            }

            async void Unpin()
            {
                _settings.TogglePin(node.Path);
                await BuildSidebarAsync();
                _pane?.RefreshHome();
            }
        }

        private void OnSidebarDragOver(object sender, DragEventArgs e) =>
            FileDrop.Over(e, NodeAt(sender) is { Path: not TabViewModel.Home } node ? node.Path : null);

        private async void OnSidebarDrop(object sender, DragEventArgs e)
        {
            if (NodeAt(sender) is { } node && _pane is { } pane) await pane.DropAsync(e, node.Path);
        }

        private void OnBack(object sender, RoutedEventArgs e) => _ = Current?.GoBackAsync();
        private void OnForward(object sender, RoutedEventArgs e) => _ = Current?.GoForwardAsync();

        /// <summary>マウスの側面にある「戻る」「進む」ボタン。</summary>
        private void OnSideButton(object sender, PointerRoutedEventArgs e)
        {
            var properties = e.GetCurrentPoint(this).Properties;
            // 左ボタンで囲んだりドラッグしたりしている間は、場所を変えない。
            if (properties.IsLeftButtonPressed) return;
            if (properties.PointerUpdateKind == PointerUpdateKind.XButton1Pressed) { e.Handled = true; _ = Current?.GoBackAsync(); }
            else if (properties.PointerUpdateKind == PointerUpdateKind.XButton2Pressed) { e.Handled = true; _ = Current?.GoForwardAsync(); }
        }

        private void OnUp(object sender, RoutedEventArgs e) => _ = Current?.GoUpAsync();
        private void OnRefresh(object sender, RoutedEventArgs e) => Refresh();

        private void Refresh()
        {
            _pane?.RefreshHome();
            _ = Current?.RefreshAsync();
        }

        // ---- アドレス ----

        private void OnBreadcrumbClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
        {
            if (Current is not { IsHome: false } tab) return;
            var segments = PathText.Segments(tab.Path);
            if (args.Index < segments.Count) _ = tab.NavigateAsync(segments[args.Index].Path);
        }

        private void OnCrumbsTapped(object sender, TappedRoutedEventArgs e)
        {
            for (var node = e.OriginalSource as DependencyObject; node is not null; node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
            {
                if (node is BreadcrumbBarItem or Button) return;
            }
            BeginAddressEdit();
        }

        private void BeginAddressEdit()
        {
            if (Current is not { } tab) return;
            Crumbs.Visibility = Visibility.Collapsed;
            AddressBox.Visibility = Visibility.Visible;
            AddressBox.Text = tab.IsHome ? "" : tab.Path;
            AddressBox.UpdateLayout();
            AddressBox.Focus(FocusState.Programmatic);
        }

        private void EndAddressEdit()
        {
            AddressBox.Visibility = Visibility.Collapsed;
            AddressBox.ItemsSource = null;
            Crumbs.Visibility = Visibility.Visible;
        }

        private async void OnAddressTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
            string text = sender.Text;
            int slash = text.LastIndexOf('\\');
            if (slash < 2)
            {
                sender.ItemsSource = null;
                return;
            }
            string parent = text[..(slash + 1)], prefix = text[(slash + 1)..];
            var matches = await Task.Run(() => DirectoryReader.ReadFolderNames(parent, _settings.ShowHidden)
                .Where(n => n.StartsWith(prefix, StringComparison.CurrentCultureIgnoreCase)).Take(12).Select(n => parent + n).ToList());
            if (sender.Text == text) sender.ItemsSource = matches;
        }

        private async void OnAddressSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
        {
            if (Current is not { } tab) return;
            string text = Environment.ExpandEnvironmentVariables((args.ChosenSuggestion as string ?? args.QueryText).Trim().Trim('"'));
            if (text.Length == 0) return;
            if (text.Length == 2 && text[1] == ':') text += "\\";
            string basePath = tab.IsHome ? "C:\\" : tab.Path;
            var (folder, file) = await Task.Run(() =>
            {
                try
                {
                    string full = Path.GetFullPath(text, basePath);
                    if (Directory.Exists(full)) return (full.Length > 3 ? Path.TrimEndingDirectorySeparator(full) : full, (string?)null);
                    if (File.Exists(full)) return (Path.GetDirectoryName(full), Path.GetFileName(full));
                }
                catch (Exception ex) when (ex is ArgumentException or IOException)
                {
                }
                return (null, null);
            });
            if (folder is null)
            {
                ShowError($"「{text}」が見つかりません。入力したパスを確認してください。");
                return;
            }
            EndAddressEdit();
            _pane?.FocusList();
            await tab.NavigateAsync(folder, file);
        }

        private void OnAddressKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key != VirtualKey.Escape) return;
            e.Handled = true;
            EndAddressEdit();
            _pane?.FocusList();
        }

        private void OnAddressLostFocus(object sender, RoutedEventArgs e)
        {
            // 候補の一覧へフォーカスが移っただけのときは閉じない。
            DispatcherQueue.TryEnqueue(() =>
            {
                for (var node = FocusManager.GetFocusedElement(XamlRoot) as DependencyObject; node is not null; node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
                {
                    if (node == AddressBox) return;
                }
                if (!AddressBox.IsSuggestionListOpen) EndAddressEdit();
            });
        }

        // ---- 検索 ----

        private void OnSearchTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (_syncing || args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
            _searchTimer.Stop();
            _searchTimer.Start();
        }

        private void OnSearchSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args) => StartSearch();

        private void StartSearch()
        {
            _searchTimer.Stop();
            if (Current is { } tab && SearchBox.Text.Trim() != tab.Query) _ = tab.SearchAsync(SearchBox.Text);
        }

        private void OnSearchKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key != VirtualKey.Escape) return;
            e.Handled = true;
            SearchBox.Text = "";
            StartSearch();
            _pane?.FocusList();
        }

        // ---- ツールバー ----

        private void OnNewFolder(object sender, RoutedEventArgs e) => _ = _pane?.CreateAsync(folder: true);
        private void OnNewTextFile(object sender, RoutedEventArgs e) => _ = _pane?.CreateAsync(folder: false);
        private void OnCut(object sender, RoutedEventArgs e) => SetClipboard(cut: true);
        private void OnCopy(object sender, RoutedEventArgs e) => SetClipboard(cut: false);
        private void OnPaste(object sender, RoutedEventArgs e) => _ = _pane?.PasteAsync();
        private void OnRename(object sender, RoutedEventArgs e) => _pane?.StartRename();
        private void OnDelete(object sender, RoutedEventArgs e) => _ = _pane?.DeleteAsync(permanently: false);

        private void SetClipboard(bool cut)
        {
            _pane?.SetClipboard(cut);
            UpdateCommands();
        }

        private void OnSortMenuOpening(object? sender, object e)
        {
            SortByName.IsChecked = _settings.SortColumn == SortColumn.Name;
            SortByModified.IsChecked = _settings.SortColumn == SortColumn.Modified;
            SortByType.IsChecked = _settings.SortColumn == SortColumn.Type;
            SortBySize.IsChecked = _settings.SortColumn == SortColumn.Size;
            SortByCreated.IsChecked = _settings.SortColumn == SortColumn.Created;
            SortAscending.IsChecked = !_settings.SortDescending;
            SortDescending.IsChecked = _settings.SortDescending;
        }

        private void OnSort(object sender, RoutedEventArgs e)
        {
            string tag = (string)((FrameworkElement)sender).Tag;
            if (Enum.TryParse(tag, out SortColumn column)) _settings.SortColumn = column;
            else _settings.SortDescending = tag == "Descending";
            foreach (var pane in Panes()) _ = pane.ResortAsync();
        }

        private void OnViewMenuOpening(object? sender, object e)
        {
            ViewDetails.IsChecked = !_settings.ShowIcons;
            ViewMedium.IsChecked = _settings.ShowIcons && _settings.IconSize == AppSettings.MediumIconSize;
            ViewLarge.IsChecked = _settings.ShowIcons && _settings.IconSize == AppSettings.LargeIconSize;
            ShowExtensions.IsChecked = _settings.ShowExtensions;
            ShowHidden.IsChecked = _settings.ShowHidden;
            ThemeLight.IsChecked = _settings.Theme == AppTheme.Light;
            ThemeDark.IsChecked = _settings.Theme == AppTheme.Dark;
            ThemeSystem.IsChecked = _settings.Theme == AppTheme.System;
        }

        private void OnTheme(object sender, RoutedEventArgs e)
        {
            _settings.Theme = Enum.Parse<AppTheme>((string)((FrameworkElement)sender).Tag);
            ((MainWindow)App.Window).ApplyTheme();
        }

        private void OnDetailsView(object sender, RoutedEventArgs e) => SetView(icons: false);
        private void OnIconsView(object sender, RoutedEventArgs e) => SetView(icons: true);
        private void OnMediumIcons(object sender, RoutedEventArgs e) => SetView(icons: true, AppSettings.MediumIconSize);
        private void OnLargeIcons(object sender, RoutedEventArgs e) => SetView(icons: true, AppSettings.LargeIconSize);

        private void SetView(bool icons, double? size = null)
        {
            bool changed = _settings.ShowIcons != icons;
            _settings.ShowIcons = icons;
            if (size is { } value) IconSizeSlider.Value = value;
            if (changed) foreach (var pane in Panes()) pane.ApplyView();
            UpdateViewSwitch();
        }

        private void OnIconSizeChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        {
            if (_settings.IconSize == e.NewValue) return;
            _settings.IconSize = e.NewValue;
            foreach (var pane in Panes()) pane.ApplyIconSize();
        }

        private void UpdateViewSwitch()
        {
            DetailsViewToggle.IsChecked = !_settings.ShowIcons;
            IconsViewToggle.IsChecked = _settings.ShowIcons;
            IconSizeSlider.Visibility = _settings.ShowIcons ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnToggleExtensions(object sender, RoutedEventArgs e)
        {
            _settings.ShowExtensions = ShowExtensions.IsChecked;
            foreach (var pane in Panes()) pane.ApplyView();
        }

        private void OnToggleHidden(object sender, RoutedEventArgs e)
        {
            SetShowHidden(ShowHidden.IsChecked);
        }

        private void SetShowHidden(bool show)
        {
            _settings.ShowHidden = show;
            foreach (var pane in Panes()) _ = pane.Tab.RefreshAsync();
        }

        private void OnToggleDetails(object sender, RoutedEventArgs e)
        {
            _settings.ShowDetailsPane = DetailsToggle.IsChecked == true;
            DetailsHost.Visibility = _settings.ShowDetailsPane ? Visibility.Visible : Visibility.Collapsed;
            UpdateStatus();
        }

        private List<FilePane> Panes() => Tabs.TabItems.OfType<TabViewItem>().Select(i => (FilePane)i.Tag).ToList();

        // ---- ショートカット ----

        private void OnNewTabKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { e.Handled = true; AddTab(TabViewModel.Home); }
        private void OnCloseTabKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { e.Handled = true; if (Tabs.SelectedItem is TabViewItem item) CloseTab(item); }
        private void OnNextTabKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { e.Handled = true; MoveTab(1); }
        private void OnPreviousTabKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { e.Handled = true; MoveTab(-1); }
        private void OnBackKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { e.Handled = true; _ = Current?.GoBackAsync(); }
        private void OnForwardKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { e.Handled = true; _ = Current?.GoForwardAsync(); }
        private void OnUpKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { e.Handled = true; _ = Current?.GoUpAsync(); }
        private void OnRefreshKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { e.Handled = true; Refresh(); }
        private void OnAddressKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { e.Handled = true; BeginAddressEdit(); }
        private void OnSearchKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { e.Handled = true; SearchBox.Focus(FocusState.Programmatic); }
        private void OnNewFolderKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { e.Handled = true; _ = _pane?.CreateAsync(folder: true); }
        private void OnNewWindowKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { e.Handled = true; FileOperations.OpenNewWindow(Current is { IsHome: false } tab ? tab.Path : ""); }
        private void OnUndoKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e)
        {
            // 文字の入力中は、入力欄の「元に戻す」に任せる。
            if (FocusManager.GetFocusedElement(XamlRoot) is TextBox) return;
            e.Handled = true;
            _ = _pane?.UndoAsync();
        }
        private void OnHiddenKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { e.Handled = true; SetShowHidden(!_settings.ShowHidden); }
        private void OnDetailsPaneKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { e.Handled = true; DetailsToggle.IsChecked = DetailsToggle.IsChecked != true; OnToggleDetails(sender, new RoutedEventArgs()); }
        private void OnLargeIconsKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { e.Handled = true; SetView(icons: true, AppSettings.LargeIconSize); }
        private void OnMediumIconsKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { e.Handled = true; SetView(icons: true, AppSettings.MediumIconSize); }
        private void OnDetailsViewKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { e.Handled = true; SetView(icons: false); }
        private void OnFullScreenKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { e.Handled = true; ((MainWindow)App.Window).ToggleFullScreen(); }
    }
}
