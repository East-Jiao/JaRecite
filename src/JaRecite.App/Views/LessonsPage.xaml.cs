using JaRecite_App.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace JaRecite_App.Views;

public sealed partial class LessonsPage : UserControl
{
    public LessonsPageViewModel Vm { get; } = new();

    public LessonsPage()
    {
        InitializeComponent();
        Vm.Load();
    }
}