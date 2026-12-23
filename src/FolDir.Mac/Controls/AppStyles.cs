using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;

namespace ExploreMac.App.Controls;

/// <summary>共通の見た目。ボタンは役割ごとのクラスで分ける。</summary>
internal static class AppStyles
{
    private static DynamicResourceExtension Key(string name) => new(name);
    private static Setter Set(AvaloniaProperty property, object? value) => new(property, value);
    private static Style Style(Func<Selector?, Selector> selector, params Setter[] setters)
    {
        var style = new Style(selector);
        foreach (var s in setters) style.Setters.Add(s);
        return style;
    }

    public static Styles Create()
    {
        // Fluent テーマは状態ごとの色を ContentPresenter に付けるため、上書きも同じ場所に行う。
        static Selector Face(Selector s) => s.Template().OfType<ContentPresenter>().Name("PART_ContentPresenter");
        var clear = Brushes.Transparent;
        var styles = new Styles
        {
            Style(x => x.OfType<Window>(), Set(TemplatedControl.ForegroundProperty, Key("Text")), Set(TemplatedControl.FontSizeProperty, 13.0)),

            Style(x => x.OfType<Button>().Class("tool"), Set(TemplatedControl.BackgroundProperty, clear), Set(TemplatedControl.BorderThicknessProperty, new Thickness(0)),
                Set(TemplatedControl.PaddingProperty, new Thickness(8, 0)), Set(Layoutable.HeightProperty, 32.0), Set(Layoutable.MinWidthProperty, 32.0),
                Set(ContentControl.VerticalContentAlignmentProperty, VerticalAlignment.Center), Set(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Center),
                Set(TemplatedControl.CornerRadiusProperty, new CornerRadius(6)), Set(TemplatedControl.ForegroundProperty, Key("Text"))),
            Style(x => Face(x.OfType<Button>().Class("tool").Class(":pointerover")), Set(ContentPresenter.BackgroundProperty, Key("Hover")), Set(ContentPresenter.ForegroundProperty, Key("Text"))),
            Style(x => Face(x.OfType<Button>().Class("tool").Class(":pressed")), Set(ContentPresenter.BackgroundProperty, Key("Pressed")), Set(ContentPresenter.ForegroundProperty, Key("Text"))),
            Style(x => Face(x.OfType<Button>().Class("tool").Class(":disabled")), Set(ContentPresenter.BackgroundProperty, clear), Set(ContentPresenter.ForegroundProperty, Key("Text")), Set(Visual.OpacityProperty, .32)),
            Style(x => Face(x.OfType<Button>().Class("tool").Class("on")), Set(ContentPresenter.BackgroundProperty, Key("Pressed"))),
            Style(x => x.OfType<Button>().Class("small"), Set(Layoutable.HeightProperty, 24.0), Set(Layoutable.MinWidthProperty, 24.0), Set(TemplatedControl.PaddingProperty, new Thickness(4, 0)), Set(TemplatedControl.CornerRadiusProperty, new CornerRadius(5))),

            // パンくず
            Style(x => x.OfType<Button>().Class("crumb"), Set(TemplatedControl.BackgroundProperty, clear), Set(TemplatedControl.BorderThicknessProperty, new Thickness(0)), Set(Layoutable.HeightProperty, 26.0),
                Set(Layoutable.MinWidthProperty, 0.0), Set(TemplatedControl.PaddingProperty, new Thickness(7, 0)), Set(TemplatedControl.CornerRadiusProperty, new CornerRadius(5)), Set(ContentControl.VerticalContentAlignmentProperty, VerticalAlignment.Center)),
            Style(x => Face(x.OfType<Button>().Class("crumb").Class(":pointerover")), Set(ContentPresenter.BackgroundProperty, Key("Hover"))),
            Style(x => Face(x.OfType<Button>().Class("crumb").Class("drop")), Set(ContentPresenter.BackgroundProperty, Key("Select"))),
            Style(x => x.OfType<Button>().Class("chevron"), Set(TemplatedControl.BackgroundProperty, clear), Set(TemplatedControl.BorderThicknessProperty, new Thickness(0)), Set(Layoutable.HeightProperty, 26.0), Set(Layoutable.WidthProperty, 18.0),
                Set(TemplatedControl.PaddingProperty, new Thickness(0)), Set(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Center), Set(ContentControl.VerticalContentAlignmentProperty, VerticalAlignment.Center),
                Set(TemplatedControl.CornerRadiusProperty, new CornerRadius(5)), Set(TemplatedControl.ForegroundProperty, Key("TextSub"))),
            Style(x => Face(x.OfType<Button>().Class("chevron").Class(":pointerover")), Set(ContentPresenter.BackgroundProperty, Key("Hover"))),

            Style(x => x.OfType<Button>().Class("branch"), Set(TemplatedControl.BackgroundProperty, Key("Hover")), Set(TemplatedControl.BorderThicknessProperty, new Thickness(0)), Set(Layoutable.HeightProperty, 24.0), Set(Layoutable.MarginProperty, new Thickness(6, 0, 4, 0)),
                Set(TemplatedControl.PaddingProperty, new Thickness(7, 0, 9, 0)), Set(TemplatedControl.CornerRadiusProperty, new CornerRadius(5)), Set(TemplatedControl.ForegroundProperty, Key("Text")), Set(ContentControl.VerticalContentAlignmentProperty, VerticalAlignment.Center)),
            Style(x => Face(x.OfType<Button>().Class("branch").Class(":pointerover")), Set(ContentPresenter.BackgroundProperty, Key("Pressed"))),

            // 確認画面などのボタン
            Style(x => x.OfType<Button>().Class("plain"), Set(TemplatedControl.BackgroundProperty, Key("Hover")), Set(TemplatedControl.PaddingProperty, new Thickness(14, 6)), Set(TemplatedControl.CornerRadiusProperty, new CornerRadius(6)), Set(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Center)),
            Style(x => Face(x.OfType<Button>().Class("plain").Class(":pointerover")), Set(ContentPresenter.BackgroundProperty, Key("Pressed"))),
            Style(x => x.OfType<Button>().Class("primary"), Set(TemplatedControl.BackgroundProperty, Key("Accent")), Set(TemplatedControl.ForegroundProperty, Brushes.White), Set(TemplatedControl.PaddingProperty, new Thickness(14, 6)), Set(TemplatedControl.CornerRadiusProperty, new CornerRadius(6)), Set(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Center)),
            Style(x => Face(x.OfType<Button>().Class("primary").Class(":pointerover")), Set(ContentPresenter.BackgroundProperty, Key("Accent")), Set(ContentPresenter.ForegroundProperty, Brushes.White), Set(Visual.OpacityProperty, .88)),

            Style(x => x.OfType<Button>().Class("primary").Class("danger"), Set(TemplatedControl.BackgroundProperty, Key("Danger"))),
            Style(x => Face(x.OfType<Button>().Class("primary").Class("danger").Class(":pointerover")), Set(ContentPresenter.BackgroundProperty, Key("Danger"))),

            // 入力欄
            Style(x => x.Is<Border>().Class("field"), Set(Border.BackgroundProperty, Key("Field")), Set(Border.BorderBrushProperty, Key("Line")), Set(Border.BorderThicknessProperty, new Thickness(1)), Set(Border.CornerRadiusProperty, new CornerRadius(7))),
            Style(x => x.Is<Border>().Class("field").Class(":focus-within"), Set(Border.BorderBrushProperty, Key("Accent"))),
            Style(x => x.OfType<TextBox>().Class("bare"), Set(TemplatedControl.BackgroundProperty, clear), Set(TemplatedControl.BorderThicknessProperty, new Thickness(0)), Set(Layoutable.MinHeightProperty, 0.0), Set(TemplatedControl.PaddingProperty, new Thickness(9, 0)), Set(TextBox.VerticalContentAlignmentProperty, VerticalAlignment.Center)),
            Style(x => x.OfType<TextBox>().Class("bare").Template().OfType<Border>().Name("PART_BorderElement"), Set(Border.BackgroundProperty, clear), Set(Border.BorderThicknessProperty, new Thickness(0))),
            Style(x => x.OfType<TextBox>().Class("bare").Class(":focus").Template().OfType<Border>().Name("PART_BorderElement"), Set(Border.BackgroundProperty, clear), Set(Border.BorderThicknessProperty, new Thickness(0))),
            Style(x => x.OfType<TextBox>().Class("bare").Class(":pointerover").Template().OfType<Border>().Name("PART_BorderElement"), Set(Border.BackgroundProperty, clear)),
            Style(x => x.OfType<TextBox>().Class("rename").Template().OfType<Border>().Name("PART_BorderElement"), Set(Border.BackgroundProperty, Key("Field")), Set(Border.BorderBrushProperty, Key("Accent")), Set(Border.BorderThicknessProperty, new Thickness(1)), Set(Border.CornerRadiusProperty, new CornerRadius(5))),
            Style(x => x.OfType<TextBox>().Class("rename").Class(":focus").Template().OfType<Border>().Name("PART_BorderElement"), Set(Border.BackgroundProperty, Key("Field")), Set(Border.BorderBrushProperty, Key("Accent")), Set(Border.BorderThicknessProperty, new Thickness(1.5))),

            // タブ
            Style(x => x.OfType<Border>().Class("tab"), Set(Border.BackgroundProperty, clear)),
            Style(x => x.OfType<Border>().Class("tab").Class(":pointerover"), Set(Border.BackgroundProperty, Key("Hover"))),
            Style(x => x.OfType<Border>().Class("tab").Class("active"), Set(Border.BackgroundProperty, Key("Bar"))),

            // サイドバーとホーム
            Style(x => x.OfType<Border>().Class("side"), Set(Border.BackgroundProperty, clear)),
            Style(x => x.OfType<Border>().Class("side").Class(":pointerover"), Set(Border.BackgroundProperty, Key("Hover"))),
            Style(x => x.OfType<Border>().Class("side").Class("active"), Set(Border.BackgroundProperty, Key("Pressed"))),
            Style(x => x.OfType<Border>().Class("side").Class("drop"), Set(Border.BackgroundProperty, Key("Select"))),
            Style(x => x.OfType<Border>().Class("suggestion"), Set(Border.BackgroundProperty, clear)),
            Style(x => x.OfType<Border>().Class("suggestion").Class(":pointerover"), Set(Border.BackgroundProperty, Key("Hover"))),
            Style(x => x.OfType<Border>().Class("suggestion").Class("active"), Set(Border.BackgroundProperty, Key("Pressed"))),
            Style(x => x.OfType<Border>().Class("marker"), Set(Visual.IsVisibleProperty, false), Set(Border.BackgroundProperty, Key("Accent"))),
            Style(x => x.OfType<Border>().Class("side").Class("active").Descendant().OfType<Border>().Class("marker"), Set(Visual.IsVisibleProperty, true)),
            Style(x => x.Is<Control>().Class("sideicon"), Set(TextBlock.ForegroundProperty, Key("TextSub"))),
            Style(x => x.OfType<Border>().Class("tile"), Set(Border.BackgroundProperty, clear)),
            Style(x => x.OfType<Border>().Class("tile").Class(":pointerover"), Set(Border.BackgroundProperty, Key("Hover"))),
            Style(x => x.OfType<Border>().Class("tile").Class(":focus"), Set(Border.BackgroundProperty, Key("Select"))),
            Style(x => x.OfType<Border>().Class("tile").Class("drop"), Set(Border.BackgroundProperty, Key("Select"))),

            Style(x => x.OfType<ToolTip>(), Set(TemplatedControl.FontSizeProperty, 12.0)),
        };
        styles.AddRange(Menus.Styles());
        return styles;
    }
}
