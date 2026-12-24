namespace FolDir.Mac.Platform;

public sealed record VolumeInfo(
    string Name, string Path, long TotalBytes, long FreeBytes, bool IsInternal, bool IsEjectable, bool IsNetwork);
