using ExploreMac.Core;
using ExploreMac.Platform;

namespace ExploreMac.App.Services;

/// <summary>Core が必要とする macOS の機能を Platform につなぐ。</summary>
internal sealed class MacServices : ISystemServices
{
    public string MoveToTrash(string path) => Trash.Move(path);
    public string DisplayName(string path) => SystemInfo.DisplayName(path);
    public string KindLabel(string extension) => SystemInfo.KindLabel(extension);
    public bool IsPackageExtension(string extension) => SystemInfo.IsPackageExtension(extension);
}
