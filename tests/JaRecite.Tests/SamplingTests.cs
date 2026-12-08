using JaRecite.Core.Models;
using JaRecite.Core.Sampling;
using Xunit;

namespace JaRecite.Tests;

public class SamplingTests
{
    private static List<VocabularyEntry> MakePool(int count, string prefix = "v") =>
        Enumerable.Range(0, count)
                  .Select(i => new VocabularyEntry { Id = $"{prefix}{i}", Surface = $"語{i}" })
                  .ToList();

    [Fact]
    public void 全局抽样每轮十个不同词条()
    {
        var pool = MakePool(50);
        var svc = new SamplingService();
        var picked = svc.PickVocabulary(pool, SamplingService.DefaultRoundSize, new Random(42));
        Assert.Equal(10, picked.Count);
        Assert.Equal(10, picked.Select(p => p.Id).Distinct().Count());
    }

    [Fact]
    public void 课时模式只从所选课时抽取()
    {
        var pool = MakePool(30);
        // 模拟课时归属：前 12 个属于 lessonA
        foreach (var v in pool.Take(12)) v.LessonIds.Add("初级上#1");
        foreach (var v in pool.Skip(12)) v.LessonIds.Add("初级上#2");

        var svc = new SamplingService();
        var lessonPool = pool.Where(v => v.LessonIds.Contains("初级上#1")).ToList();
        var picked = svc.PickVocabulary(lessonPool, 10, new Random(7));
        Assert.Equal(10, picked.Count);
        Assert.All(picked, p => Assert.Contains("初级上#1", p.LessonIds));
    }

    [Fact]
    public void 不足十个时抽完现有并返回实际数量()
    {
        var pool = MakePool(4);
        var svc = new SamplingService();
        var picked = svc.PickVocabulary(pool, 10, new Random(1));
        Assert.Equal(4, picked.Count);
    }

    [Fact]
    public void 空池返回空()
    {
        var svc = new SamplingService();
        Assert.Empty(svc.PickVocabulary(new List<VocabularyEntry>(), 10, new Random(1)));
    }

    [Fact]
    public void 相同种子产生相同抽样顺序()
    {
        var pool = MakePool(40);
        var a = new SamplingService().PickVocabulary(pool, 10, new Random(99)).Select(v => v.Id).ToList();
        var b = new SamplingService().PickVocabulary(pool, 10, new Random(99)).Select(v => v.Id).ToList();
        Assert.Equal(a, b);
    }

    [Fact]
    public void 题目抽样去重且不超过池大小()
    {
        var pool = Enumerable.Range(0, 5).Select(i => new Question
        {
            Id = $"q{i}", LessonId = "初级上#1", Type = QuestionType.Choice,
            Stem = $"题干{i}", Options = new[] { "a", "b" }, AnswerIndex = 0,
        }).ToList();
        var svc = new SamplingService();
        Assert.Equal(5, svc.PickQuestions(pool, 10, new Random(3)).Count);
        Assert.Equal(3, svc.PickQuestions(pool, 3, new Random(3)).Count);
    }
}