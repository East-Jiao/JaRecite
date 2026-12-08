using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace JaRecite_App.Navigation;

/// <summary>面包屑的一项：显示文本 + 点击后恢复到该层级的动作。</summary>
public sealed partial class BreadcrumbEntry : ObservableObject
{
    [ObservableProperty]
    public partial string Label { get; set; } = "";

    /// <summary>点击该面包屑时恢复到的页面状态；为 null 表示不可点击（当前层）。</summary>
    public Action? Restore { get; set; }

    public BreadcrumbEntry() { }

    public BreadcrumbEntry(string label, Action? restore = null)
    {
        Label = label;
        Restore = restore;
    }
}

/// <summary>
/// 页面与外壳之间的导航通道：页面在内部状态变化时调用 SetTrail 更新面包屑，
/// 面包屑点击回调恢复对应层级。与左侧 NavigationView 选中项保持一致。
/// </summary>
public static class AppShell
{
    public static ObservableCollection<BreadcrumbEntry> Breadcrumbs { get; } = new();

    /// <summary>由 MainWindow 订阅，用于在面包屑变化时刷新 UI。</summary>
    public static event Action? BreadcrumbsChanged;

    public static void SetTrail(params BreadcrumbEntry[] trail)
    {
        Breadcrumbs.Clear();
        foreach (var entry in trail) Breadcrumbs.Add(entry);
        BreadcrumbsChanged?.Invoke();
    }

    /// <summary>点击面包屑：恢复该层级。</summary>
    public static void InvokeRestore(BreadcrumbEntry entry) => entry.Restore?.Invoke();
}