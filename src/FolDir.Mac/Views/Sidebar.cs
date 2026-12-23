using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using ExploreMac.App.Controls;
using ExploreMac.App.Services;
using ExploreMac.Platform;

namespace ExploreMac.App.Views;

/// <summary>よく使う場所の一覧。フォルダは矢印で開き、中のフォルダをツリーでたどれる。</summary>
internal sealed class Sidebar : Border
{
    /// <summary>行ごとに部品を作るため、1 つのフォルダに出す数を抑える。</summary>
    private const int MaxChildren = 300;

    private readonly StackPanel _list = new() { Margin = new Thickness(8, 8, 8, 16), Spacing = 1 };
    private readonly List<(Border Row, string Path)> _rows = [];
    // 同じフォルダが複数の場所に出るため、開閉は「上の行をつないだ文字列」で区別する。
    private readonly Dictionary<string, string> _open = [];
    private readonly Dictionary<string, List<(string Name, string Path)>> _children = [];
    private readonly HashSet<string> _loading = [];
    private string _location = Places.HomePage;

    public event Action<string>? NavigateRequested;
    public event Action<string>? NewTabRequested;
    public event Action<string>? NewWindowRequested;
    public event Action<string>? EjectRequested;
    public Action<Control, string>? RegisterDropTarget { get; set; }

    public Sidebar()
    {
        this.Res(BackgroundProperty, "Bar");
        Child = new ScrollViewer { Content = _list, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        AttachedToVisualTree += (_, _) => { Settings.PinsChanged += Rebuild; Drives.Changed += Rebuild; Operations.Finished += Refresh; };
        DetachedFromVisualTree += (_, _) => { Settings.PinsChanged -= Rebuild; Drives.Changed -= Rebuild; Operations.Finished -= Refresh; };
    }

    public void Rebuild()
    {
        _list.Children.Clear();
        _rows.Clear();
        Add("", Places.HomePage, Glyphs.Home, expandable: false);
        Header("クイックアクセス");
        foreach (var pin in Settings.Data.Pins!.Where(Directory.Exists)) Add("pin", pin, Places.SpecialGlyph(pin), pinned: true);
        Header("場所");
        Add("place", Places.Home, Glyphs.User);
        Add("place", "/Applications", Glyphs.Apps);
        foreach (var volume in Drives.List) Add("place", volume.Path, Glyphs.Drive, volume.Name, volume.IsEjectable);
        Add("place", Places.TrashPath, Glyphs.Trash, expandable: false);
        Highlight();
    }

    public void SetLocation(string location) { _location = location; Highlight(); }

    /// <summary>開いているフォルダの中を読み直す。変わっていなければ何もしない。</summary>
    public void Refresh()
    {
        foreach (var path in _open.Values.Distinct().ToList()) Load(path);
    }

    internal void Toggle(string key, string path)
    {
        if (!_open.Remove(key))
        {
            _open[key] = path;
            Load(path);
        }
        Rebuild();
    }

    private async void Load(string path)
    {
        if (!_loading.Add(path)) return;
        var found = await Subfolders.Of(path);
        _loading.Remove(path);
        if (_children.TryGetValue(path, out var known) && known.SequenceEqual(found)) return;
        _children[path] = found;
        Rebuild();
    }

    private void Highlight()
    {
        // 同じ場所が 2 か所にあるときは、最初の行だけを示す。
        var found = false;
        foreach (var (row, path) in _rows)
        {
            row.Classes.Set("active", path == _location && !found);
            found |= path == _location;
        }
    }

    private void Header(string title)
    {
        var text = Ui.Text(title, 11.5, "TextSub", Avalonia.Media.FontWeight.SemiBold);
        text.Margin = new Thickness(10, 14, 0, 5);
        _list.Children.Add(text);
    }

    private void Add(string parent, string path, string? glyph, string? name = null, bool ejectable = false, bool pinned = false, bool expandable = true, int depth = 0)
    {
        var key = parent + "\n" + path;
        var isOpen = _open.ContainsKey(key);
        var children = _children.GetValueOrDefault(path);
        Control icon = glyph is null
            ? new Image { Width = 18, Height = 18, Source = FolderArt.Get(36) }
            : new Glyph(glyph).Class("sideicon");
        var label = Ui.Text(name ?? Places.Name(path));
        label.Margin = new Thickness(9, 0, 0, 0);
        var arrow = new Button { Content = new Glyph(isOpen ? Glyphs.ChevronDown : Glyphs.ChevronRight, 13), Focusable = false, Margin = new Thickness(0, 0, 2, 0) }.Class("chevron");
        // 開いてみて中にフォルダが無ければ、矢印を消す。先に調べると、書類などで macOS が許可を求めてしまう。
        if (!expandable || isOpen && children is { Count: 0 }) { arrow.Opacity = 0; arrow.IsHitTestVisible = false; }
        Avalonia.Automation.AutomationProperties.SetName(arrow, label.Text + (isOpen ? "を閉じる" : "を開く"));
        arrow.Click += (_, _) => Toggle(key, path);
        var content = new DockPanel { Children = { arrow.Dock(Dock.Left), icon.Dock(Dock.Left) } };
        if (ejectable) content.Children.Add(Ui.IconButton(Glyphs.Eject, "取り出す", () => EjectRequested?.Invoke(path), 14).Class("small").Dock(Dock.Right));
        content.Children.Add(label);
        var marker = new Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 0, 0, 0) }.Class("marker");
        content.Margin = new Thickness(3 + depth * 14, 0, 6, 0);
        var row = new Border { Height = depth == 0 ? 32 : 28, CornerRadius = new CornerRadius(6), Child = new Panel { Children = { marker, content } } }.Class("side");
        Avalonia.Automation.AutomationProperties.SetName(row, label.Text!);
        row.PointerPressed += (_, e) =>
        {
            var p = e.GetCurrentPoint(row).Properties;
            if (p.IsMiddleButtonPressed) NewTabRequested?.Invoke(path);
            else if (p.IsLeftButtonPressed && e.KeyModifiers.HasFlag(KeyModifiers.Meta)) NewTabRequested?.Invoke(path);
            else if (p.IsLeftButtonPressed && !e.KeyModifiers.HasFlag(KeyModifiers.Control)) NavigateRequested?.Invoke(path);
        };
        // 行が多いので、メニューは開くときに作る。
        row.ContextRequested += (_, e) =>
        {
            e.Handled = true;
            List<Control> menu =
            [
                Ui.Item("開く", () => NavigateRequested?.Invoke(path), glyph: Glyphs.Open),
                Ui.Item("新しいタブで開く", () => NewTabRequested?.Invoke(path), glyph: Glyphs.NewTab),
                Ui.Item("新しいウィンドウで開く", () => NewWindowRequested?.Invoke(path), glyph: Glyphs.Window),
            ];
            if (path != Places.HomePage && path != Places.TrashPath)
            {
                menu.Add(new Separator());
                menu.Add(Ui.Item(pinned || Settings.IsPinned(path) ? "クイックアクセスから外す" : "クイックアクセスに追加", () => Settings.TogglePin(path), glyph: Glyphs.Pin));
            }
            if (ejectable) { menu.Add(new Separator()); menu.Add(Ui.Item("取り出す", () => EjectRequested?.Invoke(path), glyph: Glyphs.Eject)); }
            Ui.Menu(menu, PlacementMode.Pointer).ShowAt(row, true);
        };
        if (path != Places.HomePage) RegisterDropTarget?.Invoke(row, path);
        _rows.Add((row, path));
        _list.Children.Add(row);
        if (!isOpen || children is null) return;
        foreach (var child in children.Take(MaxChildren)) Add(key, child.Path, Places.SpecialGlyph(child.Path), child.Name, depth: depth + 1);
        if (children.Count <= MaxChildren) return;
        var more = Ui.Text($"ほか {children.Count - MaxChildren:N0} 個", 12, "TextSub");
        more.Margin = new Thickness(24 + (depth + 1) * 14, 5);
        _list.Children.Add(more);
    }
}
