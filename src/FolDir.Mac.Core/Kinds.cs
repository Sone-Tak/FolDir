using System.Collections.Concurrent;

namespace FolDir.Mac.Core;

/// <summary>種類名とパッケージ判定を拡張子ごとにキャッシュする。</summary>
public static class Kinds
{
    private static ConcurrentDictionary<string, string> _labels = new(StringComparer.Ordinal);
    private static ConcurrentDictionary<string, bool> _packages = new(StringComparer.Ordinal);

    public static string LabelFor(FileItem item)
    {
        if (item.IsBrowsable) return item.IsSymlink ? "フォルダのリンク" : "フォルダ";
        return _labels.GetOrAdd(item.Extension, static e => SystemServices.Current.KindLabel(e));
    }

    internal static bool IsPackage(string extension) =>
        extension.Length != 0 && _packages.GetOrAdd(extension, static e => SystemServices.Current.IsPackageExtension(e));

    internal static void Reset()
    {
        _labels = new(StringComparer.Ordinal);
        _packages = new(StringComparer.Ordinal);
    }
}
