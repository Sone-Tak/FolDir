using System.Runtime.InteropServices;
using System.Text;

namespace ExploreMac.Core;

/// <summary>1 手で終わる操作と、操作に使う補助。</summary>
public static class FileOps
{
    public static string Rename(string path, string newName)
    {
        var old = PathUtil.Name(path);
        if (InvalidNameReason(newName) is { } reason) throw new OperationException(old, reason);
        var target = PathUtil.Join(PathUtil.Parent(path), newName);
        if (target == path) return path;
        // 大文字小文字を区別しないボリュームでは "readme" と "README" は同じファイル。
        if (LibSystem.TryLStat(path, out var a) && LibSystem.TryLStat(target, out var b)
            && a.Device == b.Device && a.Inode == b.Inode
            && string.Equals(old, newName, StringComparison.OrdinalIgnoreCase))
        {
            if (LibSystem.Rename(path, target) != 0)
                throw new OperationException(old, LibSystem.Message(Marshal.GetLastPInvokeError()));
        }
        else
        {
            RenameExclusive(path, target, newName);
        }
        return target;
    }

    public static string? InvalidNameReason(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "名前を入力してください。";
        if (name is "." or "..") return "この名前は使えません。";
        if (name.Contains('/') || name.Contains('\0')) return "名前に「/」は使えません。";
        if (Encoding.UTF8.GetByteCount(name) > 255) return "名前が長すぎます。";
        return null;
    }

    public static string CreateFolder(string directory, string name = "新しいフォルダ")
    {
        var target = UniqueName(name, directory);
        if (LibSystem.MakeDirectory(target, 0x1FF) != 0) // 0777
            throw new OperationException(name, LibSystem.Message(Marshal.GetLastPInvokeError()));
        return target;
    }

    public static string CreateFile(string directory, string name)
    {
        var target = UniqueName(name, directory);
        try
        {
            File.OpenHandle(target, FileMode.CreateNew, FileAccess.Write).Dispose();
        }
        catch (UnauthorizedAccessException e)
        {
            throw new OperationException(name, LibSystem.Message(LibSystem.EACCES), e);
        }
        catch (IOException e)
        {
            // Unix の IOException は HResult に errno を持つ。
            var message = e.HResult is > 0 and < 200 ? LibSystem.Message(e.HResult) : e.Message;
            throw new OperationException(name, message, e);
        }
        return target;
    }

    public static OperationResult Trash(IReadOnlyList<string> paths)
    {
        var result = new OperationResult();
        foreach (var path in paths)
        {
            try { result.Steps.Add(new(path, SystemServices.Current.MoveToTrash(path))); }
            catch (Exception e) { result.Failures.Add(new(PathUtil.Name(path), e.Message)); }
        }
        return result;
    }

    /// <summary>ゴミ箱に入れずに消す。元には戻せないため、必ず確認してから呼ぶ。</summary>
    public static OperationResult DeletePermanently(IReadOnlyList<string> paths)
    {
        var result = new OperationResult();
        foreach (var path in paths)
        {
            try
            {
                if (ProtectedReason(path) is { } reason) result.Failures.Add(new(PathUtil.Name(path), reason));
                else Delete(path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { result.Failures.Add(new(PathUtil.Name(path), e.Message)); }
        }
        return result;
    }

    /// <summary>消すと取り返しがつかない場所なら、その理由。</summary>
    internal static string? ProtectedReason(string path)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (path == "/" || path == home || home.StartsWith(path + "/", StringComparison.Ordinal)) return "ホームフォルダを含むため、削除できません。";
        // 接続中のドライブは、中身ごと消えてしまう。
        if (Device(path) is { } own && Device(PathUtil.Parent(path)) is { } parent && own != parent) return "ドライブそのものは削除できません。";
        return null;
    }

    /// <summary>項目を元の場所へ正確に戻す。取り消し用で、上書きはしない。</summary>
    public static OperationResult MoveBack(IReadOnlyList<OperationStep> steps)
    {
        var result = new OperationResult();
        for (var i = steps.Count - 1; i >= 0; i--)
        {
            var (from, to) = steps[i];
            var name = PathUtil.Name(from);
            try
            {
                if (FileOperation.Leftovers.ContainsKey(steps[i]) && Exists(from))
                    UndoLeftover(from, to);
                else if (LibSystem.TryStat(PathUtil.Parent(from), out var parent) && Device(to) == parent.Device)
                    RenameExclusive(to, from, name);
                else
                    MoveAcross(to, from, name);
                FileOperation.Leftovers.TryRemove(steps[i], out _);
                result.Steps.Add(new(to, from));
            }
            catch (OperationException e) { result.Failures.Add(new(e.Name, e.Reason)); }
            catch (Exception e) { result.Failures.Add(new(name, e.Message)); }
        }
        return result;
    }

    // 元の削除が途中で失敗した場合：欠けた分を写しから補い、写しはゴミ箱に入れる。
    private static void UndoLeftover(string from, string to)
    {
        Restore(to, from);
        SystemServices.Current.MoveToTrash(to);

        static void Restore(string copy, string original)
        {
            if (!Exists(original))
            {
                new FileOperation().Copy(copy, original);
                return;
            }
            if (!LibSystem.TryLStat(copy, out var a) || !a.IsDirectory) return;
            if (!LibSystem.TryLStat(original, out var b) || !b.IsDirectory) return;
            foreach (var entry in DirectoryReader.Read(copy))
                Restore(entry.Path, PathUtil.Join(original, entry.Name));
        }
    }

    private static void MoveAcross(string source, string target, string name)
    {
        if (Exists(target)) throw new OperationException(name, LibSystem.Message(LibSystem.EEXIST));
        var staging = PathUtil.Join(PathUtil.Parent(target), $".exploremac-{Guid.NewGuid():N}");
        try
        {
            new FileOperation().Copy(source, staging);
            RenameExclusive(staging, target, name);
        }
        catch
        {
            TryDelete(staging);
            throw;
        }
        Delete(source);
    }

    /// <summary>成功なら 0、失敗なら errno。</summary>
    internal static int TryRenameExclusive(string from, string to)
    {
        if (LibSystem.RenameEx(from, to, LibSystem.RENAME_EXCL) == 0) return 0;
        var code = Marshal.GetLastPInvokeError();
        if (code != LibSystem.ENOTSUP) return code;
        // 一部のネットワークや FAT ボリュームは排他的な改名に対応しない。
        if (Exists(to)) return LibSystem.EEXIST;
        return LibSystem.Rename(from, to) == 0 ? 0 : Marshal.GetLastPInvokeError();
    }

    internal static void RenameExclusive(string from, string to, string name)
    {
        var code = TryRenameExclusive(from, to);
        if (code != 0) throw new OperationException(name, LibSystem.Message(code));
    }

    /// <summary>リンクはたどらずに削除する。</summary>
    internal static void Delete(string path)
    {
        if (!LibSystem.TryLStat(path, out var st)) return;
        if (st.IsDirectory) Directory.Delete(path, recursive: true);
        else File.Delete(path);
    }

    internal static void TryDelete(string path)
    {
        try { Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static bool Exists(string path) => LibSystem.TryLStat(path, out _);

    public static int? Device(string path) => LibSystem.TryLStat(path, out var st) ? st.Device : null;

    private static (string Base, string Suffix) Split(string name)
    {
        var dot = name.LastIndexOf('.');
        if (dot <= 0 || dot == name.Length - 1 || name.AsSpan(dot).Contains(' ')) return (name, "");
        return (name[..dot], name[dot..]);
    }

    /// <summary><paramref name="directory"/> 内でまだ使われていないパスを返す。</summary>
    public static string UniqueName(string name, string directory)
    {
        var plain = PathUtil.Join(directory, name);
        if (!Exists(plain)) return plain;
        var (stem, suffix) = Split(name);
        for (var n = 2; ; n++)
        {
            var candidate = PathUtil.Join(directory, $"{stem} ({n}){suffix}");
            if (!Exists(candidate)) return candidate;
        }
    }

    internal static string CopyName(string name, string directory)
    {
        var (stem, suffix) = Split(name);
        return UniqueName($"{stem} - コピー{suffix}", directory);
    }

    public static long SizeOf(string path, FolderWalker? walker = null)
    {
        if (!LibSystem.TryLStat(path, out var st)) return 0;
        if (!st.IsDirectory) return st.Size;
        long total = 0;
        (walker ?? new FolderWalker()).Walk(path, items =>
        {
            long sum = 0;
            foreach (var item in items)
                if (!item.IsDirectory) sum += item.Size;
            Interlocked.Add(ref total, sum);
        }, static _ => true);
        return total;
    }
}
