using FolDir.Core;
using FolDir.Win.Shell;
using Microsoft.UI.Xaml;
using Windows.ApplicationModel.DataTransfer;
using Windows.ApplicationModel.DataTransfer.DragDrop;

namespace FolDir.Win.Views;

/// <summary>ファイルのドロップ。一覧・サイドバー・ホーム画面で同じ規則を使う。</summary>
internal static class FileDrop
{
    /// <summary>このアプリの中でドラッグしている項目。ほかのアプリからのドラッグでは空。</summary>
    public static List<string> Dragging { get; set; } = [];

    /// <summary>ここに落とせるかどうかと、落としたときの動作を示す。</summary>
    /// <param name="target">受け取るフォルダー。受け取れない場所なら null。</param>
    public static void Over(DragEventArgs e, string? target)
    {
        e.Handled = true;
        e.AcceptedOperation = DataPackageOperation.None;
        if (target is null || (Dragging.Count == 0 && !e.DataView.Contains(StandardDataFormats.StorageItems))) return;
        if (Dragging.Any(p => IsSameOrInside(target, p))) return;
        bool move = IsMove(e, target);
        if (move && Dragging.Count > 0 && string.Equals(Path.GetDirectoryName(Dragging[0]), target, StringComparison.OrdinalIgnoreCase)) return;
        e.AcceptedOperation = move ? DataPackageOperation.Move : DataPackageOperation.Copy;
        e.DragUIOverride.Caption = $"{PathText.DisplayName(target)} へ{(move ? "移動" : "コピー")}";
    }

    public static async Task DropAsync(DragEventArgs e, string target)
    {
        e.Handled = true;
        bool move = IsMove(e, target);
        var paths = Dragging;
        if (paths.Count == 0)
        {
            var deferral = e.GetDeferral();
            try
            {
                paths = (await e.DataView.GetStorageItemsAsync()).Select(i => i.Path).Where(p => p.Length > 0).ToList();
            }
            finally
            {
                deferral.Complete();
            }
        }
        if (paths.Count == 0) return;
        await (move ? FileOperations.MoveAsync(paths, target) : FileOperations.CopyAsync(paths, target));
    }

    private static bool IsMove(DragEventArgs e, string target)
    {
        if (e.Modifiers.HasFlag(DragDropModifiers.Control)) return false;
        if (e.Modifiers.HasFlag(DragDropModifiers.Shift)) return true;
        // エクスプローラーと同じく、同じドライブなら移動、違うドライブならコピー。
        return Dragging.Count > 0 && string.Equals(Path.GetPathRoot(Dragging[0]), Path.GetPathRoot(target), StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSameOrInside(string path, string folder) =>
        string.Equals(path, folder, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
