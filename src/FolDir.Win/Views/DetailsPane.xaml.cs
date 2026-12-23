using FolDir.Core;
using FolDir.Win.Services;
using FolDir.Win.Shell;
using Microsoft.UI.Xaml.Controls;

namespace FolDir.Win.Views;

public sealed partial class DetailsPane : UserControl
{
    private IconRequest? _request;

    public DetailsPane() => InitializeComponent();

    public void Show(IReadOnlyList<FileEntry> selection)
    {
        _request?.Cancel();
        _request = null;
        if (selection.Count != 1)
        {
            Preview.Source = null;
            NameText.Text = selection.Count == 0 ? "項目を選択すると、詳細が表示されます。" : $"{selection.Count:N0} 個の項目を選択中";
            Labels.Text = selection.Count == 0 ? "" : "合計サイズ";
            Values.Text = selection.Count == 0 ? "" : PathText.Size(selection.Sum(e => e.Size));
            return;
        }

        var entry = selection[0];
        NameText.Text = entry.Name;
        var rows = new List<(string Label, string Value)> { ("種類", ShellInfo.TypeName(entry)) };
        if (!entry.IsDirectory) rows.Add(("サイズ", PathText.Size(entry.Size)));
        rows.Add(("更新日時", PathText.Date(entry.ModifiedUtc)));
        rows.Add(("作成日時", PathText.Date(entry.CreatedUtc)));
        Labels.Text = string.Join('\n', rows.Select(r => r.Label));
        Values.Text = string.Join('\n', rows.Select(r => r.Value));
        _request = IconService.Instance.Load(entry, 256, thumbnail: true, image => Preview.Source = image);
    }
}
