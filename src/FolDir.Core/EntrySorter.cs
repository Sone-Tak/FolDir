using System.Globalization;

namespace FolDir.Core;

public enum SortColumn { Name, Modified, Type, Size, Created }

public static class EntrySorter
{
    // "file2" を "file10" より前に並べる、エクスプローラーと同じ自然順。
    private const CompareOptions NameOptions =
        CompareOptions.IgnoreCase | CompareOptions.IgnoreKanaType | CompareOptions.IgnoreWidth | CompareOptions.NumericOrdering;

    public static IComparer<string> NameComparer { get; } =
        Comparer<string>.Create((a, b) => CultureInfo.CurrentCulture.CompareInfo.Compare(a, b, NameOptions));

    public static List<FileEntry> Sort(
        List<FileEntry> entries, SortColumn column, bool descending, Func<FileEntry, string> typeName, CancellationToken ct = default)
    {
        int n = entries.Count;
        if (n < 2) return entries;

        // 文化圏依存の比較は重いので、比較キーを並列に一度だけ作り、並べ替え中はバイト比較で済ませる。
        var compare = CultureInfo.CurrentCulture.CompareInfo;
        var rows = new Row[n];
        void Fill(int i)
        {
            var e = entries[i];
            rows[i] = new Row(e, compare.GetSortKey(e.Name, NameOptions).KeyData, column == SortColumn.Type ? typeName(e) : "");
        }
        if (n < 1000) for (int i = 0; i < n; i++) Fill(i);
        else Parallel.For(0, n, new ParallelOptions { CancellationToken = ct }, Fill);

        int sign = descending ? -1 : 1;
        Array.Sort(rows, (a, b) =>
        {
            if (a.Entry.IsDirectory != b.Entry.IsDirectory) return a.Entry.IsDirectory ? -1 : 1;
            int c = column switch
            {
                SortColumn.Modified => a.Entry.ModifiedUtc.CompareTo(b.Entry.ModifiedUtc),
                SortColumn.Created => a.Entry.CreatedUtc.CompareTo(b.Entry.CreatedUtc),
                SortColumn.Size => a.Entry.Size.CompareTo(b.Entry.Size),
                SortColumn.Type => string.Compare(a.Type, b.Type, StringComparison.CurrentCultureIgnoreCase),
                _ => 0,
            };
            if (c != 0) return c * sign;
            c = a.Key.AsSpan().SequenceCompareTo(b.Key);
            if (c == 0) c = string.CompareOrdinal(a.Entry.Name, b.Entry.Name);
            return column == SortColumn.Name ? c * sign : c;
        });
        ct.ThrowIfCancellationRequested();

        var result = new List<FileEntry>(n);
        foreach (var row in rows) result.Add(row.Entry);
        return result;
    }

    private readonly record struct Row(FileEntry Entry, byte[] Key, string Type);
}
