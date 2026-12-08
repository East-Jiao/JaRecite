namespace JaRecite.Core.Models;

/// <summary>一个课时（一节课）的元数据与其归属的单词、语法点。</summary>
public sealed class Lesson
{
    /// <summary>稳定唯一 id，等于 <see cref="LessonKey.Id"/>。</summary>
    public required string Id { get; init; }

    public required string Textbook { get; init; }

    public required int Number { get; init; }

    /// <summary>课时标题，取自笔记 H1，例如「第1课 李さんは中国人です」。</summary>
    public string Title { get; set; } = "";

    /// <summary>来源文件名。</summary>
    public string SourceFile { get; set; } = "";

    /// <summary>该课归属的单词 id 列表（同一单词可属于多课）。</summary>
    public List<string> VocabularyIds { get; set; } = new();

    /// <summary>该课的语法点 id 列表。</summary>
    public List<string> GrammarPointIds { get; set; } = new();

    public LessonKey Key => new(Textbook, Number);

    public string DisplayName => Key.DisplayName;

    public int SortOrder => Key.SortOrder;
}

/// <summary>全局单词表中的一个词条（已跨课去重）。</summary>
public sealed class VocabularyEntry
{
    /// <summary>稳定唯一 id：规范化后的词面哈希。</summary>
    public required string Id { get; init; }

    /// <summary>日文词面，例如「中国人」。</summary>
    public required string Surface { get; init; }

    /// <summary>假名读音；缺失时为空并标记待核对。</summary>
    public string Reading { get; set; } = "";

    /// <summary>中文释义；缺失时为空并标记待核对。</summary>
    public string Meaning { get; set; } = "";

    /// <summary>声调（数字或「—」）。</summary>
    public string PitchAccent { get; set; } = "";

    /// <summary>词性，例如「名词」。</summary>
    public string PartOfSpeech { get; set; } = "";

    /// <summary>归属的全部课时 id（同一单词可属于多课）。</summary>
    public List<string> LessonIds { get; set; } = new();

    /// <summary>全部来源定位。</summary>
    public List<SourceRef> Sources { get; set; } = new();

    /// <summary>读音或释义缺失，需要人工核对。</summary>
    public bool NeedsReview =>
        string.IsNullOrWhiteSpace(Reading) || string.IsNullOrWhiteSpace(Meaning);

    /// <summary>归属课时的展示文本，例如「初级上 第1课、中级上 第1课」。</summary>
    public string LessonText => string.Join("、", LessonIds.Select(FormatLessonId));

    /// <summary>便于 UI 自动化与调试的可读名称。</summary>
    public override string ToString() =>
        string.IsNullOrWhiteSpace(Reading) ? Surface : $"{Surface}（{Reading}）{Meaning}";

    private static string FormatLessonId(string id)
    {
        int idx = id.LastIndexOf('#');
        if (idx <= 0) return id;
        string textbook = id[..idx];
        string numberText = id[(idx + 1)..];
        return int.TryParse(numberText, out int n) && n > 0 ? $"{textbook} 第{n}课" : textbook;
    }
}

/// <summary>例句：日文原文 + 中文翻译。</summary>
public sealed record ExampleSentence(string Japanese, string Chinese);

/// <summary>一个语法点（含结构、意义、例句、注意）。</summary>
public sealed class GrammarPoint
{
    /// <summary>稳定唯一 id：课时 id + 「#」+ 课内序号。</summary>
    public required string Id { get; init; }

    public required string LessonId { get; init; }

    /// <summary>语法形式，例如「A は B です」。重导入时原位更新，故为 set。</summary>
    public required string Pattern { get; set; }

    /// <summary>形式后的中文简述（「——」之后部分）。</summary>
    public string Summary { get; set; } = "";

    /// <summary>结构说明（**结构** 段）。</summary>
    public string Structure { get; set; } = "";

    /// <summary>意义说明（**意义** 段）。</summary>
    public string MeaningText { get; set; } = "";

    public List<ExampleSentence> Examples { get; set; } = new();

    /// <summary>**注意** 段要点。</summary>
    public List<string> Notes { get; set; } = new();

    public SourceRef? Source { get; set; }

    /// <summary>用于出题的「意义」文本：优先意义段，其次简述。</summary>
    public string MeaningForQuiz =>
        !string.IsNullOrWhiteSpace(MeaningText) ? MeaningText.Trim() : Summary.Trim();
}