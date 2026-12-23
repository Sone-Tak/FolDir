using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using ExploreMac.App.Controls;
using ExploreMac.App.Services;
using ExploreMac.Core;

namespace ExploreMac.App.Views;

/// <summary>今いる場所をパンくずで示す。余白をクリックするとパスを入力できる。</summary>
internal sealed class AddressBar : Border
{
    private readonly CrumbPanel _crumbs = new();
    private readonly TextBox _input = new TextBox { IsVisible = false, FontSize = 13, PlaceholderText = "パスを入力" }.Class("bare");
    private string _location = Places.HomePage;
    private readonly TextBlock _branchName = new() { FontSize = 12, MaxWidth = 200, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _branch;
    private GitBranch? _shown;

    public event Action<string>? NavigateRequested;
    public event Action? EditEnded;
    /// <summary>パンくずへのドロップを受け取れるよう、作った部品を知らせる。</summary>
    public Action<Control, string>? RegisterDropTarget { get; set; }

    public AddressBar()
    {
        Classes.Add("field");
        Height = 32;
        ClipToBounds = true;
        _branch = new Button { Focusable = false, IsVisible = false, Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Children = { new Glyph(Glyphs.Branch, 15), _branchName } } }.Class("branch");
        _branch.Click += (_, _) =>
        {
            if (_shown is { } b)
                Ui.Menu([
                    Ui.Item(b.IsDetached ? "コミットをコピー" : "ブランチ名をコピー", () => ExploreMac.Platform.FileClipboard.SetText(b.Name), glyph: Glyphs.Copy),
                    Ui.Item("リポジトリの一番上へ移動", () => NavigateRequested?.Invoke(b.Root), glyph: Glyphs.Up, enabled: b.Root != _location),
                ], PlacementMode.BottomEdgeAlignedRight).ShowAt(_branch);
        };
        Child = new DockPanel { Children = { _branch.Dock(Dock.Right), new Panel { Children = { _crumbs, _input, _suggestions } } } };
        PointerPressed += (_, e) => { if (!e.Handled) { BeginEdit(); e.Handled = true; } };
        _suggestions.PlacementTarget = this;
        _suggestions.Child = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(5), MinWidth = 320, MaxWidth = 720, Child = _choices }
            .Res(BackgroundProperty, "Raised").Res(BorderBrushProperty, "MenuEdge");
        _input.TextChanged += (_, _) => { if (_input.IsVisible && _input.Text != _filled) Suggest(_input.Text ?? ""); };
        // ウィンドウが後ろに回ったとき、候補だけが前に残らないようにする。
        AttachedToVisualTree += (_, _) => { if (TopLevel.GetTopLevel(this) is Window window) window.Deactivated += (_, _) => CloseSuggestions(); };
        // 入力欄が ↑↓ や Tab を使う前に受け取る。
        _input.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (!_suggestions.IsOpen) return;
            if (e.Key is Key.Down or Key.Up) Choose((_chosen + (e.Key == Key.Down ? 1 : -1) + _found.Count + 1) % (_found.Count + 1));
            else if (e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.None) Fill(_found[_chosen < _found.Count ? _chosen : 0].Path + "/", true);
            else if (e.Key == Key.Escape) CloseSuggestions();
            else return;
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _input.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; EndEdit(); }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                var text = _input.Text ?? "";
                EndEdit();
                if (text.Trim().Length > 0) NavigateRequested?.Invoke(Places.Normalize(text, _location));
            }
        };
        _input.LostFocus += (_, _) => EndEdit(false);
    }

    /// <summary>右端に今のブランチを出す。リポジトリの外では隠す。</summary>
    public void ShowBranch(GitBranch? branch)
    {
        _shown = branch;
        _branch.IsVisible = branch is not null;
        if (branch is null) return;
        _branchName.Text = branch.Name;
        var tip = branch.IsDetached ? $"コミット {branch.Name} を直接開いています（ブランチの外）" : $"ブランチ: {branch.Name}";
        ToolTip.SetTip(_branch, tip);
        Avalonia.Automation.AutomationProperties.SetName(_branch, tip);
    }

    // 入力の候補 -----------------------------------------------------------

    private readonly Avalonia.Controls.Primitives.Popup _suggestions = new() { Placement = PlacementMode.BottomEdgeAlignedLeft, VerticalOffset = 4, WindowManagerAddShadowHint = true };
    private readonly StackPanel _choices = new();
    private List<(string Name, string Path)> _found = [];
    /// <summary>選んでいる候補。候補の数と同じなら、何も選んでいない。</summary>
    private int _chosen;
    private string? _filled;
    private int _suggesting;

    /// <summary>入力途中のパスに続くフォルダを並べる。</summary>
    private async void Suggest(string text)
    {
        var request = ++_suggesting;
        _filled = null;
        var slash = text.LastIndexOf('/');
        if (text.Trim().Length == 0 || slash < 0 && _location == Places.HomePage) { CloseSuggestions(); return; }
        var parent = slash < 0 ? _location : Places.Normalize(text[..(slash + 1)], _location);
        // ディスク上の名前は濁点が分かれていることがあるため、形を揃えて比べる。
        static string Same(string s) => System.Text.Ascii.IsValid(s) ? s : s.Normalize();
        var start = Same(text[(slash + 1)..]);
        var all = await Subfolders.Of(parent);
        if (request != _suggesting || !_input.IsVisible) return;
        _found = all.Where(f => Same(Path.GetFileName(f.Path)).StartsWith(start, StringComparison.OrdinalIgnoreCase) || Same(f.Name).StartsWith(start, StringComparison.OrdinalIgnoreCase)).Take(10).ToList();
        if (_found.Count == 0) { CloseSuggestions(); return; }
        _choices.Children.Clear();
        foreach (var (name, path) in _found)
        {
            var label = Ui.Text(name);
            label.Margin = new Thickness(9, 0, 0, 0);
            var row = new Border
            {
                Height = 29, Padding = new Thickness(9, 0), CornerRadius = new CornerRadius(6),
                Child = new DockPanel { Children = { new Image { Source = FolderArt.Get(36, Places.SpecialGlyph(path)), Width = 18, Height = 18 }.Dock(Dock.Left), label } },
            }.Class("suggestion");
            row.PointerPressed += (_, e) => { e.Handled = true; EndEdit(); NavigateRequested?.Invoke(path); };
            _choices.Children.Add(row);
        }
        _chosen = _found.Count;
        _suggestions.IsOpen = true;
    }

    private void Choose(int index)
    {
        _chosen = index;
        for (var i = 0; i < _choices.Children.Count; i++) _choices.Children[i].Classes.Set("active", i == index);
        if (index < _found.Count) Fill(_found[index].Path, false);
    }

    /// <summary>候補を入力欄に写す。</summary>
    /// <param name="descend">続けて、その中の候補を出す。</param>
    private void Fill(string path, bool descend)
    {
        _filled = descend ? null : path;
        _input.Text = path;
        _input.CaretIndex = path.Length;
    }

    private void CloseSuggestions()
    {
        _suggesting++;
        _suggestions.IsOpen = false;
    }

    public void BeginEdit()
    {
        _filled = _location == Places.HomePage ? "" : _location;
        _input.Text = _location == Places.HomePage ? "" : _location;
        _crumbs.IsVisible = false;
        _input.IsVisible = true;
        _input.Focus();
        _input.SelectAll();
    }

    private void EndEdit(bool refocus = true)
    {
        if (!_input.IsVisible) return;
        CloseSuggestions();
        _input.IsVisible = false;
        _crumbs.IsVisible = true;
        if (refocus) EditEnded?.Invoke();
    }

    public void Show(string location)
    {
        _location = location;
        EndEdit(false);
        _crumbs.Children.Clear();
        // 自分のホームより下では、/ と ユーザ を省いて短く見せる。
        List<string> chain = [];
        for (var p = location; p is not null; p = Places.Parent(p))
        {
            chain.Insert(0, p);
            if (p == Places.Home) { chain.Insert(0, Places.HomePage); break; }
        }
        foreach (var place in chain)
        {
            var isRoot = place == Places.HomePage;
            Button crumb;
            if (isRoot) crumb = Ui.IconButton(Glyphs.Home, "ホーム", () => NavigateRequested?.Invoke(place), 16).Class("crumb");
            else
            {
                crumb = new Button { Content = Ui.Text(Places.Name(place)), Focusable = false }.Class("crumb");
                crumb.Click += (_, _) => NavigateRequested?.Invoke(place);
                RegisterDropTarget?.Invoke(crumb, place);
            }
            var arrow = new Button { Content = new Glyph(Glyphs.ChevronRight, 13), Focusable = false }.Class("chevron");
            Avalonia.Automation.AutomationProperties.SetName(arrow, Places.Name(place) + "の中のフォルダ");
            arrow.Click += (_, _) => _ = ShowChildren(arrow, place);
            _crumbs.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { crumb, arrow } });
        }
        _crumbs.Hidden = hidden => Ui.Menu(chain.Skip(1).Take(hidden).Select(p => (Control)Folder(Places.Name(p), p)));
    }

    private MenuItem Folder(string name, string path)
    {
        var item = Ui.Item(name, () => NavigateRequested?.Invoke(path));
        item.Icon = new Image { Source = FolderArt.Get(36, Places.SpecialGlyph(path)), Width = 18, Height = 18 };
        return item;
    }

    /// <summary>矢印から、その場所の中のフォルダへ直接移れるようにする。</summary>
    private async Task ShowChildren(Button arrow, string place)
    {
        IEnumerable<(string Name, string Path)> folders;
        if (place == Places.HomePage)
            folders = new[] { Places.Home, "/Applications" }.Concat(Settings.Data.Pins!).Concat(Drives.List.Select(v => v.Path)).Distinct().Select(p => (Places.Name(p), p));
        else
            folders = (await Subfolders.Of(place)).Take(300);
        var items = folders.Select(f => (Control)Folder(f.Name, f.Path)).ToList();
        if (items.Count == 0) items.Add(Ui.Item("フォルダはありません", enabled: false));
        Ui.Menu(items).ShowAt(arrow);
    }

    /// <summary>入りきらないときは先頭側から「…」にまとめる。今の場所は必ず見せる。</summary>
    private sealed class CrumbPanel : Panel
    {
        private readonly Button _more = Ui.IconButton(Glyphs.More, "上のフォルダ", () => { }, 16).Class("crumb");
        private int _hiddenCount;
        public Func<int, MenuFlyout>? Hidden { get; set; }

        public CrumbPanel()
        {
            HorizontalAlignment = HorizontalAlignment.Left;
            VerticalAlignment = VerticalAlignment.Center;
            LogicalChildren.Add(_more);
            VisualChildren.Add(_more);
            _more.Click += (_, _) => Hidden?.Invoke(_hiddenCount).ShowAt(_more);
        }

        protected override Size MeasureOverride(Size available)
        {
            _more.Measure(Size.Infinity);
            foreach (var c in Children) c.Measure(Size.Infinity);
            var limit = double.IsInfinity(available.Width) ? double.MaxValue : available.Width - 12;
            var total = Children.Sum(c => c.DesiredSize.Width);
            _hiddenCount = 0;
            // 先頭（ホーム）は残し、その次から隠す。
            while (total > limit && _hiddenCount < Children.Count - 2)
            {
                if (_hiddenCount == 0) total += _more.DesiredSize.Width;
                total -= Children[++_hiddenCount].DesiredSize.Width;
            }
            return new Size(Math.Min(total, limit), 28);
        }

        protected override Size ArrangeOverride(Size final)
        {
            double x = 2;
            for (var i = 0; i < Children.Count; i++)
            {
                var hidden = i >= 1 && i <= _hiddenCount;
                if (i == 1 && _hiddenCount > 0) { _more.Arrange(new Rect(x, 0, _more.DesiredSize.Width, 28)); x += _more.DesiredSize.Width; }
                Children[i].Arrange(hidden ? new Rect(-9999, 0, 0, 0) : new Rect(x, 0, Children[i].DesiredSize.Width, 28));
                if (!hidden) x += Children[i].DesiredSize.Width;
            }
            if (_hiddenCount == 0) _more.Arrange(new Rect(-9999, 0, 0, 0));
            return final;
        }
    }
}
