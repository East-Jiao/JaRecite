using JaRecite.Core.Models;
using JaRecite_App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace JaRecite_App.Views;

public sealed partial class GrammarPracticePage : UserControl
{
    public GrammarPracticePageViewModel Vm { get; } = new();

    public GrammarPracticePage()
    {
        InitializeComponent();
        Vm.Load();
    }

    // ---------- 供 x:Bind 使用的辅助 ----------

    public static Visibility RootVis(GrammarMode m) => m == GrammarMode.Root ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility LessonPickVis(GrammarMode m) => m == GrammarMode.LessonPick ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility RoundActiveVis(GrammarMode m, bool finished) =>
        m == GrammarMode.Round && !finished ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility CardVis(GrammarMode m, bool finished) =>
        m == GrammarMode.Round && !finished ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility FinishedVis(GrammarMode m, bool finished) =>
        m == GrammarMode.Round && finished ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility BoolVis(bool b) => b ? Visibility.Visible : Visibility.Collapsed;
    public static bool Not(bool b) => !b;

    public static InfoBarSeverity Severity(bool correct) =>
        correct ? InfoBarSeverity.Success : InfoBarSeverity.Error;

    public static string ResultTitle(bool correct) => correct ? "回答正确" : "回答错误";

    public static string AnswerLine(Question? q) =>
        q == null ? "" : $"正确答案：{q.AnswerText}";

    // ---------- 事件 ----------

    private void OnLessonPickClick(object sender, RoutedEventArgs e) => Vm.GoLessonPick();
    private void OnGlobalRoundClick(object sender, RoutedEventArgs e) => Vm.StartGlobalRound();
    private void OnSubmitClick(object sender, RoutedEventArgs e) => Vm.Submit();
    private void OnNextClick(object sender, RoutedEventArgs e) => Vm.Next();
    private void OnRetryClick(object sender, RoutedEventArgs e) => Vm.RetryWrong();
    private void OnBackClick(object sender, RoutedEventArgs e) => Vm.GoRoot();

    private void OnLessonPickSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LessonPickList.SelectedItem is LessonRow row)
            Vm.OpenLesson(row);
    }
}