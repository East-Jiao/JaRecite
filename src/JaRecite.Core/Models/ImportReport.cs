namespace JaRecite.Core.Models;

/// <summary>无法解析或被跳过的文件及原因。</summary>
public sealed record SkippedFile(string FileName, string Reason);

/// <summary>一次导入（或重新导入）的结果摘要。</summary>
public sealed class ImportReport
{
    public DateTimeOffset ImportedAt { get; set; } = DateTimeOffset.Now;

    public string NotesDirectory { get; set; } = "";

    public int FilesScanned { get; set; }

    public int FilesImported { get; set; }

    public int FilesSkipped { get; set; }

    public List<SkippedFile> Skipped { get; set; } = new();

    public int LessonCount { get; set; }

    public int VocabularyTotal { get; set; }

    public int VocabularyNew { get; set; }

    public int VocabularyMerged { get; set; }

    public int VocabularyNeedsReview { get; set; }

    public int GrammarPointCount { get; set; }

    public int GrammarPointsNeedsReview { get; set; }
}