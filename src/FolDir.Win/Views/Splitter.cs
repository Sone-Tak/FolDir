using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace FolDir.Win.Views;

/// <summary>左右にドラッグして幅を変えるつまみ。</summary>
public sealed partial class Splitter : Grid
{
    private double? _last;

    /// <summary>前回からの移動量（右が正）。</summary>
    public event Action<double>? Dragged;
    public event Action? Completed;

    public Splitter()
    {
        Width = 8;
        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);
        PointerPressed += (_, e) =>
        {
            _last = Position(e).X;
            CapturePointer(e.Pointer);
            e.Handled = true;
        };
        PointerMoved += (_, e) =>
        {
            if (_last is not { } last) return;
            double x = Position(e).X;
            _last = x;
            Dragged?.Invoke(x - last);
        };
        PointerReleased += (_, e) => ReleasePointerCapture(e.Pointer);
        PointerCaptureLost += (_, _) =>
        {
            if (_last is null) return;
            _last = null;
            Completed?.Invoke();
        };
    }

    // つまみ自身が動くので、ウィンドウ基準の座標で測る。
    private static Point Position(PointerRoutedEventArgs e) => e.GetCurrentPoint(null).Position;
}
