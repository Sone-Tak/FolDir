using Avalonia;
using Avalonia.Media;

namespace ExploreMac.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        // 既定のアプリメニューは英語なので、App で日本語のものを作る。
        .With(new MacOSPlatformOptions { DisableDefaultApplicationMenuItems = true })
        .With(Fonts);

    /// <summary>既定では Helvetica になるため、macOS の標準の書体を指定する。日本語はヒラギノで補う。</summary>
    public static FontManagerOptions Fonts => new()
    {
        DefaultFamilyName = ".AppleSystemUIFont",
        FontFallbacks = [new FontFallback { FontFamily = new FontFamily("Hiragino Sans") }],
    };
}
