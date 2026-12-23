using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ExploreMac.Core;

/// <summary>
/// コピーと移動。ユーザーのデータの唯一の写しは削除しない：
/// 置き換えられる項目はゴミ箱へ、ドライブをまたぐ移動はコピー完了後にだけ元を消す。
/// </summary>
public sealed unsafe class FileOperation
{
    private readonly object _gate = new();
    private readonly FolderWalker _walker = new();
    private volatile bool _cancelled;
    private long _completedBytes, _totalBytes;
    private int _completedItems, _totalItems;
    private string _currentName = "";

    /// <summary>コピーは済んだが元を消せなかった移動。取り消しの方法が変わる。</summary>
    internal static readonly ConcurrentDictionary<OperationStep, bool> Leftovers = new();

    /// <summary>テスト用：ドライブをまたぐ移動の経路を通す。</summary>
    internal bool AssumeCrossVolume { get; init; }

    public void Cancel()
    {
        _cancelled = true;
        _walker.Cancel();
    }

    public bool IsCancelled => _cancelled;

    public OperationProgress Progress
    {
        get
        {
            lock (_gate)
                return new(_completedBytes, _totalBytes, _completedItems, _totalItems, _currentName);
        }
    }

    /// <summary>同期的に実行する。<paramref name="resolve"/> は名前の衝突ごとに 1 回呼ばれる。</summary>
    public OperationResult Transfer(IReadOnlyList<string> sources, string directory, TransferMode mode,
        Func<string, ConflictChoice> resolve)
    {
        var result = new OperationResult();
        lock (_gate) _totalItems = sources.Count;
        int? destination = LibSystem.TryStat(directory, out var st) ? st.Device : null;
        var sameVolume = new bool[sources.Count];
        for (var i = 0; i < sources.Count; i++)
            sameVolume[i] = !AssumeCrossVolume && destination is not null && FileOps.Device(sources[i]) == destination;
        // 同じボリューム内は改名やクローンで即座に終わるので、サイズはまたぐ場合だけ要る。
        for (var i = 0; i < sources.Count && !_cancelled; i++)
        {
            if (sameVolume[i]) continue;
            var size = FileOps.SizeOf(sources[i], _walker);
            lock (_gate) _totalBytes += size;
        }
        for (var i = 0; i < sources.Count; i++)
        {
            if (_cancelled)
            {
                result.Cancelled = true;
                break;
            }
            var source = sources[i];
            var name = PathUtil.Name(source);
            lock (_gate) _currentName = name;
            try
            {
                TransferOne(source, name, directory, mode, sameVolume[i], resolve, result);
            }
            catch (OperationCanceledException)
            {
                result.Cancelled = true;
                break;
            }
            catch (OperationException e)
            {
                result.Failures.Add(new(e.Name, e.Reason));
            }
            catch (Exception e)
            {
                result.Failures.Add(new(name, e.Message));
            }
            lock (_gate) _completedItems++;
        }
        return result;
    }

    private void TransferOne(string source, string name, string directory, TransferMode mode, bool sameVolume,
        Func<string, ConflictChoice> resolve, OperationResult result)
    {
        if (!FileOps.Exists(source)) throw new OperationException(name, "項目が見つかりません。");
        if (IsInside(directory, source))
            throw new OperationException(name, "フォルダを自分自身の中に入れることはできません。");
        var sameFolder = IsSameFolder(PathUtil.Parent(source), directory);
        if (sameFolder && mode == TransferMode.Move) return;

        var target = PathUtil.Join(directory, name);
        var replacing = false;
        if (sameFolder)
        {
            target = FileOps.CopyName(name, directory);
        }
        else if (FileOps.Exists(target))
        {
            switch (resolve(name))
            {
                case ConflictChoice.Replace: replacing = true; break;
                case ConflictChoice.KeepBoth: target = FileOps.UniqueName(name, directory); break;
                case ConflictChoice.Skip: return;
                default:
                    Cancel();
                    throw new OperationCanceledException();
            }
        }

        // 一時名で作るので、失敗しても本来の名前に作りかけが残らず、置き換え先も失われない。
        var staging = PathUtil.Join(directory, $".exploremac-{Guid.NewGuid():N}");
        var renameOnly = mode == TransferMode.Move && sameVolume;
        if (!renameOnly)
        {
            try { Copy(source, staging); }
            catch
            {
                FileOps.TryDelete(staging);
                throw;
            }
        }
        string? trashed = null;
        try
        {
            if (replacing)
            {
                trashed = SystemServices.Current.MoveToTrash(target);
                result.Replaced.Add(new(target, trashed));
            }
            FileOps.RenameExclusive(renameOnly ? source : staging, target, name);
        }
        catch
        {
            if (!renameOnly) FileOps.TryDelete(staging);
            if (trashed is not null && !FileOps.Exists(target) && FileOps.TryRenameExclusive(trashed, target) == 0)
                result.Replaced.Remove(new(target, trashed));
            throw;
        }
        var step = new OperationStep(source, target);
        result.Steps.Add(step);
        Leftovers.TryRemove(step, out _);
        if (mode == TransferMode.Move && !renameOnly)
        {
            try { FileOps.Delete(source); }
            catch (Exception e)
            {
                Leftovers[step] = true;
                throw new OperationException(name, "コピーは完了しましたが、元の項目を削除できませんでした。", e);
            }
        }
    }

    // パスの表記（大文字小文字、リンク）に左右されないよう、inode で比べる。
    private static bool IsSameFolder(string a, string b) =>
        LibSystem.TryStat(a, out var x) && LibSystem.TryStat(b, out var y)
        && x.Device == y.Device && x.Inode == y.Inode;

    private static bool IsInside(string directory, string source)
    {
        if (!LibSystem.TryLStat(source, out var item) || !item.IsDirectory) return false;
        for (var path = LibSystem.RealPath(directory) ?? directory; ; path = PathUtil.Parent(path))
        {
            if (LibSystem.TryStat(path, out var st) && st.Device == item.Device && st.Inode == item.Inode) return true;
            if (path is "/" or ".") return false;
        }
    }

    // copyfile

    private sealed class CopyContext(FileOperation operation)
    {
        public readonly FileOperation Operation = operation;
        public long FileBytes;
    }

    internal void Copy(string source, string target)
    {
        if (_cancelled) throw new OperationCanceledException();
        var state = CopyFileNative.StateAlloc();
        var handle = GCHandle.Alloc(new CopyContext(this));
        try
        {
            delegate* unmanaged[Cdecl]<int, int, nint, byte*, byte*, nint, int> callback = &OnCopy;
            CopyFileNative.StateSet(state, CopyFileNative.StateStatusCallback, callback);
            CopyFileNative.StateSet(state, CopyFileNative.StateStatusContext, (void*)GCHandle.ToIntPtr(handle));
            if (CopyFileNative.Copy(source, target, state, CopyFileNative.Flags) != 0)
            {
                var code = Marshal.GetLastPInvokeError();
                if (_cancelled) throw new OperationCanceledException();
                throw new OperationException(PathUtil.Name(source), LibSystem.Message(code));
            }
        }
        finally
        {
            CopyFileNative.StateFree(state);
            handle.Free();
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int OnCopy(int what, int stage, nint state, byte* source, byte* target, nint info)
    {
        var context = (CopyContext)GCHandle.FromIntPtr(info).Target!;
        var operation = context.Operation;
        if (operation._cancelled) return CopyFileNative.Quit;
        if (what == CopyFileNative.CopyData && stage == CopyFileNative.Progress)
        {
            long copied = 0;
            CopyFileNative.StateGet(state, CopyFileNative.StateCopied, &copied);
            var delta = copied - context.FileBytes;
            context.FileBytes = copied;
            lock (operation._gate) operation._completedBytes += delta;
        }
        else if (what == CopyFileNative.RecurseFile && stage == CopyFileNative.Start)
        {
            context.FileBytes = 0;
        }
        else if (stage == CopyFileNative.Error)
        {
            return CopyFileNative.Quit;
        }
        return CopyFileNative.Continue;
    }
}
