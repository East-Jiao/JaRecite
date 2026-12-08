using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using JaRecite_App.Navigation;
using JaRecite_App.Services;
using JaRecite.Core.Models;
using JaRecite.Core.Sampling;

namespace JaRecite_App.ViewModels;

/// <summary>单词页的内部层级。</summary>
public enum VocabMode
{
    Root,        // 全部单词表 + 抽背入口
    LessonPick,  // 选择课时
    LessonWords, // 某课单词表
    Flashcard,   // 抽背轮次
}

public partial class VocabularyPageViewModel : ObservableObject
{
    private readonly SamplingService _sampling = new();

    [ObservableProperty]
    public partial ObservableCollection<VocabularyEntry> AllWords { get; set; } = new();

    [ObservableProperty]
    public partial ObservableCollection<LessonRow> Lessons { get; set; } = new();

    [ObservableProperty]
    public partial VocabMode Mode { get; set; } = VocabMode.Root;

    [ObservableProperty]
    public partial Lesson? CurrentLesson { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<VocabularyEntry> RoundWords { get; set; } = new();

    [ObservableProperty]
    public partial int RoundIndex { get; set; }

    [ObservableProperty]
    public partial bool Revealed { get; set; }

    [ObservableProperty]
    public partial int RememberedCount { get; set; }

    [ObservableProperty]
    public partial int ForgottenCount { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<VocabularyEntry> ForgottenWords { get; set; } = new();

    [ObservableProperty]
    public partial bool RoundFinished { get; set; }

    [ObservableProperty]
    public partial string ActualCountText { get; set; } = "";

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial ObservableCollection<VocabularyEntry> FilteredWords { get; set; } = new();

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    public VocabularyEntry? CurrentCard =>
        RoundIndex < RoundWords.Count ? RoundWords[RoundIndex] : null;

    public string ProgressText =>
        RoundWords.Count == 0 ? "" : $"{Math.Min(RoundIndex + 1, RoundWords.Count)} / {RoundWords.Count}";

    public string SummaryText =>
        $"本轮共 {RoundWords.Count} 个：记得 {RememberedCount}，没记住 {ForgottenCount}";

    public void Load()
    {
        AllWords.Clear();
        foreach (var v in AppServices.Data.Vocabulary
                     .OrderBy(v => v.Surface, StringComparer.Ordinal))
            AllWords.Add(v);
        ApplyFilter();

        Lessons.Clear();
        foreach (var lesson in AppServices.Data.LessonsSorted)
            Lessons.Add(new LessonRow(lesson, lesson.VocabularyIds.Count, lesson.GrammarPointIds.Count));

        SetRootTrail();
    }

    private void ApplyFilter()
    {
        string q = SearchText.Trim();
        FilteredWords.Clear();
        foreach (var v in AllWords)
        {
            if (q.Length == 0
                || v.Surface.Contains(q, StringComparison.OrdinalIgnoreCase)
                || v.Reading.Contains(q, StringComparison.OrdinalIgnoreCase)
                || v.Meaning.Contains(q, StringComparison.OrdinalIgnoreCase))
                FilteredWords.Add(v);
        }
    }

    // ---------- 导航与面包屑 ----------

    public void GoRoot()
    {
        Mode = VocabMode.Root;
        CurrentLesson = null;
        SetRootTrail();
    }

    public void GoLessonPick()
    {
        Mode = VocabMode.LessonPick;
        AppShell.SetTrail(new BreadcrumbEntry("单词", GoRoot), new BreadcrumbEntry("选择课时"));
    }

    public void OpenLesson(LessonRow row)
    {
        CurrentLesson = AppServices.Data.FindLesson(row.Id);
        if (CurrentLesson == null) return;
        Mode = VocabMode.LessonWords;
        AppShell.SetTrail(
            new BreadcrumbEntry("单词", GoRoot),
            new BreadcrumbEntry(CurrentLesson.DisplayName));
    }

    public void StartGlobalRound()
    {
        CurrentLesson = null;
        StartRound(AppServices.Data.Vocabulary, isGlobal: true);
    }

    public void StartLessonRound()
    {
        if (CurrentLesson == null) return;
        var pool = AppServices.Data.VocabularyForLesson(CurrentLesson.Id);
        StartRound(pool, isGlobal: false);
    }

    private void StartRound(IReadOnlyList<VocabularyEntry> pool, bool isGlobal)
    {
        var picked = _sampling.PickVocabulary(pool, SamplingService.DefaultRoundSize);
        RoundWords.Clear();
        foreach (var v in picked) RoundWords.Add(v);
        ForgottenWords.Clear();
        RoundIndex = 0;
        Revealed = false;
        RememberedCount = 0;
        ForgottenCount = 0;
        RoundFinished = RoundWords.Count == 0;
        ActualCountText = picked.Count < SamplingService.DefaultRoundSize
            ? $"现有词条不足 {SamplingService.DefaultRoundSize} 个，本轮实际抽取 {picked.Count} 个"
            : "";
        Mode = VocabMode.Flashcard;

        if (isGlobal)
        {
            AppShell.SetTrail(new BreadcrumbEntry("单词", GoRoot), new BreadcrumbEntry("全局抽背"));
        }
        else if (CurrentLesson != null)
        {
            var lesson = CurrentLesson;
            AppShell.SetTrail(
                new BreadcrumbEntry("单词", GoRoot),
                new BreadcrumbEntry(lesson.DisplayName, () => OpenLessonRow(lesson)),
                new BreadcrumbEntry("抽背"));
        }

        RaiseComputed();
    }

    /// <summary>通知依赖 CurrentCard 的计算属性，驱动 x:Bind 刷新。</summary>
    private void RaiseComputed()
    {
        OnPropertyChanged(nameof(CurrentCard));
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(SummaryText));
    }

    private void OpenLessonRow(Lesson lesson)
    {
        var row = Lessons.FirstOrDefault(l => l.Id == lesson.Id);
        if (row != null) OpenLesson(row);
        else GoRoot();
    }

    // ---------- 抽背交互 ----------

    public void Flip() => Revealed = !Revealed;

    public void MarkRemembered() => Advance(remembered: true);

    public void MarkForgotten() => Advance(remembered: false);

    private void Advance(bool remembered)
    {
        var card = CurrentCard;
        if (card == null || RoundFinished) return;

        if (remembered) RememberedCount++;
        else
        {
            ForgottenCount++;
            ForgottenWords.Add(card);
        }

        RoundIndex++;
        Revealed = false;
        if (RoundIndex >= RoundWords.Count) RoundFinished = true;
        OnPropertyChanged(nameof(CurrentCard));
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(SummaryText));
    }

    public void RetryForgotten()
    {
        if (ForgottenWords.Count == 0) return;
        var retry = ForgottenWords.ToList();
        ForgottenWords.Clear();
        RoundWords.Clear();
        foreach (var v in retry) RoundWords.Add(v);
        RoundIndex = 0;
        Revealed = false;
        RememberedCount = 0;
        ForgottenCount = 0;
        RoundFinished = false;
        ActualCountText = "";
        OnPropertyChanged(nameof(CurrentCard));
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(SummaryText));
    }

    private void SetRootTrail() => AppShell.SetTrail(new BreadcrumbEntry("单词"));
}