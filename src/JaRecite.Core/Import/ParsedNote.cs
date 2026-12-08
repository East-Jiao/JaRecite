using JaRecite.Core.Models;

namespace JaRecite.Core.Import;

/// <summary>单个笔记文件解析后的中间结果（尚未去重合并）。</summary>
public sealed class ParsedNote
{
    public required string FileName { get; init; }

    public required LessonKey Lesson { get; init; }

    public string Title { get; set; } = "";

    public List<ParsedWord> Words { get; } = new();

    public List<ParsedGrammar> Grammar { get; } = new();

    /// <summary>是否解析出了任何可用内容（课时 / 单词 / 语法）。</summary>
    public bool HasContent =>
        !Lesson.IsUnclassified || Words.Count > 0 || Grammar.Count > 0;
}

/// <summary>单词表中的一行。</summary>
public sealed class ParsedWord
{
    public required string Surface { get; init; }

    public string Reading { get; set; } = "";

    public string PitchAccent { get; set; } = "";

    public string PartOfSpeech { get; set; } = "";

    public string Meaning { get; set; } = "";

    public required int Line { get; init; }
}

/// <summary>语法小节解析结果。</summary>
public sealed class ParsedGrammar
{
    public required string Pattern { get; init; }

    public string Summary { get; set; } = "";

    public string Structure { get; set; } = "";

    public string MeaningText { get; set; } = "";

    public List<ExampleSentence> Examples { get; } = new();

    public List<string> Notes { get; } = new();

    public required int Line { get; init; }
}