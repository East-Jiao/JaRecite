using JaRecite.Core.Models;
using JaRecite.Core.Storage;

namespace JaRecite.Core.Import;

/// <summary>
/// 递归扫描笔记目录，解析 Markdown / 纯文本笔记并合并进 <see cref="StudyData"/>。
/// 重复导入按 id / 词面去重，不会产生重复词条或题目。
/// </summary>
public sealed class NoteImporter
{
    /// <summary>扫描时跳过的目录名（源码 / 构建输出 / 依赖 / 版本控制）。</summary>
    private static readonly HashSet<string> SkippedDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".vs", ".idea", "bin", "obj", "node_modules", "packages",
        ".tools", ".vscode", "dist", "build",
    };

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".md", ".markdown", ".txt",
    };

    /// <summary>导入一个目录。existing 为已有数据（重导入时传入），返回导入报告。</summary>
    public ImportReport Import(string notesDirectory, StudyData data)
    {
        var report = new ImportReport { NotesDirectory = notesDirectory };

        if (!Directory.Exists(notesDirectory))
        {
            report.Skipped.Add(new SkippedFile(notesDirectory, "目录不存在"));
            report.FilesSkipped = 1;
            return report;
        }

        var files = Directory.EnumerateFiles(notesDirectory, "*", SearchOption.AllDirectories)
            .Where(f => !IsInSkippedDirectory(f, notesDirectory))
            .Where(f => SupportedExtensions.Contains(Path.GetExtension(f)))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();

        report.FilesScanned = files.Count;

        foreach (var file in files)
        {
            ParsedNote? note;
            try
            {
                note = MarkdownNoteParser.ParseFile(file);
            }
            catch (Exception ex)
            {
                report.FilesSkipped++;
                report.Skipped.Add(new SkippedFile(Path.GetFileName(file), $"解析失败：{ex.Message}"));
                continue;
            }

            if (note == null)
            {
                report.FilesSkipped++;
                report.Skipped.Add(new SkippedFile(Path.GetFileName(file), "无法识别的文件编码或二进制内容"));
                continue;
            }

            if (!note.HasContent)
            {
                report.FilesSkipped++;
                report.Skipped.Add(new SkippedFile(
                    Path.GetFileName(file), "未识别到课时、单词或语法内容（目录 / 索引类文件）"));
                continue;
            }

            var (newWords, mergedWords) = data.MergeParsedNote(note);
            report.VocabularyNew += newWords;
            report.VocabularyMerged += mergedWords;
            report.FilesImported++;
        }

        data.RebuildAllMembership();

        report.LessonCount = data.Lessons.Count(l => !l.Key.IsUnclassified);
        report.VocabularyTotal = data.Vocabulary.Count;
        report.VocabularyNeedsReview = data.Vocabulary.Count(v => v.NeedsReview);
        report.GrammarPointCount = data.GrammarPoints.Count;
        report.GrammarPointsNeedsReview = data.GrammarPoints
            .Count(g => string.IsNullOrWhiteSpace(g.MeaningText) && string.IsNullOrWhiteSpace(g.Summary));

        return report;
    }

    private static bool IsInSkippedDirectory(string file, string root)
    {
        var relative = Path.GetRelativePath(root, file);
        var parts = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        // 只检查目录部分
        for (int i = 0; i < parts.Length - 1; i++)
        {
            if (SkippedDirectories.Contains(parts[i])) return true;
        }
        return false;
    }
}