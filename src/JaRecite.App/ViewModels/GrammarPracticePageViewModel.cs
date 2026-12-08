using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using JaRecite_App.Navigation;
using JaRecite_App.Services;
using JaRecite.Core.Models;
using JaRecite.Core.Sampling;

namespace JaRecite_App.ViewModels;

public enum GrammarMode
{
    Root,
    LessonPick,
    Round,
}

public partial class GrammarPracticePageViewModel : ObservableObject
{
    private readonly SamplingService _sampling = new();

    [ObservableProperty]
    public partial ObservableCollection<LessonRow> Lessons { get; set; } = new();

    [ObservableProperty]
    public partial GrammarMode Mode { get; set; } = GrammarMode.Root;

    [ObservableProperty]
    public partial Lesson? CurrentLesson { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<Question> RoundQuestions { get; set; } = new();

    [ObservableProperty]
    public partial int RoundIndex { get; set; }

    [ObservableProperty]
    public partial string? SelectedOption { get; set; }

    [ObservableProperty]
    public partial bool Submitted { get; set; }

    [ObservableProperty]
    public partial bool LastCorrect { get; set; }

    [ObservableProperty]
    public partial bool RoundFinished { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<Question> WrongQuestions { get; set; } = new();

    [ObservableProperty]
    public partial string ActualCountText { get; set; } = "";

    [ObservableProperty]
    public partial string BankStatsText { get; set; } = "";

    public Question? CurrentQuestion =>
        RoundIndex < RoundQuestions.Count ? RoundQuestions[RoundIndex] : null;

    public string ProgressText =>
        RoundQuestions.Count == 0 ? "" : $"{Math.Min(RoundIndex + 1, RoundQuestions.Count)} / {RoundQuestions.Count}";

    public string SummaryText =>
        $"本轮共 {RoundQuestions.Count} 题：答对 {RoundQuestions.Count - WrongQuestions.Count}，答错 {WrongQuestions.Count}";

    public string SourceText => CurrentQuestion?.Source?.Display ?? "";

    /// <summary>题型中文文本（避免在 XAML 中绑定枚举）。</summary>
    public string TypeText =>
        CurrentQuestion == null ? "" :
        CurrentQuestion.Type == QuestionType.FillBlank ? "填空题" : "选择题";

    public string StemText => CurrentQuestion?.Stem ?? "";

    public string ExplanationText => CurrentQuestion?.Explanation ?? "";

    public IReadOnlyList<string> OptionsList => CurrentQuestion?.Options ?? Array.Empty<string>();

    public void Load()
    {
        Lessons.Clear();
        foreach (var lesson in AppServices.Data.LessonsSorted)
            Lessons.Add(new LessonRow(lesson, lesson.VocabularyIds.Count, lesson.GrammarPointIds.Count));
        RefreshStats();
        SetRootTrail();
    }

    public void RefreshStats()
    {
        var byLesson = AppServices.Bank.CountByLesson();
        var byGen = AppServices.Bank.CountByGenerator();
        BankStatsText =
            $"题库共 {AppServices.Bank.Count} 题，覆盖 {byLesson.Count} 个课时；" +
            string.Join("，", byGen.Select(kv => $"{kv.Key} {kv.Value}"));
    }

    // ---------- 导航 ----------

    public void GoRoot()
    {
        Mode = GrammarMode.Root;
        CurrentLesson = null;
        SetRootTrail();
    }

    public void GoLessonPick()
    {
        Mode = GrammarMode.LessonPick;
        AppShell.SetTrail(new BreadcrumbEntry("语法练习", GoRoot), new BreadcrumbEntry("选择课时"));
    }

    public void StartGlobalRound()
    {
        CurrentLesson = null;
        StartRound(AppServices.Bank.Questions, isGlobal: true);
    }

    public void StartLessonRound()
    {
        if (CurrentLesson == null) return;
        StartRound(AppServices.Bank.ForLesson(CurrentLesson.Id), isGlobal: false);
    }

    public void OpenLesson(LessonRow row)
    {
        CurrentLesson = AppServices.Data.FindLesson(row.Id);
        if (CurrentLesson == null) return;
        // 选中课时后直接进入该课抽题
        StartRound(AppServices.Bank.ForLesson(CurrentLesson.Id), isGlobal: false);
    }

    private void StartRound(IReadOnlyList<Question> pool, bool isGlobal)
    {
        var picked = _sampling.PickQuestions(pool, SamplingService.DefaultRoundSize);
        RoundQuestions.Clear();
        foreach (var q in picked) RoundQuestions.Add(q);
        WrongQuestions.Clear();
        RoundIndex = 0;
        SelectedOption = null;
        Submitted = false;
        LastCorrect = false;
        RoundFinished = RoundQuestions.Count == 0;
        ActualCountText = picked.Count < SamplingService.DefaultRoundSize
            ? $"现有题目不足 {SamplingService.DefaultRoundSize} 道，本轮实际抽取 {picked.Count} 道"
            : "";
        Mode = GrammarMode.Round;

        if (isGlobal)
        {
            AppShell.SetTrail(new BreadcrumbEntry("语法练习", GoRoot), new BreadcrumbEntry("全局"), new BreadcrumbEntry("练习"));
        }
        else if (CurrentLesson != null)
        {
            var lesson = CurrentLesson;
            AppShell.SetTrail(
                new BreadcrumbEntry("语法练习", GoRoot),
                new BreadcrumbEntry(lesson.DisplayName),
                new BreadcrumbEntry("练习"));
        }
        RaiseComputed();
    }

    // ---------- 作答 ----------

    public void Submit()
    {
        var q = CurrentQuestion;
        if (q == null || Submitted || SelectedOption == null) return;
        Submitted = true;
        LastCorrect = string.Equals(SelectedOption, q.AnswerText, StringComparison.Ordinal);
        if (!LastCorrect) WrongQuestions.Add(q);
        RaiseComputed();
    }

    public void Next()
    {
        if (RoundFinished) return;
        RoundIndex++;
        SelectedOption = null;
        Submitted = false;
        if (RoundIndex >= RoundQuestions.Count) RoundFinished = true;
        RaiseComputed();
    }

    public void RetryWrong()
    {
        if (WrongQuestions.Count == 0) return;
        var retry = WrongQuestions.ToList();
        WrongQuestions.Clear();
        RoundQuestions.Clear();
        foreach (var q in retry) RoundQuestions.Add(q);
        RoundIndex = 0;
        SelectedOption = null;
        Submitted = false;
        RoundFinished = false;
        ActualCountText = "";
        RaiseComputed();
    }

    private void RaiseComputed()
    {
        OnPropertyChanged(nameof(CurrentQuestion));
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(SourceText));
        OnPropertyChanged(nameof(TypeText));
        OnPropertyChanged(nameof(StemText));
        OnPropertyChanged(nameof(ExplanationText));
        OnPropertyChanged(nameof(OptionsList));
    }

    private void SetRootTrail() => AppShell.SetTrail(new BreadcrumbEntry("语法练习"));
}