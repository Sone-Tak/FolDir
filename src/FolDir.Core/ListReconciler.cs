namespace FolDir.Core;

/// <summary>
/// 表示中の一覧を最新の内容に近づける。全件を入れ替えないので、選択とスクロール位置が保たれる。
/// </summary>
public static class ListReconciler
{
    /// <returns>変更が <paramref name="maxEdits"/> を超えたら false。呼び出し側で全件を入れ替える。</returns>
    public static bool TryApply(IList<FileEntry> current, List<FileEntry> next, int maxEdits, Action<FileEntry> updated)
    {
        var nextNames = new HashSet<string>(next.Count, StringComparer.Ordinal);
        foreach (var e in next) nextNames.Add(e.Name);
        var currentNames = new HashSet<string>(current.Count, StringComparer.Ordinal);
        int removals = 0;
        foreach (var e in current)
        {
            currentNames.Add(e.Name);
            if (!nextNames.Contains(e.Name)) removals++;
        }
        int additions = 0;
        foreach (var e in next) if (!currentNames.Contains(e.Name)) additions++;
        int edits = removals + additions;
        if (edits > maxEdits) return false;

        for (int i = current.Count - 1; i >= 0 && removals > 0; i--)
        {
            if (nextNames.Contains(current[i].Name)) continue;
            current.RemoveAt(i);
            removals--;
        }

        for (int i = 0; i < next.Count; i++)
        {
            var target = next[i];
            if (i < current.Count && current[i].Name == target.Name)
            {
                Update(current[i], target);
                continue;
            }
            if (!currentNames.Contains(target.Name))
            {
                current.Insert(i, target);
                continue;
            }
            // 更新日時などが変わって並び順が動いた項目。
            if (++edits > maxEdits) return false;
            int from = i + 1;
            while (current[from].Name != target.Name) from++;
            var moved = current[from];
            current.RemoveAt(from);
            Update(moved, target);
            current.Insert(i, moved);
        }
        return true;

        void Update(FileEntry old, FileEntry latest)
        {
            if (old.HasSameMetadata(latest)) return;
            old.UpdateFrom(latest);
            updated(old);
        }
    }
}
