using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace ExploreMac.App.Controls;

/// <summary>24×24 の線画アイコン。色は周囲の文字色に従う。</summary>
internal sealed class Glyph : Control
{
    private readonly Geometry _geometry;
    private readonly double _size;

    static Glyph() => AffectsRender<Glyph>(TextElement.ForegroundProperty);

    public Glyph(string data, double size = 18)
    {
        _geometry = Geometry.Parse(data);
        _size = size;
        Width = Height = size;
        IsHitTestVisible = false;
    }

    public override void Render(DrawingContext context) => Draw(context, _geometry, TextElement.GetForeground(this) ?? Brushes.Gray, default, _size);

    /// <summary>コントロールを作らずに、独自描画の中で使う。</summary>
    public static void Draw(DrawingContext context, Geometry shape, IBrush brush, Point at, double size)
    {
        var pen = new Pen(brush, 1.5, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        using (context.PushTransform(Matrix.CreateScale(size / 24, size / 24) * Matrix.CreateTranslation(at.X, at.Y)))
            context.DrawGeometry(null, pen, shape);
    }
}

internal static class Glyphs
{
    public const string Back = "M19,12 H5 M11,6 L5,12 L11,18";
    public const string Forward = "M5,12 H19 M13,6 L19,12 L13,18";
    public const string Up = "M12,19 V5 M6,11 L12,5 L18,11";
    public const string Refresh = "M19,12 A7,7 0 1 1 16.6,6.7 M17,3 V7 H13";
    public const string Close = "M7,7 L17,17 M17,7 L7,17";
    public const string Plus = "M12,5 V19 M5,12 H19";
    public const string ChevronRight = "M10,7 L15,12 L10,17";
    public const string ChevronDown = "M7,10 L12,15 L17,10";
    // 点は小さな円で描く。長さがほぼ 0 の線は、実際の画面（GPU 描画）では消える。
    public const string More = "M6,11.6 A0.4,0.4 0 1 1 5.99,11.6 M12,11.6 A0.4,0.4 0 1 1 11.99,11.6 M18,11.6 A0.4,0.4 0 1 1 17.99,11.6";
    public const string Search = "M11,4.5 A6.5,6.5 0 1 1 10.99,4.5 M15.8,15.8 L20,20";
    public const string NewItem = "M12,8 V16 M8,12 H16 M12,3.5 A8.5,8.5 0 1 1 11.99,3.5";
    public const string Cut = "M8.2,15.8 L17,4 M15.8,15.8 L7,4 M6.5,15 A2.5,2.5 0 1 1 6.49,15 M17.5,15 A2.5,2.5 0 1 1 17.49,15";
    public const string Copy = "M9,8 H18 A1.5,1.5 0 0 1 19.5,9.5 V19 A1.5,1.5 0 0 1 18,20.5 H9 A1.5,1.5 0 0 1 7.5,19 V9.5 A1.5,1.5 0 0 1 9,8 Z M15.5,8 V5 A1.5,1.5 0 0 0 14,3.5 H6 A1.5,1.5 0 0 0 4.5,5 V14.5 A1.5,1.5 0 0 0 6,16 H7.5";
    public const string Paste = "M9,5 H6.5 A1.5,1.5 0 0 0 5,6.5 V19 A1.5,1.5 0 0 0 6.5,20.5 H17.5 A1.5,1.5 0 0 0 19,19 V6.5 A1.5,1.5 0 0 0 17.5,5 H15 M9,3.5 H15 V7 H9 Z M9,12 H15 M9,16 H13";
    public const string Rename = "M11,6 H4.5 A1.5,1.5 0 0 0 3,7.5 V16.5 A1.5,1.5 0 0 0 4.5,18 H11 M19,18 H19.5 A1.5,1.5 0 0 0 21,16.5 V7.5 A1.5,1.5 0 0 0 19.5,6 H19 M15,3.5 V20.5 M13,3.5 H17 M13,20.5 H17 M6.5,12 H10.5";
    public const string Trash = "M4.5,6.5 H19.5 M9.5,6.5 V4 H14.5 V6.5 M6.5,6.5 L7.3,20 H16.7 L17.5,6.5 M10.3,10 V16.5 M13.7,10 V16.5";
    public const string Sort = "M8,5 V19 M4.5,8.5 L8,5 L11.5,8.5 M16,19 V5 M12.5,15.5 L16,19 L19.5,15.5";
    public const string Details = "M4,6 H20 M4,12 H20 M4,18 H20";
    public const string Tiles = "M4.5,4.5 H10 V10 H4.5 Z M14,4.5 H19.5 V10 H14 Z M4.5,14 H10 V19.5 H4.5 Z M14,14 H19.5 V19.5 H14 Z";
    public const string Pane = "M5,4.5 H19 A1.5,1.5 0 0 1 20.5,6 V18 A1.5,1.5 0 0 1 19,19.5 H5 A1.5,1.5 0 0 1 3.5,18 V6 A1.5,1.5 0 0 1 5,4.5 Z M14.5,4.5 V19.5";
    public const string Home = "M4,11 L12,4 L20,11 M6,9.5 V19.5 H10 V14 H14 V19.5 H18 V9.5";
    public const string Desktop = "M4.5,4.5 H19.5 A1,1 0 0 1 20.5,5.5 V15 A1,1 0 0 1 19.5,16 H4.5 A1,1 0 0 1 3.5,15 V5.5 A1,1 0 0 1 4.5,4.5 Z M12,16 V20 M8,20 H16";
    public const string Document = "M7,3.5 H14 L18.5,8 V20.5 H5.5 V5 A1.5,1.5 0 0 1 7,3.5 Z M14,3.5 V8 H18.5 M9,12.5 H15 M9,16 H15";
    public const string Download = "M12,4 V15 M7,10.5 L12,15.5 L17,10.5 M5,20 H19";
    public const string Picture = "M5,4.5 H19 A1.5,1.5 0 0 1 20.5,6 V18 A1.5,1.5 0 0 1 19,19.5 H5 A1.5,1.5 0 0 1 3.5,18 V6 A1.5,1.5 0 0 1 5,4.5 Z M4,17 L9.5,11.5 L14,16 L16.5,13.5 L20,17 M15.5,8 A1.2,1.2 0 1 1 15.49,8";
    public const string Music = "M9,17.5 V5.5 L19,3.5 V15.5 M6.5,15 A2.5,2.5 0 1 1 6.49,15 M16.5,13 A2.5,2.5 0 1 1 16.49,13";
    public const string Movie = "M5,5 H19 A1.5,1.5 0 0 1 20.5,6.5 V17.5 A1.5,1.5 0 0 1 19,19 H5 A1.5,1.5 0 0 1 3.5,17.5 V6.5 A1.5,1.5 0 0 1 5,5 Z M10,9 L15,12 L10,15 Z";
    public const string Apps = "M12,3.5 L20,8 V16 L12,20.5 L4,16 V8 Z M4,8 L12,12.5 L20,8 M12,12.5 V20.5";
    public const string Drive = "M5,13 L7,5.5 A1.5,1.5 0 0 1 8.5,4.5 H15.5 A1.5,1.5 0 0 1 17,5.5 L19,13 M5,13 H19 A1.5,1.5 0 0 1 20.5,14.5 V18 A1.5,1.5 0 0 1 19,19.5 H5 A1.5,1.5 0 0 1 3.5,18 V14.5 A1.5,1.5 0 0 1 5,13 Z M16.5,15.9 A0.4,0.4 0 1 1 16.49,15.9";
    public const string Folder = "M5,5 H9.5 L12,7.5 H19 A1.5,1.5 0 0 1 20.5,9 V17.5 A1.5,1.5 0 0 1 19,19 H5 A1.5,1.5 0 0 1 3.5,17.5 V6.5 A1.5,1.5 0 0 1 5,5 Z";
    public const string User = "M12,4 A4,4 0 1 1 11.99,4 M4.5,20 C5,15.5 8,14 12,14 C16,14 19,15.5 19.5,20";
    public const string Eject = "M12,6 L18.5,13.5 H5.5 Z M5.5,18 H18.5";
    public const string Pin = "M9,4 H15 L14.3,10 L17.5,13.5 H6.5 L9.7,10 Z M12,13.5 V20.5";
    public const string Lock = "M6.5,10.5 H17.5 V20 H6.5 Z M8.5,10.5 V8 A3.5,3.5 0 0 1 15.5,8 V10.5";
    public const string Branch = "M7,8.5 V15.5 M7,8.5 A2.25,2.25 0 1 1 7.01,8.5 M7,20 A2.25,2.25 0 1 1 7.01,20 M17,10 A2.25,2.25 0 1 1 17.01,10 M17,10 C17,13.5 13,13 7,15.5";
    public const string NewTab = "M4.5,9 V6.5 A1.5,1.5 0 0 1 6,5 H18 A1.5,1.5 0 0 1 19.5,6.5 V17.5 A1.5,1.5 0 0 1 18,19 H6 A1.5,1.5 0 0 1 4.5,17.5 V9 H19.5 M12,11.5 V16.5 M9.5,14 H14.5";
    public const string Window = "M5,5 H19 A1.5,1.5 0 0 1 20.5,6.5 V17.5 A1.5,1.5 0 0 1 19,19 H5 A1.5,1.5 0 0 1 3.5,17.5 V6.5 A1.5,1.5 0 0 1 5,5 Z M3.5,9 H20.5";
    public const string Open = "M13.5,4.5 H19.5 V10.5 M19.5,4.5 L11.5,12.5 M10,5.5 H6 A1.5,1.5 0 0 0 4.5,7 V18 A1.5,1.5 0 0 0 6,19.5 H17 A1.5,1.5 0 0 0 18.5,18 V14";
    public const string Eye = "M3,12 C5.5,7.5 8.5,5.8 12,5.8 C15.5,5.8 18.5,7.5 21,12 C18.5,16.5 15.5,18.2 12,18.2 C8.5,18.2 5.5,16.5 3,12 Z M12,9.2 A2.8,2.8 0 1 1 11.99,9.2";
    public const string Duplicate = "M9,8 H18 A1.5,1.5 0 0 1 19.5,9.5 V19 A1.5,1.5 0 0 1 18,20.5 H9 A1.5,1.5 0 0 1 7.5,19 V9.5 A1.5,1.5 0 0 1 9,8 Z M15.5,8 V5 A1.5,1.5 0 0 0 14,3.5 H6 A1.5,1.5 0 0 0 4.5,5 V14.5 A1.5,1.5 0 0 0 6,16 H7.5 M13.5,11.5 V17 M10.75,14.25 H16.25";
    public const string Archive = "M4,4.5 H20 V9 H4 Z M5.5,9 V18 A1.5,1.5 0 0 0 7,19.5 H17 A1.5,1.5 0 0 0 18.5,18 V9 M10,13 H14";
    public const string Link = "M10,14 A4,4 0 0 0 15.7,14.3 L19,11 A4,4 0 0 0 13.3,5.3 L12,6.6 M14,10 A4,4 0 0 0 8.3,9.7 L5,13 A4,4 0 0 0 10.7,18.7 L12,17.4";
    public const string SelectAll = "M4.5,8 V6 A1.5,1.5 0 0 1 6,4.5 H8 M16,4.5 H18 A1.5,1.5 0 0 1 19.5,6 V8 M19.5,16 V18 A1.5,1.5 0 0 1 18,19.5 H16 M8,19.5 H6 A1.5,1.5 0 0 1 4.5,18 V16 M8.5,12.5 L11,15 L15.5,9.5";
    public const string Theme = "M12,3.5 A8.5,8.5 0 1 1 11.99,3.5 M12,3.5 V20.5 M12,8 L18,6.2 M12,12 L20.5,12 M12,16 L18,17.8";
    public const string Check = "M5.5,12.5 L10,17 L18.5,7.5";
}
