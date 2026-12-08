using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace JaRecite_App;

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
        Heart("OnLaunched enter");
        JaRecite_App.Services.AppServices.EnsureLoaded();
        Heart("EnsureLoaded done");
        HookCrashLogging();

        Window = new MainWindow();
        Heart("MainWindow ctor done");
        DispatcherQueue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        Window.Activate();
        Heart("Activated");
    }

    public static void Heart(string stage)
    {
        try
        {
            string dir = JaRecite.Core.Storage.AppPaths.DataDirectory;
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.AppendAllText(
                System.IO.Path.Combine(dir, "heartbeat.log"), $"{DateTimeOffset.Now:HH:mm:ss.fff} {stage}\n");
        }
        catch
        {
        }
    }

    private void HookCrashLogging()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogCrash(e.ExceptionObject as Exception);
    }

    private static void LogCrash(Exception? ex)
    {
        try
        {
            string dir = JaRecite.Core.Storage.AppPaths.DataDirectory;
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.AppendAllText(
                System.IO.Path.Combine(dir, "crash.log"),
                $"{DateTimeOffset.Now:O} {ex}\n\n");
        }
        catch
        {
            // 日志失败不影响主流程
        }
    }

    /// <summary>
    /// 按设置把主题应用到当前窗口根元素。
    /// 注意：Application.RequestedTheme 在本环境赋值会触发原生崩溃，
    /// 因此统一使用 FrameworkElement.RequestedTheme（见 MainWindow.ApplyTheme）。
    /// </summary>
    public static void ApplyTheme()
    {
        if (Window is MainWindow mw) mw.ApplyTheme();
    }

    /// <summary>把主题字符串映射为 ApplicationTheme；auto 时读系统主题。</summary>
    public static Microsoft.UI.Xaml.ElementTheme MapTheme(string theme)
    {
        string t = (theme ?? "auto").ToLowerInvariant();
        if (t == "auto") t = ReadSystemTheme();
        return t == "dark"
            ? Microsoft.UI.Xaml.ElementTheme.Dark
            : Microsoft.UI.Xaml.ElementTheme.Light;
    }

    /// <summary>读取系统当前是否使用浅色主题（AppsUseLightTheme）。</summary>
    private static string ReadSystemTheme()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser
                .OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int value)
                return value == 1 ? "light" : "dark";
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
            // 读不到时回退浅色
        }
        return "light";
    }
}
