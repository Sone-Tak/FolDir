using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;

namespace ExploreMac.App.Controls;

/// <summary>コードで画面を組むための短い書き方。</summary>
internal static class Ui
{
    /// <summary>テーマに追従するリソースを割り当てる。</summary>
    public static T Res<T>(this T control, AvaloniaProperty property, string key) where T : Control
    {
        control.Bind(property, control.GetResourceObservable(key));
        return control;
    }

    public static T Dock<T>(this T control, Dock dock) where T : Control
    {
        DockPanel.SetDock(control, dock);
        return control;
    }

    public static T Class<T>(this T control, params string[] classes) where T : Control
    {
        control.Classes.AddRange(classes);
        return control;
    }

    public static TextBlock Text(string text, double size = 13, string brush = "Text", FontWeight weight = FontWeight.Normal) =>
        new TextBlock
        {
            Text = text, FontSize = size, FontWeight = weight, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        }.Res(TextBlock.ForegroundProperty, brush);

    /// <summary>アイコンだけのボタン。説明はツールチップと読み上げの両方に使う。</summary>
    public static Button IconButton(string glyph, string tip, Action click, double size = 18)
    {
        var button = new Button { Content = new Glyph(glyph, size), Focusable = false }.Class("tool");
        ToolTip.SetTip(button, tip);
        Avalonia.Automation.AutomationProperties.SetName(button, tip.Split('（')[0]);
        button.Click += (_, _) => click();
        return button;
    }

    public static Button LabelButton(string glyph, string label, bool dropDown = false)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
        row.Children.Add(new Glyph(glyph));
        row.Children.Add(new TextBlock { Text = label, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
        if (dropDown) row.Children.Add(new Glyph(Glyphs.ChevronDown, 13));
        return new Button { Content = row, Focusable = false }.Class("tool");
    }

    public static Control Separator() =>
        new Border { Width = 1, Height = 18, Margin = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center }
            .Res(Border.BackgroundProperty, "Line");

    public static MenuItem Item(string header, Action? click = null, string? gesture = null, string? glyph = null, bool enabled = true)
    {
        var item = new MenuItem { Header = header, IsEnabled = enabled };
        if (glyph is not null) item.Icon = new Glyph(glyph, 16);
        // InputGesture は macOS では記号に変わるため、表示用にそのまま渡せる。
        if (gesture is not null) item.InputGesture = Avalonia.Input.KeyGesture.Parse(gesture);
        if (click is not null) item.Click += (_, _) => click();
        return item;
    }

    public static MenuItem Check(string header, bool isChecked, Action click)
    {
        var item = Item(header, click);
        if (isChecked) item.Icon = new Glyph(Glyphs.Check, 15);
        return item;
    }

    public static MenuFlyout Menu(IEnumerable<Control> items, PlacementMode placement = PlacementMode.BottomEdgeAlignedLeft)
    {
        var flyout = new MenuFlyout { Placement = placement };
        foreach (var item in items) flyout.Items.Add(item);
        // 開いた直後はどれも選ばず、↓ で最初の項目に移るようにする。
        flyout.Opened += (_, _) => { if (flyout.Items.OfType<MenuItem>().FirstOrDefault()?.Parent is Control menu) { menu.Focusable = true; menu.Focus(); } };
        return flyout;
    }
}
