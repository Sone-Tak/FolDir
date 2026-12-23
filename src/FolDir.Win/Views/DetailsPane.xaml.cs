using FolDir.Core;
using FolDir.Win.Services;
using FolDir.Win.Shell;
using FolDir.Win.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace FolDir.Win.Views;

public sealed partial class DetailsPane : UserControl
{
    private IconRequest? _request;
    private CancellationTokenSource _measure = new();
    private List<FileEntry> _shown = [];
    private string _shownState = "";

    public DetailsPane() => InitializeComponent();

    public void Show(List<FileEntry> selection, TabViewModel tab)
    {
        // 件数の変化などで何度も呼ばれる。同じ内容なら、フォルダーを数え直さない。
        string state = $"{tab.Path}|{tab.Branch?.Name}|{tab.Branches.Count}|{(selection.Count == 0 ? tab.Items.Count : 0)}|{(selection.Count == 1 ? selection[0].ModifiedUtc.Ticks : 0)}";
        if (state == _shownState && selection.SequenceEqual(_shown)) return;
        (_shown, _shownState) = (selection, state);
        _request?.Cancel();
        _request = null;
        _measure.Cancel();
        _measure = new();

        var rows = new List<(string Label, string Value)>();
        bool measure = false;
        if (selection.Count == 1)
        {
            var entry = selection[0];
            NameText.Text = entry.Name;
            rows.Add(("種類", ShellInfo.TypeName(entry)));
            rows.Add(("サイズ", entry.IsDirectory ? "計算中…" : PathText.Size(entry.Size)));
            measure = entry.IsDirectory;
            rows.Add(("更新日時", PathText.Date(entry.ModifiedUtc)));
            rows.Add(("作成日時", PathText.Date(entry.CreatedUtc)));
            if (tab.Branches.TryGetValue(entry.FullPath, out var branch)) rows.Add(("ブランチ", branch));
            rows.Add(("場所", entry.Directory));
            _request = IconService.Instance.Load(entry, 256, thumbnail: true, image => Preview.Source = image);
        }
        else if (selection.Count > 1)
        {
            NameText.Text = $"{selection.Count:N0} 個の項目を選択中";
            measure = selection.Any(e => e.IsDirectory);
            rows.Add(("合計サイズ", measure ? "計算中…" : PathText.Size(selection.Sum(e => e.Size))));
            Preview.Source = null;
        }
        else if (tab.IsHome)
        {
            NameText.Text = "項目を選択すると、詳細が表示されます。";
            Preview.Source = null;
        }
        else
        {
            NameText.Text = tab.Title;
            rows.Add(("項目", $"{tab.Items.Count:N0} 個"));
            if (tab.Branch is { } here) rows.Add((here.IsDetached ? "コミット" : "ブランチ", here.Name));
            rows.Add(("場所", tab.Path));
            _request = IconService.Instance.LoadPath(tab.Path, 256, image => Preview.Source = image);
        }
        ShowRows(rows);
        if (measure) _ = MeasureAsync(selection, rows, _measure.Token);
    }

    private void ShowRows(List<(string Label, string Value)> rows)
    {
        Labels.Text = string.Join('\n', rows.Select(r => r.Label));
        Values.Text = string.Join('\n', rows.Select(r => r.Value));
        ToolTipService.SetToolTip(Values, rows.Count > 0 ? rows[^1].Value : null);
    }

    /// <summary>フォルダーの中まで数えた合計を出す。選択が変わったら途中でやめる。</summary>
    private async Task MeasureAsync(List<FileEntry> selection, List<(string Label, string Value)> rows, CancellationToken ct)
    {
        try
        {
            // 矢印キーで素早く移動している間は、数え始めない。
            await Task.Delay(200, ct);
            long total = await Task.Run(() => selection.Sum(e => e.IsDirectory ? DirectoryReader.Measure(e.FullPath, ct) : e.Size), ct);
            if (ct.IsCancellationRequested) return;
            int row = rows.FindIndex(r => r.Label.EndsWith("サイズ", StringComparison.Ordinal));
            rows[row] = (rows[row].Label, PathText.Size(total));
            ShowRows(rows);
        }
        catch (OperationCanceledException)
        {
        }
    }
}
