using FolDir.Win.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using DispatcherQueueTimer = Microsoft.UI.Dispatching.DispatcherQueueTimer;

namespace FolDir.Win.Views;

/// <summary>マウスで囲んだ範囲の項目を選択する。項目の位置は計算で求めるので、画面外まで囲んでも行を作らない。</summary>
internal sealed class Marquee
{
    private const double Threshold = 4;

    private readonly ListViewBase _list;
    private readonly FrameworkElement _box;
    private readonly EntryCollection _items;
    private readonly DispatcherQueueTimer _scrollTimer;
    private ScrollViewer? _scroller;
    private Pointer? _pointer;
    private bool _active;
    private Point _start;    // 一覧の中身を基準にした位置。スクロールしても動かない。
    private Point _current;  // 一覧の見えている範囲を基準にした位置。
    private List<ItemIndexRange> _kept = [], _applied = [];

    public Marquee(ListViewBase list, FrameworkElement box, EntryCollection items)
    {
        (_list, _box, _items) = (list, box, items);
        _scrollTimer = App.DispatcherQueue.CreateTimer();
        _scrollTimer.Interval = TimeSpan.FromMilliseconds(16);
        _scrollTimer.Tick += (_, _) => AutoScroll();
        list.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(OnMoved), handledEventsToo: true);
        list.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, _) => End()), handledEventsToo: true);
        list.PointerCaptureLost += (_, e) => { if (ReferenceEquals(e.OriginalSource, list)) End(); };
        items.CollectionChanged += (_, _) => { if (_pointer is not null) End(); };
    }

    /// <summary>ボタンを押したときに呼ぶ。少し動かすまでは、普通のクリックとして扱う。</summary>
    /// <param name="keepSelection">今の選択に付け足すかどうか。</param>
    public void Arm(PointerRoutedEventArgs e, bool keepSelection)
    {
        if (e.Pointer.PointerDeviceType == PointerDeviceType.Touch || _list.ItemsPanelRoot is null) return;
        _pointer = e.Pointer;
        // 行の上から始めたときに、項目のドラッグが始まらないようにする。
        _list.CanDragItems = false;
        Begin(e.GetCurrentPoint(_list).Position, keepSelection);
    }

    private void Begin(Point point, bool keepSelection)
    {
        _start = ToContent(point);
        _kept = keepSelection ? [.. _items.GetSelectedRanges()] : [];
        _applied = [];
        _scroller ??= FindScroller(_list);
    }

    private void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_pointer is null || e.Pointer.PointerId != _pointer.PointerId) return;
        var point = e.GetCurrentPoint(_list);
        if (!point.Properties.IsLeftButtonPressed)
        {
            End();
            return;
        }
        if (!_active)
        {
            var from = ToContent(point.Position);
            if (Math.Abs(from.X - _start.X) < Threshold && Math.Abs(from.Y - _start.Y) < Threshold) return;
            _list.CapturePointer(e.Pointer);
        }
        MoveTo(point.Position);
    }

    private void MoveTo(Point point)
    {
        if (!_active)
        {
            _active = true;
            // 行の上から始めたとき、押した行の選択が残っていることがある。
            if (_kept.Count == 0) foreach (var range in _items.GetSelectedRanges()) _list.DeselectRange(range);
            if (_scroller is not null) _scroller.ViewChanged += OnViewChanged;
            _scrollTimer.Start();
        }
        _current = point;
        Update();
    }

    private void OnViewChanged(object? sender, ScrollViewerViewChangedEventArgs e) => Update();

    private void End()
    {
        if (_pointer is null && !_active) return;
        var pointer = _pointer;
        _pointer = null;
        _list.CanDragItems = true;
        if (!_active) return;
        _active = false;
        _scrollTimer.Stop();
        if (_scroller is not null) _scroller.ViewChanged -= OnViewChanged;
        _box.Visibility = Visibility.Collapsed;
        if (pointer is not null) _list.ReleasePointerCapture(pointer);
    }

    private Point ToContent(Point point) => _list.TransformToVisual(_list.ItemsPanelRoot).TransformPoint(point);

    private void Update()
    {
        if (!_active || _list.ItemsPanelRoot is null) return;
        var start = _list.ItemsPanelRoot.TransformToVisual(_list).TransformPoint(_start);
        double width = _list.ActualWidth, height = _list.ActualHeight;
        var end = new Point(Math.Clamp(_current.X, 0, width), Math.Clamp(_current.Y, 0, height));
        // 枠は、見えている範囲に切り取って描く。
        double left = Math.Clamp(Math.Min(start.X, end.X), 0, width), right = Math.Clamp(Math.Max(start.X, end.X), 0, width);
        double top = Math.Clamp(Math.Min(start.Y, end.Y), -2, height), bottom = Math.Clamp(Math.Max(start.Y, end.Y), 0, height + 2);
        Canvas.SetLeft(_box, left);
        Canvas.SetTop(_box, top);
        _box.Width = right - left;
        _box.Height = bottom - top;
        _box.Visibility = Visibility.Visible;

        Select(RangesIn(new Rect(_start, ToContent(end))));
    }

    private void Select(List<ItemIndexRange> ranges)
    {
        if (ranges.Count == _applied.Count && ranges.Zip(_applied).All(p => p.First.FirstIndex == p.Second.FirstIndex && p.First.Length == p.Second.Length)) return;
        foreach (var range in _applied) _list.DeselectRange(range);
        foreach (var range in _kept) _list.SelectRange(range);
        foreach (var range in ranges) _list.SelectRange(range);
        _applied = ranges;
    }

    private List<ItemIndexRange> RangesIn(Rect area)
    {
        var result = new List<ItemIndexRange>();
        int count = _items.Count, columns = 1, firstColumn = 0, lastColumn = 0;
        double rowHeight;
        if (_list.ItemsPanelRoot is ItemsWrapGrid grid)
        {
            rowHeight = grid.ItemHeight;
            columns = Math.Max(1, (int)(grid.ActualWidth / grid.ItemWidth));
            firstColumn = Math.Max(0, (int)Math.Floor(area.Left / grid.ItemWidth));
            lastColumn = Math.Min(columns - 1, (int)Math.Floor(area.Right / grid.ItemWidth));
        }
        else
        {
            rowHeight = _list.ItemsPanelRoot.Children.OfType<FrameworkElement>().FirstOrDefault(c => c.ActualHeight > 0)?.ActualHeight ?? 32;
        }
        int firstRow = Math.Max(0, (int)Math.Floor(area.Top / rowHeight));
        int lastRow = Math.Min((count - 1) / columns, (int)Math.Floor(area.Bottom / rowHeight));
        if (count == 0 || lastRow < firstRow || lastColumn < firstColumn) return result;
        if (columns == 1)
        {
            result.Add(new ItemIndexRange(firstRow, (uint)(lastRow - firstRow + 1)));
            return result;
        }
        for (int row = firstRow; row <= lastRow; row++)
        {
            int first = row * columns + firstColumn, last = Math.Min(count - 1, row * columns + lastColumn);
            if (last >= first) result.Add(new ItemIndexRange(first, (uint)(last - first + 1)));
        }
        return result;
    }

    private void AutoScroll()
    {
        if (_scroller is null) return;
        double past = _current.Y < 0 ? _current.Y : Math.Max(0, _current.Y - _list.ActualHeight);
        if (past != 0) _scroller.ChangeView(null, _scroller.VerticalOffset + Math.Clamp(past * 0.4, -60, 60), null, disableAnimation: true);
    }

    private static ScrollViewer? FindScroller(DependencyObject node)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if ((child as ScrollViewer ?? FindScroller(child)) is { } found) return found;
        }
        return null;
    }
}
