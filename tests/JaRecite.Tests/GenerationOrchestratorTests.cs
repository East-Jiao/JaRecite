using JaRecite.Core.Llm;
using JaRecite.Core.Models;
using JaRecite.Core.Questions;
using JaRecite.Core.Settings;
using JaRecite.Core.Storage;
using Xunit;

namespace JaRecite.Tests;

/// <summary>可控的假传输层：无需密钥或联网。</summary>
public sealed class FakeTransport : IChatTransport
{
    public List<ChatRequest> Requests { get; } = new();
    public int CallCount;

    /// <summary>(请求, 第几次调用) → 响应文本；抛异常表示失败。</summary>
    public Func<ChatRequest, int, string> Responder { get; set; } =
        (_, _) => """{"questions":[]}""";

    public Task<string> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
    {
        CallCount++;
        Requests.Add(request);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Responder(request, CallCount));
    }
}

public class GenerationOrchestratorTests : IDisposable
{
    private readonly string _dir;

    public GenerationOrchestratorTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "jarecite-orch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static (StudyData data, List<GrammarPoint> grammar) BuildGrammar(int count)
    {
        var data = new StudyData();
        var list = new List<GrammarPoint>();
        for (int i = 0; i < count; i++)
        {
            string lessonId = $"初级上#{i + 1}";
            data.Lessons.Add(new Lesson { Id = lessonId, Textbook = "初级上", Number = i + 1 });
            var g = new GrammarPoint
            {
                Id = $"{lessonId}#0",
                LessonId = lessonId,
                Pattern = $"パターン{i}",
                Summary = $"简述{i}",
                MeaningText = $"意义{i}",
                Source = new SourceRef($"{i + 1}.md", "三、语法", 10),
            };
            data.GrammarPoints.Add(g);
            list.Add(g);
        }
        data.RebuildIndexes();
        return (data, list);
    }

    private static string QuestionsJson(int count, int offset)
    {
        var items = Enumerable.Range(0, count).Select(i =>
        {
            int n = offset + i;
            return System.Text.Json.JsonSerializer.Serialize(new
            {
                type = "choice",
                lessonId = "初级上#1",
                grammarPointId = "初级上#1#0",
                stem = $"测试题干编号{n}，问语法含义。",
                options = new[] { $"正确含义{n}", $"干扰含义A{n}", $"干扰含义B{n}", $"干扰含义C{n}" },
                answerIndex = 0,
                explanation = $"解析支持答案{n}，说明判断依据。",
                source = new { file = "1.md", heading = "三、语法", line = 10 },
            });
        });
        return "{\"questions\":[" + string.Join(",", items) + "]}";
    }

    [Fact]
    public async Task 正常生成入库并写状态()
    {
        var (data, grammar) = BuildGrammar(4);
        var bank = new QuestionBank();
        // 每批返回不同编号的题目，避免触发跨批去重
        var transport = new FakeTransport { Responder = (_, call) => QuestionsJson(2, call * 100) };
        var orch = new GenerationOrchestrator(transport, new AppSettings(), data, bank,
            new GenerationOptions { BatchSize = 2, TargetCount = 100 });
        string statePath = Path.Combine(_dir, "state.json");

        var result = await orch.RunAsync(grammar, statePath, CancellationToken.None);

        Assert.True(result.Completed);
        Assert.Equal(4, result.Saved); // 2 批 × 2 题
        Assert.Equal(4, bank.Count);
        Assert.True(File.Exists(statePath));
        var state = JsonStore.Load<GenerationState>(statePath);
        Assert.NotNull(state);
        Assert.Equal(2, state!.CompletedBatches.Count);
    }

    /// <summary>可编程的传输层：第二次调用时挂起，等待取消。</summary>
    private sealed class BlockingAfterFirstTransport : IChatTransport
    {
        private int _calls;
        public TaskCompletionSource<bool> SecondStarted { get; } = new();
        public int CallCount;

        public async Task<string> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
        {
            CallCount++;
            if (_calls++ == 0) return QuestionsJson(2, 0);
            SecondStarted.TrySetResult(true);
            await Task.Delay(Timeout.Infinite, cancellationToken); // 取消时抛 OperationCanceledException
            return "";
        }
    }

    [Fact]
    public async Task 中断后续跑跳过已完成批次()
    {
        var (data, grammar) = BuildGrammar(4);
        var bank = new QuestionBank();
        string statePath = Path.Combine(_dir, "state.json");

        // 第一次：第一批入库后，在第二批挂起时取消
        var blocking = new BlockingAfterFirstTransport();
        var orch1 = new GenerationOrchestrator(blocking, new AppSettings(), data, bank,
            new GenerationOptions { BatchSize = 2, TargetCount = 100 });
        var task1 = orch1.RunAsync(grammar, statePath, CancellationToken.None);
        await blocking.SecondStarted.Task;
        orch1.RequestCancel();
        var r1 = await task1;
        Assert.True(r1.Cancelled);
        Assert.Equal(2, bank.Count); // 只有第一批入库

        // 第二次：续跑，应跳过第一批、只补第二批
        var t2 = new FakeTransport { Responder = (_, _) => QuestionsJson(2, 200) };
        var orch2 = new GenerationOrchestrator(t2, new AppSettings(), data, bank,
            new GenerationOptions { BatchSize = 2, TargetCount = 100 });
        var r2 = await orch2.RunAsync(grammar, statePath, CancellationToken.None);
        Assert.True(r2.Completed);
        Assert.Equal(2, r2.Saved); // 只补了第二批
        Assert.Equal(4, bank.Count);
        Assert.Equal(1, t2.CallCount); // 第一批被跳过，未发请求
    }

    [Fact]
    public async Task 瞬时错误重试后成功()
    {
        var (data, grammar) = BuildGrammar(2);
        var bank = new QuestionBank();
        var transport = new FakeTransport
        {
            Responder = (_, call) =>
            {
                if (call < 3) throw new LlmTransientException("模拟限流");
                return QuestionsJson(2, 0);
            },
        };
        var orch = new GenerationOrchestrator(transport, new AppSettings(), data, bank,
            new GenerationOptions { BatchSize = 2, MaxRetries = 3, TargetCount = 100 });

        var result = await orch.RunAsync(grammar, Path.Combine(_dir, "s.json"), CancellationToken.None);

        Assert.True(result.Completed);
        Assert.Equal(2, result.Saved);
        Assert.Equal(3, transport.CallCount); // 2 次失败 + 1 次成功
    }

    [Fact]
    public async Task 非瞬时错误不重试并记录失败批次()
    {
        var (data, grammar) = BuildGrammar(2);
        var bank = new QuestionBank();
        var transport = new FakeTransport
        {
            Responder = (_, _) => throw new LlmApiException(401, "密钥无效"),
        };
        var orch = new GenerationOrchestrator(transport, new AppSettings(), data, bank,
            new GenerationOptions { BatchSize = 2, MaxRetries = 3, TargetCount = 100 });

        var result = await orch.RunAsync(grammar, Path.Combine(_dir, "s.json"), CancellationToken.None);

        Assert.False(result.Completed);
        Assert.Single(result.FailedBatchKeys);
        Assert.Equal(1, transport.CallCount); // 不重试
    }

    [Fact]
    public async Task 达到目标数量后停止()
    {
        var (data, grammar) = BuildGrammar(6);
        var bank = new QuestionBank();
        var transport = new FakeTransport { Responder = (_, call) => QuestionsJson(2, call * 100) };
        var orch = new GenerationOrchestrator(transport, new AppSettings(), data, bank,
            new GenerationOptions { BatchSize = 2, TargetCount = 4 });

        var result = await orch.RunAsync(grammar, Path.Combine(_dir, "s.json"), CancellationToken.None);

        Assert.True(result.Completed);
        Assert.Equal(4, bank.Count);
        Assert.Equal(2, transport.CallCount); // 两批即达目标
    }

    [Fact]
    public void 解析剥离代码围栏与多种字段名()
    {
        string fenced = """
            ```json
            {"questions":[{"type":"fill","lessonId":"L","grammarPointId":"G",
            "stem":"雨だった____、行かなかった。","options":["のに","ので","から","けど"],
            "answerIndex":0,"explanation":"「のに」表示转折。","source":{"file":"a.md","line":3}}]}
            ```
            """;
        var parsed = GenerationOrchestrator.ParseQuestions(fenced);
        var q = Assert.Single(parsed, x => x != null)!;
        Assert.Equal(QuestionType.FillBlank, q.Type);
        Assert.Equal(0, q.AnswerIndex);
        Assert.Equal("のに", q.AnswerText);

        // 顶层数组 + answer 为字符串
        string arrayForm = """
            [{"type":"choice","lessonId":"L","stem":"哪个是判断句？",
            "options":["A は B です","其余"],"answer":"A は B です","explanation":"です 表判断。"}]
            """;
        var parsed2 = GenerationOrchestrator.ParseQuestions(arrayForm);
        var q2 = Assert.Single(parsed2, x => x != null)!;
        Assert.Equal(0, q2.AnswerIndex);
    }

    [Fact]
    public async Task 无效模型输出被拒收()
    {
        var (data, grammar) = BuildGrammar(2);
        var bank = new QuestionBank();
        var transport = new FakeTransport
        {
            Responder = (_, _) => """{"questions":[{"stem":"短","options":["a"],"answerIndex":5,"explanation":""}]}""",
        };
        var orch = new GenerationOrchestrator(transport, new AppSettings(), data, bank,
            new GenerationOptions { BatchSize = 2, TargetCount = 100 });

        var result = await orch.RunAsync(grammar, Path.Combine(_dir, "s.json"), CancellationToken.None);
        Assert.Equal(0, bank.Count);
        Assert.True(result.Rejected >= 1);
    }

    [Fact]
    public async Task 取消后状态已保存可续跑()
    {
        var (data, grammar) = BuildGrammar(4);
        var bank = new QuestionBank();
        string statePath = Path.Combine(_dir, "state.json");
        var blocking = new BlockingAfterFirstTransport();
        var orch = new GenerationOrchestrator(blocking, new AppSettings(), data, bank,
            new GenerationOptions { BatchSize = 2, TargetCount = 100 });

        var task = orch.RunAsync(grammar, statePath, CancellationToken.None);
        await blocking.SecondStarted.Task;
        orch.RequestCancel();
        var result = await task;

        Assert.True(result.Cancelled);
        Assert.True(File.Exists(statePath)); // 第一批完成后状态已落盘
        var state = JsonStore.Load<GenerationState>(statePath);
        Assert.NotNull(state);
        Assert.Single(state!.CompletedBatches);
    }
}