using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;

namespace ExploreMac.App.Controls;

/// <summary>配色の唯一の定義。スタイルからは同名のリソースとして、独自描画からは直接参照する。</summary>
internal sealed class Palette
{
    public static Palette Light { get; private set; } = Create(false, Color.Parse("#0A6ED1"));
    public static Palette Dark { get; private set; } = Create(true, Color.Parse("#4AA3F0"));

    public required IBrush Chrome { get; init; }
    public required IBrush Bar { get; init; }
    public required IBrush Surface { get; init; }
    public required IBrush Raised { get; init; }
    public required IBrush Field { get; init; }
    public required IBrush Line { get; init; }
    public required IBrush Text { get; init; }
    public required IBrush TextSub { get; init; }
    public required IBrush Hover { get; init; }
    public required IBrush Pressed { get; init; }
    public required IBrush Accent { get; init; }
    public required IBrush Select { get; init; }
    public required IBrush SelectHover { get; init; }
    public required IBrush SelectInactive { get; init; }
    public required IBrush Track { get; init; }
    public required IBrush Danger { get; init; }
    public required IBrush MenuEdge { get; init; }

    public static Palette Of(Control control) => control.ActualThemeVariant == ThemeVariant.Dark ? Dark : Light;

    public static void SetAccent(Color accent)
    {
        Light = Create(false, accent);
        Dark = Create(true, accent);
    }

    private static Palette Create(bool dark, Color accent)
    {
        static IBrush B(string hex) => new ImmutableSolidColorBrush(Color.Parse(hex));
        IBrush A(double opacity) => new ImmutableSolidColorBrush(accent, opacity);
        return dark
            ? new Palette
            {
                Chrome = B("#191C20"), Bar = B("#24282D"), Surface = B("#1D2024"), Raised = B("#2B3036"),
                Field = B("#1A1D21"), Line = B("#343A41"), Text = B("#E7EAED"), TextSub = B("#9BA5AF"),
                Hover = B("#12FFFFFF"), Pressed = B("#1FFFFFFF"), Accent = A(1), Select = A(.34),
                SelectHover = A(.42), SelectInactive = B("#1CFFFFFF"), Track = B("#3A4148"), Danger = B("#FF6B61"),
                MenuEdge = B("#454C54"),
            }
            : new Palette
            {
                Chrome = B("#DFE4EA"), Bar = B("#F5F7F9"), Surface = B("#FFFFFF"), Raised = B("#FFFFFF"),
                Field = B("#FFFFFF"), Line = B("#D8DEE4"), Text = B("#1B2025"), TextSub = B("#5C6771"),
                Hover = B("#0D1B2025"), Pressed = B("#1A1B2025"), Accent = A(1), Select = A(.18),
                SelectHover = A(.25), SelectInactive = B("#141B2025"), Track = B("#E1E6EB"), Danger = B("#C6281C"),
                MenuEdge = B("#D3D9DF"),
            };
    }

    public ResourceDictionary ToResources() => new()
    {
        ["Chrome"] = Chrome, ["Bar"] = Bar, ["Surface"] = Surface, ["Raised"] = Raised, ["Field"] = Field,
        ["Line"] = Line, ["Text"] = Text, ["TextSub"] = TextSub, ["Hover"] = Hover, ["Pressed"] = Pressed,
        ["Accent"] = Accent, ["Select"] = Select, ["SelectHover"] = SelectHover, ["Track"] = Track, ["Danger"] = Danger, ["MenuEdge"] = MenuEdge,
    };
}
