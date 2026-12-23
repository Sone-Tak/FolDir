using FolDir.Win.Services;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace FolDir.Win
{
    /// <summary>The application window. This hosts a Frame that displays <see cref="MainPage"/>.</summary>
    public sealed partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();

            ExtendsContentIntoTitleBar = true;
            AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
            AppWindow.SetIcon(Path.Join(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));

            var settings = AppSettings.Current;
            if (settings.WindowWidth > 400 && settings.WindowHeight > 300)
            {
                AppWindow.Resize(new SizeInt32(settings.WindowWidth, settings.WindowHeight));
            }
            Closed += (_, _) =>
            {
                if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored })
                {
                    settings.WindowWidth = AppWindow.Size.Width;
                    settings.WindowHeight = AppWindow.Size.Height;
                }
                settings.SaveOnClose();
            };

            ApplyTheme();
            RootFrame.Navigate(typeof(MainPage));
        }

        /// <summary>設定で選んだ配色にする。「Windows の設定に合わせる」では、Windows 側の変更にもそのまま追従する。</summary>
        public void ApplyTheme()
        {
            (RootFrame.RequestedTheme, AppWindow.TitleBar.PreferredTheme) = AppSettings.Current.Theme switch
            {
                AppTheme.Light => (ElementTheme.Light, TitleBarTheme.Light),
                AppTheme.Dark => (ElementTheme.Dark, TitleBarTheme.Dark),
                _ => (ElementTheme.Default, TitleBarTheme.UseDefaultAppMode),
            };
        }

        public void ToggleFullScreen() => AppWindow.SetPresenter(
            AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen ? AppWindowPresenterKind.Default : AppWindowPresenterKind.FullScreen);

        /// <summary>つかんでウィンドウを動かせる部分と、OS の最小化ボタンなどに空ける幅を設定する。</summary>
        public void UseTitleBar(FrameworkElement dragRegion)
        {
            SetTitleBar(dragRegion);
            void Reserve() => dragRegion.MinWidth = AppWindow.TitleBar.RightInset / (Content?.XamlRoot?.RasterizationScale ?? 1.0) + 48;
            Reserve();
            SizeChanged += (_, _) => Reserve();
        }
    }
}
