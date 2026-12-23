using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using FolDir.Core;

namespace FolDir.Win.Shell;

internal static unsafe class ShellInfo
{
    private static readonly ConcurrentDictionary<string, string> TypeNames = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>「テキスト ドキュメント」などの種類名。拡張子ごとに一度だけ問い合わせる。</summary>
    public static string TypeName(FileEntry entry) =>
        TypeNames.GetOrAdd(entry.IsDirectory ? "\\" : entry.Extension, static key =>
        {
            const uint typeName = 0x400, useAttributes = 0x10;
            NativeMethods.SHFILEINFO info;
            bool folder = key == "\\";
            nint ok = NativeMethods.SHGetFileInfo(
                folder ? "folder" : "file" + key, (uint)(folder ? FileAttributes.Directory : FileAttributes.Normal),
                &info, (uint)sizeof(NativeMethods.SHFILEINFO), typeName | useAttributes);
            string name = ok == 0 ? "" : new string(info.TypeName);
            return name.Length > 0 ? name : folder ? "ファイル フォルダー" : "ファイル";
        });

    /// <summary>デスクトップなど。OneDrive に移動されている場合も実際の場所を返す。</summary>
    public static string? KnownFolder(string id)
    {
        if (NativeMethods.SHGetKnownFolderPath(new Guid(id), 0, 0, out nint pointer) < 0) return null;
        string? path = Marshal.PtrToStringUni(pointer);
        Marshal.FreeCoTaskMem(pointer);
        return Directory.Exists(path) ? path : null;
    }
}
