using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using JaRecite_App.Navigation;
using JaRecite_App.Services;
using JaRecite.Core.Models;

namespace JaRecite_App.ViewModels;

/// <summary>课时列表行：课时 + 单词 / 语法点计数。</summary>
public sealed record LessonRow(Lesson Lesson, int WordCount, int GrammarCount)
{
    public string Id => Lesson.Id;

    /// <summary>展示名：去掉标题里与课时名重复的「第N课」前缀。</summary>
    public string Display
    {
        get
        {
            string title = System.Text.RegularExpressions.Regex.Replace(
                Lesson.Title ?? "", @"^第\s*\d+\s*课\s*", "");
            return title.Length == 0 ? Lesson.DisplayName : $"{Lesson.DisplayName} · {title}";
        }
    }

    public string CountText => $"{WordCount} 词 · {GrammarCount} 语法";

    /// <summary>便于 UI 自动化与调试的可读名称。</summary>
    public override string ToString() => Display;
}

public partial class LessonsPageViewModel : ObservableObject
{
    [ObservableProperty]
    public partial ObservableCollection<LessonRow> Rows { get; set; } = new();

    [ObservableProperty]
    public partial LessonRow? Selected { get; set; }

    [ObservableProperty]
    public partial string SelectedCountText { get; set; } = "";

    [ObservableProperty]
    public partial ObservableCollection<string> SelectedGrammar { get; set; } = new();

    partial void OnSelectedChanged(LessonRow? value)
    {
        if (value == null)
        {
            SelectedCountText = "";
            SelectedGrammar.Clear();
            SetRootTrail();
            return;
        }

        SelectedCountText =
            $"{value.WordCount} 个单词 · {value.GrammarCount} 个语法点 · 来源 {value.Lesson.SourceFile}";
        SelectedGrammar.Clear();
        foreach (var g in AppServices.Data.GrammarForLesson(value.Lesson.Id))
            SelectedGrammar.Add(g.Pattern);

        AppShell.SetTrail(
            new BreadcrumbEntry("课时", SetRootTrail),
            new BreadcrumbEntry(value.Lesson.DisplayName));
    }

    public void Load()
    {
        Rows.Clear();
        foreach (var lesson in AppServices.Data.LessonsSorted)
        {
            Rows.Add(new LessonRow(
                lesson,
                lesson.VocabularyIds.Count,
                lesson.GrammarPointIds.Count));
        }
        SetRootTrail();
    }

    private void SetRootTrail() => AppShell.SetTrail(new BreadcrumbEntry("课时"));
}