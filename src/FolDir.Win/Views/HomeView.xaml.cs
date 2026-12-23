using System.Collections.ObjectModel;
using FolDir.Win.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace FolDir.Win.Views;

public sealed partial class HomeView : UserControl
{
    private readonly ObservableCollection<Place> _folders = [];
    private readonly ObservableCollection<DrivePlace> _drives = [];

    public event Action<string, bool>? FolderInvoked;
    public event Action<DragEventArgs, string>? Dropped;

    public HomeView()
    {
        InitializeComponent();
        FolderList.ItemsSource = _folders;
        DriveList.ItemsSource = _drives;
        // 中クリックは Button が処理済みにするので、処理済みのイベントも受け取る。
        AddHandler(PointerPressedEvent, new PointerEventHandler(OnCardPointerPressed), handledEventsToo: true);
    }

    public async void Refresh()
    {
        double scale = XamlRoot?.RasterizationScale ?? 1;
        _folders.Clear();
        foreach (var (name, path, pinned) in Places.QuickAccess())
        {
            var place = new Place { Name = name, Path = path, IsPinned = pinned };
            place.LoadIcon((int)(32 * scale));
            _folders.Add(place);
        }
        var drives = await Task.Run(Places.Drives);
        _drives.Clear();
        foreach (var drive in drives)
        {
            drive.LoadIcon((int)(40 * scale));
            _drives.Add(drive);
        }
    }

    private void OnCardClick(object sender, RoutedEventArgs e) => FolderInvoked?.Invoke((string)((Button)sender).Tag, false);

    private void OnCardDragOver(object sender, DragEventArgs e) => FileDrop.Over(e, (string)((Button)sender).Tag);
    private void OnCardDrop(object sender, DragEventArgs e) => Dropped?.Invoke(e, (string)((Button)sender).Tag);

    private void OnCardPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsMiddleButtonPressed) return;
        for (var node = e.OriginalSource as DependencyObject; node is not null; node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
        {
            if (node is Button { Tag: string path })
            {
                FolderInvoked?.Invoke(path, true);
                return;
            }
        }
    }
}
