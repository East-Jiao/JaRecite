using JaRecite_App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace JaRecite_App.Views;

public sealed partial class VocabularyPage : UserControl
{
    public VocabularyPageViewModel Vm { get; } = new();

    public VocabularyPage()
    {
        InitializeComponent();
        Vm.Load();
    }

    // ---------- 供 x:Bind 使用的可见性辅助 ----------

    public static Visibility RootVis(VocabMode m) => m == VocabMode.Root ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility LessonPickVis(VocabMode m) => m == VocabMode.LessonPick ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility LessonWordsVis(VocabMode m) => m == VocabMode.LessonWords ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility WordListVis(VocabMode m) =>
        m is VocabMode.Root or VocabMode.LessonWords ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility CardVis(VocabMode m, bool finished) =>
        m == VocabMode.Flashcard && !finished ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility FinishedVis(VocabMode m, bool finished) =>
        m == VocabMode.Flashcard && finished ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility BoolVis(bool b) => b ? Visibility.Visible : Visibility.Collapsed;

    // ---------- 事件 ----------

    private void OnLessonPickClick(object sender, RoutedEventArgs e) => Vm.GoLessonPick();

    private void OnGlobalRoundClick(object sender, RoutedEventArgs e) => Vm.StartGlobalRound();

    private void OnLessonRoundClick(object sender, RoutedEventArgs e) => Vm.StartLessonRound();

    private void OnFlipClick(object sender, RoutedEventArgs e) => Vm.Flip();

    private void OnRememberClick(object sender, RoutedEventArgs e) => Vm.MarkRemembered();

    private void OnForgottenClick(object sender, RoutedEventArgs e) => Vm.MarkForgotten();

    private void OnRetryClick(object sender, RoutedEventArgs e) => Vm.RetryForgotten();

    private void OnBackToRootClick(object sender, RoutedEventArgs e) => Vm.GoRoot();

    private void OnLessonPickSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LessonPickList.SelectedItem is LessonRow row)
            Vm.OpenLesson(row);
    }
}