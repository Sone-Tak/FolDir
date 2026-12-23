using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace FolDir.Win.Shell;

/// <summary>
/// コピーや削除を Windows 標準の IFileOperation に任せる。
/// 進行状況・上書き確認・管理者権限の要求は、エクスプローラーと同じ画面が出る。
/// </summary>
internal static class FileOperations
{
    private const uint AllowUndo = 0x0040, RenameOnCollision = 0x0008, NoConfirmMkDir = 0x0200, WantNukeWarning = 0x4000;
    private const uint RecycleOnDelete = 0x00080000, AddUndoRecord = 0x20000000, PreserveExtensions = 0x00200000;
    private const uint Standard = AllowUndo | NoConfirmMkDir | AddUndoRecord;

    private static readonly Guid FileOperationClass = new("3ad05575-8857-4850-9277-11b85bdb8e09");
    private static readonly Guid FileOperationInterface = typeof(IFileOperation).GUID;
    private static readonly Guid ShellItem = typeof(IShellItem).GUID;

    public static Task<bool> CopyAsync(IReadOnlyList<string> paths, string destination)
    {
        // 同じフォルダーへの貼り付けは、上書きではなく複製にする。
        bool duplicate = paths.Any(p => SamePath(Path.GetDirectoryName(p), destination));
        uint flags = Standard | (duplicate ? RenameOnCollision | PreserveExtensions : 0);
        return RecordAsync("コピー", UndoKind.Remove, paths, duplicate ? null : destination, flags, (op, item) =>
        {
            nint target = item(destination);
            foreach (var path in paths) op.CopyItem(item(path), target, 0, 0);
        });
    }

    public static Task<bool> MoveAsync(IReadOnlyList<string> paths, string destination)
    {
        var moving = paths.Where(p => !SamePath(Path.GetDirectoryName(p), destination)).ToList();
        if (moving.Count == 0) return Task.FromResult(true);
        return RecordAsync("移動", UndoKind.MoveBack, moving, destination, Standard, (op, item) =>
        {
            nint target = item(destination);
            foreach (var path in moving) op.MoveItem(item(path), target, null, 0);
        });
    }

    public static Task<bool> DeleteAsync(IReadOnlyList<string> paths, bool permanently) => permanently
        ? RunAsync(NoConfirmMkDir, 0, (op, item) => { foreach (var path in paths) op.DeleteItem(item(path), 0); })
        : RecordAsync("削除", UndoKind.MoveBack, paths, null, Standard | RecycleOnDelete | WantNukeWarning, (op, item) =>
        {
            foreach (var path in paths) op.DeleteItem(item(path), 0);
        });

    public static Task<bool> RenameAsync(string path, string newName) =>
        RecordAsync("名前の変更", UndoKind.MoveBack, [path], null, Standard, (op, item) => op.RenameItem(item(path), newName, 0));

    public static async Task<bool> CreateAsync(string directory, string name, bool folder)
    {
        bool done = await RunAsync(Standard, 0, (op, item) =>
            op.NewItem(item(directory), (uint)(folder ? FileAttributes.Directory : FileAttributes.Normal), name, 0, 0));
        if (done) RecordCreated("新規作成", Path.Join(directory, name));
        return done;
    }

    // ---- 元に戻す ----

    private enum UndoKind { MoveBack, Remove }

    /// <param name="From">元の場所。Remove では使わない。</param>
    /// <param name="To">操作した後の場所。削除ではごみ箱の中。</param>
    private readonly record struct UndoStep(string From, string To);

    private sealed record UndoEntry(string Label, UndoKind Kind, List<UndoStep> Steps, bool Overwrote);

    // UI スレッドからのみ触る。すべてのタブで共有する。
    private static readonly Stack<UndoEntry> History = new();

    /// <summary>次に元に戻せる操作の名前。なければ null。</summary>
    public static string? UndoLabel => History.TryPeek(out var entry) ? entry.Label : null;

    public static void RecordCreated(string label, string path) => History.Push(new(label, UndoKind.Remove, [new("", path)], false));

    /// <summary>直前の操作を元に戻す。戻せなかったものがあれば、その理由を返す。</summary>
    public static async Task<string?> UndoAsync()
    {
        if (!History.TryPop(out var entry)) return null;
        var steps = await Task.Run(() => entry.Steps.Where(s => Path.Exists(s.To) && (entry.Kind == UndoKind.Remove || CanRestore(s))).ToList());
        if (steps.Count > 0)
        {
            const uint flags = AllowUndo | NoConfirmMkDir;
            bool done = entry.Kind == UndoKind.Remove
                ? await RunAsync(flags | RecycleOnDelete | WantNukeWarning, 0, (op, item) =>
                {
                    foreach (var step in steps) op.DeleteItem(item(step.To), 0);
                })
                : await RunAsync(flags, 0, (op, item) =>
                {
                    foreach (var step in steps)
                    {
                        string directory = Path.GetDirectoryName(step.From)!, name = Path.GetFileName(step.From);
                        if (SamePath(Path.GetDirectoryName(step.To), directory)) op.RenameItem(item(step.To), name, 0);
                        else op.MoveItem(item(step.To), item(directory), name, 0);
                    }
                });
            if (!done)
            {
                // 途中で中止したときは、残りをもう一度戻せるようにしておく。
                History.Push(entry);
                return null;
            }
            await Task.Run(() => steps.ForEach(CleanRecycleBin));
        }
        if (steps.Count < entry.Steps.Count) return $"{entry.Label}した項目の一部を元に戻せませんでした。元の場所に同じ名前の項目があるか、すでに移動または削除されています。";
        return entry.Overwrote ? "上書きまたは統合した項目は、元に戻せません。" : null;
    }

    private static bool CanRestore(UndoStep step) =>
        Directory.Exists(Path.GetDirectoryName(step.From)) && (!Path.Exists(step.From) || SamePath(step.From, step.To));

    // ごみ箱の中では、本体 ($R…) と、元の場所を記録したファイル ($I…) が対になっている。
    private static void CleanRecycleBin(UndoStep step)
    {
        string name = Path.GetFileName(step.To);
        if (!name.StartsWith("$R", StringComparison.Ordinal) || !step.To.Contains(@"\$Recycle.Bin\", StringComparison.OrdinalIgnoreCase) || Path.Exists(step.To)) return;
        try { File.Delete(Path.Join(Path.GetDirectoryName(step.To), "$I" + name[2..])); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Debug.WriteLine(ex); }
    }

    /// <param name="destination">上書きが起こり得る移動先。なければ null。</param>
    private static async Task<bool> RecordAsync(
        string label, UndoKind kind, IReadOnlyList<string> paths, string? destination, uint flags, Action<IFileOperation, Func<string, nint>> prepare)
    {
        // 上書きや統合をした先を「元に戻す」で動かすと、もともとあった中身まで失われる。先に調べて、対象から外す。
        var existing = await Task.Run(() => destination is null
            ? []
            : paths.Select(p => Path.Join(destination, Path.GetFileName(p))).Where(Path.Exists).ToHashSet(StringComparer.OrdinalIgnoreCase));
        var sources = paths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sink = new OperationSink();
        try
        {
            return await RunAsync(flags, NativeMethods.ToPointer(sink), prepare);
        }
        finally
        {
            // 中止や失敗をしても、そこまでに終わった分は元に戻せる。
            var finished = sink.Results.Where(r => sources.Contains(r.From)).ToList();
            var steps = finished.Where(r => !existing.Contains(r.To)).Select(r => new UndoStep(r.From, r.To)).ToList();
            if (finished.Count > 0) History.Push(new(label, kind, steps, steps.Count < finished.Count));
        }
    }

    /// <summary>関連付けられたアプリで開く。</summary>
    public static Task OpenAsync(string path) => StaTask.Run(() =>
    {
        using var process = Process.Start(new ProcessStartInfo(path)
        {
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(path) ?? "",
        });
        return true;
    });

    public static void OpenTerminal(string directory)
    {
        var start = new ProcessStartInfo("wt.exe") { UseShellExecute = true };
        start.ArgumentList.Add("-d");
        // 末尾が \ だと、続く引用符がエスケープされてしまう。
        start.ArgumentList.Add(directory.EndsWith('\\') ? directory + "." : directory);
        using var process = Process.Start(start);
    }

    public static void ShowProperties(string path) =>
        NativeMethods.SHObjectProperties(App.WindowHandle, 2 /* SHOP_FILEPATH */, path, null);

    /// <summary>エクスプローラーで開き、その項目を選択する。</summary>
    public static void Reveal(string path)
    {
        // explorer.exe は、引用符の位置が標準と違う引数しか受け付けない。
        using var process = Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
    }

    /// <summary>VS Code の場所。入っていなければ null。</summary>
    public static string? VsCode { get; } = FindVsCode();

    private static string? FindVsCode()
    {
        // 「"C:\…\Code.exe" "%1"」という形で登録されている。
        string? command = Microsoft.Win32.Registry.GetValue(@"HKEY_CLASSES_ROOT\Applications\Code.exe\shell\open\command", "", null) as string;
        string? path = command?.Split('"', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return File.Exists(path) ? path : null;
    }

    public static void OpenInVsCode(IEnumerable<string> paths)
    {
        if (VsCode is not { } code) return;
        using var process = Process.Start(new ProcessStartInfo(code, paths) { UseShellExecute = false });
    }

    public static void OpenNewWindow(string path)
    {
        using var process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, [path]) { UseShellExecute = false });
    }

    private static bool SamePath(string? a, string b) =>
        a is not null && string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);

    /// <returns>最後まで完了したら true。利用者が中止した場合は false。</returns>
    private static Task<bool> RunAsync(uint flags, nint sink, Action<IFileOperation, Func<string, nint>> prepare)
    {
        nint owner = App.WindowHandle;
        return StaTask.Run(() =>
        {
            var items = new List<nint>();
            IFileOperation? operation = null;
            try
            {
                Marshal.ThrowExceptionForHR(NativeMethods.CoCreateInstance(FileOperationClass, 0, 1 /* INPROC */ | 4 /* LOCAL */, FileOperationInterface, out nint pointer));
                operation = NativeMethods.Wrap<IFileOperation>(pointer);
                operation.SetOperationFlags(flags);
                operation.SetOwnerWindow(owner);
                if (sink != 0) operation.Advise(sink, out _);
                prepare(operation, path =>
                {
                    Marshal.ThrowExceptionForHR(NativeMethods.SHCreateItemFromParsingName(path, 0, ShellItem, out nint item));
                    items.Add(item);
                    return item;
                });
                int result = operation.PerformOperations();
                const int cancelled = unchecked((int)0x800704C7), userCancelled = unchecked((int)0x80270000);
                if (result is cancelled or userCancelled) return false;
                Marshal.ThrowExceptionForHR(result);
                operation.GetAnyOperationsAborted(out int aborted);
                return aborted == 0;
            }
            finally
            {
                foreach (var item in items) Marshal.Release(item);
                NativeMethods.Release(operation);
                if (sink != 0) Marshal.Release(sink);
            }
        });
    }
}

/// <summary>どの項目がどこへ行ったかを受け取る。ごみ箱の中の場所や、重複を避けて付いた名前は、ここでしか分からない。</summary>
[GeneratedComClass]
internal sealed partial class OperationSink : IFileOperationProgressSink
{
    public List<(string From, string To)> Results { get; } = [];

    private void Add(nint item, int result, nint created)
    {
        if (result >= 0 && created != 0 && PathOf(item) is { } from && PathOf(created) is { } to) Results.Add((from, to));
    }

    private static string? PathOf(nint item)
    {
        const uint fileSystemPath = 0x80058000;
        Marshal.AddRef(item); // Wrap は所有権ごと受け取る。
        var shellItem = NativeMethods.Wrap<IShellItem>(item);
        try
        {
            if (shellItem.GetDisplayName(fileSystemPath, out nint name) < 0) return null;
            string? path = Marshal.PtrToStringUni(name);
            Marshal.FreeCoTaskMem(name);
            return path;
        }
        finally
        {
            NativeMethods.Release(shellItem);
        }
    }

    public void PostRenameItem(uint flags, nint item, nint newName, int result, nint created) => Add(item, result, created);
    public void PostMoveItem(uint flags, nint item, nint destination, nint newName, int result, nint created) => Add(item, result, created);
    public void PostCopyItem(uint flags, nint item, nint destination, nint newName, int result, nint created) => Add(item, result, created);
    public void PostDeleteItem(uint flags, nint item, int result, nint created) => Add(item, result, created);

    public void StartOperations() { }
    public void FinishOperations(int result) { }
    public void PreRenameItem(uint flags, nint item, nint newName) { }
    public void PreMoveItem(uint flags, nint item, nint destination, nint newName) { }
    public void PreCopyItem(uint flags, nint item, nint destination, nint newName) { }
    public void PreDeleteItem(uint flags, nint item) { }
    public void PreNewItem(uint flags, nint destination, nint newName) { }
    public void PostNewItem(uint flags, nint destination, nint newName, nint templateName, uint attributes, int result, nint created) { }
    public void UpdateProgress(uint total, uint done) { }
    public void ResetTimer() { }
    public void PauseTimer() { }
    public void ResumeTimer() { }
}

/// <summary>シェルの COM は STA スレッドを前提にしているものが多い。</summary>
internal static class StaTask
{
    public static Task<T> Run<T>(Func<T> work)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { completion.SetResult(work()); }
            catch (Exception ex) { completion.SetException(ex); }
        }) { IsBackground = false, Name = "Shell operation" }; // ウィンドウを閉じても、進行中のコピーは最後まで続ける。
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }
}
