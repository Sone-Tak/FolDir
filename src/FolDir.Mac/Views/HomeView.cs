using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ExploreMac.App.Controls;
using ExploreMac.App.Services;
using ExploreMac.Platform;

namespace ExploreMac.App.Views;

/// <summary>最初の画面。よく使うフォルダと、ドライブの空き容量を並べる。</summary>
internal sealed class HomeView : ScrollViewer
{
    private readonly StackPanel _body = new() { Margin = new Thickness(28, 22, 28, 32), Spacing = 12 };
    public event Action<string>? NavigateRequested;
    public event Action<string>? NewTabRequested;
    public Action<Control, string>? RegisterDropTarget { get; set; }

    public HomeView()
    {
        Content = _body;
        this.Res(BackgroundProperty, "Surface");
        void Update() { if (IsVisible) Rebuild(); }
        AttachedToVisualTree += (_, _) => { Settings.PinsChanged += Update; Drives.Changed += Update; };
        DetachedFromVisualTree += (_, _) => { Settings.PinsChanged -= Update; Drives.Changed -= Update; };
    }

    public void Rebuild()
    {
        _body.Children.Clear();
        _body.Children.Add(Ui.Text("フォルダ", 15, weight: FontWeight.SemiBold));
        var folders = new WrapPanel { Margin = new Thickness(-10, 0, 0, 14) };
        foreach (var pin in Settings.Data.Pins!.Where(Directory.Exists)) folders.Children.Add(FolderTile(pin));
        _body.Children.Add(folders);
        _body.Children.Add(Ui.Text("ドライブ", 15, weight: FontWeight.SemiBold));
        var drives = new WrapPanel { Margin = new Thickness(-10, 0, 0, 0) };
        foreach (var volume in Drives.List) drives.Children.Add(DriveTile(volume));
        _body.Children.Add(drives);
    }

    private Control FolderTile(string path)
    {
        var name = Ui.Text(Places.Name(path));
        name.HorizontalAlignment = HorizontalAlignment.Center;
        return Tile(path, 124, new StackPanel
        {
            Spacing = 6,
            Children = { new Image { Width = 68, Height = 68, Source = FolderArt.Get(136, Places.SpecialGlyph(path)) }, name },
        });
    }

    private Control DriveTile(VolumeInfo volume)
    {
        var used = volume.TotalBytes > 0 ? 1 - (double)volume.FreeBytes / volume.TotalBytes : 0;
        var bar = new Grid { Height = 8, Margin = new Thickness(0, 2), ColumnDefinitions = new ColumnDefinitions($"{Star(used)}*,{Star(1 - used)}*") };
        static string Star(double v) => Math.Max(.001, v).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
        var track = new Border { CornerRadius = new CornerRadius(4) }.Res(Border.BackgroundProperty, "Track");
        Grid.SetColumnSpan(track, 2);
        bar.Children.Add(track);
        // 残りが 1 割を切ったら色で知らせる。
        bar.Children.Add(new Border { CornerRadius = new CornerRadius(4) }.Res(Border.BackgroundProperty, used > .9 ? "Danger" : "Accent"));
        var text = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Text(volume.Name, weight: FontWeight.Medium), bar, Ui.Text($"空き {Format.Size(volume.FreeBytes)} / {Format.Size(volume.TotalBytes)}", 12, "TextSub") } };
        var icon = new Image { Width = 48, Height = 48, Margin = new Thickness(0, 0, 14, 0) };
        void Set() => icon.Source = ImageStore.IconForPath(volume.Path, 96);
        Set();
        icon.AttachedToVisualTree += (_, _) => ImageStore.Changed += Set;
        icon.DetachedFromVisualTree += (_, _) => ImageStore.Changed -= Set;
        return Tile(volume.Path, 316, new DockPanel { Children = { icon.Dock(Dock.Left), text } });
    }

    private Border Tile(string path, double width, Control content)
    {
        var tile = new Border { Width = width, Padding = new Thickness(12, 10), CornerRadius = new CornerRadius(8), Child = content, Focusable = true }.Class("tile");
        Avalonia.Automation.AutomationProperties.SetName(tile, Places.Name(path));
        tile.PointerPressed += (_, e) =>
        {
            var p = e.GetCurrentPoint(tile).Properties;
            if (p.IsMiddleButtonPressed || p.IsLeftButtonPressed && e.KeyModifiers.HasFlag(KeyModifiers.Meta)) NewTabRequested?.Invoke(path);
            else if (p.IsLeftButtonPressed && e.ClickCount == 2) NavigateRequested?.Invoke(path);
        };
        tile.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; NavigateRequested?.Invoke(path); } };
        RegisterDropTarget?.Invoke(tile, path);
        return tile;
    }
}
