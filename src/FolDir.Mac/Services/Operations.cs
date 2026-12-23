using Avalonia.Threading;
using ExploreMac.Core;

namespace ExploreMac.App.Services;

/// <summary>ファイル操作を裏で実行し、取り消しのために記録する。取り消しの履歴は全ウィンドウで共有する。</summary>
internal static class Operations
{
    private sealed record Entry(string Label, Func<OperationResult> Revert);

    private static readonly Stack<Entry> History = new();
    private static int _running;

    public static string? UndoLabel => History.TryPeek(out var top) ? top.Label : null;
    public static bool IsBusy => _running > 0;

    /// <summary>終わったコピーや移動。複数のウィンドウが表示を更新するために使う。</summary>
    public static event Action? Finished;

    public static async Task<OperationResult> Transfer(FileOperation operation, IReadOnlyList<string> sources, string directory, TransferMode mode, Func<string, ConflictChoice> resolve)
    {
        var result = await Run(() => operation.Transfer(sources, directory, mode, resolve));
        if (result.Steps.Count > 0)
            History.Push(new Entry(mode == TransferMode.Move ? "移動" : "コピー", () =>
            {
                // 先に新しい項目を退け、そのあと置き換えられた項目を元の場所へ戻す。
                var undone = mode == TransferMode.Move ? FileOps.MoveBack(result.Steps) : FileOps.Trash(result.Steps.Select(s => s.To).ToList());
                var restored = FileOps.MoveBack(result.Replaced);
                undone.Failures.AddRange(restored.Failures);
                return undone;
            }));
        return result;
    }

    public static async Task<OperationResult> Trash(IReadOnlyList<string> paths)
    {
        var result = await Run(() => FileOps.Trash(paths));
        if (result.Steps.Count > 0) History.Push(new Entry("削除", () => FileOps.MoveBack(result.Steps)));
        return result;
    }

    /// <summary>ゴミ箱に入れずに消す。取り消せないので履歴には残さない。</summary>
    public static Task<OperationResult> DeletePermanently(IReadOnlyList<string> paths) => Run(() => FileOps.DeletePermanently(paths));

    /// <exception cref="OperationException">同じ名前の項目があるなど。</exception>
    public static async Task<string> Rename(string path, string name)
    {
        var target = await Run(() => FileOps.Rename(path, name));
        if (target != path) History.Push(new Entry("名前の変更", () => FileOps.MoveBack([new OperationStep(path, target)])));
        return target;
    }

    public static async Task<string> Create(Func<string> create, string label)
    {
        var path = await Run(create);
        History.Push(new Entry(label, () => FileOps.Trash([path])));
        return path;
    }

    public static async Task<OperationResult?> Undo() => History.TryPop(out var entry) ? await Run(entry.Revert) : null;

    private static async Task<T> Run<T>(Func<T> work)
    {
        _running++;
        try { return await Task.Run(work); }
        finally { _running--; Dispatcher.UIThread.Post(() => Finished?.Invoke()); }
    }
}
