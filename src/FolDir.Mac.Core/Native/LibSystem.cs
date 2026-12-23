using System.Runtime.InteropServices;
using System.Text;

namespace FolDir.Mac.Core;

[StructLayout(LayoutKind.Sequential)]
internal struct AttrList
{
    public ushort BitmapCount;
    public ushort Reserved;
    public uint Common, Volume, Directory, File, Fork;
}

/// <summary>64 ビット inode 版の struct stat（arm64・x64 共通の配置）。</summary>
[StructLayout(LayoutKind.Explicit, Size = 144)]
internal struct Stat
{
    [FieldOffset(0)] public int Device;
    [FieldOffset(4)] public ushort Mode;
    [FieldOffset(8)] public ulong Inode;
    [FieldOffset(96)] public long Size;

    public readonly bool IsDirectory => (Mode & 0xF000) == 0x4000;
    public readonly bool IsSymlink => (Mode & 0xF000) == 0xA000;
}

/// <summary>struct tm（macOS の配置）。</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct BrokenTime
{
    public int Second, Minute, Hour, Day, Month, Year, WeekDay, YearDay, IsDst;
    public long Offset;
    public nint Zone;
}

internal static unsafe partial class LibSystem
{
    private const string Lib = "/usr/lib/libSystem.B.dylib";
    private static readonly bool X64 = RuntimeInformation.ProcessArchitecture == Architecture.X64;

    public const int EPERM = 1, ENOENT = 2, EINTR = 4, EACCES = 13, EEXIST = 17, ENOTDIR = 20, ENOSPC = 28,
        EROFS = 30, ENOTSUP = 45, ENAMETOOLONG = 63, ENOTEMPTY = 66;
    public const int O_RDONLY = 0, O_DIRECTORY = 0x00100000, O_CLOEXEC = 0x01000000;
    public const uint RENAME_EXCL = 4;

    // open は可変長引数だが、mode を渡さない呼び出しは固定引数だけで足りる。
    [LibraryImport(Lib, EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Open(string path, int flags);

    [LibraryImport(Lib, EntryPoint = "localtime_r")]
    public static partial BrokenTime* LocalTime(long* seconds, BrokenTime* result);

    [LibraryImport(Lib, EntryPoint = "tzset")]
    public static partial void ReadTimeZone();

    [LibraryImport(Lib, EntryPoint = "close")]
    public static partial int Close(int fd);

    [LibraryImport(Lib, EntryPoint = "getattrlistbulk", SetLastError = true)]
    public static partial int GetAttrListBulk(int fd, AttrList* list, byte* buffer, nuint size, ulong options);

    [LibraryImport(Lib, EntryPoint = "mkdir", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int MakeDirectory(string path, ushort mode);

    [LibraryImport(Lib, EntryPoint = "rename", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Rename(string from, string to);

    [LibraryImport(Lib, EntryPoint = "renamex_np", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int RenameEx(string from, string to, uint flags);

    [LibraryImport(Lib, EntryPoint = "realpath", StringMarshalling = StringMarshalling.Utf8)]
    private static partial byte* RealPathNative(string path, byte* resolved);

    [LibraryImport(Lib, EntryPoint = "strerror")]
    private static partial byte* StrError(int code);

    [LibraryImport(Lib, EntryPoint = "stat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int StatArm(string path, Stat* st);
    [LibraryImport(Lib, EntryPoint = "stat$INODE64", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int StatIntel(string path, Stat* st);
    [LibraryImport(Lib, EntryPoint = "lstat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int LStatArm(string path, Stat* st);
    [LibraryImport(Lib, EntryPoint = "lstat$INODE64", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int LStatIntel(string path, Stat* st);
    [LibraryImport(Lib, EntryPoint = "fstatat", SetLastError = true)]
    private static partial int FStatAtArm(int fd, byte* path, Stat* st, int flags);
    [LibraryImport(Lib, EntryPoint = "fstatat$INODE64", SetLastError = true)]
    private static partial int FStatAtIntel(int fd, byte* path, Stat* st, int flags);

    public static bool TryStat(string path, out Stat st)
    {
        fixed (Stat* p = &st)
            return (X64 ? StatIntel(path, p) : StatArm(path, p)) == 0;
    }

    public static bool TryLStat(string path, out Stat st)
    {
        fixed (Stat* p = &st)
            return (X64 ? LStatIntel(path, p) : LStatArm(path, p)) == 0;
    }

    public static bool TryStatAt(int fd, byte* name, out Stat st)
    {
        fixed (Stat* p = &st)
            return (X64 ? FStatAtIntel(fd, name, p, 0) : FStatAtArm(fd, name, p, 0)) == 0;
    }

    public static string? RealPath(string path)
    {
        byte* buffer = stackalloc byte[1024]; // PATH_MAX
        var result = RealPathNative(path, buffer);
        return result == null ? null : Marshal.PtrToStringUTF8((nint)result);
    }

    public static string Message(int code) => code switch
    {
        EEXIST or ENOTEMPTY => "同じ名前の項目がすでにあります。",
        EACCES or EPERM => "アクセス権がありません。",
        ENOSPC => "ディスクの空き容量が足りません。",
        EROFS => "このディスクには書き込めません。",
        ENOENT => "項目が見つかりません。",
        ENOTDIR => "フォルダではありません。",
        ENAMETOOLONG => "名前が長すぎます。",
        _ => Marshal.PtrToStringUTF8((nint)StrError(code)) ?? $"エラー {code}",
    };
}
