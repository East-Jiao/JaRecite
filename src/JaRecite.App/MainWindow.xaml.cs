using JaRecite_App.Navigation;
using JaRecite_App.Services;
using JaRecite_App.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace JaRecite_App;

/// <summary>
/// 应用主窗口：左侧 NavigationView + 顶部 BreadcrumbBar + 内容宿主。
/// 面包屑与左侧选中项保持一致，点击上级面包屑返回对应层级。
/// </summary>
public sealed partial class MainWindow : Window
{
    private readonly Dictionary<string, UserControl> _pages = new();

    public MainWindow()
    {
        InitializeComponent();
        App.Heart("MainWindow InitializeComponent");

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        AppServices.EnsureLoaded();

        Crumbs.ItemsSource = AppShell.Breadcrumbs;

        ApplyWindowIcon();
        ResizeWindow();
        App.Heart("MainWindow pre-select");

        // 默认选中第一项（对话）
        RootNav.SelectedItem = RootNav.MenuItems.OfType<NavigationViewItem>().First();
        App.Heart("MainWindow selected");

        ApplyTheme();
    }

    /// <summary>
    /// 在窗口根元素上应用主题。Application.RequestedTheme 在本环境赋值会触发原生崩溃，
    /// 因此改用 FrameworkElement.RequestedTheme 作用于整个可视树。
    /// </summary>
    public void ApplyTheme()
    {
        RootGrid.RequestedTheme = App.MapTheme(AppServices.Settings.Theme);
    }

    private void RootNav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem item || item.Tag is not string tag) return;
        PageHost.Content = GetPage(tag);
    }

    private UserControl GetPage(string tag)
    {
        if (_pages.TryGetValue(tag, out var cached)) return cached;

        UserControl page = tag switch
        {
            "chat" => new ChatPage(),
            "vocabulary" => new VocabularyPage(),
            "settings" => new SettingsPage(),
            _ => new ChatPage(),
        };
        _pages[tag] = page;
        return page;
    }

    private void Crumbs_ItemClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
    {
        if (args.Item is BreadcrumbEntry entry)
            AppShell.InvokeRestore(entry);
    }

    /// <summary>显式设置窗口 / 任务栏图标，避免沿用模板图标。</summary>
    private void ApplyWindowIcon()
    {
        try
        {
            AppWindow.SetIcon("Assets/AppIcon.ico");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // 图标缺失不影响功能
        }
    }

    /// <summary>多 pane 布局按 1200×800 DIP 设定窗口（AppWindow.Resize 需物理像素）。</summary>
    private void ResizeWindow()
    {
        const int widthDip = 1200;
        const int heightDip = 800;
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        double scale = GetDpiForWindow(hwnd) / 96.0;
        if (scale <= 0) scale = 1.0;
        AppWindow.Resize(new Windows.Graphics.SizeInt32(
            (int)(widthDip * scale), (int)(heightDip * scale)));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);
}