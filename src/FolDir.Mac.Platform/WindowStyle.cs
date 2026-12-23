using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ExploreMac.Platform;

/// <summary>独自のタイトルバーに合わせたウインドウボタンの配置。メインスレッドから呼ぶ。</summary>
public static unsafe class WindowStyle
{
    private const nint FullScreenMask = 1 << 14;
    private const int ButtonCount = 3; // 閉じる、しまう、拡大

    private static readonly nint StandardWindowButton = ObjC.Sel("standardWindowButton:");
    private static readonly nint StyleMask = ObjC.Sel("styleMask");
    private static readonly nint Superview = ObjC.Sel("superview");
    private static readonly nint Frame = ObjC.Sel("frame");
    private static readonly nint SetFrame = ObjC.Sel("setFrame:");
    private static readonly nint SetFrameOrigin = ObjC.Sel("setFrameOrigin:");
    private static readonly nint SetPostsFrameChanges = ObjC.Sel("setPostsFrameChangedNotifications:");
    private static readonly nint WindowOfView = ObjC.Sel("window");
    private static readonly nint NotificationObject = ObjC.Sel("object");

    private static readonly nint DefaultCenter =
        ObjC.Send(ObjC.Class("NSNotificationCenter"), ObjC.Sel("defaultCenter"));
    private static readonly nint AddObserver = ObjC.Sel("addObserver:selector:name:object:");
    private static readonly nint RemoveObserver = ObjC.Sel("removeObserver:name:object:");
    private static readonly nint WindowChanged = ObjC.Sel("windowChanged:");
    private static readonly nint ViewChanged = ObjC.Sel("viewChanged:");
    private static readonly nint EnteringFullScreen = ObjC.Sel("enteringFullScreen:");
    private static readonly nint ExitedFullScreen = ObjC.Sel("exitedFullScreen:");
    private static readonly nint WindowClosing = ObjC.Sel("windowClosing:");

    private static readonly nint NSRunLoop = ObjC.Class("NSRunLoop");
    private static readonly nint MainRunLoop = ObjC.Sel("mainRunLoop");
    private static readonly nint PerformInModes = ObjC.Sel("performInModes:block:");
    private static readonly nint CommonModes = ObjC.Constant("Foundation", "NSRunLoopCommonModes");
    private static readonly nint BlockDescriptor = Block.CreateDescriptor("v8@?0");
    private static readonly nint FrameDidChange = ObjC.Constant("AppKit", "NSViewFrameDidChangeNotification");

    private static readonly Dictionary<nint, State> Windows = [];
    private static nint _observer;
    private static bool _arranging;

    private sealed class State(nint window)
    {
        public nint Window { get; } = window;
        public double Height;
        public bool InFullScreen;
        public bool IsScheduled;
        public nint[] Views = [];
    }

    /// <summary>ウインドウボタンを、上端から <paramref name="titleBarHeight"/> ポイントの帯の上下中央に置き続ける。</summary>
    public static void Apply(nint nsWindow, double titleBarHeight)
    {
        if (nsWindow == 0) return;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(titleBarHeight);
        using var pool = AutoreleasePool.Push();

        if (!Windows.TryGetValue(nsWindow, out var state))
        {
            Windows[nsWindow] = state = new State(nsWindow);
            ObserveWindow(nsWindow);
        }
        state.Height = titleBarHeight;
        state.InFullScreen = (ObjC.Send(nsWindow, StyleMask) & FullScreenMask) != 0;
        Arrange(nsWindow);
    }

    private static void ObserveWindow(nint window)
    {
        if (_observer == 0) _observer = CreateObserver();
        foreach (var name in (string[])
                 [
                     "NSWindowDidResizeNotification", "NSWindowDidBecomeKeyNotification",
                     "NSWindowDidResignKeyNotification", "NSWindowDidChangeBackingPropertiesNotification",
                 ])
            Observe(WindowChanged, ObjC.Constant("AppKit", name), window);
        Observe(EnteringFullScreen, ObjC.Constant("AppKit", "NSWindowWillEnterFullScreenNotification"), window);
        Observe(ExitedFullScreen, ObjC.Constant("AppKit", "NSWindowDidExitFullScreenNotification"), window);
        Observe(WindowClosing, ObjC.Constant("AppKit", "NSWindowWillCloseNotification"), window);
    }

    // AppKit は題名の変更などでもボタンを標準の位置に戻し、それはウインドウの通知では分からない。
    private static void ObserveViews(State state, ReadOnlySpan<nint> views)
    {
        if (views.SequenceEqual(state.Views)) return;
        StopObservingViews(state);
        state.Views = views.ToArray();
        foreach (var view in state.Views)
        {
            if (view == 0) continue;
            ObjC.SendWithBool(view, SetPostsFrameChanges, 1);
            Observe(ViewChanged, FrameDidChange, view);
        }
    }

    private static void StopObservingViews(State state)
    {
        foreach (var view in state.Views)
            if (view != 0) ObjC.Send(DefaultCenter, RemoveObserver, _observer, FrameDidChange, view);
        state.Views = [];
    }

    private static void Observe(nint selector, nint name, nint target) =>
        ObjC.Send(DefaultCenter, AddObserver, _observer, selector, name, target);

    private static void Arrange(nint window)
    {
        // フルスクリーンとその切り替え中のタイトルバーは AppKit が別のウインドウで動かすので触らない。
        if (_arranging || !Windows.TryGetValue(window, out var state) || state.InFullScreen) return;

        Span<nint> buttons = stackalloc nint[ButtonCount];
        for (var i = 0; i < ButtonCount; i++) buttons[i] = ObjC.Send(window, StandardWindowButton, i);
        var titleBar = buttons[0] == 0 ? 0 : ObjC.Send(buttons[0], Superview);
        var container = titleBar == 0 ? 0 : ObjC.Send(titleBar, Superview);
        if (container == 0) return;

        _arranging = true;
        ObserveViews(state, [container, .. buttons]);

        // ボタンだけを動かすと、標準の高さからはみ出た部分が切れて押せなくなる。
        var windowHeight = ObjC.GetRect(window, Frame).Height;
        var bar = ObjC.GetRect(container, Frame);
        var wanted = bar with { Y = windowHeight - state.Height, Height = state.Height };
        if (bar != wanted) ObjC.SendRect(container, SetFrame, wanted);

        var barHeight = ObjC.GetRect(titleBar, Frame).Height;
        foreach (var button in buttons)
        {
            if (button == 0) continue;
            var frame = ObjC.GetRect(button, Frame);
            var y = Math.Round((barHeight - frame.Height) / 2);
            if (frame.Y != y) ObjC.SendPoint(button, SetFrameOrigin, new CGPoint(frame.X, y));
        }
        _arranging = false;
    }

    // 位置が変わった通知の最中は、そのボタン自身を動かしても無視される。
    // 終わったあと、実行ループの次の区切りで並べ直す。
    private static void ArrangeSoon(nint window)
    {
        if (!Windows.TryGetValue(window, out var state) || state.IsScheduled || state.InFullScreen) return;
        state.IsScheduled = true;
        var block = new Block(
            (nint)(delegate* unmanaged[Cdecl]<Block*, void>)&OnArrangeSoon, BlockDescriptor, GCHandle.Alloc(state));
        ObjC.Send(ObjC.Send(NSRunLoop, MainRunLoop), PerformInModes, Foundation.ArrayOf(CommonModes), (nint)(&block));
    }

    private static nint CreateObserver()
    {
        var cls = ObjC.objc_allocateClassPair(ObjC.Class("NSObject"), "ExploreMacWindowObserver", 0);
        AddMethod(cls, WindowChanged, &OnWindowChanged);
        AddMethod(cls, ViewChanged, &OnViewChanged);
        AddMethod(cls, EnteringFullScreen, &OnEnteringFullScreen);
        AddMethod(cls, ExitedFullScreen, &OnExitedFullScreen);
        AddMethod(cls, WindowClosing, &OnWindowClosing);
        ObjC.objc_registerClassPair(cls);
        return ObjC.Send(cls, ObjC.Sel("new"));
    }

    private static void AddMethod(
        nint cls, nint selector, delegate* unmanaged[Cdecl]<nint, nint, nint, void> implementation) =>
        ObjC.class_addMethod(cls, selector, (nint)implementation, "v@:@");

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnWindowChanged(nint self, nint sel, nint notification) =>
        Arrange(ObjC.Send(notification, NotificationObject));

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnViewChanged(nint self, nint sel, nint notification)
    {
        if (!_arranging) ArrangeSoon(ObjC.Send(ObjC.Send(notification, NotificationObject), WindowOfView));
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnArrangeSoon(Block* block)
    {
        var state = Block.TakeState<State>(block);
        state.IsScheduled = false;
        Arrange(state.Window);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnEnteringFullScreen(nint self, nint sel, nint notification)
    {
        if (Windows.TryGetValue(ObjC.Send(notification, NotificationObject), out var state)) state.InFullScreen = true;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnExitedFullScreen(nint self, nint sel, nint notification)
    {
        var window = ObjC.Send(notification, NotificationObject);
        if (Windows.TryGetValue(window, out var state)) state.InFullScreen = false;
        Arrange(window);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnWindowClosing(nint self, nint sel, nint notification)
    {
        var window = ObjC.Send(notification, NotificationObject);
        ObjC.Send(DefaultCenter, RemoveObserver, self, 0, window);
        if (Windows.Remove(window, out var state)) StopObservingViews(state);
    }
}
