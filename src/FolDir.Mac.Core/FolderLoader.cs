namespace FolDir.Mac.Core;

public static class FolderLoader
{
    // ローカライズ名の問い合わせは 1 件ずつ高くつくので、必要なフォルダに限る。
    private static readonly HashSet<string> LocalizedParents = MakeLocalizedParents();

    private static HashSet<string> MakeLocalizedParents()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return new(StringComparer.Ordinal)
        {
            "/", "/Users", "/Applications", "/Applications/Utilities", "/System/Applications",
            "/System/Applications/Utilities", home, home + "/Applications",
        };
    }

    /// <summary>このフォルダの中には、「デスクトップ」のように実際の名前と違う表示名を持つ項目がある。</summary>
    public static bool HasLocalizedNames(string folder) => LocalizedParents.Contains(folder);

    /// <param name="previous">
    /// 前に読んだときの結果。変わっていない項目は同じインスタンスを返すので、項目ごとに覚えた文字やアイコンがそのまま使える。
    /// </param>
    public static List<FileItem> Load(string path, CancellationToken ct = default, IReadOnlyList<FileItem>? previous = null)
    {
        using var context = new ReadContext();
        var items = new List<FileItem>();
        context.Read(path, items, ct);
        // Finder は /Applications の中にシステムのアプリも並べる。
        if (path is "/Applications" or "/Applications/Utilities")
        {
            var names = items.Select(i => i.Name).ToHashSet(StringComparer.Ordinal);
            var system = new List<FileItem>();
            try
            {
                context.Read("/System" + path, system, ct);
                items.AddRange(system.Where(i => !names.Contains(i.Name)));
            }
            catch (ReadException) { }
        }
        var reused = previous is { Count: > 0 } ? Reuse(items, previous) : null;
        if (LocalizedParents.Contains(path))
        {
            var services = SystemServices.Current;
            foreach (var item in items)
            {
                ct.ThrowIfCancellationRequested();
                if (!item.IsDirectory || item.IsHidden || reused?.Contains(item) == true) continue;
                var shown = services.DisplayName(item.Path);
                if (shown != item.Name) item.LocalizedNameValue = shown;
            }
        }
        ct.ThrowIfCancellationRequested();
        if (reused is null) NameOrder.AssignRanks(items);
        else if (reused.Count < items.Count) RankNew(items, reused);
        return items;
    }

    /// <summary>
    /// 変わっていない項目を前のインスタンスに置き換え、置き換えたものを返す。大きく変わっていたら何もせず null を返す。
    /// どちらもディスクから読んだ順に並んでいるので、少しの増減なら順に突き合わせるだけで見つかる。
    /// </summary>
    private static HashSet<FileItem>? Reuse(List<FileItem> items, IReadOnlyList<FileItem> previous)
    {
        const int reach = 32;
        var matches = new FileItem?[items.Count];
        int from = 0, missed = 0;
        for (var i = 0; i < items.Count; i++)
        {
            var end = Math.Min(previous.Count, from + reach);
            var at = from;
            while (at < end && previous[at].Name != items[i].Name) at++;
            if (at == end)
            {
                if (++missed > 256 + items.Count / 8) return null;
                continue;
            }
            if (items[i].IsSameAs(previous[at])) matches[i] = previous[at];
            from = at + 1;
        }
        var reused = new HashSet<FileItem>(items.Count);
        for (var i = 0; i < matches.Length; i++)
            if (matches[i] is { } same) { items[i] = same; reused.Add(same); }
        return reused;
    }

    /// <summary>
    /// 増えた項目だけに順位を付ける。使い回した項目は画面側も参照しているので書き換えず、
    /// 前後の順位の間を割り当てる。間が足りなければ、すべてを新しいインスタンスにして付け直す。
    /// </summary>
    private static void RankNew(List<FileItem> items, HashSet<FileItem> reused)
    {
        var order = NameOrder.SortedIndices(items);
        var below = -1;
        for (var i = 0; i < order.Length;)
        {
            if (reused.Contains(items[order[i]])) { below = items[order[i++]].NameRank; continue; }
            var end = i;
            while (end < order.Length && !reused.Contains(items[order[end]])) end++;
            long above = end < order.Length ? items[order[end]].NameRank : int.MaxValue;
            var step = (above - below) / (end - i + 1);
            if (step < 1)
            {
                for (var n = 0; n < items.Count; n++) if (reused.Contains(items[n])) items[n] = items[n].Copy();
                NameOrder.AssignRanks(items);
                return;
            }
            for (var n = 1; i < end; i++, n++) items[order[i]].NameRank = (int)(below + step * n);
        }
    }
}
