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