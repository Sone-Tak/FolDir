namespace FolDir.Mac.Platform;

/// <summary>Finder と共有するクリップボード。メインスレッドから呼ぶ。</summary>
public static class FileClipboard
{
    /// <summary>テストでは専用のものに差し替え、利用者のクリップボードに触れないようにする。</summary>
    internal static FilePasteboard General { get; set; } = FilePasteboard.General();

    public static bool HasFiles => General.HasFiles;

    /// <summary>どのアプリが書き換えても増える番号。</summary>
    public static long ChangeCount => General.ChangeCount;

    public static void SetFiles(IReadOnlyList<string> paths, bool cut) => General.SetFiles(paths, cut);

    public static (IReadOnlyList<string> Paths, bool IsCut) GetFiles() => General.GetFiles();

    public static void SetText(string text) => General.SetText(text);

    public static void Clear() => General.Clear();
}
