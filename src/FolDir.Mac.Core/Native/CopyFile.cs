using System.Runtime.InteropServices;

namespace FolDir.Mac.Core;

internal static unsafe partial class CopyFileNative
{
    private const string Lib = "/usr/lib/libSystem.B.dylib";

    public const uint StateStatusCallback = 6, StateStatusContext = 7, StateCopied = 8;
    // COPYFILE_ALL | RECURSIVE | NOFOLLOW | CLONE（同じ APFS ボリュームなら即時、他はデータコピー）
    public const uint Flags = 0xF | (1u << 15) | (1u << 18) | (1u << 19) | (1u << 24);
    public const int RecurseFile = 1, CopyData = 4;
    public const int Start = 1, Error = 3, Progress = 4;
    public const int Continue = 0, Quit = 2;

    [LibraryImport(Lib, EntryPoint = "copyfile", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Copy(string from, string to, nint state, uint flags);

    [LibraryImport(Lib, EntryPoint = "copyfile_state_alloc")]
    public static partial nint StateAlloc();

    [LibraryImport(Lib, EntryPoint = "copyfile_state_free")]
    public static partial int StateFree(nint state);

    [LibraryImport(Lib, EntryPoint = "copyfile_state_get")]
    public static partial int StateGet(nint state, uint flag, void* destination);

    [LibraryImport(Lib, EntryPoint = "copyfile_state_set")]
    public static partial int StateSet(nint state, uint flag, void* source);
}
