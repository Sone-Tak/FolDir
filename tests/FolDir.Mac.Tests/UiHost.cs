using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using ExploreMac.App.Services;
using ExploreMac.App.Views;
using ExploreMac.Core;
using ExploreMac.Platform;

namespace ExploreMac.App.Tests;

/// <summary>画面なしで本物のウィンドウを動かす。使う設定とフォルダは毎回作る一時フォルダの中だけ。</summary>
internal sealed class UiHost : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "exploremac-ui-" + Guid.NewGuid().ToString("N"));
    private static readonly FilePasteboard Clipboard = FilePasteboard.Named("exploremac-ui-tests");
    public MainWindow Window { get; private set; } = null!;

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .With(Program.Fonts)
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false, OverlayPopups = true });

    public string File(string name, string text = "x")
    {
        var path = Path.Combine(Root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, text);
        return path;
    }

    public string Folder(string name) => Directory.CreateDirectory(Path.Combine(Root, name)).FullName;

    public static Task Run(Func<UiHost, Task> body) => Headless.Session.Dispatch(async () =>
    {
        using var host = new UiHost();
        Directory.CreateDirectory(host.Root);
        try { await body(host); } finally { host.Window?.Close(); }
        return 0;
    }, TestContext.Current.CancellationToken);

    public async Task Open(string? path = null, double width = 1180, double height = 760)
    {
        FileClipboard.General = Clipboard;
        SystemServices.Current = new TestServices(Path.Combine(Root + "-trash"));
        Settings.Data.Width = width;
        Settings.Data.Height = height;
        Window = new MainWindow(path ?? Root);
        Window.Show();
        await Until(() => !Window.ActiveTab.IsLoading);
    }

    public async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 400; i++)
        {
            Dispatcher.UIThread.RunJobs();
            if (done()) { Dispatcher.UIThread.RunJobs(); return; }
            await Task.Delay(10);
        }
        Assert.Fail("時間内に終わらなかった");
    }

    public string[] Names => Window.ActiveTab.Items.Select(i => i.Name).ToArray();
    public string[] SelectedNames => Window.ActiveTab.Selected.Select(i => i.Name).ToArray();
    public void Select(params string[] names) =>
        Window.ActiveTab.Selection.Set(Enumerable.Range(0, Names.Length).Where(i => names.Contains(Names[i])));

    public void Press(Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.KeyPress(key, modifiers, PhysicalKey.None, null);
        Window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        Dispatcher.UIThread.RunJobs();
    }

    public void Type(string text) { Window.KeyTextInput(text); Dispatcher.UIThread.RunJobs(); }

    /// <summary>一覧の項目の、画面上の位置。</summary>
    public Point At(string name)
    {
        var canvas = Window.Files.Canvas;
        var rect = canvas.RectOf(Array.IndexOf(Names, name));
        return canvas.TranslatePoint(new Point(rect.X + 40, rect.Center.Y - canvas.Offset), Window)!.Value;
    }

    public void Click(Point p, RawInputModifiers modifiers = RawInputModifiers.None, int count = 1)
    {
        for (var i = 0; i < count; i++)
        {
            Window.MouseDown(p, MouseButton.Left, modifiers);
            Window.MouseUp(p, MouseButton.Left, modifiers);
        }
        Dispatcher.UIThread.RunJobs();
    }

    public async Task Shot(string file, bool dark = false)
    {
        Application.Current!.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        Window.SetRenderScaling(2);
        for (var i = 0; i < 60; i++) { Dispatcher.UIThread.RunJobs(); await Task.Delay(10); }
        Window.CaptureRenderedFrame()!.Save(file, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }

    public void Dispose()
    {
        Clipboard.Clear();
        foreach (var folder in new[] { Root, Root + "-trash" })
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
    }
}

/// <summary>BuildAvaloniaApp は別スレッドから呼ばれる。同じ型の静的初期化で開始すると互いに待ち合うため、型を分ける。</summary>
internal static class Headless
{
    public static readonly HeadlessUnitTestSession Session = Start();

    private static HeadlessUnitTestSession Start()
    {
        Environment.SetEnvironmentVariable("EXPLOREMAC_SETTINGS", Path.Combine(Path.GetTempPath(), $"exploremac-ui-settings-{Environment.ProcessId}.json"));
        return HeadlessUnitTestSession.StartNew(typeof(UiHost));
    }
}

/// <summary>本物のゴミ箱の代わりに一時フォルダへ移す。ほかは本物を使う。</summary>
internal sealed class TestServices(string trash) : ISystemServices
{
    private readonly MacServices _mac = new();

    public string MoveToTrash(string path)
    {
        Directory.CreateDirectory(trash);
        var target = FileOps.UniqueName(Path.GetFileName(path), trash);
        Directory.Move(path, target);
        return target;
    }

    public string DisplayName(string path) => _mac.DisplayName(path);
    public string KindLabel(string extension) => _mac.KindLabel(extension);
    public bool IsPackageExtension(string extension) => _mac.IsPackageExtension(extension);
}
