namespace JaRecite.Core.Models;

/// <summary>题型。两种题型都带选项。</summary>
public enum QuestionType
{
    /// <summary>选择题。</summary>
    Choice = 0,

    /// <summary>带选项的填空题（题干含 ____ 空位）。</summary>
    FillBlank = 1,
}

/// <summary>一道语法题：课时、语法点、题干、选项、答案、解析、出处。</summary>
public sealed class Question
{
    public required string Id { get; init; }

    /// <summary>归属课时 id。</summary>
    public required string LessonId { get; init; }

    /// <summary>关联的语法点 id（来源关联校验用）。</summary>
    public string GrammarPointId { get; set; } = "";

    public required QuestionType Type { get; init; }

    /// <summary>日文题干；填空题含 ____ 空位。</summary>
    public required string Stem { get; init; }

    public required IReadOnlyList<string> Options { get; init; }

    /// <summary>正确选项下标。</summary>
    public required int AnswerIndex { get; init; }

    /// <summary>中文解析。</summary>
    public string Explanation { get; set; } = "";

    /// <summary>笔记出处。</summary>
    public SourceRef? Source { get; set; }

    /// <summary>生成来源标记，例如 local-notes / tju-llm。</summary>
    public string Generator { get; set; } = "";

    /// <summary>内容哈希，用于跨批次去重。</summary>
    public string ContentHash { get; set; } = "";

    public string AnswerText =>
        AnswerIndex >= 0 && AnswerIndex < Options.Count ? Options[AnswerIndex] : "";

    /// <summary>判分：用户所选下标是否正确。</summary>
    public bool IsCorrect(int selectedIndex) => selectedIndex == AnswerIndex;

    /// <summary>便于 UI 自动化与调试的可读名称。</summary>
    public override string ToString() =>
        Stem.Length <= 40 ? Stem : Stem[..40] + "…";
}