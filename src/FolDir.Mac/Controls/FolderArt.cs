using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ExploreMac.App.Controls;

/// <summary>琥珀色のフォルダ。サイズごとに 1 度だけ描いて使い回す。</summary>
internal static class FolderArt
{
    private static readonly Dictionary<(int, string?), Bitmap> Cache = [];
    private static readonly Geometry BackShape = Geometry.Parse("M4,13 A3,3 0 0 1 7,10 H22.5 C24,10 25,10.6 25.8,11.6 L28,14.5 H57 A3,3 0 0 1 60,17.5 V48 H4 Z");
    private static readonly Geometry FrontShape = Geometry.Parse("M4,22.5 A3,3 0 0 1 7,19.5 H57 A3,3 0 0 1 60,22.5 V51 A3.5,3.5 0 0 1 56.5,54.5 H7.5 A3.5,3.5 0 0 1 4,51 Z");
    private static readonly IBrush Back = new SolidColorBrush(Color.Parse("#D99524"));
    private static readonly IBrush Edge = new SolidColorBrush(Color.Parse("#FFE39A"));
    private static readonly IBrush Mark = new SolidColorBrush(Color.Parse("#A3650B"));
    private static readonly IBrush Front = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse("#FFD36B"), 0), new GradientStop(Color.Parse("#F5B53A"), 1) },
    };

    /// <param name="pixels">1 辺の実ピクセル数。</param>
    /// <param name="glyph">書類やダウンロードなど、特別なフォルダに重ねる印。</param>
    public static Bitmap Get(int pixels, string? glyph = null)
    {
        if (Cache.TryGetValue((pixels, glyph), out var hit)) return hit;
        var bitmap = new RenderTargetBitmap(new PixelSize(pixels, pixels));
        using (var c = bitmap.CreateDrawingContext())
        using (c.PushTransform(Matrix.CreateScale(pixels / 64.0, pixels / 64.0)))
        {
            c.DrawGeometry(Back, null, BackShape);
            c.DrawGeometry(Front, null, FrontShape);
            c.DrawLine(new Pen(Edge, 1.2), new Point(6.5, 20.4), new Point(57.5, 20.4));
            if (glyph is not null)
                using (c.PushTransform(Matrix.CreateScale(1.05, 1.05) * Matrix.CreateTranslation(19.4, 24.5)))
                    c.DrawGeometry(null, new Pen(Mark, 2.2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), Geometry.Parse(glyph));
        }
        return Cache[(pixels, glyph)] = bitmap;
    }
}
