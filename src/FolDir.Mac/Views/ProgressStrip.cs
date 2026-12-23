using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using ExploreMac.App.Controls;
using ExploreMac.App.Services;
using ExploreMac.Core;

namespace ExploreMac.App.Views;

/// <summary>時間のかかるコピーや移動の進み具合。すぐ終わる操作では現れない。</summary>
internal sealed class ProgressStrip : Border
{
    private readonly DispatcherTimer _timer;

    public ProgressStrip(FileOperation operation, string verb)
    {
        IsVisible = false;
        BorderThickness = new Thickness(0, 1, 0, 0);
        Padding = new Thickness(16, 8, 10, 8);
        this.Res(BackgroundProperty, "Bar").Res(BorderBrushProperty, "Line");
        var text = Ui.Text("", 12.5);
        var bar = new ProgressBar { Height = 5, MinHeight = 5, Maximum = 1, Margin = new Thickness(0, 6, 0, 0) };
        var stop = new Button { Content = "中止", Margin = new Thickness(14, 0, 0, 0) }.Class("plain");
        stop.Click += (_, _) => { operation.Cancel(); stop.IsEnabled = false; };
        Child = new DockPanel { Children = { stop.Dock(Dock.Right), new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { text, bar } } } };
        var started = DateTime.UtcNow;
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Normal, (_, _) =>
        {
            IsVisible |= DateTime.UtcNow - started > TimeSpan.FromMilliseconds(500);
            var p = operation.Progress;
            var known = p.TotalBytes > 0;
            bar.IsIndeterminate = !known && p.TotalItems <= 1;
            bar.Value = known ? (double)p.CompletedBytes / p.TotalBytes : p.TotalItems > 0 ? (double)p.CompletedItems / p.TotalItems : 0;
            text.Text = $"{verb}中: {p.CurrentName}（{Math.Min(p.CompletedItems + 1, p.TotalItems):N0} / {p.TotalItems:N0}）" + (known ? $" {Format.Size(p.CompletedBytes)} / {Format.Size(p.TotalBytes)}" : "");
        });
        _timer.Start();
    }

    public void Stop() => _timer.Stop();
}
