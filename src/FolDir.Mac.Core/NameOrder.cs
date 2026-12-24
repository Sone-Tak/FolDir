using System.Buffers;
using System.Runtime.InteropServices;

namespace FolDir.Mac.Core;

/// <summary>
/// Finder と同じ名前順（file2 は file10 の前、大文字小文字を区別しない）。
/// 照合キーは名前ごとに 1 度だけ並列に作る。
/// </summary>
public static unsafe class NameOrder
{
    public static void AssignRanks(List<FileItem> items)
    {
        var order = SortedIndices(items);
        var step = int.MaxValue / (items.Count + 1);
        for (var i = 0; i < order.Length; i++) items[order[i]].NameRank = (i + 1) * step;
    }

    internal static int[] SortedIndices(List<FileItem> items)
    {
        var names = new string[items.Count];
        for (var i = 0; i < names.Length; i++) names[i] = items[i].DisplayName;
        return SortedIndices(names);
    }

    public static int[] SortedIndices(IReadOnlyList<string> names)
    {
        var count = names.Count;
        var order = new int[count];
        for (var i = 0; i < count; i++) order[i] = i;
        if (count <= 1) return order;

        var chunkCount = Math.Min(Environment.ProcessorCount, Math.Max(1, count / 512));
        var chunkSize = (count + chunkCount - 1) / chunkCount;
        var keys = (Key*)NativeMemory.AllocZeroed((nuint)count, (nuint)sizeof(Key));
        var chunkKeys = new nint[chunkCount];
        var scratch = ArrayPool<int>.Shared.Rent(count);
        try
        {
            var keysAddress = (nint)keys;
            Parallel.For(0, chunkCount, c =>
            {
                var start = Math.Min(count, c * chunkSize);
                var end = Math.Min(count, start + chunkSize);
                chunkKeys[c] = BuildKeys(names, start, end, (Key*)keysAddress);
                order.AsSpan(start, end - start).Sort(new KeyComparer((Key*)keysAddress));
            });

            // 整列済みの区間を、区間が 1 つになるまで並列に併合する。
            int[] source = order, target = scratch;
            for (var width = chunkSize; width < count; width *= 2)
            {
                Merge(source, target, count, width, new KeyComparer(keys));
                (source, target) = (target, source);
            }
            if (source != order) source.AsSpan(0, count).CopyTo(order);
            return order;
        }
        finally
        {
            ArrayPool<int>.Shared.Return(scratch);
            foreach (var block in chunkKeys) NativeMemory.Free((void*)block);
            NativeMemory.Free(keys);
        }
    }

    private static void Merge(int[] source, int[] target, int count, int width, KeyComparer comparer)
    {
        var pairs = (int)((count + 2L * width - 1) / (2L * width));
        // 組が少ない段では 1 組を分割して、全コアを使う。
        var parts = Math.Max(1, Environment.ProcessorCount / pairs);
        Parallel.For(0, pairs * parts, job =>
        {
            var low = job / parts * 2 * width;
            var middle = Math.Min(count, low + width);
            var high = Math.Min(count, middle + width);
            ReadOnlySpan<int> left = source.AsSpan(low, middle - low);
            ReadOnlySpan<int> right = source.AsSpan(middle, high - middle);
            var total = high - low;
            var from = (int)((long)total * (job % parts) / parts);
            var to = (int)((long)total * (job % parts + 1) / parts);
            var a = Split(left, right, from, comparer);
            var b = from - a;
            for (var i = from; i < to; i++)
            {
                if (a < left.Length && (b >= right.Length || comparer.Compare(left[a], right[b]) < 0))
                    target[low + i] = left[a++];
                else
                    target[low + i] = right[b++];
            }
        });
    }

    /// <summary>併合結果の先頭 <paramref name="taken"/> 件のうち、左の区間から来る件数。</summary>
    private static int Split(ReadOnlySpan<int> left, ReadOnlySpan<int> right, int taken, KeyComparer comparer)
    {
        int low = Math.Max(0, taken - right.Length), high = Math.Min(taken, left.Length);
        while (low < high)
        {
            var a = (low + high) / 2;
            if (comparer.Compare(left[a], right[taken - a - 1]) < 0) low = a + 1;
            else high = a;
        }
        return low;
    }

    private struct Key
    {
        public uint* Data;
        public int Length;
    }

    /// <summary>区間 1 つ分のキーを 1 個のブロックに作り、そのブロックを返す。</summary>
    private static nint BuildKeys(IReadOnlyList<string> names, int start, int end, Key* keys)
    {
        nint collator = 0;
        if (CoreServices.UCCreateCollator(0, 0, CoreServices.CollateOptions, &collator) != 0) collator = 0;
        nuint capacity = (nuint)Math.Max(1, end - start) * 40 + 2048, used = 0;
        var block = (uint*)NativeMemory.Alloc(capacity, sizeof(uint));
        try
        {
            for (var i = start; i < end; i++)
            {
                var name = names[i];
                var needed = (nuint)name.Length * 8 + 64;
                if (capacity - used < needed)
                {
                    capacity = capacity * 2 + needed;
                    block = (uint*)NativeMemory.Realloc(block, capacity * sizeof(uint));
                }
                nuint length = 0;
                if (collator != 0)
                {
                    fixed (char* text = name)
                    {
                        if (CoreServices.UCGetCollationKey(
                                collator, text, (nuint)name.Length, capacity - used, &length, block + used) != 0)
                            length = 0;
                    }
                }
                // ブロックは移動しうるので、まず位置を記録する。
                keys[i].Data = (uint*)used;
                keys[i].Length = (int)length;
                used += length;
            }
            for (var i = start; i < end; i++) keys[i].Data = block + (nuint)keys[i].Data;
        }
        finally
        {
            if (collator != 0) CoreServices.UCDisposeCollator(&collator);
        }
        return (nint)block;
    }

    private readonly struct KeyComparer(Key* keys) : IComparer<int>
    {
        private readonly Key* _keys = keys;

        public int Compare(int a, int b)
        {
            Key x = _keys[a], y = _keys[b];
            int result = 0;
            byte equivalent = 0;
            if (x.Length == 0 || y.Length == 0)
                result = Math.Sign(x.Length - y.Length);
            else
                CoreServices.UCCompareCollationKeys(
                    x.Data, (nuint)x.Length, y.Data, (nuint)y.Length, &equivalent, &result);
            return result != 0 ? result : a - b;
        }
    }
}
