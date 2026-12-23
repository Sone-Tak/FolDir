using System.Runtime.InteropServices;

namespace FolDir.Win.Shell;

/// <summary>7-Zip などの拡張も含む、Windows 標準の右クリックメニューを表示する。</summary>
internal static unsafe class ShellContextMenu
{
    private const uint FirstId = 1, LastId = 0x7FFF;
    private static readonly Guid FolderId = typeof(IShellFolder).GUID;
    private static readonly Guid MenuId = typeof(IContextMenu).GUID;

    private static IContextMenu2? _menu2;
    private static IContextMenu3? _menu3;

    /// <param name="paths">同じフォルダーにある項目。</param>
    public static void Show(IReadOnlyList<string> paths)
    {
        nint hwnd = App.WindowHandle;
        var pidls = new List<nint>();
        IShellFolder? folder = null;
        IContextMenu? menu = null;
        nint popup = 0;
        try
        {
            var children = new List<nint>();
            foreach (var path in paths)
            {
                if (NativeMethods.SHParseDisplayName(path, 0, out nint pidl, 0, 0) < 0) continue;
                pidls.Add(pidl);
                if (NativeMethods.SHBindToParent(pidl, FolderId, out nint parent, out nint child) < 0) continue;
                if (folder is null) folder = NativeMethods.Wrap<IShellFolder>(parent);
                else Marshal.Release(parent);
                children.Add(child);
            }
            if (folder is null) return;

            fixed (nint* array = children.ToArray())
            {
                if (folder.GetUIObjectOf(hwnd, (uint)children.Count, (nint)array, MenuId, 0, out nint pointer) < 0) return;
                menu = NativeMethods.Wrap<IContextMenu>(pointer);
            }

            popup = NativeMethods.CreatePopupMenu();
            if (menu.QueryContextMenu(popup, 0, FirstId, LastId, 0x4 /* CMF_EXPLORE */) < 0) return;

            _menu3 = menu as IContextMenu3;
            _menu2 = menu as IContextMenu2;
            NativeMethods.GetCursorPos(out var cursor);
            NativeMethods.SetWindowSubclass(hwnd, &MenuProc, 1, 0);
            int command;
            try
            {
                command = NativeMethods.TrackPopupMenuEx(popup, 0x100 /* TPM_RETURNCMD */ | 0x2 /* TPM_RIGHTBUTTON */, cursor.X, cursor.Y, hwnd, 0);
            }
            finally
            {
                NativeMethods.RemoveWindowSubclass(hwnd, &MenuProc, 1);
                _menu2 = null;
                _menu3 = null;
            }
            if (command == 0) return;

            var info = new NativeMethods.CMINVOKECOMMANDINFO
            {
                Size = (uint)sizeof(NativeMethods.CMINVOKECOMMANDINFO),
                Hwnd = hwnd,
                Verb = command - (int)FirstId,
                Show = 1,
            };
            menu.InvokeCommand((nint)(&info));
        }
        finally
        {
            if (popup != 0) NativeMethods.DestroyMenu(popup);
            NativeMethods.Release(menu);
            NativeMethods.Release(folder);
            foreach (var pidl in pidls) Marshal.FreeCoTaskMem(pidl);
        }
    }

    // 「送る」などのサブメニューは、このメッセージを受け取ってから中身を作る。
    [UnmanagedCallersOnly]
    private static nint MenuProc(nint hwnd, uint message, nint wParam, nint lParam, nuint id, nuint data)
    {
        if (message is 0x117 /* INITMENUPOPUP */ or 0x2B /* DRAWITEM */ or 0x2C /* MEASUREITEM */ or 0x120 /* MENUCHAR */)
        {
            try
            {
                if (_menu3 is not null && _menu3.HandleMenuMsg2(message, wParam, lParam, out nint result) >= 0)
                {
                    return message == 0x120 ? result : message == 0x117 ? 0 : 1;
                }
                if (_menu3 is null && _menu2 is not null && _menu2.HandleMenuMsg(message, wParam, lParam) >= 0)
                {
                    return message == 0x117 ? 0 : 1;
                }
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException)
            {
                // 拡張側の失敗でアプリを落とさない。
            }
        }
        return NativeMethods.DefSubclassProc(hwnd, message, wParam, lParam);
    }
}
