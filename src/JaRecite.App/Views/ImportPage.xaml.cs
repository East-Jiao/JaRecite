using JaRecite_App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;

namespace JaRecite_App.Views;

public sealed partial class ImportPage : UserControl
{
    public ImportPageViewModel Vm { get; } = new();

    public ImportPage()
    {
        InitializeComponent();
        Vm.Load();
    }

    public static bool Not(bool b) => !b;

    private async void OnChooseFolderClick(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker();
        picker.FileTypeFilter.Add("*");
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.Window);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
        var folder = await picker.PickSingleFolderAsync();
        if (folder != null)
        {
            Vm.SetNotesDirectory(folder.Path);
            Vm.StatusText = $"已选择笔记目录：{folder.Path}";
        }
    }

    private async void OnImportClick(object sender, RoutedEventArgs e) =>
        await Vm.ImportAsync(Vm.NotesDirectory);

    private async void OnGenerateLocalClick(object sender, RoutedEventArgs e) =>
        await Vm.GenerateLocalAsync();

    private async void OnGenerateApiClick(object sender, RoutedEventArgs e) =>
        await Vm.GenerateApiAsync();

    private void OnCancelClick(object sender, RoutedEventArgs e) => Vm.CancelGeneration();

    private async void OnRetryClick(object sender, RoutedEventArgs e) => await Vm.RetryAsync();
}