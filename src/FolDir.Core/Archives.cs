using System.IO.Compression;
using System.Text;

namespace FolDir.Core;

/// <summary>ZIP の作成と展開。作りかけのファイルは、中止や失敗のときに残さない。</summary>
public static class Archives
{
    /// <summary>同じフォルダーにある項目を 1 つの ZIP にまとめ、できたファイルのパスを返す。</summary>
    public static string Compress(IReadOnlyList<string> sources, CancellationToken ct = default)
    {
        string directory = Path.GetDirectoryName(sources[0])!;
        string name = sources.Count > 1 ? "アーカイブ" : Directory.Exists(sources[0]) ? Path.GetFileName(sources[0]) : Path.GetFileNameWithoutExtension(sources[0]);
        string staging = Path.Join(directory, $".foldir-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var zip = new ZipArchive(new FileStream(staging, FileMode.CreateNew), ZipArchiveMode.Create))
            {
                foreach (var source in sources) Add(zip, source, Path.GetFileName(source), ct);
            }
            string target = Path.Join(directory, PathText.UniqueName(directory, name, ".zip"));
            File.Move(staging, target);
            return target;
        }
        catch
        {
            TryDelete(staging);
            throw;
        }
    }

    private static void Add(ZipArchive zip, string path, string entryName, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var info = new DirectoryInfo(path);
        if (!info.Exists)
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var entry = zip.CreateEntry(entryName);
            var modified = File.GetLastWriteTime(path);
            // ZIP が表せる日時は 1980 年から 2107 年まで。
            if (modified.Year is >= 1980 and <= 2107) entry.LastWriteTime = modified;
            using var output = entry.Open();
            Copy(input, output, ct);
            return;
        }
        zip.CreateEntry(entryName + "/");
        // ジャンクションの先まで含めると、循環することがある。
        if (info.LinkTarget is not null) return;
        foreach (var child in Directory.EnumerateFileSystemEntries(path)) Add(zip, child, $"{entryName}/{Path.GetFileName(child)}", ct);
    }

    /// <summary>同じフォルダーに展開し、できた項目のパスを返す。中身が 1 つだけならそのまま、複数ならフォルダーにまとめる。</summary>
    public static string Extract(string archive, CancellationToken ct = default)
    {
        string directory = Path.GetDirectoryName(archive)!;
        string staging = Path.Join(directory, $".foldir-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var zip = Open(archive))
            {
                Directory.CreateDirectory(staging);
                foreach (var entry in zip.Entries) Extract(entry, staging, ct);
            }
            var items = Directory.GetFileSystemEntries(staging);
            bool single = items.Length == 1;
            string wanted = single ? Path.GetFileName(items[0]) : Path.GetFileNameWithoutExtension(archive);
            bool folder = !single || Directory.Exists(items[0]);
            string target = Path.Join(directory, folder
                ? PathText.UniqueName(directory, wanted)
                : PathText.UniqueName(directory, Path.GetFileNameWithoutExtension(wanted), Path.GetExtension(wanted)));
            Directory.Move(single ? items[0] : staging, target);
            if (single) Directory.Delete(staging);
            return target;
        }
        catch
        {
            TryDelete(staging);
            throw;
        }
    }

    private static void Extract(ZipArchiveEntry entry, string root, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // Mac が付け足す管理用の情報。Windows では使い道がない。
        if (entry.FullName.StartsWith("__MACOSX/", StringComparison.Ordinal)) return;
        if (entry.IsEncrypted) throw new InvalidDataException("パスワード付きの ZIP には対応していません。");
        string target = Path.GetFullPath(Path.Join(root, entry.FullName));
        // 「..」を含む細工された名前で、展開先の外に書き込ませない。
        if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("展開先の外を指す項目が含まれています。");
        if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
        {
            Directory.CreateDirectory(target);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        using (var input = entry.Open())
        using (var output = new FileStream(target, FileMode.CreateNew))
        {
            Copy(input, output, ct);
        }
        File.SetLastWriteTime(target, entry.LastWriteTime.DateTime);
    }

    private static ZipArchive Open(string path)
    {
        // 名前の文字コードが書かれていない ZIP は、Mac 製なら UTF-8、古い Windows 製なら Shift_JIS のことが多い。
        var zip = ZipFile.Open(path, ZipArchiveMode.Read, Encoding.UTF8);
        if (!zip.Entries.Any(e => e.FullName.Contains('\uFFFD'))) return zip;
        zip.Dispose();
        return ZipFile.Open(path, ZipArchiveMode.Read, TextDecoder.ShiftJis);
    }

    private static void Copy(Stream input, Stream output, CancellationToken ct)
    {
        var buffer = new byte[1 << 17];
        int read;
        while ((read = input.Read(buffer)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            output.Write(buffer, 0, read);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
            else File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 元のエラーを伝えるほうを優先する。
        }
    }
}
