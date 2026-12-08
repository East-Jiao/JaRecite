using JaRecite.Core.Models;
using JaRecite.Core.Questions;
using JaRecite.Core.Storage;
using Xunit;

namespace JaRecite.Tests;

public class QuestionBankTests
{
    private static Question ValidQuestion(string suffix = "1") => new()
    {
        Id = "q:" + suffix,
        LessonId = "初级上#1",
        GrammarPointId = "初级上#1#0",
        Type = QuestionType.Choice,
        Stem = "「A は B です」表示什么含义？",
        Options = new[] { "判断句，A 是 B", "疑问句，A 是 B 吗", "否定句，A 不是 B", "感叹句" },
        AnswerIndex = 0,
        Explanation = "「は」提示主题，「です」表示判断，故为肯定判断句。",
        Source = new SourceRef("01.第1课.md", "三、语法", 20),
        Generator = "test",
    };

    [Fact]
    public void 判分正确与错误下标()
    {
        var q = ValidQuestion();
        Assert.True(q.IsCorrect(0));
        Assert.False(q.IsCorrect(1));
        Assert.Equal("判断句，A 是 B", q.AnswerText);
    }

    [Fact]
    public void 合法题目通过校验入库()
    {
        var bank = new QuestionBank();
        Assert.True(bank.Add(ValidQuestion(), null, out var reason));
        Assert.Null(reason);
        Assert.Equal(1, bank.Count);
    }

    [Fact]
    public void 拒收答案下标越界()
    {
        var bank = new QuestionBank();
        var q = ValidQuestion();
        q = With(q, answerIndex: 9);
        Assert.False(bank.Add(q, null, out var reason));
        Assert.Contains("越界", reason);
        Assert.Equal(0, bank.Count);
    }

    [Fact]
    public void 拒收重复选项()
    {
        var bank = new QuestionBank();
        var q = ValidQuestion();
        q = With(q, options: new[] { "判断句，A 是 B", "判断句，A 是 B", "疑问句", "否定句" });
        Assert.False(bank.Add(q, null, out var reason));
        Assert.Contains("重复", reason);
    }

    [Fact]
    public void 拒收选项过少()
    {
        var bank = new QuestionBank();
        var q = ValidQuestion();
        q = With(q, options: new[] { "只有一个选项" });
        Assert.False(bank.Add(q, null, out var reason));
        Assert.Contains("选项数量", reason);
    }

    [Fact]
    public void 拒收解析缺失()
    {
        var bank = new QuestionBank();
        var q = ValidQuestion();
        q = With(q, explanation: "短");
        Assert.False(bank.Add(q, null, out var reason));
        Assert.Contains("解析", reason);
    }

    [Fact]
    public void 拒收缺少出处()
    {
        var bank = new QuestionBank();
        var q = new Question
        {
            Id = "q:nosrc",
            LessonId = "初级上#1",
            Type = QuestionType.Choice,
            Stem = "「A は B です」表示什么含义？",
            Options = new[] { "判断句，A 是 B", "疑问句", "否定句", "感叹句" },
            AnswerIndex = 0,
            Explanation = "「は」提示主题，「です」表示判断。",
            Source = null,
            Generator = "test",
        };
        Assert.False(bank.Add(q, null, out var reason));
        Assert.Contains("出处", reason);
    }

    [Fact]
    public void 拒收重复题()
    {
        var bank = new QuestionBank();
        Assert.True(bank.Add(ValidQuestion("a"), null, out _));
        var dup = ValidQuestion("b"); // 不同 id 但内容相同
        Assert.False(bank.Add(dup, null, out var reason));
        Assert.Contains("重复", reason);
        Assert.Equal(1, bank.Count);
    }

    [Fact]
    public void 拒收填空题缺少空位()
    {
        var bank = new QuestionBank();
        var q = ValidQuestion();
        q = With(q, type: QuestionType.FillBlank, stem: "李さんは中国人です。");
        Assert.False(bank.Add(q, null, out var reason));
        Assert.Contains("空位", reason);
    }

    [Fact]
    public void 拒收答案已出现在题干中的填空题()
    {
        var bank = new QuestionBank();
        var q = ValidQuestion();
        q = With(q,
            type: QuestionType.FillBlank,
            stem: "李さんは____中国人です。",
            options: new[] { "は", "が", "を", "に" },
            answerIndex: 0);
        // 「は」在去掉空位后仍出现于题干 → 拒收
        Assert.False(bank.Add(q, null, out var reason));
        Assert.Contains("题干", reason);
    }

    [Fact]
    public void 拒收与答案实质相同的干扰项()
    {
        var bank = new QuestionBank();
        var q = ValidQuestion();
        q = With(q, options: new[]
        {
            "判断句，A 是 B",
            "判断句，A 是 B！",   // 与答案实质相同
            "疑问句，A 是 B 吗",
            "否定句，A 不是 B",
        });
        Assert.False(bank.Add(q, null, out var reason));
        Assert.Contains("多解", reason);
    }

    [Fact]
    public void 拒收关联到不存在课时的题()
    {
        var bank = new QuestionBank();
        var data = new StudyData();
        var q = ValidQuestion(); // LessonId 初级上#1 不在 data 中
        Assert.False(bank.Add(q, data, out var reason));
        Assert.Contains("课时", reason);
    }

    [Fact]
    public void 题库持久化往返一致()
    {
        string path = Path.Combine(Path.GetTempPath(), "jb-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var bank = new QuestionBank();
            bank.Add(ValidQuestion("x"), null, out _);
            bank.Save(path);

            var loaded = QuestionBank.Load(path);
            Assert.Equal(1, loaded.Count);
            Assert.Equal("判断句，A 是 B", loaded.Questions[0].AnswerText);
            Assert.True(loaded.ContainsHash(loaded.Questions[0].ContentHash));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static Question With(
        Question q,
        QuestionType? type = null,
        string? stem = null,
        string[]? options = null,
        int? answerIndex = null,
        string? explanation = null) => new()
        {
            Id = q.Id,
            LessonId = q.LessonId,
            GrammarPointId = q.GrammarPointId,
            Type = type ?? q.Type,
            Stem = stem ?? q.Stem,
            Options = options ?? q.Options.ToArray(),
            AnswerIndex = answerIndex ?? q.AnswerIndex,
            Explanation = explanation ?? q.Explanation,
            Source = q.Source,
            Generator = q.Generator,
        };
}