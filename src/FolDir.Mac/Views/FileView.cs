using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ExploreMac.App.Controls;
using ExploreMac.App.Models;
using ExploreMac.App.Services;
using ExploreMac.Core;
using ExploreMac.Platform;

namespace ExploreMac.App.Views;

/// <summary>一覧の表示域。見出し、一覧、スクロールバー、名前の編集欄、空のときの案内をまとめる。</summary>
internal sealed class FileView : Grid
{
    private readonly DetailsCanvas _details;
    private readonly TilesCanvas _tiles = new();
    private readonly ColumnHeader _header;
    private readonly ScrollBar _bar = new() { Orientation = Orientation.Vertical, AllowAutoHide = true, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly Canvas _overlay = new() { ClipToBounds = true };
    private readonly StackPanel _message = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Spacing = 8, MaxWidth = 380 };
    private BrowserTab? _tab;
    private TextBox? _editor;
    private bool _syncing;

    public event Action? OpenRequested;
    public event Action<Control, Point>? MenuRequested;
    public event Action<PointerPressedEventArgs>? DragRequested;
    public event Action<FileItem, string>? RenameRequested;
    public event Action<SortOrder>? OrderRequested;

    public ItemsCanvas Canvas => _tab?.View == ViewMode.Tiles ? _tiles : _details;
    public bool IsRenaming => _editor is not null;

    public FileView(Func<FileItem, bool> isCut)
    {
        RowDefinitions = new RowDefinitions("Auto,*");
        _header = new ColumnHeader();
        _details = new DetailsCanvas { Columns = _header.Columns };
        _header.ColumnsChanged += () => { _details.Columns = _header.Columns; _details.ResetVisuals(); };
        _header.OrderRequested += order => OrderRequested?.Invoke(order);
        Children.Add(_header);
        foreach (var canvas in new ItemsCanvas[] { _details, _tiles })
        {
            canvas.IsCut = isCut;
            canvas.BranchOf = item => item.IsBrowsable && _tab!.Branches is { Count: > 0 } branches ? branches.GetValueOrDefault(item.Path) : null;
            canvas.OffsetChanged += () => OnOffsetChanged(canvas);
            canvas.OpenRequested += () => OpenRequested?.Invoke();
            canvas.MenuRequested += p => MenuRequested?.Invoke(canvas, p);
            canvas.DragRequested += e => DragRequested?.Invoke(e);
            SetRow(canvas, 1);
            Children.Add(canvas);
        }
        foreach (var layer in new Control[] { _message, _overlay, _bar }) { SetRow(layer, 1); Children.Add(layer); }
        _bar.Scroll += (_, _) => { if (!_syncing) Canvas.Offset = _bar.Value; };
        SizeChanged += (_, _) => _header.SetWidth(Bounds.Width);
    }

    public void Attach(BrowserTab tab)
    {
        if (ReferenceEquals(_tab, tab)) return;
        CancelRename();
        if (_tab is not null) _tab.Reveal -= OnReveal;
        _tab = tab;
        tab.Reveal += OnReveal;
        Refresh();
    }

    private void OnReveal(int index) => Avalonia.Threading.Dispatcher.UIThread.Post(() => Canvas.ScrollTo(index), Avalonia.Threading.DispatcherPriority.Loaded);

    public void Refresh()
    {
        if (_tab is not { } tab) return;
        if (_editor is { } editor && editor.Tag is FileItem edited)
        {
            // 編集中に一覧が更新されたら、同じ項目を追いかける。消えていたら編集をやめる。
            var at = IndexOfPath(tab.Items, edited.Path);
            if (at < 0) CancelRename(); else { Canvas.Editing = at; PlaceEditor(at); }
        }
        var tiles = tab.View == ViewMode.Tiles;
        _details.IsVisible = _header.IsVisible = !tiles;
        _tiles.IsVisible = tiles;
        _header.Update(tab.Order, tab.Query.Length > 0);
        var offset = tab.Offset;
        Canvas.Show(tab.Items, tab.Selection, offset);
        ShowMessage(tab);
    }

    private static int IndexOfPath(IReadOnlyList<FileItem> items, string path)
    {
        for (var i = 0; i < items.Count; i++) if (items[i].Path == path) return i;
        return -1;
    }

    public void RedrawAll() { _details.ResetVisuals(); _tiles.ResetVisuals(); }
    public void Redraw() => Canvas.InvalidateVisual();
    public void FocusItems() => Canvas.Focus();

    public void SetTileSize(double size)
    {
        _tiles.SetIconSize(size);
        Settings.Data.TileSize = _tiles.IconSize;
    }

    private void OnOffsetChanged(ItemsCanvas canvas)
    {
        if (canvas != Canvas || _tab is null) return;
        if (canvas.Bounds.Height > 0) _tab.Offset = canvas.Offset;
        _syncing = true;
        _bar.Maximum = canvas.MaxOffset;
        _bar.ViewportSize = canvas.Bounds.Height;
        _bar.LargeChange = canvas.Bounds.Height;
        _bar.SmallChange = DetailsCanvas.RowHeight;
        _bar.Value = canvas.Offset;
        _bar.IsVisible = canvas.MaxOffset > 0;
        _syncing = false;
        if (Canvas.Editing >= 0) PlaceEditor(Canvas.Editing);
    }

    // 空のときや読めないときの案内 ------------------------------------------

    private void ShowMessage(BrowserTab tab)
    {
        _message.Children.Clear();
        _message.IsHitTestVisible = false;
        if (tab.Items.Count > 0 || tab.IsLoading || tab.IsHome && tab.Query.Length == 0) return;
        void Lines(string glyph, string title, string? body)
        {
            _message.Children.Add(new Glyph(glyph, 40) { HorizontalAlignment = HorizontalAlignment.Center }.Res(TextBlock.ForegroundProperty, "TextSub"));
            _message.Children.Add(Center(Ui.Text(title, 15, weight: FontWeight.SemiBold)));
            if (body is not null) _message.Children.Add(Center(Ui.Text(body, 13, "TextSub")));
        }
        static TextBlock Center(TextBlock t) { t.TextAlignment = TextAlignment.Center; t.TextWrapping = TextWrapping.Wrap; return t; }

        if (tab.Error is { IsPermission: true })
        {
            Lines(Glyphs.Lock, "このフォルダを開く許可がありません", "システム設定の「フルディスクアクセス」でExploreMacを許可すると開けます。");
            var button = new Button { Content = "システム設定を開く", HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) }.Class("plain");
            button.Click += (_, _) => Workspace.OpenPrivacySettings();
            _message.Children.Add(button);
            _message.IsHitTestVisible = true;
        }
        else if (tab.Error is not null) Lines(Glyphs.Folder, "フォルダを開けません", tab.Error.Message);
        else if (tab.Query.Length > 0)
        {
            if (!tab.IsSearching) Lines(Glyphs.Search, $"「{tab.Query}」に一致する項目はありません", "別の言葉で試すか、上のフォルダから検索してください。");
        }
        else Lines(Glyphs.Folder, "このフォルダは空です", "ファイルをここにドラッグするか、⇧⌘Nでフォルダを作れます。");
    }

    // 名前の変更 -----------------------------------------------------------

    public void BeginRename(int index)
    {
        if (_tab is null || index < 0 || index >= _tab.Items.Count) return;
        CancelRename();
        Canvas.ScrollTo(index);
        var item = _tab.Items[index];
        var editor = _editor = new TextBox { Text = item.Name, Tag = item, FontSize = 13, MinHeight = 0, Padding = new Thickness(6, 3), VerticalContentAlignment = VerticalAlignment.Center }.Class("rename");
        Canvas.Editing = index;
        _overlay.Children.Add(editor);
        PlaceEditor(index);
        editor.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; CommitRename(); }
            else if (e.Key == Key.Escape) { e.Handled = true; CancelRename(); FocusItems(); }
        };
        editor.LostFocus += (_, _) => { if (_editor == editor) CommitRename(false); };
        editor.Focus();
        // 拡張子を残して名前だけを選ぶ。
        editor.SelectionStart = 0;
        editor.SelectionEnd = item.IsBrowsable || item.Extension.Length == 0 ? item.Name.Length : item.Name.Length - item.Extension.Length - 1;
        Canvas.InvalidateVisual();
    }

    private void PlaceEditor(int index)
    {
        if (_editor is null) return;
        var rect = Canvas.NameRectOf(index);
        Avalonia.Controls.Canvas.SetLeft(_editor, rect.X);
        Avalonia.Controls.Canvas.SetTop(_editor, rect.Y - Canvas.Offset);
        _editor.Width = rect.Width;
        _editor.Height = rect.Height;
    }

    private void CommitRename(bool refocus = true)
    {
        if (_editor is not { } editor || editor.Tag is not FileItem item) return;
        var name = editor.Text ?? "";
        CancelRename();
        if (refocus) FocusItems();
        if (name != item.Name) RenameRequested?.Invoke(item, name);
    }

    public void CancelRename()
    {
        if (_editor is not { } editor) return;
        _editor = null;
        _details.Editing = _tiles.Editing = -1;
        _overlay.Children.Remove(editor);
        Canvas.InvalidateVisual();
    }
}

/// <summary>列の見出し。クリックで並べ替え、境目のドラッグで幅を変える。</summary>
internal sealed class ColumnHeader : Control
{
    private const double Height_ = 32;
    private readonly Dictionary<Column, double> _widths = new()
    {
        [Column.Modified] = 142, [Column.Kind] = 168, [Column.Size] = 96, [Column.Location] = 220,
    };
    private double _nameWidth = 300, _total = 800;
    private bool _searching, _nameFixed;
    private SortOrder _order;
    private int _hover = -1, _resizing = -1;
    private double _dragStart, _startWidth;

    public IReadOnlyList<(Column Column, double Width)> Columns { get; private set; } = [(Column.Name, 300)];
    public event Action? ColumnsChanged;
    public event Action<SortOrder>? OrderRequested;

    public ColumnHeader()
    {
        Height = Height_;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
        Build();
    }

    private static string Title(Column c) => c switch
    {
        Column.Name => "名前", Column.Modified => "更新日時", Column.Kind => "種類", Column.Size => "サイズ", _ => "場所",
    };

    private static SortKey? KeyOf(Column c) => c switch
    {
        Column.Name => SortKey.Name, Column.Modified => SortKey.Modified, Column.Kind => SortKey.Kind, Column.Size => SortKey.Size, _ => null,
    };

    public void Update(SortOrder order, bool searching)
    {
        _order = order;
        if (searching != _searching) { _searching = searching; Build(); }
        InvalidateVisual();
    }

    public void SetWidth(double width)
    {
        if (width == _total) return;
        _total = width;
        Build();
    }

    private void Build()
    {
        List<Column> shown = _searching
            ? [Column.Name, Column.Location, Column.Modified, Column.Size]
            : [Column.Name, Column.Modified, Column.Kind, Column.Size];
        // 狭いときは重要度の低い列から隠し、名前の幅を守る。
        double Rest() => shown.Skip(1).Sum(c => _widths[c]);
        foreach (var drop in new[] { Column.Kind, Column.Size, Column.Modified, Column.Location })
            if (_total - 12 - Rest() < 220 && shown.Count > 1) shown.Remove(drop);
        var name = _nameFixed ? _nameWidth : Math.Clamp(_total - 12 - Rest(), 200, 620);
        name = Math.Min(name, Math.Max(200, _total - 12 - Rest()));
        var next = shown.Select(c => (c, c == Column.Name ? name : _widths[c])).ToList();
        if (next.SequenceEqual(Columns)) return;
        Columns = next;
        ColumnsChanged?.Invoke();
        InvalidateVisual();
    }

    private int ColumnAt(double x)
    {
        double left = 0;
        for (var i = 0; i < Columns.Count; i++) { left += Columns[i].Width; if (x < left) return i; }
        return -1;
    }

    private int EdgeAt(double x)
    {
        double left = 0;
        for (var i = 0; i < Columns.Count; i++) { left += Columns[i].Width; if (Math.Abs(x - left) < 5) return i; }
        return -1;
    }

    public override void Render(DrawingContext context)
    {
        var palette = Palette.Of(this);
        context.FillRectangle(palette.Surface, new Rect(Bounds.Size));
        double x = 0;
        for (var i = 0; i < Columns.Count; i++)
        {
            var (column, width) = Columns[i];
            if (i == _hover && KeyOf(column) is not null) context.DrawRectangle(palette.Hover, null, new Rect(x + (i == 0 ? 8 : 2), 3, width - (i == 0 ? 10 : 4), Height_ - 6), 5, 5);
            var active = KeyOf(column) == _order.Key;
            using var text = new Avalonia.Media.TextFormatting.TextLayout(Title(column), new Typeface(FontFamily.Default, weight: active ? FontWeight.SemiBold : FontWeight.Normal), 12, active ? palette.Text : palette.TextSub);
            var left = column == Column.Size ? x + width - 14 - text.Width : x + (i == 0 ? 16 : 10);
            text.Draw(context, new Point(left, 20.5 - text.Baseline));
            if (active)
            {
                var cx = column == Column.Size ? left - 11 : left + text.Width + 11;
                var d = _order.Ascending ? 2.2 : -2.2;
                var pen = new Pen(palette.Accent, 1.6, lineCap: PenLineCap.Round);
                context.DrawLine(pen, new Point(cx - 3.8, Height_ / 2 + d), new Point(cx, Height_ / 2 - d));
                context.DrawLine(pen, new Point(cx, Height_ / 2 - d), new Point(cx + 3.8, Height_ / 2 + d));
            }
            x += width;
            context.FillRectangle(palette.Line, new Rect(x - .5, 9, 1, Height_ - 18));
        }
        context.FillRectangle(palette.Line, new Rect(0, Height_ - 1, Bounds.Width, 1));
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var x = e.GetPosition(this).X;
        if (_resizing >= 0)
        {
            var width = Math.Clamp(_startWidth + x - _dragStart, _resizing == 0 ? 160 : 70, 900);
            if (_resizing == 0) { _nameWidth = width; _nameFixed = true; } else _widths[Columns[_resizing].Column] = width;
            Build();
            return;
        }
        Cursor = EdgeAt(x) >= 0 ? new Cursor(StandardCursorType.SizeWestEast) : Cursor.Default;
        var hover = ColumnAt(x);
        if (hover == _hover) return;
        _hover = hover;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); _hover = -1; InvalidateVisual(); }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var x = e.GetPosition(this).X;
        if (EdgeAt(x) is >= 0 and var edge)
        {
            if (e.ClickCount == 2) { _nameFixed = false; Build(); return; }
            _resizing = edge;
            _dragStart = x;
            _startWidth = Columns[edge].Width;
            e.Pointer.Capture(this);
            return;
        }
        if (ColumnAt(x) is >= 0 and var i && KeyOf(Columns[i].Column) is { } key)
            OrderRequested?.Invoke(new SortOrder(key, key == _order.Key ? !_order.Ascending : key is SortKey.Name or SortKey.Kind));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); _resizing = -1; }
}
