using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace FolDir.Win.Shell;

internal static unsafe partial class NativeMethods
{
    // ---- shell32 ----
    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int SHCreateItemFromParsingName(string path, nint bindContext, in Guid iid, out nint item);

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int SHParseDisplayName(string name, nint bindContext, out nint pidl, uint attributesIn, nint attributesOut);

    [LibraryImport("shell32.dll")]
    public static partial int SHBindToParent(nint pidl, in Guid iid, out nint folder, out nint childPidl);

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SHObjectProperties(nint hwnd, uint objectType, string name, string? page);

    [LibraryImport("shell32.dll", EntryPoint = "SHGetFileInfoW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint SHGetFileInfo(string path, uint attributes, SHFILEINFO* info, uint size, uint flags);

    [LibraryImport("shell32.dll", EntryPoint = "DragQueryFileW")]
    public static partial uint DragQueryFile(nint drop, uint index, char* buffer, uint length);

    [LibraryImport("shell32.dll")]
    public static partial int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out nint path);

    [StructLayout(LayoutKind.Sequential)]
    public struct SHFILEINFO
    {
        public nint Icon;
        public int IconIndex;
        public uint Attributes;
        public fixed char DisplayName[260];
        public fixed char TypeName[80];
    }

    // ---- ole32 ----
    [LibraryImport("ole32.dll")]
    public static partial int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint instance);

    // ---- gdi32 ----
    [LibraryImport("gdi32.dll", EntryPoint = "GetObjectW")]
    public static partial int GetObject(nint handle, int size, BITMAP* bitmap);

    [LibraryImport("gdi32.dll")]
    public static partial int GetDIBits(nint dc, nint bitmap, uint start, uint lines, void* bits, BITMAPINFOHEADER* info, uint usage);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeleteObject(nint handle);

    [LibraryImport("user32.dll")]
    public static partial nint GetDC(nint hwnd);

    [LibraryImport("user32.dll")]
    public static partial int ReleaseDC(nint hwnd, nint dc);

    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAP
    {
        public int Type, Width, Height, WidthBytes;
        public ushort Planes, BitsPixel;
        public nint Bits;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFOHEADER
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, SizeImage;
        public int XPelsPerMeter, YPelsPerMeter;
        public uint ClrUsed, ClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SIZE { public int Width, Height; }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    // ---- clipboard ----
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool OpenClipboard(nint owner);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseClipboard();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EmptyClipboard();

    [LibraryImport("user32.dll")]
    public static partial nint SetClipboardData(uint format, nint handle);

    [LibraryImport("user32.dll")]
    public static partial nint GetClipboardData(uint format);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsClipboardFormatAvailable(uint format);

    [LibraryImport("user32.dll")]
    public static partial uint GetClipboardSequenceNumber();

    [LibraryImport("user32.dll", EntryPoint = "RegisterClipboardFormatW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint RegisterClipboardFormat(string name);

    [LibraryImport("kernel32.dll")]
    public static partial nint GlobalAlloc(uint flags, nuint bytes);

    [LibraryImport("kernel32.dll")]
    public static partial void* GlobalLock(nint handle);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GlobalUnlock(nint handle);

    [LibraryImport("kernel32.dll")]
    public static partial nint GlobalFree(nint handle);

    // ---- menus ----
    [LibraryImport("user32.dll")]
    public static partial nint CreatePopupMenu();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DestroyMenu(nint menu);

    [LibraryImport("user32.dll")]
    public static partial int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint hwnd, nint parameters);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetCursorPos(out POINT point);

    [LibraryImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowSubclass(nint hwnd, delegate* unmanaged<nint, uint, nint, nint, nuint, nuint, nint> proc, nuint id, nuint data);

    [LibraryImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool RemoveWindowSubclass(nint hwnd, delegate* unmanaged<nint, uint, nint, nint, nuint, nuint, nint> proc, nuint id);

    [LibraryImport("comctl32.dll")]
    public static partial nint DefSubclassProc(nint hwnd, uint message, nint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential)]
    public struct CMINVOKECOMMANDINFO
    {
        public uint Size, Mask;
        public nint Hwnd, Verb, Parameters, Directory;
        public int Show;
        public uint HotKey;
        public nint Icon;
    }

    /// <summary>COM ポインターを所有権ごと受け取り、使い終わったら <see cref="Release"/> で確実に解放する。</summary>
    public static T Wrap<T>(nint pointer) where T : class
    {
        try
        {
            return (T)Wrappers.GetOrCreateObjectForComInstance(pointer, CreateObjectFlags.UniqueInstance);
        }
        finally
        {
            Marshal.Release(pointer);
        }
    }

    /// <summary>ネイティブ側へ渡すポインター。渡した側が Marshal.Release で解放する。</summary>
    public static nint ToPointer(IFileOperationProgressSink sink)
    {
        nint unknown = Wrappers.GetOrCreateComInterfaceForObject(sink, CreateComInterfaceFlags.None);
        try
        {
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown, typeof(IFileOperationProgressSink).GUID, out nint pointer));
            return pointer;
        }
        finally
        {
            Marshal.Release(unknown);
        }
    }

    public static void Release(object? com) => (com as ComObject)?.FinalRelease();

    private static readonly StrategyBasedComWrappers Wrappers = new();
}

[GeneratedComInterface, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
internal partial interface IShellItemImageFactory
{
    [PreserveSig] int GetImage(NativeMethods.SIZE size, int flags, out nint bitmap);
}

[GeneratedComInterface, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
internal partial interface IShellItem
{
    void BindToHandler(nint bindContext, in Guid handler, in Guid iid, out nint result);
    void GetParent(out nint parent);
    [PreserveSig] int GetDisplayName(uint kind, out nint name);
}

[GeneratedComInterface, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2")]
internal partial interface IFileOperationProgressSink
{
    void StartOperations();
    void FinishOperations(int result);
    void PreRenameItem(uint flags, nint item, nint newName);
    void PostRenameItem(uint flags, nint item, nint newName, int result, nint created);
    void PreMoveItem(uint flags, nint item, nint destination, nint newName);
    void PostMoveItem(uint flags, nint item, nint destination, nint newName, int result, nint created);
    void PreCopyItem(uint flags, nint item, nint destination, nint newName);
    void PostCopyItem(uint flags, nint item, nint destination, nint newName, int result, nint created);
    void PreDeleteItem(uint flags, nint item);
    void PostDeleteItem(uint flags, nint item, int result, nint created);
    void PreNewItem(uint flags, nint destination, nint newName);
    void PostNewItem(uint flags, nint destination, nint newName, nint templateName, uint attributes, int result, nint created);
    void UpdateProgress(uint total, uint done);
    void ResetTimer();
    void PauseTimer();
    void ResumeTimer();
}

// 使わないメソッドも、vtable の並びを合わせるために宣言が必要。
[GeneratedComInterface, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8")]
internal partial interface IFileOperation
{
    void Advise(nint sink, out uint cookie);
    void Unadvise(uint cookie);
    void SetOperationFlags(uint flags);
    void SetProgressMessage(nint message);
    void SetProgressDialog(nint dialog);
    void SetProperties(nint properties);
    void SetOwnerWindow(nint hwnd);
    void ApplyPropertiesToItem(nint item);
    void ApplyPropertiesToItems(nint items);
    void RenameItem(nint item, [MarshalAs(UnmanagedType.LPWStr)] string newName, nint sink);
    void RenameItems(nint items, nint newName);
    void MoveItem(nint item, nint destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName, nint sink);
    void MoveItems(nint items, nint destination);
    void CopyItem(nint item, nint destination, nint copyName, nint sink);
    void CopyItems(nint items, nint destination);
    void DeleteItem(nint item, nint sink);
    void DeleteItems(nint items);
    void NewItem(nint destination, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name, nint templateName, nint sink);
    [PreserveSig] int PerformOperations();
    void GetAnyOperationsAborted(out int aborted);
}

[GeneratedComInterface, Guid("000214E6-0000-0000-C000-000000000046")]
internal partial interface IShellFolder
{
    void ParseDisplayName(nint hwnd, nint bindContext, nint name, nint eaten, out nint pidl, nint attributes);
    void EnumObjects(nint hwnd, uint flags, out nint enumerator);
    void BindToObject(nint pidl, nint bindContext, in Guid iid, out nint result);
    void BindToStorage(nint pidl, nint bindContext, in Guid iid, out nint result);
    [PreserveSig] int CompareIDs(nint lParam, nint pidl1, nint pidl2);
    void CreateViewObject(nint hwnd, in Guid iid, out nint result);
    void GetAttributesOf(uint count, nint pidls, nint attributes);
    [PreserveSig] int GetUIObjectOf(nint hwnd, uint count, nint pidls, in Guid iid, nint reserved, out nint result);
}

[GeneratedComInterface, Guid("000214e4-0000-0000-c000-000000000046")]
internal partial interface IContextMenu
{
    [PreserveSig] int QueryContextMenu(nint menu, uint index, uint firstId, uint lastId, uint flags);
    [PreserveSig] int InvokeCommand(nint info);
    [PreserveSig] int GetCommandString(nuint id, uint type, nint reserved, nint name, uint length);
}

[GeneratedComInterface, Guid("000214f4-0000-0000-c000-000000000046")]
internal partial interface IContextMenu2 : IContextMenu
{
    [PreserveSig] int HandleMenuMsg(uint message, nint wParam, nint lParam);
}

[GeneratedComInterface, Guid("BCFCE0A0-EC17-11d0-8D10-00A0C90F2719")]
internal partial interface IContextMenu3 : IContextMenu2
{
    [PreserveSig] int HandleMenuMsg2(uint message, nint wParam, nint lParam, out nint result);
}
