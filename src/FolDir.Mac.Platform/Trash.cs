namespace FolDir.Mac.Platform;

/// <summary>ゴミ箱。どのスレッドからでも呼べる。</summary>
public static unsafe class Trash
{
    private static readonly nint TrashItem = ObjC.Sel("trashItemAtURL:resultingItemURL:error:");

    /// <summary>項目をゴミ箱に入れ、移動後のパスを返す。</summary>
    /// <exception cref="IOException">移動できなかった。メッセージは macOS が示した理由。</exception>
    public static string Move(string path)
    {
        using var pool = AutoreleasePool.Push();
        nint result = 0, error = 0;
        if (!ObjC.SendBool(FileManager.Default, TrashItem, Foundation.Url(path), (nint)(&result), (nint)(&error)))
            throw new IOException(Foundation.ErrorText(error));
        return Foundation.PathOf(result) ?? throw new IOException("ゴミ箱に入れた項目の場所がわかりません。");
    }
}
