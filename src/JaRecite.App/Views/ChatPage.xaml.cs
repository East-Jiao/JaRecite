using JaRecite_App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using JaRecite_App.Services;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Storage.Pickers;

namespace JaRecite_App.Views;

public sealed partial class ChatPage : UserControl
{
    public ChatPageViewModel Vm { get; } = new();

    public ChatPage()
    {
        InitializeComponent();
        Vm.Load();
        Vm.Messages.CollectionChanged += (_, _) => ScrollToEnd();
    }

    // ---------- 供 x:Bind 使用的辅助 ----------

    public static HorizontalAlignment Align(bool isUser) =>
        isUser ? HorizontalAlignment.Right : HorizontalAlignment.Left;

    /// <summary>用户消息用强调色底、助手消息用卡片底；资源缺失时回退到固定色。</summary>
    public static Brush BubbleBrush(bool isUser)
    {
        string key = isUser ? "AccentFillColorDefaultBrush" : "CardBackgroundFillColorDefaultBrush";
        if (Application.Current.Resources.TryGetValue(key, out var res) && res is Brush brush)
            return brush;
        return new SolidColorBrush(isUser
            ? Windows.UI.Color.FromArgb(0xFF, 0x3B, 0x4C, 0xCA)
            : Windows.UI.Color.FromArgb(0xFF, 0x2B, 0x2B, 0x2B));
    }

    public static bool Not(bool b) => !b;

    // ---------- 事件 ----------

    private void OnSuggestionClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag }) Vm.SendSuggestion(tag);
    }

    private void OnSendClick(object sender, RoutedEventArgs e) => _ = Vm.SendAsync();

    private void OnInputKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter)
        {
            e.Handled = true;
            _ = Vm.SendAsync();
        }
    }

    private void OnApiSettingsClick(object sender, RoutedEventArgs e)
    {
        Vm.RefreshFlyout();
        FlyoutBase.ShowAttachedFlyout(ApiSettingsButton);
    }

    private void OnSaveFlyoutClick(object sender, RoutedEventArgs e)
    {
        Vm.FlyoutApiKey = FlyoutKeyBox.Password;
        Vm.SaveFlyoutSettings();
        FlyoutKeyBox.Password = "";
        FlyoutBase.GetAttachedFlyout(ApiSettingsButton)?.Hide();
    }

    private async void OnImportClick(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker();
        picker.FileTypeFilter.Add("*");
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.Window);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
        var folder = await picker.PickSingleFolderAsync();
        if (folder == null) return;

        Vm.AppendAssistant($"正在导入 {folder.Path} …");
        var report = await Task.Run(() => AppServices.ImportNotes(folder.Path));
        Vm.AppendAssistant(
            $"导入完成：{report.FilesImported} 个文件，课时 {report.LessonCount}，" +
            $"单词 {report.VocabularyTotal}，语法点 {report.GrammarPointCount}，跳过 {report.FilesSkipped}。");
    }

    private void ScrollToEnd()
    {
        MessageList.UpdateLayout();
        int count = MessageList.Items.Count;
        if (count > 0) MessageList.ScrollIntoView(MessageList.Items[count - 1]);
    }
}