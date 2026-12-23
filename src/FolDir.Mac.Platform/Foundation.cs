using System.Runtime.InteropServices;
using System.Text;

namespace FolDir.Mac.Platform;

/// <summary>Foundation の値と .NET の値の変換。返すオブジェクトはすべて autorelease 済み。</summary>
internal static unsafe class Foundation
{
    private static readonly nint NSString = ObjC.Class("NSString");
    private static readonly nint NSUrl = ObjC.Class("NSURL");
    private static readonly nint NSMutableArray = ObjC.Class("NSMutableArray");

    private static readonly nint StringWithCharacters = ObjC.Sel("stringWithCharacters:length:");
    private static readonly nint Utf8String = ObjC.Sel("UTF8String");
    private static readonly nint UrlWithRepresentation =
        ObjC.Sel("fileURLWithFileSystemRepresentation:isDirectory:relativeToURL:");
    private static readonly nint UrlPath = ObjC.Sel("path");
    private static readonly nint IsFileUrl = ObjC.Sel("isFileURL");
    private static readonly nint Array = ObjC.Sel("array");
    private static readonly nint AddObject = ObjC.Sel("addObject:");
    private static readonly nint Count = ObjC.Sel("count");
    private static readonly nint ObjectAtIndex = ObjC.Sel("objectAtIndex:");
    private static readonly nint LocalizedDescription = ObjC.Sel("localizedDescription");

    internal static nint String(string value)
    {
        fixed (char* chars = value)
            return ObjC.Send(NSString, StringWithCharacters, (nint)chars, value.Length);
    }

    internal static string? String(nint value) =>
        value == 0 ? null : Marshal.PtrToStringUTF8(ObjC.Send(value, Utf8String));

    /// <summary>
    /// パスのバイト列を変えずに URL にする。fileURLWithPath: は濁点などを分解した形に変えることがあるため使わない。
    /// </summary>
    internal static nint Url(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (path.Contains('\0')) throw new ArgumentException("パスに使えない文字が含まれています。", nameof(path));

        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        // フォルダを指すシンボリックリンクをフォルダとして渡すと、リンク先が操作の対象になる。
        var attributes = new FileInfo(full).Attributes;
        var isDirectory = (int)attributes != -1
            && attributes.HasFlag(FileAttributes.Directory)
            && !attributes.HasFlag(FileAttributes.ReparsePoint);

        fixed (byte* bytes = Encoding.UTF8.GetBytes(full + '\0'))
            return ObjC.SendWithBool(NSUrl, UrlWithRepresentation, (nint)bytes, isDirectory ? (byte)1 : (byte)0, 0);
    }

    internal static nint Urls(IEnumerable<string> paths)
    {
        var array = ObjC.Send(NSMutableArray, Array);
        foreach (var path in paths) ObjC.Send(array, AddObject, Url(path));
        return array;
    }

    internal static nint ArrayOf(nint item)
    {
        var array = ObjC.Send(NSMutableArray, Array);
        ObjC.Send(array, AddObject, item);
        return array;
    }

    // fileSystemRepresentation も濁点などを分解することがあるため使わない。
    internal static string? PathOf(nint url) =>
        url != 0 && ObjC.SendBool(url, IsFileUrl) ? String(ObjC.Send(url, UrlPath)) : null;

    internal static List<nint> Items(nint array)
    {
        if (array == 0) return [];
        var count = (int)ObjC.Send(array, Count);
        var items = new List<nint>(count);
        for (var i = 0; i < count; i++) items.Add(ObjC.Send(array, ObjectAtIndex, i));
        return items;
    }

    internal static string ErrorText(nint error) =>
        (error == 0 ? null : String(ObjC.Send(error, LocalizedDescription))) ?? "原因不明のエラーが発生しました。";
}
