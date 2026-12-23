using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using ExploreMac.App.Services;

namespace ExploreMac.App.Controls;

/// <summary>メニューの見た目と、メニューにだけ使う部品。</summary>
internal static class Menus
{
    public static IEnumerable<Style> Styles()
    {
        static Style Make(Func<Selector?, Selector> selector, params Setter[] setters)
        {
            var style = new Style(selector);
            foreach (var s in setters) style.Setters.Add(s);
            return style;
        }
        static Setter Set(AvaloniaProperty property, object? value) => new(property, value);
        static Selector Row(Selector s) => s.Template().OfType<Border>().Name("MenuRow");

        yield return Make(x => x.OfType<MenuFlyoutPresenter>(), Set(TemplatedControl.TemplateProperty, new FuncControlTemplate<MenuFlyoutPresenter>((p, scope) =>
            Frame(new ItemsPresenter { Name = "PART_ItemsPresenter", [!ItemsPresenter.ItemsPanelProperty] = p[!ItemsControl.ItemsPanelProperty] }.RegisterInNameScope(scope)))));
        yield return Make(x => x.OfType<MenuItem>(), Set(TemplatedControl.TemplateProperty, new FuncControlTemplate<MenuItem>(ItemTemplate)),
            Set(TemplatedControl.FontSizeProperty, 13.0), Set(Control.FocusAdornerProperty, null));
        yield return Make(x => x.OfType<MenuItem>().Class("strip"), Set(TemplatedControl.TemplateProperty, new FuncControlTemplate<MenuItem>((item, _) =>
            new ContentPresenter { [!ContentPresenter.ContentProperty] = item[!MenuItem.HeaderProperty] })));
        // 部品に直接色を付けると下の :selected が効かないため、スタイルで付ける。透明でも塗らないと余白で反応しない。
        yield return Make(x => Row(x.OfType<MenuItem>()), Set(Border.BackgroundProperty, Brushes.Transparent));
        yield return Make(x => Row(x.OfType<MenuItem>().Class(":selected")), Set(Border.BackgroundProperty, new DynamicResourceExtension("Pressed")));
        yield return Make(x => Row(x.OfType<MenuItem>().Class(":disabled")), Set(Visual.OpacityProperty, .38), Set(Border.BackgroundProperty, Brushes.Transparent));
        yield return Make(x => x.OfType<MenuFlyoutPresenter>().Descendant().OfType<Separator>(), Set(Layoutable.HeightProperty, 1.0), Set(Layoutable.MarginProperty, new Thickness(8, 5)),
            Set(TemplatedControl.BackgroundProperty, new DynamicResourceExtension("Line")));
        yield return Make(x => x.OfType<Button>().Class("quick"), Set(Layoutable.HeightProperty, 50.0), Set(Layoutable.WidthProperty, 58.0), Set(TemplatedControl.PaddingProperty, new Thickness(0)));
    }

    /// <summary>影は macOS がウィンドウの形に合わせて付ける。</summary>
    private static Border Frame(Control items) => new Border
    {
        BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(5), MinWidth = 180, MaxHeight = 760, ClipToBounds = true,
        Child = new ScrollViewer { Content = items, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled },
    }.Res(Border.BackgroundProperty, "Raised").Res(Border.BorderBrushProperty, "MenuEdge");

    private static Control ItemTemplate(MenuItem item, INameScope scope)
    {
        var icon = new ContentPresenter { Width = 18, Height = 18, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, [!ContentPresenter.ContentProperty] = item[!MenuItem.IconProperty] };
        var header = new ContentPresenter { VerticalAlignment = VerticalAlignment.Center, [!ContentPresenter.ContentProperty] = item[!MenuItem.HeaderProperty] }.Res(ContentPresenter.ForegroundProperty, "Text");
        var keys = new TextBlock { FontSize = 12, Margin = new Thickness(28, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, [!TextBlock.TextProperty] = item.GetObservable(MenuItem.InputGestureProperty, Keys).ToBinding() }.Res(TextBlock.ForegroundProperty, "TextSub");
        var arrow = new Glyph(Glyphs.ChevronRight, 14) { Margin = new Thickness(20, 0, -4, 0), [!Visual.IsVisibleProperty] = item.GetObservable(ItemsControl.ItemCountProperty, n => n > 0).ToBinding() }.Res(TextBlock.ForegroundProperty, "TextSub");
        var popup = new Popup
        {
            Name = "PART_Popup", Placement = PlacementMode.RightEdgeAlignedTop, HorizontalOffset = 8, VerticalOffset = -6, WindowManagerAddShadowHint = true, IsLightDismissEnabled = false,
            Child = Frame(new ItemsPresenter { Name = "PART_ItemsPresenter", [!ItemsPresenter.ItemsPanelProperty] = item[!ItemsControl.ItemsPanelProperty] }.RegisterInNameScope(scope)),
            [!!Popup.IsOpenProperty] = item[!!MenuItem.IsSubMenuOpenProperty],
        }.RegisterInNameScope(scope);
        return new Border
        {
            Name = "MenuRow", Height = 29, Padding = new Thickness(9, 0), CornerRadius = new CornerRadius(6),
            Child = new Panel { Children = { new DockPanel { Children = { icon.Dock(Dock.Left), arrow.Dock(Dock.Right), keys.Dock(Dock.Right), header } }, popup } },
        }.RegisterInNameScope(scope);
    }

    /// <summary>Mac のメニューと同じ書き方（⇧⌘N など）にする。</summary>
    public static string Keys(KeyGesture? gesture)
    {
        if (gesture is null) return "";
        var m = gesture.KeyModifiers;
        var text = (m.HasFlag(KeyModifiers.Control) ? "⌃" : "") + (m.HasFlag(KeyModifiers.Alt) ? "⌥" : "") + (m.HasFlag(KeyModifiers.Shift) ? "⇧" : "") + (m.HasFlag(KeyModifiers.Meta) ? "⌘" : "");
        return text + gesture.Key switch { Key.Enter => "↩", Key.Back => "⌫", Key.Delete => "⌦", Key.Space => "スペース", Key.OemPeriod => ".", var k => k.ToString() };
    }

    /// <summary>よく使う操作を、メニューの一番上に横へ並べる。</summary>
    public static MenuItem Strip(params (string Glyph, string Label, string Tip, Action Run, bool Enabled)[] actions)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 1 };
        var strip = new MenuItem { Header = row, Focusable = false, StaysOpenOnClick = true }.Class("strip");
        foreach (var (glyph, label, tip, run, enabled) in actions)
        {
            var button = Ui.IconButton(glyph, tip, () =>
            {
                (strip.Parent as MenuFlyoutPresenter)?.Close();
                // メニューが閉じて一覧にフォーカスが戻ってから行う。
                Avalonia.Threading.Dispatcher.UIThread.Post(run, Avalonia.Threading.DispatcherPriority.Input);
            }).Class("quick");
            button.IsEnabled = enabled;
            button.Content = new StackPanel { Spacing = 5, Children = { new Glyph(glyph, 19), new TextBlock { Text = label, FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Center } } };
            row.Children.Add(button);
        }
        return strip;
    }

    public static MenuItem Sub(string header, string glyph, IEnumerable<Control> items)
    {
        var item = Ui.Item(header, glyph: glyph);
        foreach (var child in items) item.Items.Add(child);
        return item;
    }

    /// <summary>アプリ自身のアイコンを付けた項目。</summary>
    public static MenuItem ForApp(string header, string appPath, Action click)
    {
        var item = Ui.Item(header, click);
        item.Icon = new AppIcon(appPath);
        return item;
    }

    private sealed class AppIcon : Image
    {
        private readonly string _path;

        public AppIcon(string path)
        {
            _path = path;
            Width = Height = 18;
            RenderOptions.SetBitmapInterpolationMode(this, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
            AttachedToVisualTree += (_, _) => { ImageStore.Changed += Load; Load(); };
            DetachedFromVisualTree += (_, _) => ImageStore.Changed -= Load;
        }

        private void Load() => Source = ImageStore.IconForPath(_path, 36);
    }
}
