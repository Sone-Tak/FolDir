namespace ExploreMac.Platform;

/// <summary>拡張子から UTType を引く。返すオブジェクトは autorelease 済み。</summary>
internal static class FileTypes
{
    private static readonly nint UTType = ObjC.Class("UTType");
    private static readonly nint WithIdentifier = ObjC.Sel("typeWithIdentifier:");
    private static readonly nint WithExtension = ObjC.Sel("typeWithFilenameExtension:");
    private static readonly nint WithExtensionConforming = ObjC.Sel("typeWithFilenameExtension:conformingToType:");
    private static readonly nint IsDeclared = ObjC.Sel("isDeclared");
    private static readonly nint LocalizedDescription = ObjC.Sel("localizedDescription");

    internal static nint PlainFile => ObjC.Send(UTType, WithIdentifier, Foundation.String("public.data"));

    internal static string Normalize(string extension) => extension.TrimStart('.').ToLowerInvariant();

    /// <summary>宣言済みの型。なければ 0。</summary>
    internal static nint Declared(string extension)
    {
        if (extension.Length == 0) return 0;
        var type = ObjC.Send(UTType, WithExtension, Foundation.String(extension));
        // 拡張子だけの検索は通常のファイルの型しか返さないので、app などは別に探す。
        return type != 0 && ObjC.SendBool(type, IsDeclared) ? type : Conforming(extension, "public.directory");
    }

    /// <summary>中身がフォルダで 1 つのファイルとして扱う型。なければ 0。</summary>
    internal static nint Package(string extension) => Conforming(extension, "com.apple.package");

    private static nint Conforming(string extension, string parent)
    {
        if (extension.Length == 0) return 0;
        var type = ObjC.Send(UTType, WithExtensionConforming,
            Foundation.String(extension), ObjC.Send(UTType, WithIdentifier, Foundation.String(parent)));
        return type != 0 && ObjC.SendBool(type, IsDeclared) ? type : 0;
    }

    internal static string? Description(nint type) => Foundation.String(ObjC.Send(type, LocalizedDescription));
}
