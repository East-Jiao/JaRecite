using System.Text.Json;
using JaRecite.Core.Models;
using JaRecite.Core.Questions;
using JaRecite.Core.Settings;
using JaRecite.Core.Storage;

namespace JaRecite.Core.Llm;

/// <summary>生成参数。</summary>
public sealed class GenerationOptions
{
    /// <summary>每批送入模型语法点的数量。</summary>
    public int BatchSize { get; set; } = 20;

    /// <summary>瞬时错误的最大重试次数。</summary>
    public int MaxRetries { get; set; } = 3;

    /// <summary>达到该入库数量后停止（约 1,000 道指通过校验后存入题库的数量）。</summary>
    public int TargetCount { get; set; } = 1000;

    public string GeneratorTag { get; set; } = "tju-llm";

    public double Temperature { get; set; } = 0.4;
}

/// <summary>生成进度快照（供界面显示）。</summary>
public sealed class GenerationProgress
{
    public int BatchesDone { get; set; }
    public int BatchesTotal { get; set; }
    public int ValidSaved { get; set; }
    public int Rejected { get; set; }
    public int FailedBatches { get; set; }
    public string? CurrentInfo { get; set; }
    public bool Cancelled { get; set; }
    public bool Completed { get; set; }
}

/// <summary>一次生成运行的结果。</summary>
public sealed class GenerationResult
{
    public bool Cancelled { get; init; }
    public bool Completed { get; init; }
    public int Saved { get; init; }
    public int Rejected { get; init; }
    public IReadOnlyList<string> FailedBatchKeys { get; init; } = Array.Empty<string>();
}

/// <summary>
/// 后台分批生成编排器：按语法点分批调用模型，逐题校验入库，
/// 支持取消、瞬时错误重试与中断后续跑（依据 <see cref="GenerationState"/>）。
/// 只把当前批次所需的笔记片段发送给 API。
/// </summary>
public sealed class GenerationOrchestrator
{
    private readonly IChatTransport _transport;
    private readonly AppSettings _settings;
    private readonly StudyData _data;
    private readonly QuestionBank _bank;
    private readonly GenerationOptions _options;

    public event Action<GenerationProgress>? ProgressChanged;

    public GenerationOrchestrator(
        IChatTransport transport, AppSettings settings, StudyData data,
        QuestionBank bank, GenerationOptions? options = null)
    {
        _transport = transport;
        _settings = settings;
        _data = data;
        _bank = bank;
        _options = options ?? new GenerationOptions();
    }

    public async Task<GenerationResult> RunAsync(
        IReadOnlyList<GrammarPoint> grammarPoints,
        string statePath,
        CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _cancelSource = linked;

        var state = JsonStore.Load<GenerationState>(statePath) ?? new GenerationState();
        var completed = state.CompletedBatches.ToHashSet(StringComparer.Ordinal);
        var failed = state.FailedBatches.ToHashSet(StringComparer.Ordinal);

        var batches = Partition(grammarPoints, _options.BatchSize);
        var progress = new GenerationProgress
        {
            BatchesTotal = batches.Count,
            ValidSaved = _bank.Count,
        };

        int savedThisRun = 0, rejectedThisRun = 0;
        var failedThisRun = new List<string>();
        bool cancelled = false, completedRun = false;

        try
        {
            for (int b = 0; b < batches.Count; b++)
            {
                if (linked.Token.IsCancellationRequested)
                {
                    cancelled = true;
                    break;
                }

                var batch = batches[b];
                string batchKey = BatchKey(batch);

                if (completed.Contains(batchKey))
                {
                    progress.BatchesDone++;
                    Raise(progress, $"跳过已完成批次 {b + 1}/{batches.Count}");
                    continue;
                }

                if (_bank.Count >= _options.TargetCount)
                {
                    completedRun = true;
                    Raise(progress, $"已达目标数量 {_options.TargetCount}，停止生成");
                    break;
                }

                Raise(progress, $"正在生成批次 {b + 1}/{batches.Count}（{batch.Count} 个语法点）");

                string? content = await CallWithRetryAsync(batch, linked.Token);
                if (content == null)
                {
                    failed.Add(batchKey);
                    failedThisRun.Add(batchKey);
                    progress.FailedBatches = failed.Count;
                    Raise(progress, $"批次 {b + 1} 多次重试后仍失败，已记录以便重试");
                    continue;
                }

                var (saved, rejected) = Ingest(content, batch, progress);
                savedThisRun += saved;
                rejectedThisRun += rejected;

                completed.Add(batchKey);
                failed.Remove(batchKey);
                state.CompletedBatches = completed.ToList();
                state.FailedBatches = failed.ToList();
                state.SavedCount = _bank.Count;
                state.LastUpdated = DateTimeOffset.Now;
                JsonStore.Save(statePath, state);

                progress.BatchesDone++;
                progress.ValidSaved = _bank.Count;
                progress.Rejected += rejected;
                Raise(progress, $"批次 {b + 1} 完成：入库 {saved}，拒收 {rejected}");
            }
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }
        finally
        {
            _cancelSource = null;
        }

        if (!cancelled && !completedRun && progress.BatchesDone >= batches.Count) completedRun = true;

        return new GenerationResult
        {
            Cancelled = cancelled,
            Completed = completedRun,
            Saved = savedThisRun,
            Rejected = rejectedThisRun,
            FailedBatchKeys = failedThisRun,
        };
    }

    private CancellationTokenSource? _cancelSource;

    /// <summary>取消当前运行（协作式：在批次边界生效并保存状态）。</summary>
    public void RequestCancel() => _cancelSource?.Cancel();

    // ---------- 内部 ----------

    private static List<List<GrammarPoint>> Partition(IReadOnlyList<GrammarPoint> items, int size)
    {
        var batches = new List<List<GrammarPoint>>();
        for (int i = 0; i < items.Count; i += size)
            batches.Add(items.Skip(i).Take(size).ToList());
        return batches;
    }

    private static string BatchKey(List<GrammarPoint> batch) =>
        StudyData.StableHash(string.Join(",", batch.Select(g => g.Id).OrderBy(x => x, StringComparer.Ordinal)));

    private async Task<string?> CallWithRetryAsync(List<GrammarPoint> batch, CancellationToken ct)
    {
        var request = new ChatRequest(_settings.Model, BuildMessages(batch), _options.Temperature);
        for (int attempt = 0; attempt <= _options.MaxRetries; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                return await _transport.CompleteAsync(request, ct);
            }
            catch (LlmTransientException) when (attempt < _options.MaxRetries)
            {
                await Task.Delay(TimeSpan.FromSeconds(2 * (attempt + 1)), ct);
            }
            catch (LlmApiException ex) when (ex.IsTransient && attempt < _options.MaxRetries)
            {
                await Task.Delay(TimeSpan.FromSeconds(2 * (attempt + 1)), ct);
            }
            catch (LlmApiException)
            {
                return null; // 非瞬时错误，不重试
            }
        }
        return null;
    }

    /// <summary>只发送本批次语法点对应的笔记片段。</summary>
    private static IReadOnlyList<ChatMessage> BuildMessages(List<GrammarPoint> batch)
    {
        var system =
            "你是日语教材语法出题助手。根据用户给出的语法点笔记片段出题，只输出 JSON，不要输出多余文字。" +
            "JSON 格式：{\"questions\":[{\"type\":\"choice|fill\",\"lessonId\":\"…\",\"grammarPointId\":\"…\"," +
            "\"stem\":\"日文题干（填空题用____表示空位）\",\"options\":[\"选项1\",\"选项2\",\"选项3\",\"选项4\"]," +
            "\"answerIndex\":0,\"explanation\":\"中文解析\",\"source\":{\"file\":\"…\",\"heading\":\"…\",\"line\":0}}]}。" +
            "要求：每题有且只有一个正确答案；选项互不相同；解析必须支持答案；不要出重复题或机械换词的题。";

        var fragments = batch.Select(g =>
        {
            var lines = new List<string>
            {
                $"[语法点 {g.Id}]",
                $"形式：{g.Pattern}",
                $"简述：{g.Summary}",
                $"结构：{g.Structure}",
                $"意义：{g.MeaningText}",
            };
            if (g.Examples.Count > 0)
                lines.Add("例句：" + string.Join(" / ", g.Examples.Take(3).Select(e => e.Japanese)));
            if (g.Notes.Count > 0)
                lines.Add("注意：" + string.Join(" / ", g.Notes.Take(2)));
            if (g.Source != null)
                lines.Add($"出处：{g.Source.File} L{g.Source.Line}");
            return string.Join("\n", lines);
        });

        var user = "请为以下语法点各出 2–4 道有区分度的题（覆盖不同考查角度）：\n\n" + string.Join("\n\n", fragments);
        return new ChatMessage[]
        {
            new("system", system),
            new("user", user),
        };
    }

    private (int Saved, int Rejected) Ingest(string content, List<GrammarPoint> batch, GenerationProgress progress)
    {
        var items = ParseQuestions(content);
        int saved = 0, rejected = 0;
        foreach (var q in items)
        {
            if (q == null) { rejected++; continue; }
            q.Generator = _options.GeneratorTag;
            if (_bank.Add(q, _data, out _)) saved++;
            else rejected++;
        }
        return (saved, rejected);
    }

    /// <summary>宽容地解析模型输出：剥离代码围栏，取 questions 数组或顶层数组。</summary>
    public static List<Question?> ParseQuestions(string content)
    {
        var result = new List<Question?>();
        string text = StripFences(content);
        int arrStart = text.IndexOf('[');
        int objStart = text.IndexOf('{');
        if (arrStart < 0 && objStart < 0) return result;

        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(text.Substring(Math.Min(
                arrStart < 0 ? int.MaxValue : arrStart,
                objStart < 0 ? int.MaxValue : objStart)));
            root = doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return result;
        }

        JsonElement array;
        if (root.ValueKind == JsonValueKind.Array)
        {
            array = root;
        }
        else if (root.ValueKind == JsonValueKind.Object
                 && root.TryGetProperty("questions", out var qs)
                 && qs.ValueKind == JsonValueKind.Array)
        {
            array = qs;
        }
        else
        {
            return result;
        }

        foreach (var el in array.EnumerateArray())
        {
            result.Add(MapQuestion(el));
        }
        return result;
    }

    private static string StripFences(string text)
    {
        text = text.Trim();
        if (text.StartsWith("```"))
        {
            int firstNewline = text.IndexOf('\n');
            if (firstNewline > 0) text = text[(firstNewline + 1)..];
            int lastFence = text.LastIndexOf("```", StringComparison.Ordinal);
            if (lastFence >= 0) text = text[..lastFence];
        }
        return text.Trim();
    }

    private static Question? MapQuestion(JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.Object) return null;

        string stem = GetString(el, "stem", "question", "题干");
        if (stem.Length == 0) return null;

        var options = new List<string>();
        if (el.TryGetProperty("options", out var optsEl) && optsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var o in optsEl.EnumerateArray())
            {
                if (o.ValueKind == JsonValueKind.String) options.Add(o.GetString()!);
            }
        }
        if (options.Count < 2) return null;

        int answerIndex = -1;
        if (el.TryGetProperty("answerIndex", out var ai) && ai.ValueKind == JsonValueKind.Number)
            answerIndex = ai.GetInt32();
        else if (el.TryGetProperty("answer_index", out var ai2) && ai2.ValueKind == JsonValueKind.Number)
            answerIndex = ai2.GetInt32();
        else if (el.TryGetProperty("answer", out var ans))
        {
            if (ans.ValueKind == JsonValueKind.Number) answerIndex = ans.GetInt32();
            else if (ans.ValueKind == JsonValueKind.String)
                answerIndex = options.FindIndex(
                    o => string.Equals(o, ans.GetString(), StringComparison.Ordinal));
        }
        if (answerIndex < 0 || answerIndex >= options.Count) return null;

        var type = QuestionType.Choice;
        if (el.TryGetProperty("type", out var typeEl) && typeEl.ValueKind == JsonValueKind.String)
        {
            string t = typeEl.GetString() ?? "";
            if (t.Contains("fill", StringComparison.OrdinalIgnoreCase)) type = QuestionType.FillBlank;
        }

        string lessonId = GetString(el, "lessonId", "lesson", "lesson_id");
        string grammarId = GetString(el, "grammarPointId", "grammar_point_id", "grammar");
        string explanation = GetString(el, "explanation", "analysis", "解析");

        SourceRef? source = null;
        if (el.TryGetProperty("source", out var srcEl) && srcEl.ValueKind == JsonValueKind.Object)
        {
            source = new SourceRef(
                GetString(srcEl, "file", "fileName"),
                GetString(srcEl, "heading", "title") is { } h && h.Length > 0 ? h : null,
                srcEl.TryGetProperty("line", out var lineEl) && lineEl.ValueKind == JsonValueKind.Number
                    ? lineEl.GetInt32() : 0);
        }

        return new Question
        {
            Id = "q:" + Guid.NewGuid().ToString("N")[..12],
            LessonId = lessonId,
            GrammarPointId = grammarId,
            Type = type,
            Stem = stem,
            Options = options,
            AnswerIndex = answerIndex,
            Explanation = explanation,
            Source = source,
            Generator = "",
            ContentHash = "",
        };
    }

    private static string GetString(JsonElement el, params string[] names)
    {
        foreach (var name in names)
        {
            if (el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String)
                return (v.GetString() ?? "").Trim();
        }
        return "";
    }

    private void Raise(GenerationProgress progress, string? info)
    {
        progress.CurrentInfo = info;
        ProgressChanged?.Invoke(progress);
    }
}