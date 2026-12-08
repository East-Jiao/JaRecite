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

/// <summary>抽背轮次中单个单词的标记状态。</summary>
public enum WordMark
{
    None,
    Remembered,
    Forgotten,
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

    /// <summary>本轮每个单词的标记（与 RoundWords 同索引）。</summary>
    private readonly List<WordMark> _marks = new();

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

    public int RememberedCount => _marks.Count(m => m == WordMark.Remembered);

    public int ForgottenCount => _marks.Count(m => m == WordMark.Forgotten);

    public string SummaryText =>
        $"本轮共 {RoundWords.Count} 个：记得 {RememberedCount}，没记住 {ForgottenCount}";

    /// <summary>当前单词的标记状态。</summary>
    public WordMark CurrentMark =>
        RoundIndex >= 0 && RoundIndex < _marks.Count ? _marks[RoundIndex] : WordMark.None;

    public string CurrentMarkText => CurrentMark switch
    {
        WordMark.Remembered => "已标记：记得",
        WordMark.Forgotten => "已标记：没记住",
        _ => "未标记",
    };

    /// <summary>只有当前单词已标记（未完成）才能点「下一个」。</summary>
    public bool CanNext =>
        !RoundFinished && RoundIndex >= 0 && RoundIndex < _marks.Count
        && _marks[RoundIndex] != WordMark.None;

    /// <summary>第一个单词不能「上一个」；轮末汇总后也不能回溯。</summary>
    public bool CanPrev => !RoundFinished && RoundIndex > 0;

    /// <summary>本轮标记为「没记住」的词条（供重练）。</summary>
    public IReadOnlyList<VocabularyEntry> ForgottenList =>
        RoundWords.Where((w, i) => i < _marks.Count && _marks[i] == WordMark.Forgotten).ToList();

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
        _marks.Clear();
        _marks.AddRange(Enumerable.Repeat(WordMark.None, RoundWords.Count));
        RoundIndex = 0;
        Revealed = false;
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

    /// <summary>通知依赖轮次状态的计算属性，驱动 x:Bind 刷新。</summary>
    private void RaiseComputed()
    {
        OnPropertyChanged(nameof(CurrentCard));
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(CurrentMark));
        OnPropertyChanged(nameof(CurrentMarkText));
        OnPropertyChanged(nameof(CanNext));
        OnPropertyChanged(nameof(CanPrev));
        OnPropertyChanged(nameof(RememberedCount));
        OnPropertyChanged(nameof(ForgottenCount));
    }

    private void OpenLessonRow(Lesson lesson)
    {
        var row = Lessons.FirstOrDefault(l => l.Id == lesson.Id);
        if (row != null) OpenLesson(row);
        else GoRoot();
    }

    // ---------- 抽背交互 ----------

    /// <summary>翻面：切换读音 / 释义的显示。</summary>
    public void Flip() => Revealed = !Revealed;

    /// <summary>
    /// 标记当前单词（记得 / 没记住）。标记后立即展示释义与假名，
    /// 但不自动前进——由用户点「下一个」继续。
    /// </summary>
    public void MarkCurrent(WordMark mark)
    {
        if (RoundFinished || RoundIndex < 0 || RoundIndex >= _marks.Count) return;
        _marks[RoundIndex] = mark;
        Revealed = true; // 标记后展示答案
        RaiseComputed();
    }

    public void MarkRemembered() => MarkCurrent(WordMark.Remembered);

    public void MarkForgotten() => MarkCurrent(WordMark.Forgotten);

    /// <summary>下一个：当前单词未标记时不可用（边界检查）；最后一个标记后进入轮末汇总。</summary>
    public void GoNext()
    {
        if (!CanNext) return;
        if (RoundIndex >= RoundWords.Count - 1)
        {
            RoundFinished = true;
            RaiseComputed();
            return;
        }
        RoundIndex++;
        Revealed = _marks[RoundIndex] != WordMark.None;
        RaiseComputed();
    }

    /// <summary>上一个：回溯到前一个单词（保留其标记与展示状态）；第一个不可用。</summary>
    public void GoPrev()
    {
        if (!CanPrev) return;
        RoundIndex--;
        Revealed = _marks[RoundIndex] != WordMark.None;
        RaiseComputed();
    }

    /// <summary>重练本轮没记住的词。</summary>
    public void RetryForgotten()
    {
        var retry = ForgottenList;
        if (retry.Count == 0) return;
        RoundWords.Clear();
        foreach (var v in retry) RoundWords.Add(v);
        _marks.Clear();
        _marks.AddRange(Enumerable.Repeat(WordMark.None, RoundWords.Count));
        RoundIndex = 0;
        Revealed = false;
        RoundFinished = false;
        ActualCountText = "";
        RaiseComputed();
    }

    private void SetRootTrail() => AppShell.SetTrail(new BreadcrumbEntry("单词"));
}