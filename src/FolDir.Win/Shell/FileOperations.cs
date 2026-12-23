using System.Diagnostics;
using System.Runtime.InteropServices;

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
    private static readonly Guid ShellItem = new("43826d1e-e718-42ee-bc55-a1e261c37bfe");

    public static Task<bool> CopyAsync(IReadOnlyList<string> paths, string destination)
    {
        // 同じフォルダーへの貼り付けは、上書きではなく複製にする。
        bool duplicate = paths.Any(p => SamePath(Path.GetDirectoryName(p), destination));
        uint flags = Standard | (duplicate ? RenameOnCollision | PreserveExtensions : 0);
        return RunAsync(flags, (op, item) =>
        {
            nint target = item(destination);
            foreach (var path in paths) op.CopyItem(item(path), target, 0, 0);
        });
    }

    public static Task<bool> MoveAsync(IReadOnlyList<string> paths, string destination)
    {
        var moving = paths.Where(p => !SamePath(Path.GetDirectoryName(p), destination)).ToList();
        if (moving.Count == 0) return Task.FromResult(true);
        return RunAsync(Standard, (op, item) =>
        {
            nint target = item(destination);
            foreach (var path in moving) op.MoveItem(item(path), target, 0, 0);
        });
    }

    public static Task<bool> DeleteAsync(IReadOnlyList<string> paths, bool permanently) =>
        RunAsync(permanently ? NoConfirmMkDir : Standard | RecycleOnDelete | WantNukeWarning, (op, item) =>
        {
            foreach (var path in paths) op.DeleteItem(item(path), 0);
        });

    public static Task<bool> RenameAsync(string path, string newName) =>
        RunAsync(Standard, (op, item) => op.RenameItem(item(path), newName, 0));

    public static Task<bool> CreateAsync(string directory, string name, bool folder) =>
        RunAsync(Standard, (op, item) =>
            op.NewItem(item(directory), (uint)(folder ? FileAttributes.Directory : FileAttributes.Normal), name, 0, 0));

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

    private static bool SamePath(string? a, string b) =>
        a is not null && string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);

    /// <returns>最後まで完了したら true。利用者が中止した場合は false。</returns>
    private static Task<bool> RunAsync(uint flags, Action<IFileOperation, Func<string, nint>> prepare)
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
            }
        });
    }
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
