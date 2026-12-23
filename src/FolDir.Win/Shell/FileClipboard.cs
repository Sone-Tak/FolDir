using System.Runtime.InteropServices;

namespace FolDir.Win.Shell;

/// <summary>エクスプローラーと相互にコピー・貼り付けできる形式でクリップボードを扱う。</summary>
internal static unsafe class FileClipboard
{
    private const uint HDrop = 15;
    private const uint Copy = 1, Move = 2, Link = 4;
    private static readonly uint DropEffect = NativeMethods.RegisterClipboardFormat("Preferred DropEffect");

    public static bool HasFiles => NativeMethods.IsClipboardFormatAvailable(HDrop);

    public static bool Set(IReadOnlyList<string> paths, bool cut)
    {
        if (!TryOpen()) return false;
        try
        {
            NativeMethods.EmptyClipboard();
            // DROPFILES 構造体 (20 バイト) の後ろに、NUL 区切りのパスが並ぶ。
            string list = string.Join('\0', paths) + "\0\0";
            var data = new byte[20 + list.Length * 2];
            BitConverter.TryWriteBytes(data, 20);
            BitConverter.TryWriteBytes(data.AsSpan(16), 1);
            MemoryMarshal.AsBytes(list.AsSpan()).CopyTo(data.AsSpan(20));
            return Put(HDrop, data) && Put(DropEffect, BitConverter.GetBytes(cut ? Move : Copy | Link));
        }
        finally
        {
            NativeMethods.CloseClipboard();
        }
    }

    public static (List<string> Paths, bool Cut) Get()
    {
        var paths = new List<string>();
        if (!TryOpen()) return (paths, false);
        try
        {
            nint drop = NativeMethods.GetClipboardData(HDrop);
            if (drop == 0) return (paths, false);
            uint count = NativeMethods.DragQueryFile(drop, uint.MaxValue, null, 0);
            for (uint i = 0; i < count; i++)
            {
                var buffer = new char[NativeMethods.DragQueryFile(drop, i, null, 0) + 1];
                fixed (char* p = buffer)
                {
                    uint length = NativeMethods.DragQueryFile(drop, i, p, (uint)buffer.Length);
                    paths.Add(new string(p, 0, (int)length));
                }
            }

            bool cut = false;
            nint effect = NativeMethods.GetClipboardData(DropEffect);
            if (effect != 0 && NativeMethods.GlobalLock(effect) is var value && value != null)
            {
                cut = (*(uint*)value & Move) != 0;
                NativeMethods.GlobalUnlock(effect);
            }
            return (paths, cut);
        }
        finally
        {
            NativeMethods.CloseClipboard();
        }
    }

    public static void Clear()
    {
        if (!TryOpen()) return;
        NativeMethods.EmptyClipboard();
        NativeMethods.CloseClipboard();
    }

    // 他のアプリが一瞬だけ開いていることがあるので、少し待って再試行する。
    private static bool TryOpen()
    {
        for (int i = 0; i < 5; i++)
        {
            if (NativeMethods.OpenClipboard(App.WindowHandle)) return true;
            Thread.Sleep(10);
        }
        return false;
    }

    private static bool Put(uint format, byte[] data)
    {
        nint handle = NativeMethods.GlobalAlloc(2 /* GMEM_MOVEABLE */, (nuint)data.Length);
        if (handle == 0) return false;
        data.CopyTo(new Span<byte>(NativeMethods.GlobalLock(handle), data.Length));
        NativeMethods.GlobalUnlock(handle);
        if (NativeMethods.SetClipboardData(format, handle) != 0) return true;
        NativeMethods.GlobalFree(handle);
        return false;
    }
}
