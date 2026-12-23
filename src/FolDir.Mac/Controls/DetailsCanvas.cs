using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using ExploreMac.App.Services;
using ExploreMac.Core;

namespace ExploreMac.App.Controls;

internal enum Column { Name, Modified, Kind, Size, Location }

/// <summary>詳細表示。1 項目 1 行。</summary>
internal sealed class DetailsCanvas : ItemsCanvas
{
    public const double RowHeight = 30;
    private const double Inset = 8, IconSize = 18, TextLeft = Inset + 8 + IconSize + 9, Top = 4;
    private const int RowLimit = 600;
    private readonly Dictionary<FileItem, TextLayout?[]> _text = [];
    // 覚えた順。あふれたら古い行から少しずつ捨て、一度に作り直して引っかかるのを防ぐ。
    private readonly Queue<FileItem> _order = new();
    // 種類は多くの行で同じなので、1 つを共有する。
    private readonly Dictionary<string, TextLayout> _kinds = [];

    /// <summary>左から順の列と幅。見出しと共有する。</summary>
    public required IReadOnlyList<(Column Column, double Width)> Columns { get; set; }

    public override double ContentHeight => Items.Count * RowHeight + Top * 2;
    public override Rect RectOf(int index) => new(Inset, Top + index * RowHeight, Math.Max(0, Bounds.Width - Inset * 2), RowHeight);
    public override Rect NameRectOf(int index) => new(TextLeft - 7, Top + index * RowHeight + 2, Math.Max(60, NameWidth + 6), RowHeight - 4);
    private double NameWidth => Columns[0].Width - TextLeft - 8;

    protected override (int First, int Last) VisibleRange =>
        (Math.Max(0, (int)((Offset - Top) / RowHeight)), (int)((Offset + Bounds.Height) / RowHeight));

    protected override int IndexAt(Point p)
    {
        var i = (int)Math.Floor((p.Y - Top) / RowHeight);
        return i >= 0 && i < Items.Count && p.X >= Inset && p.X <= Bounds.Width - Inset ? i : -1;
    }

    protected override bool IsGrip(int index, Point p) =>
        p.X < TextLeft + (_text.TryGetValue(Items[index], out var row) && row[0] is { } name ? name.Width : NameWidth);

    protected override IEnumerable<int> IndicesIn(Rect r)
    {
        var first = Math.Max(0, (int)Math.Floor((r.Top - Top) / RowHeight));
        var last = Math.Min(Items.Count - 1, (int)Math.Floor((r.Bottom - Top) / RowHeight));
        for (var i = first; i <= last; i++) yield return i;
    }

    protected override int Move(int from, Key key)
    {
        var page = Math.Max(1, (int)(Bounds.Height / RowHeight) - 1);
        return key switch
        {
            Key.Up => from - 1, Key.Down => from + 1, Key.PageUp => from - page, Key.PageDown => from + page,
            Key.Home => 0, Key.End => Items.Count - 1, _ => from,
        };
    }

    protected override void ClearTextCache()
    {
        foreach (var row in _text.Values) Drop(row);
        foreach (var t in _kinds.Values) t.Dispose();
        _text.Clear();
        _order.Clear();
        _kinds.Clear();
    }

    private void Drop(TextLayout?[] row)
    {
        foreach (var text in row)
            if (text is not null && !_kinds.ContainsValue(text)) text.Dispose();
    }

    /// <summary>あふれた分を捨てる。描いている途中の行を捨てないよう、描き始める前に呼ばれる。</summary>
    protected override void TrimTextCache()
    {
        while (_order.Count > RowLimit)
            if (_text.Remove(_order.Dequeue(), out var row)) Drop(row);
    }

    protected override void DrawItem(DrawingContext context, int index, Rect rect)
    {
        var item = Items[index];
        DrawState(context, index, rect.Deflate(new Thickness(0, 1)));
        if (ImageStore.Icon(item, Pixels(IconSize)) is { } icon)
            context.DrawImage(icon, new Rect(Inset + 8, rect.Y + (RowHeight - IconSize) / 2, IconSize, IconSize));

        if (!_text.TryGetValue(item, out var row))
        {
            _text[item] = row = new TextLayout?[Columns.Count + 1];
            _order.Enqueue(item);
        }
        double x = 0;
        for (var c = 0; c < Columns.Count; c++)
        {
            var (column, width) = Columns[c];
            if (c > 0 || Editing != index)
            {
                var text = row[c] ??= Make(item, column, width);
                var left = c == 0 ? TextLeft : column == Column.Size ? x + width - 14 - text.Width : x + 10;
                text.Draw(context, new Point(left, rect.Y + 19.5 - text.Baseline));
            }
            x += width;
        }
        if (Editing != index && BranchOf(item) is { } branch) DrawBranch(context, branch, row, rect);
    }

    /// <summary>名前のすぐ右に、名前の列に収まる範囲で添える。</summary>
    private void DrawBranch(DrawingContext context, string branch, TextLayout?[] row, Rect rect)
    {
        var left = TextLeft + row[0]!.Width + 12;
        var room = TextLeft + NameWidth - left - 16;
        if (room < 24) return;
        Glyph.Draw(context, BranchShape, Palette.TextSub, new Point(left, rect.Y + (RowHeight - 13) / 2), 13);
        var text = row[^1] ??= MakeText(branch, 11.5, Palette.TextSub, room);
        text.Draw(context, new Point(left + 16, rect.Y + 19.5 - text.Baseline));
    }

    private static readonly Geometry BranchShape = Geometry.Parse(Glyphs.Branch);

    private TextLayout Kind(string label, double width)
    {
        if (!_kinds.TryGetValue(label, out var made)) _kinds[label] = made = MakeText(label, 12, Palette.TextSub, width - 20);
        return made;
    }

    private TextLayout Make(FileItem item, Column column, double width) => column switch
    {
        Column.Name => MakeText(NameOf(item), 13, Palette.Text, NameWidth),
        Column.Modified => MakeText(Format.Date(item.Modified), 12, Palette.TextSub, width - 20, digits: true),
        Column.Kind => Kind(Kinds.LabelFor(item), width),
        Column.Size => MakeText(item.IsDirectory ? "" : Format.Size(item.Size), 12, Palette.TextSub, width - 20, digits: true),
        _ => MakeText(item.Directory.StartsWith(Places.Home, StringComparison.Ordinal) ? "~" + item.Directory[Places.Home.Length..] : item.Directory, 12, Palette.TextSub, width - 20),
    };
}
