using System.IO.Enumeration;
using System.Runtime.InteropServices;
using System.Threading.Channels;

namespace FolDir.Core;

/// <summary>
/// 列挙 API が返す情報だけで一覧を作る。FileInfo を使わないので、項目ごとの追加 I/O が発生しない。
/// </summary>
public static class DirectoryReader
{
    public static List<FileEntry> Read(string directory, bool includeHidden, CancellationToken ct = default)
    {
        var items = new FileSystemEnumerable<FileEntry>(
            directory,
            (ref FileSystemEntry e) => Create(ref e, directory),
            new EnumerationOptions { AttributesToSkip = Skip(includeHidden), IgnoreInaccessible = false, BufferSize = 65536 });

        var result = new List<FileEntry>(256);
        foreach (var item in items)
        {
            ct.ThrowIfCancellationRequested();
            result.Add(item);
        }
        return result;
    }

    /// <summary>サブフォルダー名だけを返す。アクセスできない場合は空。</summary>
    public static List<string> ReadFolderNames(string directory, bool includeHidden)
    {
        try
        {
            var names = new FileSystemEnumerable<string>(
                directory,
                (ref FileSystemEntry e) => e.FileName.ToString(),
                new EnumerationOptions { AttributesToSkip = Skip(includeHidden) })
            {
                ShouldIncludePredicate = (ref FileSystemEntry e) => e.IsDirectory,
            }.ToList();
            names.Sort(EntrySorter.NameComparer);
            return names;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return [];
        }
    }

    /// <summary>サブフォルダーも含めて名前で検索し、見つかった順に小分けで返す。</summary>
    public static async IAsyncEnumerable<List<FileEntry>> SearchAsync(
        string directory, string query, bool includeHidden,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        var found = Channel.CreateUnbounded<FileEntry>(new() { SingleReader = true });
        var worker = Task.Run(async () =>
        {
            Exception? error = null;
            try
            {
                await SearchFoldersAsync(directory, query, includeHidden, found.Writer, ct);
            }
            catch (Exception ex)
            {
                error = ex;
            }
            found.Writer.Complete(error);
        }, CancellationToken.None);

        while (await found.Reader.WaitToReadAsync(ct))
        {
            // 1 件ずつ UI に渡すと描画が詰まるので、少しためてから渡す。
            await Task.Delay(60, ct);
            var batch = new List<FileEntry>();
            while (batch.Count < 500 && found.Reader.TryRead(out var entry))
            {
                batch.Add(entry);
            }
            yield return batch;
        }
        await worker;
    }

    // 時間の大半はフォルダーを開く待ち時間なので、複数のフォルダーを同時に調べる。
    private static async Task SearchFoldersAsync(
        string root, string query, bool includeHidden, ChannelWriter<FileEntry> found, CancellationToken ct)
    {
        var matcher = new NameMatcher(query);
        var folders = Channel.CreateUnbounded<string>();
        folders.Writer.TryWrite(root);
        int pending = 1; // 見つかったが、まだ調べ終えていないフォルダーの数。

        var workers = Enumerable.Range(0, Math.Clamp(Environment.ProcessorCount, 2, 8)).Select(_ => Task.Run(async () =>
        {
            await foreach (var folder in folders.Reader.ReadAllAsync(ct))
            {
                try
                {
                    foreach (var entry in EnumerateMatches(folder, matcher, includeHidden, AddFolder, ct)) found.TryWrite(entry);
                }
                catch (Exception ex) when (folder != root && ex is (IOException or UnauthorizedAccessException))
                {
                    // 途中のフォルダーが読めなくても、残りの検索は続ける。
                }
                finally
                {
                    if (Interlocked.Decrement(ref pending) == 0) folders.Writer.TryComplete();
                }
            }
        }, ct));
        await Task.WhenAll(workers);

        void AddFolder(string path)
        {
            Interlocked.Increment(ref pending);
            folders.Writer.TryWrite(path);
        }
    }

    private static FileSystemEnumerable<FileEntry> EnumerateMatches(
        string directory, NameMatcher matcher, bool includeHidden, Action<string> addFolder, CancellationToken ct)
    {
        return new FileSystemEnumerable<FileEntry>(
            directory,
            (ref FileSystemEntry e) => Create(ref e, directory),
            new EnumerationOptions { AttributesToSkip = Skip(includeHidden), IgnoreInaccessible = false })
        {
            ShouldIncludePredicate = (ref FileSystemEntry e) =>
            {
                ct.ThrowIfCancellationRequested();
                if (e.IsDirectory && !IsLink(e.Attributes))
                {
                    addFolder(Path.Join(directory, e.FileName));
                }
                return matcher.Matches(e.FileName);
            },
        };
    }

    /// <summary>中に入っているファイルの合計サイズ。読めないフォルダーは数えない。</summary>
    public static long Measure(string directory, CancellationToken ct = default)
    {
        long total = 0;
        try
        {
            var sizes = new FileSystemEnumerable<long>(
                directory,
                (ref FileSystemEntry e) => e.IsDirectory ? 0 : e.Length,
                new EnumerationOptions { AttributesToSkip = 0, RecurseSubdirectories = true, BufferSize = 65536 })
            {
                ShouldRecursePredicate = (ref FileSystemEntry e) => !IsLink(e.Attributes),
            };
            foreach (long size in sizes)
            {
                ct.ThrowIfCancellationRequested();
                total += size;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return total;
    }

    // ジャンクションをたどると循環することがある。
    private static bool IsLink(FileAttributes a) => (a & FileAttributes.ReparsePoint) != 0 && !IsCloudFolder(a);

    // OneDrive のフォルダーも ReparsePoint なので、リンクとは区別して検索対象に残す。
    private static bool IsCloudFolder(FileAttributes a) => ((int)a & 0x00580000) != 0;

    private static FileAttributes Skip(bool includeHidden) =>
        includeHidden ? 0 : FileAttributes.Hidden | (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? FileAttributes.System : 0);

    private static FileEntry Create(ref FileSystemEntry e, string directory) =>
        new(e.FileName.ToString(), directory, e.Attributes, e.IsDirectory ? 0 : e.Length,
            e.LastWriteTimeUtc.UtcDateTime, e.CreationTimeUtc.UtcDateTime);
}
