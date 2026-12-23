using System.Collections.Concurrent;

namespace ExploreMac.Platform;

/// <summary>項目の表示名と種類。どのスレッドからでも呼べる。</summary>
public static class SystemInfo
{
    private static readonly nint DisplayNameAtPath = ObjC.Sel("displayNameAtPath:");
    private static readonly ConcurrentDictionary<string, string> Kinds = new();
    private static readonly ConcurrentDictionary<string, bool> Packages = new();

    /// <summary>Finder での表示名。末尾の .app は付けない。</summary>
    public static string DisplayName(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        using var pool = AutoreleasePool.Push();
        var name = Foundation.String(ObjC.Send(FileManager.Default, DisplayNameAtPath, Foundation.String(path)));
        if (string.IsNullOrEmpty(name)) name = Path.GetFileName(path);
        return name.Length > 4 && name.EndsWith(".app", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    /// <summary>拡張子に対応する種類の名前。</summary>
    public static string KindLabel(string extension)
    {
        ArgumentNullException.ThrowIfNull(extension);
        return Kinds.GetOrAdd(FileTypes.Normalize(extension), static ext =>
        {
            if (ext.Length == 0) return "ファイル";
            using var pool = AutoreleasePool.Push();
            var type = FileTypes.Declared(ext);
            var label = type == 0 ? null : FileTypes.Description(type);
            return string.IsNullOrEmpty(label) ? $"{ext.ToUpperInvariant()} ファイル" : label;
        });
    }

    /// <summary>app のように、フォルダでありながら 1 つのファイルとして扱う拡張子か。</summary>
    public static bool IsPackageExtension(string extension)
    {
        ArgumentNullException.ThrowIfNull(extension);
        return Packages.GetOrAdd(FileTypes.Normalize(extension), static ext =>
        {
            using var pool = AutoreleasePool.Push();
            return FileTypes.Package(ext) != 0;
        });
    }
}
