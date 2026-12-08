using JaRecite.Core.Import;
using JaRecite.Core.Models;
using JaRecite.Core.Storage;
using Xunit;

namespace JaRecite.Tests;

public class ImportTests : IDisposable
{
    private readonly string _dir;

    public ImportTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "jarecite-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private void WriteNote(string fileName, string content) =>
        File.WriteAllText(Path.Combine(_dir, fileName), content);

    [Fact]
    public void 导入真实结构笔记产生课时单词语法()
    {
        WriteNote("01.第1课 李さんは中国人です.md", TestFixtures.Lesson1);
        WriteNote("49.中级上第1课 出会い.md", TestFixtures.Intermediate1);

        var data = new StudyData();
        var report = new NoteImporter().Import(_dir, data);

        Assert.Equal(2, report.FilesImported);
        Assert.Equal(2, report.LessonCount);
        Assert.True(report.VocabularyTotal >= 6);
        Assert.True(report.GrammarPointCount >= 3);
    }

    [Fact]
    public void 同一单词属于多课时全局去重但保留各课归属()
    {
        // 「学生」同时出现在初级第1课与中级上第1课
        WriteNote("01.第1课.md", TestFixtures.Lesson1);
        WriteNote("49.中级上第1课.md", TestFixtures.Intermediate1);

        var data = new StudyData();
        new NoteImporter().Import(_dir, data);

        var gaku = data.Vocabulary.First(v => v.Surface == "学生");
        Assert.Equal(2, gaku.LessonIds.Count);
        Assert.Contains("初级上#1", gaku.LessonIds);
        Assert.Contains("中级上#1", gaku.LessonIds);
        // 全局单词表中只有一条
        Assert.Single(data.Vocabulary, v => v.Surface == "学生");
    }

    [Fact]
    public void 重复导入不产生重复词条()
    {
        WriteNote("01.第1课.md", TestFixtures.Lesson1);
        var data = new StudyData();
        var importer = new NoteImporter();

        var r1 = importer.Import(_dir, data);
        int countAfterFirst = data.Vocabulary.Count;
        int lessonsAfterFirst = data.Lessons.Count;

        var r2 = importer.Import(_dir, data); // 重新导入
        Assert.Equal(countAfterFirst, data.Vocabulary.Count);
        Assert.Equal(lessonsAfterFirst, data.Lessons.Count);
        Assert.Equal(0, r2.VocabularyNew);
        Assert.True(r2.VocabularyMerged > 0);
    }

    [Fact]
    public void 重复导入不产生重复语法点()
    {
        WriteNote("01.第1课.md", TestFixtures.Lesson1);
        var data = new StudyData();
        var importer = new NoteImporter();
        importer.Import(_dir, data);
        int grammarAfterFirst = data.GrammarPoints.Count;
        importer.Import(_dir, data);
        Assert.Equal(grammarAfterFirst, data.GrammarPoints.Count);
    }

    [Fact]
    public void 目录索引文件被跳过并记录原因()
    {
        WriteNote("_目录.md", TestFixtures.IndexOnly);
        WriteNote("01.第1课.md", TestFixtures.Lesson1);

        var data = new StudyData();
        var report = new NoteImporter().Import(_dir, data);

        Assert.Equal(1, report.FilesSkipped);
        var skipped = Assert.Single(report.Skipped);
        Assert.Equal("_目录.md", skipped.FileName);
        Assert.Contains("未识别", skipped.Reason);
    }

    [Fact]
    public void 缺失字段标记待核对()
    {
        WriteNote("03.第3课.md", TestFixtures.IncompleteWords);
        var data = new StudyData();
        var report = new NoteImporter().Import(_dir, data);
        Assert.True(report.VocabularyNeedsReview >= 1);
        Assert.Contains(data.Vocabulary, v => v.NeedsReview);
    }

    [Fact]
    public void 递归扫描子目录并跳过构建输出目录()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "sub"));
        Directory.CreateDirectory(Path.Combine(_dir, "bin"));
        File.WriteAllText(Path.Combine(_dir, "sub", "02.第2课.md"), TestFixtures.FileNameOnly.Replace("第7课", "第2课"));
        File.WriteAllText(Path.Combine(_dir, "bin", "03.第3课.md"), TestFixtures.IncompleteWords);

        var data = new StudyData();
        var report = new NoteImporter().Import(_dir, data);

        Assert.Equal(1, report.FilesImported); // 只有 sub 下的被导入
        Assert.DoesNotContain(data.Lessons, l => l.SourceFile.Contains("bin"));
    }

    [Fact]
    public void 导入报告记录来源文件与行号()
    {
        WriteNote("01.第1课.md", TestFixtures.Lesson1);
        var data = new StudyData();
        new NoteImporter().Import(_dir, data);

        var word = data.Vocabulary.First(v => v.Surface == "中国人");
        Assert.NotEmpty(word.Sources);
        Assert.Equal("01.第1课.md", word.Sources[0].File);
        Assert.True(word.Sources[0].Line > 0);

        var grammar = data.GrammarPoints.First();
        Assert.NotNull(grammar.Source);
        Assert.Equal("01.第1课.md", grammar.Source!.File);
    }
}