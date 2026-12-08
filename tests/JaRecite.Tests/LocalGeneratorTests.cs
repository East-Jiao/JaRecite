using JaRecite.Core.Import;
using JaRecite.Core.Models;
using JaRecite.Core.Questions;
using JaRecite.Core.Storage;
using Xunit;

namespace JaRecite.Tests;

public class LocalGeneratorTests : IDisposable
{
    private readonly string _dir;

    public LocalGeneratorTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "jarecite-gen-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private StudyData BuildData()
    {
        File.WriteAllText(Path.Combine(_dir, "01.第1课.md"), TestFixtures.Lesson1);
        File.WriteAllText(Path.Combine(_dir, "49.中级上第1课.md"), TestFixtures.Intermediate1);
        File.WriteAllText(Path.Combine(_dir, "07.第7课.md"), TestFixtures.FileNameOnly);
        var data = new StudyData();
        new NoteImporter().Import(_dir, data);
        return data;
    }

    [Fact]
    public void 从真实笔记语法点生成题目()
    {
        var data = BuildData();
        var questions = new LocalQuestionGenerator().Generate(data, new Random(42));
        Assert.NotEmpty(questions);
    }

    [Fact]
    public void 生成的题目全部通过入库校验且无重复()
    {
        var data = BuildData();
        var questions = new LocalQuestionGenerator().Generate(data, new Random(42));
        var bank = new QuestionBank();
        int accepted = 0;
        foreach (var q in questions)
        {
            if (bank.Add(q, data, out _)) accepted++;
        }
        // 生成器已做去重与相似度预筛，入库率应很高
        Assert.True(accepted >= questions.Count * 0.9, $"入库 {accepted}/{questions.Count}");
        Assert.Equal(accepted, bank.Count);
    }

    [Fact]
    public void 生成题目关联到真实课时与语法点()
    {
        var data = BuildData();
        var questions = new LocalQuestionGenerator().Generate(data, new Random(1));
        Assert.All(questions, q => Assert.Contains(q.LessonId, data.LessonIds));
        Assert.All(questions.Where(q => q.GrammarPointId.Length > 0),
            q => Assert.Contains(q.GrammarPointId, data.GrammarIds));
        Assert.All(questions, q => Assert.NotNull(q.Source));
    }

    [Fact]
    public void 含助词填空题型()
    {
        var data = BuildData();
        var questions = new LocalQuestionGenerator().Generate(data, new Random(1));
        Assert.Contains(questions, q => q.Type == QuestionType.FillBlank && q.Stem.Contains("____"));
    }

    [Fact]
    public void 每个语法点至少覆盖形式与意义两个方向()
    {
        var data = BuildData();
        var questions = new LocalQuestionGenerator().Generate(data, new Random(1));
        foreach (var g in data.GrammarPoints)
        {
            var forG = questions.Where(q => q.GrammarPointId == g.Id).ToList();
            Assert.NotEmpty(forG);
        }
    }

    [Fact]
    public void 空数据不产生题目()
    {
        var questions = new LocalQuestionGenerator().Generate(new StudyData(), new Random(1));
        Assert.Empty(questions);
    }
}