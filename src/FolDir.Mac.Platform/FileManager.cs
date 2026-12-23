namespace ExploreMac.Platform;

internal static class FileManager
{
    /// <summary>NSFileManager.defaultManager。どのスレッドからでも使える。</summary>
    internal static readonly nint Default = ObjC.Send(ObjC.Class("NSFileManager"), ObjC.Sel("defaultManager"));
}
