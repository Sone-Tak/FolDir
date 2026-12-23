using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using ExploreMac.App.Services;
using ExploreMac.Core;

namespace ExploreMac.App.Controls;

/// <summary>アイコン表示。画像や書類は中身を縮小して見せる。</summary>
internal sealed class TilesCanvas : ItemsCanvas
{
    private static readonly Geometry BranchShape = Geometry.Parse(Glyphs.Branch);
    private const double Margin_ = 14, NameHeight = 38;
    private readonly Dictionary<FileItem, TextLayout> _text = [];

    public double IconSize { get; private set; } = Settings.Data.TileSize;
    private double CellWidth => IconSize + 32;
    private double CellHeight => IconSize + NameHeight + 18;
    private int PerRow => Math.Max(1, (int)((Bounds.Width - Margin_ * 2) / CellWidth));
    /// <summary>余りを列に配り、右端が不自然に空かないようにする。</summary>
    private double Pitch => Items.Count < PerRow ? CellWidth + 6 : (Bounds.Width - Margin_ * 2) / PerRow;

    public void SetIconSize(double size)
    {
        IconSize = Math.Clamp(size, 48, 224);
        ResetVisuals();
        Offset = Math.Min(Offset, MaxOffset);
    }

    public override double ContentHeight => (Items.Count + PerRow - 1) / PerRow * CellHeight + Margin_ * 2;

    public override Rect RectOf(int index) => new(
        Margin_ + index % PerRow * Pitch + (Pitch - CellWidth) / 2, Margin_ + index / PerRow * CellHeight, CellWidth, CellHeight - 4);

    public override Rect NameRectOf(int index)
    {
        var r = RectOf(index);
        return new Rect(r.X, r.Y + IconSize + 11, r.Width, 28);
    }

    protected override (int First, int Last) VisibleRange
    {
        get
        {
            var first = Math.Max(0, (int)((Offset - Margin_) / CellHeight));
            var last = (int)((Offset + Bounds.Height - Margin_) / CellHeight);
            return (first * PerRow, last * PerRow + PerRow - 1);
        }
    }

    protected override int IndexAt(Point p)
    {
        var column = (int)Math.Floor((p.X - Margin_) / Pitch);
        var row = (int)Math.Floor((p.Y - Margin_) / CellHeight);
        if (column < 0 || column >= PerRow || row < 0) return -1;
        var i = row * PerRow + column;
        return i < Items.Count && RectOf(i).Contains(p) ? i : -1;
    }

    protected override bool IsGrip(int index, Point p) => true;

    protected override IEnumerable<int> IndicesIn(Rect r)
    {
        var first = Math.Max(0, (int)((r.Top - Margin_) / CellHeight)) * PerRow;
        var last = Math.Min(Items.Count - 1, ((int)((r.Bottom - Margin_) / CellHeight) + 1) * PerRow - 1);
        for (var i = first; i <= last; i++) if (RectOf(i).Intersects(r)) yield return i;
    }

    protected override int Move(int from, Key key)
    {
        var page = Math.Max(1, (int)(Bounds.Height / CellHeight)) * PerRow;
        return key switch
        {
            Key.Left => from - 1, Key.Right => from + 1,
            Key.Up => from - PerRow < 0 ? from : from - PerRow,
            Key.Down => from + PerRow >= Items.Count && from / PerRow == (Items.Count - 1) / PerRow ? from : from + PerRow,
            Key.PageUp => from - page, Key.PageDown => from + page, Key.Home => 0, Key.End => Items.Count - 1, _ => from,
        };
    }

    protected override void TrimTextCache() { if (_text.Count > 1500) ClearTextCache(); }

    protected override void ClearTextCache()
    {
        foreach (var t in _text.Values) t.Dispose();
        _text.Clear();
    }

    protected override void DrawItem(DrawingContext context, int index, Rect rect)
    {
        var item = Items[index];
        DrawState(context, index, rect);
        var box = new Rect(rect.X + (rect.Width - IconSize) / 2, rect.Y + 8, IconSize, IconSize);
        var pixels = Pixels(IconSize);
        var thumbnail = ImageStore.HasThumbnail(item) ? ImageStore.Thumbnail(item, pixels, () => IsVisibleItem(item)) : null;
        if (thumbnail is not null)
        {
            var size = thumbnail.PixelSize;
            var scale = Math.Min(1.0 / (Pixels(1000) / 1000.0), Math.Min(box.Width / size.Width, box.Height / size.Height));
            var fit = new Rect(box.Center.X - size.Width * scale / 2, box.Bottom - size.Height * scale, size.Width * scale, size.Height * scale);
            using (context.PushClip(new RoundedRect(fit, 3))) context.DrawImage(thumbnail, fit);
            context.DrawRectangle(null, new Pen(Palette.Line), fit.Deflate(.5), 3, 3);
        }
        else if (ImageStore.Icon(item, pixels) is { } icon) context.DrawImage(icon, box);

        if (Editing == index) return;
        if (!_text.TryGetValue(item, out var text))
        {
            _text[item] = text = MakeText(NameOf(item), 12.5, Palette.Text, rect.Width - 10, TextAlignment.Center, 2);
        }
        text.Draw(context, new Point(rect.X + 5, box.Bottom + 20 - text.Baseline));
        // 名前が 1 行で収まっていれば、空いた 2 行目にブランチを添える。
        if (text.TextLines.Count > 1 || BranchOf(item) is not { } branch) return;
        using var sub = MakeText(branch, 11, Palette.TextSub, rect.Width - 30);
        var left = rect.X + (rect.Width - sub.Width - 15) / 2;
        Glyph.Draw(context, BranchShape, Palette.TextSub, new Point(left, box.Bottom + 25), 12);
        sub.Draw(context, new Point(left + 15, box.Bottom + 35 - sub.Baseline));
    }
}
