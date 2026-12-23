using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.InteropServices;
using FolDir.Core;
using Microsoft.UI.Xaml.Data;

namespace FolDir.Win.ViewModels;

/// <summary>
/// 一覧の項目と、その選択状態。
/// 選択を ListView に任せると、数万件の選択を解除するときに 10 秒以上固まる。
/// ISelectionInfo を実装すると、ListView は選択を範囲だけで伝えてくるので、件数によらずすぐ終わる。
/// </summary>
public sealed partial class EntryCollection : ObservableCollection<FileEntry>, ISelectionInfo
{
    private readonly List<bool> _selected = [];

    /// <summary>選択状態が変わった。</summary>
    public event Action? SelectionChanged;

    public void ReplaceAll(List<FileEntry> entries)
    {
        Items.Clear();
        ((List<FileEntry>)Items).AddRange(entries);
        _selected.Clear();
        CollectionsMarshal.SetCount(_selected, entries.Count);
        CollectionsMarshal.AsSpan(_selected).Clear();
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        SelectionChanged?.Invoke();
    }

    public List<FileEntry> SelectedEntries()
    {
        var result = new List<FileEntry>();
        for (int i = 0; i < _selected.Count; i++) if (_selected[i]) result.Add(this[i]);
        return result;
    }

    public int FirstSelectedIndex => _selected.IndexOf(true);

    public void SelectRange(ItemIndexRange range) => Set(range, true);
    public void DeselectRange(ItemIndexRange range) => Set(range, false);
    public bool IsSelected(int index) => index >= 0 && index < _selected.Count && _selected[index];

    public IReadOnlyList<ItemIndexRange> GetSelectedRanges()
    {
        var ranges = new List<ItemIndexRange>();
        for (int i = 0; i < _selected.Count; i++)
        {
            if (!_selected[i]) continue;
            int start = i;
            while (i < _selected.Count && _selected[i]) i++;
            ranges.Add(new ItemIndexRange(start, (uint)(i - start)));
        }
        return ranges;
    }

    private void Set(ItemIndexRange range, bool value)
    {
        int first = Math.Max(range.FirstIndex, 0), last = Math.Min(range.LastIndex, _selected.Count - 1);
        if (last < first) return;
        CollectionsMarshal.AsSpan(_selected)[first..(last + 1)].Fill(value);
        SelectionChanged?.Invoke();
    }

    protected override void InsertItem(int index, FileEntry item)
    {
        _selected.Insert(index, false);
        base.InsertItem(index, item);
    }

    protected override void RemoveItem(int index)
    {
        bool wasSelected = _selected[index];
        _selected.RemoveAt(index);
        base.RemoveItem(index);
        if (wasSelected) SelectionChanged?.Invoke();
    }
}
