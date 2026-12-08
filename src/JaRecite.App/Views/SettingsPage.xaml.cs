using JaRecite_App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;

namespace JaRecite_App.Views;

public sealed partial class SettingsPage : UserControl
{
    public SettingsPageViewModel Vm { get; } = new();

    public SettingsPage()
    {
        InitializeComponent();
        Vm.Load();
        SelectTheme(Vm.Theme);
    }

    public static bool Not(bool b) => !b;

    private void SelectTheme(string theme)
    {
        foreach (var item in ThemeBox.Items.OfType<ComboBoxItem>())
        {
            if (string.Equals(item.Tag as string, theme, StringComparison.Ordinal))
            {
                ThemeBox.SelectedItem = item;
                return;
            }
        }
        ThemeBox.SelectedIndex = 0;
    }

    private void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThemeBox.SelectedItem is ComboBoxItem { Tag: string tag })
            Vm.Theme = tag;
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        // 从 PasswordBox 读取当前输入（不持久化到 VM 之外）
        Vm.ApiKeyInput = ApiKeyBox.Password;
        Vm.Save();
    }

    private async void OnTestClick(object sender, RoutedEventArgs e) =>
        await Vm.TestConnectionAsync();

    private async void OnChooseFolderClick(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker();
        picker.FileTypeFilter.Add("*");
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.Window);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
        var folder = await picker.PickSingleFolderAsync();
        if (folder != null) Vm.SetNotesDirectory(folder.Path);
    }
}