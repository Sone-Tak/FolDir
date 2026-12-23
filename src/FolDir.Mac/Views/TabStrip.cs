using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using ExploreMac.App.Controls;
using ExploreMac.App.Models;
using ExploreMac.App.Services;

namespace ExploreMac.App.Views;

/// <summary>タイトルバーを兼ねるタブの列。</summary>
internal sealed class TabStrip : DockPanel
{
    public const double BarHeight = 42;
    private readonly StackPanel _tabs = new() { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Bottom };
    private readonly Border _lights = new() { Width = 82 };

    public event Action<BrowserTab>? Selected;
    public event Action<BrowserTab>? CloseRequested;
    public event Action? NewRequested;
    /// <summary>ドラッグで並べ替える。番号は移動した後の位置。</summary>
    public event Action<BrowserTab, int>? MoveRequested;

    public TabStrip()
    {
        Height = BarHeight;
        this.Res(BackgroundProperty, "Chrome");
        Children.Add(_lights.Dock(Dock.Left));
        var add = Ui.IconButton(Glyphs.Plus, "新しいタブ（⌘T）", () => NewRequested?.Invoke(), 16);
        add.Margin = new Thickness(4, 6, 0, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
        row.Children.Add(_tabs);
        row.Children.Add(add);
        Children.Add(row);
        PointerPressed += (_, e) =>
        {
            if (e.Handled || TopLevel.GetTopLevel(this) is not Window window || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2) window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            else window.BeginMoveDrag(e);
        };
        // タブは更新のたびに作り直すので、ドラッグは作り直されない列のほうで受ける。
        PointerMoved += (_, e) =>
        {
            if (_dragged is null) return;
            var x = e.GetPosition(_tabs).X;
            if (!_moving && Math.Abs(x - _pressedAt) < 8) return;
            _moving = true;
            var index = Math.Clamp((int)(x / (_width + _tabs.Spacing)), 0, _shown.Count - 1);
            if (index != _shown.FindIndex(t => t.Item1 == _dragged)) MoveRequested?.Invoke(_dragged, index);
        };
        PointerReleased += (_, _) => EndDrag();
        PointerCaptureLost += (_, _) => EndDrag();
    }

    private BrowserTab? _dragged;
    private double _pressedAt;
    private bool _moving;

    private void EndDrag() { _dragged = null; _moving = false; }

    public void SetFullScreen(bool full) => _lights.Width = full ? 10 : 82;

    private List<(BrowserTab, string, string, string, bool)> _shown = [];
    private double _width;

    public void Update(IReadOnlyList<BrowserTab> tabs, BrowserTab active)
    {
        var width = Math.Clamp((Bounds.Width - 140) / Math.Max(1, tabs.Count) - 2, 72, 220);
        // 一覧の更新のたびに呼ばれるので、見た目が変わらないときは作り直さない。
        var shown = tabs.Select(t => (t, t.Location, t.Title, t.Query, t == active)).ToList();
        if (width == _width && shown.SequenceEqual(_shown)) return;
        _width = width;
        _shown = shown;
        _tabs.Children.Clear();
        foreach (var tab in tabs) _tabs.Children.Add(Make(tab, tab == active, width, tabs.Count > 1));
    }

    private Border Make(BrowserTab tab, bool active, double width, bool closable)
    {
        var close = Ui.IconButton(Glyphs.Close, "タブを閉じる（⌘W）", () => CloseRequested?.Invoke(tab), 13).Class("small");
        close.IsVisible = closable;
        var icon = new Image { Width = 16, Height = 16, Source = tab.IsHome ? null : FolderArt.Get(32, null) };
        Control lead = tab.IsHome ? new Glyph(Glyphs.Home, 16) : icon;
        var title = Ui.Text(tab.Query.Length > 0 ? $"「{tab.Query}」の検索結果" : tab.Title, 12.5, active ? "Text" : "TextSub");
        title.Margin = new Thickness(8, 0, 4, 0);
        var border = new Border
        {
            Width = width, Height = 34, Padding = new Thickness(11, 0, 5, 0), CornerRadius = new CornerRadius(8, 8, 0, 0),
            Child = new DockPanel { Children = { lead.Dock(Dock.Left), close.Dock(Dock.Right), title } },
        }.Class("tab");
        if (active) border.Classes.Add("active");
        Avalonia.Automation.AutomationProperties.SetName(border, tab.Title);
        ToolTip.SetTip(border, tab.IsHome ? tab.Title : tab.Location);
        ToolTip.SetShowDelay(border, 900);
        border.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            if (e.GetCurrentPoint(border).Properties.IsMiddleButtonPressed) { if (closable) CloseRequested?.Invoke(tab); }
            else if (e.GetCurrentPoint(border).Properties.IsLeftButtonPressed)
            {
                var x = e.GetPosition(_tabs).X;
                Selected?.Invoke(tab);
                e.Pointer.Capture(this);
                (_dragged, _pressedAt, _moving) = (tab, x, false);
            }
        };
        return border;
    }
}
