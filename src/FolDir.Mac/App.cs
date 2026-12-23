using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using ExploreMac.App.Controls;
using ExploreMac.App.Services;
using ExploreMac.App.Views;
using ExploreMac.Core;
using ExploreMac.Platform;

namespace ExploreMac.App;

internal sealed class App : Application
{
    public override void Initialize()
    {
        Name = "ExploreMac";
        // ここで設定しないと、既定の英語のメニューが使われる。
        NativeMenu.SetMenu(this, CreateMenu());
        SystemServices.Current = new MacServices();
        Settings.Load();
        Styles.Add(new FluentTheme());
        Styles.Add(AppStyles.Create());
        // 入力欄の右クリックメニュー
        Resources["StringTextFlyoutCutText"] = "切り取り";
        Resources["StringTextFlyoutCopyText"] = "コピー";
        Resources["StringTextFlyoutPasteText"] = "貼り付け";
        // 変換中の文字は、macOS のほかのアプリと同じく、選択中の文字と置き換わって見えるようにする。
        TextPresenter.PreeditTextProperty.Changed.AddClassHandler<TextPresenter>((presenter, e) =>
        {
            if (string.IsNullOrEmpty(e.OldValue as string) && !string.IsNullOrEmpty(e.NewValue as string)
                && presenter.TemplatedParent is TextBox { SelectedText.Length: > 0 } box) box.SelectedText = "";
        });
        ApplyTheme();
        Settings.ThemeChanged += ApplyTheme;
        ApplyPalette(PlatformSettings?.GetColorValues().AccentColor1);
        if (PlatformSettings is { } platform) platform.ColorValuesChanged += (_, values) => ApplyPalette(values.AccentColor1);
    }

    private void ApplyTheme()
    {
        var theme = Settings.Data.Theme;
        RequestedThemeVariant = theme switch { ThemeChoice.Light => ThemeVariant.Light, ThemeChoice.Dark => ThemeVariant.Dark, _ => ThemeVariant.Default };
        // 画面のないテストでは、macOS のアプリとしての設定には触れない。
        if (_native) MacApp.SetAppearance(theme == ThemeChoice.System ? null : theme == ThemeChoice.Dark);
    }

    private bool _native;

    private void ApplyPalette(Color? accent)
    {
        if (accent is { } color) Palette.SetAccent(color);
        Resources.ThemeDictionaries[ThemeVariant.Light] = Palette.Light.ToResources();
        Resources.ThemeDictionaries[ThemeVariant.Dark] = Palette.Dark.ToResources();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _native = true;
            if (Settings.Data.Theme != ThemeChoice.System) ApplyTheme();
            var start = desktop.Args?.FirstOrDefault(Directory.Exists);
            desktop.MainWindow = new MainWindow(start is null ? null : Places.Normalize(start, Environment.CurrentDirectory));
            desktop.ShutdownMode = ShutdownMode.OnLastWindowClose;
            if (this.TryGetFeature<IActivatableLifetime>() is { } activation)
                activation.Activated += (_, e) =>
                {
                    if (e is not FileActivatedEventArgs files) return;
                    foreach (var path in files.Files.Select(f => Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(f)).OfType<string>())
                        desktop.Windows.OfType<MainWindow>().LastOrDefault()?.OpenFromOutside(path.Length > 1 ? path.TrimEnd('/') : path);
                };
        }
        base.OnFrameworkInitializationCompleted();
    }

    private NativeMenu CreateMenu()
    {
        static NativeMenuItem Item(string header, Action run, string? gesture = null)
        {
            var item = new NativeMenuItem(header) { Gesture = gesture is null ? null : KeyGesture.Parse(gesture) };
            item.Click += (_, _) => run();
            return item;
        }
        return
        [
            Item("ExploreMacについて", MacApp.ShowAbout),
            new NativeMenuItemSeparator(),
            Item("ExploreMacを隠す", MacApp.Hide, "Cmd+H"),
            Item("ほかを隠す", MacApp.HideOthers, "Cmd+Alt+H"),
            Item("すべてを表示", MacApp.ShowAll),
            new NativeMenuItemSeparator(),
            Item("ExploreMacを終了", () => (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.TryShutdown(), "Cmd+Q"),
        ];
    }
}
