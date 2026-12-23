using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ExploreMac.App.Controls;
using ExploreMac.App.Models;
using ExploreMac.App.Services;
using ExploreMac.Core;

namespace ExploreMac.App.Views;

/// <summary>選んだ項目のプレビューと情報。</summary>
internal sealed class DetailsPane : Border
{
    private readonly Image _image = new() { MaxHeight = 220, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
    private readonly TextBlock _title = Ui.Text("", 15, weight: FontWeight.SemiBold);
    private readonly TextBlock _subtitle = Ui.Text("", 12.5, "TextSub");
    private readonly StackPanel _facts = new() { Spacing = 10 };
    private readonly DispatcherTimer _delay;
    private BrowserTab? _tab;
    private FileItem? _item;
    private FolderWalker? _walker;

    public DetailsPane()
    {
        BorderThickness = new Thickness(1, 0, 0, 0);
        this.Res(BorderBrushProperty, "Line").Res(BackgroundProperty, "Surface");
        _title.TextWrapping = TextWrapping.Wrap;
        _title.MaxLines = 4;
        _title.TextAlignment = _subtitle.TextAlignment = TextAlignment.Center;
        RenderOptions.SetBitmapInterpolationMode(_image, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
        Child = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(18, 24, 18, 24), Spacing = 6,
                Children = { new Border { Child = _image, MinHeight = 96, Margin = new Thickness(0, 0, 0, 12) }, _title, _subtitle, new Border { Child = _facts, Margin = new Thickness(0, 18, 0, 0) } },
            },
        };
        // 矢印キーで素早く移動している間は作り直さない。
        _delay = new DispatcherTimer(TimeSpan.FromMilliseconds(70), DispatcherPriority.Background, (_, _) => Build());
        _delay.Stop();
        void Update() { if (IsVisible) UpdateImage(); }
        AttachedToVisualTree += (_, _) => ImageStore.Changed += Update;
        DetachedFromVisualTree += (_, _) => ImageStore.Changed -= Update;
    }

    public void Show(BrowserTab tab)
    {
        _tab = tab;
        if (!IsVisible) return;
        _delay.Stop();
        _delay.Start();
    }

    private void Build()
    {
        _delay.Stop();
        _walker?.Cancel();
        _facts.Children.Clear();
        _item = null;
        if (_tab is not { } tab) return;
        // 大量に選んだときは、項目の一覧を作らずに合計だけを出す。
        var count = tab.Selection.Count;
        IReadOnlyList<FileItem> selected = count <= 200 ? tab.Selected : [];
        if (count == 1)
        {
            var item = _item = selected[0];
            _title.Text = item.DisplayName;
            _subtitle.Text = Kinds.LabelFor(item);
            if (item.IsDirectory) MeasureSize([item]); else Fact("サイズ", Format.Size(item.Size));
            Fact("更新日時", Format.Date(item.Modified));
            Fact("作成日時", Format.Date(item.Created));
            if (tab.Branches.TryGetValue(item.Path, out var branch)) Fact("ブランチ", branch);
            Fact("場所", item.Directory);
        }
        else if (count > 1)
        {
            _title.Text = $"{count:N0} 個の項目を選択中";
            _subtitle.Text = "";
            if (count <= 200) MeasureSize(selected);
            else Fact("ファイルの合計", Format.Size(tab.SelectedFileSize().Size));
        }
        else
        {
            _title.Text = tab.Title;
            _subtitle.Text = tab.IsHome ? "" : $"{tab.Items.Count:N0} 個の項目";
            if (tab.Branch is { } here) Fact(here.IsDetached ? "コミット" : "ブランチ", here.Name);
            if (!tab.IsHome) Fact("場所", tab.Location);
        }
        UpdateImage();
    }

    private void UpdateImage()
    {
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 2;
        if (_item is { } item)
        {
            var preview = ImageStore.HasThumbnail(item) ? ImageStore.Thumbnail(item, (int)(256 * scale), () => _item == item) : null;
            _image.Source = preview ?? ImageStore.Icon(item, (int)(96 * scale));
            _image.MaxWidth = preview is null ? 96 : 230;
        }
        else
        {
            _image.MaxWidth = 96;
            _image.Source = _tab is null || _tab.IsHome ? null : FolderArt.Get((int)(96 * scale), Places.SpecialGlyph(_tab.Location));
        }
    }

    private TextBlock Fact(string label, string value)
    {
        var text = Ui.Text(value, 13);
        text.TextWrapping = TextWrapping.Wrap;
        text.LineHeight = 18;
        _facts.Children.Add(new StackPanel { Spacing = 2, Children = { Ui.Text(label, 11.5, "TextSub"), text } });
        return text;
    }

    /// <summary>フォルダの中身を数えて合計を出す。選択が変わったら途中でやめる。</summary>
    private void MeasureSize(IReadOnlyList<FileItem> items)
    {
        var text = Fact("サイズ", "計算中…");
        var walker = _walker = new FolderWalker();
        Task.Run(() =>
        {
            long total = 0;
            foreach (var item in items)
            {
                if (walker.IsCancelled) return;
                total += item.IsDirectory ? FileOps.SizeOf(item.Path, walker) : item.Size;
            }
            if (!walker.IsCancelled) Dispatcher.UIThread.Post(() => text.Text = Format.Size(total));
        });
    }
}
