using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace FolDir.Win
{
    /// <summary>
    /// Provides application-specific behavior to supplement the default Application class.
    /// </summary>
    public partial class App : Application
    {
        /// <summary>
        /// The main application window. Use <c>App.Window</c> from any class that needs
        /// the window reference (for dialogs, pickers, interop, etc.).
        /// </summary>
        public static Window Window { get; private set; } = null!;

        /// <summary>
        /// The UI thread dispatcher. Use <c>App.DispatcherQueue</c> to marshal calls
        /// to the UI thread. Fully qualified to avoid CS0104 ambiguity with
        /// <see cref="Windows.System.DispatcherQueue"/>.
        /// </summary>
        public static Microsoft.UI.Dispatching.DispatcherQueue DispatcherQueue { get; private set; } = null!;

        /// <summary>
        /// The native window handle (HWND). Use for file pickers,
        /// <c>DataTransferManager</c>, and any WinRT interop that requires
        /// <c>InitializeWithWindow</c>.
        /// </summary>
        public static nint WindowHandle =>
            WinRT.Interop.WindowNative.GetWindowHandle(Window);

        /// <summary>
        /// Initializes the singleton application object.
        /// </summary>
        // Native AOT で発行すると、コードで new していない WinUI の型は削られ、as や is での変換がいつも失敗する。
        // 画面の部品をたどるときに変換する型を、ここでまとめて残す。
        [WinRT.DynamicWindowsRuntimeCast(typeof(Border))]
        [WinRT.DynamicWindowsRuntimeCast(typeof(BreadcrumbBarItem))]
        [WinRT.DynamicWindowsRuntimeCast(typeof(Button))]
        [WinRT.DynamicWindowsRuntimeCast(typeof(Control))]
        [WinRT.DynamicWindowsRuntimeCast(typeof(Grid))]
        [WinRT.DynamicWindowsRuntimeCast(typeof(GridViewItem))]
        [WinRT.DynamicWindowsRuntimeCast(typeof(Image))]
        [WinRT.DynamicWindowsRuntimeCast(typeof(ItemsStackPanel))]
        [WinRT.DynamicWindowsRuntimeCast(typeof(ItemsWrapGrid))]
        [WinRT.DynamicWindowsRuntimeCast(typeof(ListViewItem))]
        [WinRT.DynamicWindowsRuntimeCast(typeof(MenuFlyout))]
        [WinRT.DynamicWindowsRuntimeCast(typeof(ScrollViewer))]
        [WinRT.DynamicWindowsRuntimeCast(typeof(TabViewItem))]
        [WinRT.DynamicWindowsRuntimeCast(typeof(TextBlock))]
        [WinRT.DynamicWindowsRuntimeCast(typeof(TextBox))]
        [WinRT.DynamicWindowsRuntimeCast(typeof(TreeViewItem))]
        [WinRT.DynamicWindowsRuntimeCast(typeof(Microsoft.UI.Xaml.Controls.Primitives.ScrollBar))]
        [WinRT.DynamicWindowsRuntimeCast(typeof(Microsoft.UI.Xaml.Controls.Primitives.SelectorItem))]
        [WinRT.DynamicWindowsRuntimeCast(typeof(Microsoft.UI.Xaml.Media.Imaging.BitmapSource))]
        [WinRT.DynamicWindowsRuntimeCast(typeof(FontFamily))]
        [WinRT.DynamicWindowsRuntimeCast(typeof(FrameworkElement))]
        [WinRT.DynamicWindowsRuntimeCast(typeof(UIElement))]
        public App()
        {
            InitializeComponent();
        }

        /// <summary>
        /// Invoked when the application is launched.
        /// </summary>
        /// <param name="args">Details about the launch request and process.</param>
        protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
        {
            // ページの生成中にも使われるため、ウィンドウより先に設定する。
            DispatcherQueue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
            Window = new MainWindow();
            Window.Activate();
        }
    }
}
