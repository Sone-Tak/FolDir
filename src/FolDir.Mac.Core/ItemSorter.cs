using System.Buffers;
using System.Runtime.InteropServices;

namespace ExploreMac.Core;

public static class ItemSorter
{
    /// <summary>Windows のエクスプローラーと同じく、どちらの向きでもフォルダが先。</summary>
    public static List<FileItem> Sort(List<FileItem> list, SortOrder order)
    {
        var items = CollectionsMarshal.AsSpan(list);
        var count = items.Length;
        var names = ArrayPool<ulong>.Shared.Rent(count);
        var keys = ArrayPool<ulong>.Shared.Rent(count * 2);
        var indices = ArrayPool<int>.Shared.Rent(count * 2);
        try
        {
            // まず名前順（順位と元の位置を 1 つの整数にまとめる）。名前順だけが名前を逆にする。
            var reverse = order.Key == SortKey.Name && !order.Ascending;
            for (var i = 0; i < count; i++)
            {
                var rank = items[i].NameRank;
                names[i] = (ulong)(uint)(reverse ? int.MaxValue - rank : rank) << 32 | (uint)i;
            }
            names.AsSpan(0, count).Sort();
            for (var i = 0; i < count; i++) indices[i] = (int)(uint)names[i];

            // 次に値で安定ソートする。同値内は名前の昇順のまま残る。
            var start = 0;
            if (order.Key != SortKey.Name)
            {
                var kinds = order.Key == SortKey.Kind ? KindRanks(items) : null;
                var flip = order.Ascending ? 0UL : ulong.MaxValue;
                for (var i = 0; i < count; i++)
                {
                    var item = items[indices[i]];
                    var value = order.Key switch
                    {
                        SortKey.Modified => item.Modified,
                        SortKey.Created => item.Created,
                        SortKey.Size => item.IsBrowsable ? 0 : item.Size,
                        _ => kinds![Kinds.LabelFor(item)],
                    };
                    keys[i] = Sortable(value) ^ flip;
                }
                start = RadixSort(keys, indices, count);
            }

            var result = new List<FileItem>(count);
            CollectionsMarshal.SetCount(result, count);
            var span = CollectionsMarshal.AsSpan(result);
            var written = 0;
            for (var folders = 1; folders >= 0; folders--)
                for (var i = 0; i < count; i++)
                {
                    var item = items[indices[start + i]];
                    if (item.IsBrowsable == (folders == 1)) span[written++] = item;
                }
            return result;
        }
        finally
        {
            ArrayPool<ulong>.Shared.Return(names);
            ArrayPool<ulong>.Shared.Return(keys);
            ArrayPool<int>.Shared.Return(indices);
        }
    }

    /// <summary>大小関係を保ったまま double を符号なし整数にする。</summary>
    private static ulong Sortable(double value)
    {
        var bits = BitConverter.DoubleToUInt64Bits(value + 0.0); // -0 は +0 に
        return (bits & 0x8000_0000_0000_0000) != 0 ? ~bits : bits | 0x8000_0000_0000_0000;
    }

    /// <summary>
    /// 8 ビットずつの安定な基数ソート。配列の前半と後半を交互に使い、結果の開始位置を返す。
    /// </summary>
    private static int RadixSort(ulong[] keys, int[] indices, int count)
    {
        if (count == 0) return 0;
        Span<int> histogram = stackalloc int[256];
        int source = 0, target = count;
        for (var shift = 0; shift < 64; shift += 8)
        {
            histogram.Clear();
            for (var i = 0; i < count; i++) histogram[(byte)(keys[source + i] >> shift)]++;
            if (histogram[(byte)(keys[source] >> shift)] == count) continue; // 全件同じ桁は飛ばす
            var position = target;
            for (var b = 0; b < 256; b++) (histogram[b], position) = (position, position + histogram[b]);
            for (var i = source; i < source + count; i++)
            {
                var slot = histogram[(byte)(keys[i] >> shift)]++;
                keys[slot] = keys[i];
                indices[slot] = indices[i];
            }
            (source, target) = (target, source);
        }
        return source;
    }

    private static Dictionary<string, int> KindRanks(ReadOnlySpan<FileItem> items)
    {
        var labels = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in items) labels.Add(Kinds.LabelFor(item));
        var list = labels.ToArray();
        var order = NameOrder.SortedIndices(list);
        var ranks = new Dictionary<string, int>(list.Length, StringComparer.Ordinal);
        for (var rank = 0; rank < order.Length; rank++) ranks[list[order[rank]]] = rank;
        return ranks;
    }
}
