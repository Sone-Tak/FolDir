using FolDir.Core;
using FolDir.Win.Services;
using FolDir.Win.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Imaging;

namespace FolDir.Win.Views;

/// <summary>アプリを開かずに中身を確かめるための、大きなプレビュー。</summary>
public sealed partial class PreviewPanel : UserControl
{
    private const int ImagePixels = 1280, IconPixels = 256;

    private FileEntry? _entry;
    private IconRequest? _request;

    public event Action? OpenRequested;

    public PreviewPanel() => InitializeComponent();

    public bool IsOpen => Visibility == Visibility.Visible;

    public async void Show(FileEntry entry)
    {
        Visibility = Visibility.Visible;
        if (_entry == entry) return;
        _entry = entry;
        _request?.Cancel();
        _request = null;
        NameText.Text = entry.Name;
        FactsText.Text = string.Join("    ", new[] { ShellInfo.TypeName(entry), entry.IsDirectory ? "" : PathText.Size(entry.Size), PathText.Date(entry.ModifiedUtc) }.Where(t => t.Length > 0));

        bool picture = IconService.HasThumbnail(entry);
        string? text = null;
        if (!picture && !entry.IsDirectory && !entry.IsCloudOnly)
        {
            text = await Task.Run(() =>
            {
                try { return TextDecoder.ReadStart(entry.FullPath); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
            });
            if (_entry != entry) return;
        }

        BodyText.Text = text ?? "";
        TextScroller.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
        TextScroller.ChangeView(0, 0, null, disableAnimation: true);
        Picture.Source = null;
        if (text is not null) return;
        _request = IconService.Instance.Load(entry, picture ? ImagePixels : IconPixels, picture, source =>
        {
            if (_entry != entry) return;
            // 小さな画像を引き伸ばしてぼやけさせない。
            double scale = XamlRoot?.RasterizationScale ?? 1;
            var bitmap = (BitmapSource)source;
            Picture.MaxWidth = bitmap.PixelWidth / scale;
            Picture.MaxHeight = bitmap.PixelHeight / scale;
            Picture.Source = source;
        });
    }

    public void Close()
    {
        Visibility = Visibility.Collapsed;
        _request?.Cancel();
        _request = null;
        _entry = null;
        // 大きな画像を、閉じた後まで抱えておかない。
        Picture.Source = null;
        BodyText.Text = "";
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        Close();
        OpenRequested?.Invoke();
    }

    private void OnBackdropPressed(object sender, PointerRoutedEventArgs e)
    {
        e.Handled = true;
        if (ReferenceEquals(e.OriginalSource, Backdrop)) Close();
    }
}
