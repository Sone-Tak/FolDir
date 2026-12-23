using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ExploreMac.Platform;

/// <summary>クイックルックのパネル。メインスレッドから呼ぶ。</summary>
public static unsafe class QuickLook
{
    private const nint KeyDown = 10, KeyUp = 11;
    private const ushort LeftArrow = 123, RightArrow = 124, DownArrow = 125, UpArrow = 126;

    private static readonly nint PanelClass = LoadPanelClass();
    private static readonly nint SharedPanel = ObjC.Sel("sharedPreviewPanel");
    private static readonly nint SharedPanelExists = ObjC.Sel("sharedPreviewPanelExists");
    private static readonly nint IsVisibleSel = ObjC.Sel("isVisible");
    private static readonly nint UpdateController = ObjC.Sel("updateController");
    private static readonly nint DataSource = ObjC.Sel("dataSource");
    private static readonly nint SetDataSource = ObjC.Sel("setDataSource:");
    private static readonly nint SetDelegate = ObjC.Sel("setDelegate:");
    private static readonly nint ReloadData = ObjC.Sel("reloadData");
    private static readonly nint SetIndex = ObjC.Sel("setCurrentPreviewItemIndex:");
    private static readonly nint MakeKeyAndOrderFront = ObjC.Sel("makeKeyAndOrderFront:");
    private static readonly nint OrderOut = ObjC.Sel("orderOut:");
    private static readonly nint Count = ObjC.Sel("count");
    private static readonly nint ObjectAtIndex = ObjC.Sel("objectAtIndex:");
    private static readonly nint MainWindow = ObjC.Sel("mainWindow");
    private static readonly nint FirstResponder = ObjC.Sel("firstResponder");
    private static readonly nint EventType = ObjC.Sel("type");
    private static readonly nint EventKeyCode = ObjC.Sel("keyCode");
    private static readonly nint KeyDownSel = ObjC.Sel("keyDown:");
    private static readonly nint KeyUpSel = ObjC.Sel("keyUp:");

    private static string[] _paths = [];
    private static nint _items; // 表示中の NSURL の配列（retain 済み）
    private static nint _source;
    private static bool _controllerInstalled;

    public static bool IsVisible
    {
        get
        {
            using var pool = AutoreleasePool.Push();
            return VisiblePanel() != 0;
        }
    }

    /// <summary>開いていれば閉じ、閉じていれば開く。</summary>
    public static void Toggle(IReadOnlyList<string> paths, int index)
    {
        using var pool = AutoreleasePool.Push();
        if (VisiblePanel() is not 0 and var visible)
        {
            ObjC.Send(visible, OrderOut, 0);
            return;
        }
        if (paths.Count == 0) return;

        InstallController();
        SetItems(paths);
        var panel = ObjC.Send(PanelClass, SharedPanel);
        ObjC.Send(panel, UpdateController);
        // ウインドウが前面にないなど、パネルが操作役を見つけられなかった場合に備える。
        if (ObjC.Send(panel, DataSource) != Source) Attach(panel);
        Show(panel, index);
        ObjC.Send(panel, MakeKeyAndOrderFront, 0);
    }

    /// <summary>選択が変わったときに内容を差し替える。閉じていれば何もしない。</summary>
    public static void Update(IReadOnlyList<string> paths, int index)
    {
        using var pool = AutoreleasePool.Push();
        var panel = VisiblePanel();
        if (panel == 0) return;

        if (_paths.SequenceEqual(paths))
        {
            ObjC.Send(panel, SetIndex, Clamp(index));
            return;
        }
        SetItems(paths);
        Show(panel, index);
    }

    public static void Close()
    {
        using var pool = AutoreleasePool.Push();
        if (VisiblePanel() is not 0 and var panel) ObjC.Send(panel, OrderOut, 0);
    }

    /// <summary>パネルに項目を渡すオブジェクト。パネルは retain しないので、作ったら解放しない。</summary>
    internal static nint Source => _source != 0 ? _source : _source = CreateSource();

    internal static void SetItems(IReadOnlyList<string> paths)
    {
        var items = ObjC.Retain(Foundation.Urls(paths));
        if (_items != 0) ObjC.Send(_items, ObjC.Sel("autorelease"));
        _items = items;
        _paths = [.. paths];
    }

    private static nint LoadPanelClass()
    {
        ObjC.Load("QuickLookUI");
        return ObjC.Class("QLPreviewPanel");
    }

    // 共有パネルは取得するだけで作られるので、先に有無を確かめる。
    private static nint VisiblePanel()
    {
        if (!ObjC.SendBool(PanelClass, SharedPanelExists)) return 0;
        var panel = ObjC.Send(PanelClass, SharedPanel);
        return ObjC.SendBool(panel, IsVisibleSel) ? panel : 0;
    }

    private static void Show(nint panel, int index)
    {
        ObjC.Send(panel, ReloadData);
        if (_paths.Length > 0) ObjC.Send(panel, SetIndex, Clamp(index));
    }

    private static nint Clamp(int index) => Math.Clamp(index, 0, Math.Max(0, _paths.Length - 1));

    private static void Attach(nint panel)
    {
        ObjC.Send(panel, SetDataSource, Source);
        ObjC.Send(panel, SetDelegate, Source);
    }

    private static nint CreateSource()
    {
        var cls = ObjC.objc_allocateClassPair(ObjC.Class("NSObject"), "ExploreMacPreviewSource", 0);
        AddMethod(cls, "numberOfPreviewItemsInPreviewPanel:",
            (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, nint>)&NumberOfItems, "q@:@");
        AddMethod(cls, "previewPanel:previewItemAtIndex:",
            (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, nint, nint>)&ItemAtIndex, "@@:@q");
        AddMethod(cls, "previewPanel:handleEvent:",
            (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, nint, byte>)&HandleEvent, "B@:@@");
        foreach (var name in (string[])["QLPreviewPanelDataSource", "QLPreviewPanelDelegate"])
            if (ObjC.objc_getProtocol(name) is not 0 and var protocol) ObjC.class_addProtocol(cls, protocol);
        ObjC.objc_registerClassPair(cls);
        return ObjC.Send(cls, ObjC.Sel("new"));
    }

    // パネルはレスポンダチェーンから操作役を探す。その終端にいる NSApplication に役目を持たせれば、
    // Avalonia のウインドウに手を入れずに済む。
    internal static void InstallController()
    {
        if (_controllerInstalled) return;
        _controllerInstalled = true;
        var app = ObjC.Send(ObjC.Class("NSApplication"), ObjC.Sel("sharedApplication"));
        var cls = ObjC.object_getClass(app);
        AddMethod(cls, "acceptsPreviewPanelControl:",
            (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, byte>)&AcceptsControl, "B@:@");
        AddMethod(cls, "beginPreviewPanelControl:",
            (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, void>)&BeginControl, "v@:@");
        AddMethod(cls, "endPreviewPanelControl:",
            (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, void>)&EndControl, "v@:@");
    }

    private static void AddMethod(nint cls, string selector, nint implementation, string types) =>
        ObjC.class_addMethod(cls, ObjC.Sel(selector), implementation, types);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nint NumberOfItems(nint self, nint sel, nint panel) => _items == 0 ? 0 : ObjC.Send(_items, Count);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nint ItemAtIndex(nint self, nint sel, nint panel, nint index) =>
        _items == 0 || index < 0 || index >= ObjC.Send(_items, Count) ? 0 : ObjC.Send(_items, ObjectAtIndex, index);

    // Finder と同じく、パネルが前面にあっても矢印キーで一覧の選択を動かせるようにする。
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte HandleEvent(nint self, nint sel, nint panel, nint nsEvent)
    {
        var type = ObjC.Send(nsEvent, EventType);
        if (type is not (KeyDown or KeyUp)) return 0;

        var forward = (ushort)ObjC.Send(nsEvent, EventKeyCode) switch
        {
            UpArrow or DownArrow => true,
            LeftArrow or RightArrow => _paths.Length <= 1, // 複数ならパネル自身が前後の項目へ動く
            _ => false,
        };
        if (!forward) return 0;

        var window = ObjC.Send(ObjC.Send(ObjC.Class("NSApplication"), ObjC.Sel("sharedApplication")), MainWindow);
        var responder = window == 0 || window == panel ? 0 : ObjC.Send(window, FirstResponder);
        if (responder == 0) return 0;
        ObjC.Send(responder, type == KeyDown ? KeyDownSel : KeyUpSel, nsEvent);
        return 1;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte AcceptsControl(nint self, nint sel, nint panel) => 1;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void BeginControl(nint self, nint sel, nint panel) => Attach(panel);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void EndControl(nint self, nint sel, nint panel)
    {
        ObjC.Send(panel, SetDataSource, 0);
        ObjC.Send(panel, SetDelegate, 0);
    }
}
