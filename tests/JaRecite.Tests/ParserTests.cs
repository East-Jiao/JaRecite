using JaRecite.Core.Import;
using JaRecite.Core.Models;
using Xunit;

namespace JaRecite.Tests;

public class ParserTests
{
    [Fact]
    public void 从frontmatter识别课时与教材()
    {
        var note = MarkdownNoteParser.ParseText("01.第1课.md", TestFixtures.Lesson1);
        Assert.Equal("初级上", note.Lesson.Textbook);
        Assert.Equal(1, note.Lesson.Number);
        Assert.False(note.Lesson.IsUnclassified);
    }

    [Fact]
    public void 中级课号与初级重复但教材不同()
    {
        var a = MarkdownNoteParser.ParseText("01.第1课.md", TestFixtures.Lesson1);
        var b = MarkdownNoteParser.ParseText("49.中级上第1课.md", TestFixtures.Intermediate1);
        Assert.Equal("初级上#1", a.Lesson.Id);
        Assert.Equal("中级上#1", b.Lesson.Id);
        Assert.NotEqual(a.Lesson.Id, b.Lesson.Id);
    }

    [Fact]
    public void 无frontmatter时按文件名识别课时()
    {
        var note = MarkdownNoteParser.ParseText("07.第7课 李さんは毎日コーヒーを飲みます.md", TestFixtures.FileNameOnly);
        Assert.Equal(7, note.Lesson.Number);
        Assert.Equal("初级上", note.Lesson.Textbook);
    }

    [Fact]
    public void 无法判断课时标为未归类()
    {
        var note = MarkdownNoteParser.ParseText("_目录.md", TestFixtures.IndexOnly);
        Assert.True(note.Lesson.IsUnclassified);
        Assert.Equal(LessonKey.UnclassifiedTextbook, note.Lesson.Textbook);
    }

    [Fact]
    public void 解析日语Unicode单词表含假名声调词性释义()
    {
        var note = MarkdownNoteParser.ParseText("01.第1课.md", TestFixtures.Lesson1);
        var word = note.Words.First(w => w.Surface == "中国人");
        Assert.Equal("ちゅうごくじん", word.Reading);
        Assert.Equal("4", word.PitchAccent);
        Assert.Equal("名词", word.PartOfSpeech);
        Assert.Equal("中国人", word.Meaning);
    }

    [Fact]
    public void 拓展单词与主单词表都被解析()
    {
        var note = MarkdownNoteParser.ParseText("01.第1课.md", TestFixtures.Lesson1);
        // 一、单词 4 行 + 二、拓展单词 2 行 = 6
        Assert.Equal(6, note.Words.Count);
        Assert.Contains(note.Words, w => w.Surface == "会社員");
    }

    [Fact]
    public void 解析语法小节含结构意义例句注意()
    {
        var note = MarkdownNoteParser.ParseText("01.第1课.md", TestFixtures.Lesson1);
        Assert.Equal(2, note.Grammar.Count);
        var g = note.Grammar[0];
        Assert.Equal("A は B です", g.Pattern);
        Assert.Equal("判断句（肯定）", g.Summary);
        Assert.Contains("名词A", g.Structure);
        Assert.Contains("A 是 B", g.MeaningText);
        Assert.Equal(2, g.Examples.Count);
        Assert.Equal("李さんは中国人です。", g.Examples[0].Japanese);
        Assert.Equal("小李是中国人。", g.Examples[0].Chinese);
        Assert.Single(g.Notes);
        Assert.True(g.Line > 0);
    }

    [Fact]
    public void 中级语法标题语法与表现也能解析()
    {
        var note = MarkdownNoteParser.ParseText("49.中级上第1课.md", TestFixtures.Intermediate1);
        Assert.Single(note.Grammar);
        Assert.Equal("～とは", note.Grammar[0].Pattern);
    }

    [Fact]
    public void 缺失读音释义的字段留空()
    {
        var note = MarkdownNoteParser.ParseText("03.第3课.md", TestFixtures.IncompleteWords);
        var depato = note.Words.First(w => w.Surface == "デパート");
        Assert.Equal("", depato.Reading);
        Assert.Equal("百货商店", depato.Meaning);
        var koko = note.Words.First(w => w.Surface == "ここ");
        Assert.Equal("", koko.Reading);
        Assert.Equal("", koko.Meaning);
    }

    [Fact]
    public void 课时排序按教材再按课号自然排序()
    {
        var keys = new[]
        {
            new LessonKey("中级下", 17),
            new LessonKey("初级上", 10),
            new LessonKey("中级上", 2),
            new LessonKey("初级上", 1),
            new LessonKey(LessonKey.UnclassifiedTextbook, 0),
        };
        var sorted = keys.OrderBy(k => k.SortOrder).ToList();
        Assert.Equal(
            new[] { "初级上#1", "初级上#10", "中级上#2", "中级下#17", "未归类#0" },
            sorted.Select(k => k.Id));
    }
}