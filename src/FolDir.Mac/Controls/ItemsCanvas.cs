using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using ExploreMac.App.Models;
using ExploreMac.App.Services;
using ExploreMac.Core;

namespace ExploreMac.App.Controls;

/// <summary>
/// 項目の一覧を 1 つのコントロールで描く土台。行ごとのコントロールを作らないため、
/// 件数が増えても見えている分の手間しかかからない。配置と描き方は派生クラスが決める。
/// </summary>
internal abstract class ItemsCanvas : Control
{
    protected IReadOnlyList<FileItem> Items { get; private set; } = [];
    protected Selection Selection { get; private set; } = new();
    protected Palette Palette { get; private set; } = Palette.Light;
    protected int Hovered { get; private set; } = -1;
    protected int DropTarget { get; private set; } = -1;
    private double _offset;
    private Rect? _marquee;
    private Point _pressPoint;
    private PointerPressedEventArgs? _press;
    private int _pressIndex = -1;
    private bool _marqueeArmed, _collapseOnRelease;
    private HashSet<int> _marqueeBase = [];
    private string _typed = "";
    private DateTime _typedAt;
    private readonly DispatcherTimer _autoScroll;
    private Point _pointer;

    public event Action? OffsetChanged;
    public event Action? OpenRequested;
    public event Action<Point>? MenuRequested;
    public event Action<PointerPressedEventArgs>? DragRequested;
    /// <summary>切り取り中の項目。薄く描く。</summary>
    public Func<FileItem, bool> IsCut { get; set; } = _ => false;
    /// <summary>項目がリポジトリなら、そのブランチ名。</summary>
    public Func<FileItem, string?> BranchOf { get; set; } = _ => null;
    public int Editing { get; set; } = -1;

    protected ItemsCanvas()
    {
        Focusable = true;
        ClipToBounds = true;
        FocusAdorner = null;
        _autoScroll = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Input, (_, _) => AutoScroll());
        _autoScroll.Stop();
        ActualThemeVariantChanged += (_, _) => ResetVisuals();
        AttachedToVisualTree += (_, _) => ImageStore.Changed += OnImagesChanged;
        DetachedFromVisualTree += (_, _) => ImageStore.Changed -= OnImagesChanged;
    }

    private void OnImagesChanged()
    {
        if (IsEffectivelyVisible) InvalidateVisual();
    }

    // 派生クラスが決める配置 -----------------------------------------------

    public abstract double ContentHeight { get; }
    /// <summary>内容座標での項目の範囲。</summary>
    public abstract Rect RectOf(int index);
    /// <summary>名前の編集欄を置く範囲。</summary>
    public abstract Rect NameRectOf(int index);
    protected abstract int IndexAt(Point content);
    /// <summary>この位置から始めたドラッグは、囲み選択ではなく項目の移動とみなす。</summary>
    protected abstract bool IsGrip(int index, Point content);
    protected abstract IEnumerable<int> IndicesIn(Rect content);
    protected abstract (int First, int Last) VisibleRange { get; }
    protected abstract int Move(int from, Key key);
    protected abstract void DrawItem(DrawingContext context, int index, Rect rect);
    protected abstract void ClearTextCache();
    protected abstract void TrimTextCache();

    // 状態 ----------------------------------------------------------------

    public void Show(IReadOnlyList<FileItem> items, Selection selection, double offset)
    {
        if (!ReferenceEquals(Selection, selection))
        {
            Selection.Changed -= InvalidateVisual;
            Selection = selection;
            Selection.Changed += InvalidateVisual;
        }
        Items = items;
        if (Hovered >= items.Count) Hovered = -1;
        DropTarget = -1;
        _press = null;
        _offset = ClampOffset(offset);
        OffsetChanged?.Invoke();
        InvalidateVisual();
    }

    public void ResetVisuals()
    {
        ClearTextCache();
        InvalidateVisual();
    }

    public double Offset
    {
        get => _offset;
        set
        {
            var next = ClampOffset(value);
            if (next == _offset) return;
            _offset = next;
            OffsetChanged?.Invoke();
            InvalidateVisual();
        }
    }

    public double MaxOffset => Math.Max(0, ContentHeight - Bounds.Height);
    private double ClampOffset(double value) => Bounds.Height == 0 ? Math.Max(0, value) : Math.Clamp(value, 0, MaxOffset);

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        _offset = ClampOffset(_offset);
        OffsetChanged?.Invoke();
        InvalidateVisual();
    }

    public void ScrollTo(int index)
    {
        if (index < 0 || index >= Items.Count || Bounds.Height == 0) return;
        var rect = RectOf(index);
        if (rect.Top < _offset) Offset = rect.Top - 4;
        else if (rect.Bottom > _offset + Bounds.Height) Offset = rect.Bottom - Bounds.Height + 4;
    }

    protected bool IsVisibleItem(FileItem item)
    {
        if (!IsEffectivelyVisible) return false;
        var (first, last) = VisibleRange;
        for (var i = first; i <= last && i < Items.Count; i++) if (ReferenceEquals(Items[i], item)) return true;
        return false;
    }

    // 描画 ----------------------------------------------------------------

    public sealed override void Render(DrawingContext context)
    {
        Palette = Palette.Of(this);
        // 透明でも塗っておかないと、空白部分でポインターを受け取れない。
        context.FillRectangle(Palette.Surface, new Rect(Bounds.Size));
        TrimTextCache();
        var (first, last) = VisibleRange;
        for (var i = first; i <= last && i < Items.Count; i++)
        {
            var rect = RectOf(i).Translate(new Vector(0, -_offset));
            if (IsCut(Items[i]) || Items[i].IsHidden)
                using (context.PushOpacity(.5)) DrawItem(context, i, rect);
            else
                DrawItem(context, i, rect);
        }
        if (_marquee is { } m)
        {
            var box = m.Translate(new Vector(0, -_offset));
            using (context.PushOpacity(.5)) context.FillRectangle(Palette.Select, box);
            context.DrawRectangle(new Pen(Palette.Accent), box);
        }
    }

    /// <summary>選択、ポインター、ドロップ先の下地。</summary>
    protected void DrawState(DrawingContext context, int index, Rect rect)
    {
        var fill = Selection[index]
            ? !IsFocused && Editing < 0 ? Palette.SelectInactive : Hovered == index ? Palette.SelectHover : Palette.Select
            : Hovered == index && _marquee is null ? Palette.Hover : null;
        if (fill is not null) context.DrawRectangle(fill, null, rect, 5, 5);
        if (index == DropTarget) context.DrawRectangle(Palette.Select, new Pen(Palette.Accent, 1.5), rect.Deflate(.75), 5, 5);
        else if (index == Selection.Focus && IsFocused && Selection.Count != 1) context.DrawRectangle(null, new Pen(Palette.Accent), rect.Deflate(.5), 5, 5);
    }

    protected static string NameOf(FileItem item)
    {
        if (item.LocalizedName is { } local) return local;
        if (Settings.Data.ShowExtensions || item.IsBrowsable || item.Extension.Length == 0) return item.Name;
        return Path.GetFileNameWithoutExtension(item.Name);
    }

    protected static readonly Typeface Face = new(FontFamily.Default);
    private static readonly FontFeatureCollection Tabular = [FontFeature.Parse("tnum")];

    protected static TextLayout MakeText(string text, double size, IBrush brush, double width, TextAlignment align = TextAlignment.Left, int lines = 1, bool digits = false) =>
        new(text, Face, size, brush, align, lines > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming.CharacterEllipsis,
            maxWidth: Math.Max(1, width), maxLines: lines, fontFeatures: digits ? Tabular : null);

    protected int Pixels(double size) => (int)Math.Ceiling(size * (TopLevel.GetTopLevel(this)?.RenderScaling ?? 1));

    protected override void OnGotFocus(FocusChangedEventArgs e) { base.OnGotFocus(e); InvalidateVisual(); }
    protected override void OnLostFocus(FocusChangedEventArgs e) { base.OnLostFocus(e); InvalidateVisual(); }

    // ポインター -----------------------------------------------------------

    private Point ToContent(Point p) => new(p.X, p.Y + _offset);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var properties = e.GetCurrentPoint(this).Properties;
        var content = ToContent(e.GetPosition(this));
        var index = IndexAt(content);
        // macOS では Control を押しながらのクリックも右クリックとして扱う。
        if (properties.IsRightButtonPressed || properties.IsLeftButtonPressed && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            if (index < 0) Selection.Clear(); else if (!Selection[index]) Selection.Only(index);
            MenuRequested?.Invoke(e.GetPosition(this));
            e.Handled = true;
            return;
        }
        if (!properties.IsLeftButtonPressed) return;
        e.Handled = true;
        if (e.ClickCount == 2 && index >= 0 && !e.KeyModifiers.HasFlag(KeyModifiers.Meta) && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            _press = null;
            Selection.Only(index);
            OpenRequested?.Invoke();
            return;
        }
        _press = e;
        _pressPoint = content;
        _pressIndex = index;
        _collapseOnRelease = false;
        _marqueeArmed = index < 0 || !Selection[index] && !IsGrip(index, content);
        var adding = e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (index < 0)
        {
            if (!adding && !e.KeyModifiers.HasFlag(KeyModifiers.Shift)) Selection.Clear();
        }
        else if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) Selection.Extend(index);
        else if (adding) Selection.Toggle(index);
        else if (Selection[index] && Selection.Count > 1) _collapseOnRelease = true; // まとめてドラッグできるよう、離すまで待つ
        else Selection.Only(index);
        _marqueeBase = adding ? Selection.Indices.ToHashSet() : [];
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _pointer = e.GetPosition(this);
        var content = ToContent(_pointer);
        if (_marquee is not null) { UpdateMarquee(); return; }
        if (_press is { } press && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            if (Math.Abs(content.X - _pressPoint.X) + Math.Abs(content.Y - _pressPoint.Y) < 6) return;
            if (_marqueeArmed)
            {
                _marquee = new Rect(_pressPoint, content);
                _autoScroll.Start();
                UpdateMarquee();
            }
            else if (_pressIndex >= 0 && Selection[_pressIndex])
            {
                _press = null;
                _collapseOnRelease = false;
                e.Pointer.Capture(null);
                DragRequested?.Invoke(press);
            }
            return;
        }
        SetHovered(IndexAt(content));
    }

    private void UpdateMarquee()
    {
        var p = ToContent(new Point(Math.Clamp(_pointer.X, 0, Bounds.Width), Math.Clamp(_pointer.Y, 0, Bounds.Height)));
        _marquee = new Rect(new Point(Math.Min(p.X, _pressPoint.X), Math.Min(p.Y, _pressPoint.Y)), new Point(Math.Max(p.X, _pressPoint.X), Math.Max(p.Y, _pressPoint.Y)));
        Selection.Set(_marqueeBase.Concat(IndicesIn(_marquee.Value)));
        InvalidateVisual();
    }

    private void AutoScroll()
    {
        var past = _pointer.Y < 0 ? _pointer.Y : _pointer.Y > Bounds.Height ? _pointer.Y - Bounds.Height : 0;
        if (past == 0 || _marquee is null) return;
        Offset += Math.Clamp(past * .4, -40, 40);
        UpdateMarquee();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_collapseOnRelease && _marquee is null && _pressIndex >= 0) Selection.Only(_pressIndex);
        EndPress();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); EndPress(); }

    private void EndPress()
    {
        _press = null;
        _collapseOnRelease = false;
        _autoScroll.Stop();
        if (_marquee is null) return;
        _marquee = null;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); SetHovered(-1); }

    private void SetHovered(int index)
    {
        if (index == Hovered) return;
        Hovered = index;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        Offset -= e.Delta.Y * 50;
        _pointer = e.GetPosition(this);
        if (_marquee is not null) UpdateMarquee(); else SetHovered(IndexAt(ToContent(_pointer)));
        e.Handled = true;
    }

    // ドロップ -------------------------------------------------------------

    /// <summary>位置にあるフォルダの番号。無ければ -1 で、開いているフォルダが受け取る。</summary>
    public int FolderAt(Point point)
    {
        var index = IndexAt(ToContent(point));
        return index >= 0 && Items[index].IsBrowsable ? index : -1;
    }

    public void SetDropTarget(int index)
    {
        if (index == DropTarget) return;
        DropTarget = index;
        InvalidateVisual();
    }

    // キー ----------------------------------------------------------------

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Items.Count == 0) return;
        if (e.Key is not (Key.Up or Key.Down or Key.Left or Key.Right or Key.Home or Key.End or Key.PageUp or Key.PageDown)) return;
        if ((e.KeyModifiers & ~KeyModifiers.Shift) != 0) return;
        var from = Selection.Focus;
        var next = from < 0 ? e.Key == Key.End ? Items.Count - 1 : 0 : Math.Clamp(Move(from, e.Key), 0, Items.Count - 1);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) Selection.Extend(next); else Selection.Only(next);
        ScrollTo(next);
        e.Handled = true;
    }

    /// <summary>文字を打つと、その文字で始まる項目へ移る。</summary>
    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (e.Handled || string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0]) || Items.Count == 0) return;
        var now = DateTime.UtcNow;
        var fresh = now - _typedAt > TimeSpan.FromMilliseconds(900);
        if (fresh && e.Text == " ") return;
        _typed = fresh ? e.Text : _typed + e.Text;
        _typedAt = now;
        // 同じ文字を続けて打ったときは、その文字の項目を順にたどる。
        var repeated = _typed.Length > 1 && _typed.All(c => c == _typed[0]);
        var prefix = repeated ? _typed[..1] : _typed;
        var start = Math.Max(0, Selection.Focus) + (fresh || repeated ? 1 : 0);
        for (var n = 0; n < Items.Count; n++)
        {
            var i = (start + n) % Items.Count;
            if (!Items[i].DisplayName.StartsWith(prefix, StringComparison.CurrentCultureIgnoreCase)) continue;
            Selection.Only(i);
            ScrollTo(i);
            break;
        }
        e.Handled = true;
    }
}
