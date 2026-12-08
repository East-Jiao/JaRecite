using JaRecite.Core.Models;
using JaRecite.Core.Storage;

namespace JaRecite.Core.Questions;

/// <summary>
/// 离线初始题库生成器：直接从真实笔记的语法点出题，不依赖任何 API。
/// 每个语法点产出：
///   1) 形式→意义 选择题；2) 意义→形式 选择题；3) 例句→语法形式 选择题（最多 2 例）；
///   4) 助词填空 题（当语法形式含独立助词且例句中恰好出现一次时）。
/// 全部题目经 <see cref="QuestionValidator"/> 校验后才入库，拒收无效题与重复题。
/// </summary>
public sealed class LocalQuestionGenerator
{
    /// <summary>常见助词，用于助词填空题的干扰项。</summary>
    private static readonly string[] ParticlePool =
        { "は", "が", "を", "に", "へ", "と", "で", "から", "まで", "の", "より", "か", "も" };

    private const int MaxExampleQuestions = 2;

    /// <summary>为全部语法点生成候选题目（尚未入库）。</summary>
    public IReadOnlyList<Question> Generate(StudyData data, Random? rng = null)
    {
        rng ??= Random.Shared;
        var result = new List<Question>();
        var grammar = data.GrammarPoints;
        if (grammar.Count == 0) return result;

        var lessonOf = grammar.ToDictionary(g => g.Id, g => g.LessonId);
        var lessonByTextbook = data.Lessons.ToDictionary(l => l.Id, l => l.Textbook);

        foreach (var g in grammar)
        {
            string correctMeaning = g.MeaningForQuiz;
            if (correctMeaning.Length == 0) continue;

            var sameLesson = grammar.Where(o => o.Id != g.Id && lessonOf[o.Id] == g.LessonId).ToList();
            string textbook = lessonByTextbook.TryGetValue(g.LessonId, out var tb) ? tb : "";
            var sameTextbook = grammar.Where(o => o.Id != g.Id
                && lessonOf[o.Id] != g.LessonId
                && lessonByTextbook.TryGetValue(o.LessonId, out var ot) && ot == textbook).ToList();
            var rest = grammar.Where(o => o.Id != g.Id
                && lessonOf[o.Id] != g.LessonId
                && !(lessonByTextbook.TryGetValue(o.LessonId, out var ot2) && ot2 == textbook)).ToList();

            var ordered = sameLesson.Concat(sameTextbook).Concat(rest).ToList();

            // 1) 形式 → 意义
            AddMeaningChoice(result, g, correctMeaning, ordered, rng);

            // 2) 意义 → 形式
            string meaningPrompt = g.Summary.Length > 0 ? g.Summary : correctMeaning;
            AddPatternChoice(result, g, $"下列哪个语法形式表示「{meaningPrompt}」？", ordered, rng);

            // 3) 例句 → 语法形式
            foreach (var ex in g.Examples.Take(MaxExampleQuestions))
            {
                if (string.IsNullOrWhiteSpace(ex.Japanese)) continue;
                AddPatternChoice(
                    result, g, $"例句「{ex.Japanese.Trim()}」主要体现了哪个语法形式？", ordered, rng);
            }

            // 4) 助词填空
            AddParticleFillBlank(result, g, rng);
        }

        return result;
    }

    // ---------- 各题型 ----------

    private static void AddMeaningChoice(
        List<Question> result, GrammarPoint g, string correctMeaning,
        List<GrammarPoint> ordered, Random rng)
    {
        var distractors = PickDistinct(ordered, o => o.MeaningForQuiz, correctMeaning, 3, rng);
        if (distractors.Count < 3) return;

        var options = new List<string> { correctMeaning };
        options.AddRange(distractors);
        result.Add(MakeQuestion(g, QuestionType.Choice,
            $"「{g.Pattern}」的主要用法是？", options, BuildExplanation(g), rng));
    }

    private static void AddPatternChoice(
        List<Question> result, GrammarPoint g, string stem,
        List<GrammarPoint> ordered, Random rng)
    {
        var distractors = PickDistinct(ordered, o => o.Pattern, g.Pattern, 3, rng);
        if (distractors.Count < 3) return;

        var options = new List<string> { g.Pattern };
        options.AddRange(distractors);
        result.Add(MakeQuestion(g, QuestionType.Choice, stem, options, BuildExplanation(g), rng));
    }

    private static void AddParticleFillBlank(
        List<Question> result, GrammarPoint g, Random rng)
    {
        string? particle = ExtractStandaloneParticle(g.Pattern);
        if (particle == null) return;

        // 找一条恰好包含该助词一次的例句（出现多次则空位有歧义，跳过）
        ExampleSentence? target = null;
        foreach (var ex in g.Examples)
        {
            if (string.IsNullOrWhiteSpace(ex.Japanese)) continue;
            if (CountOccurrences(ex.Japanese, particle) == 1) { target = ex; break; }
        }
        if (target == null) return;

        string stem = target.Japanese.Replace(particle, "____", StringComparison.Ordinal);
        var distractors = ParticlePool
            .Where(p => p != particle)
            .OrderBy(_ => rng.Next())
            .Take(3)
            .ToList();
        if (distractors.Count < 3) return;

        var options = new List<string> { particle };
        options.AddRange(distractors);
        result.Add(MakeQuestion(g, QuestionType.FillBlank, stem, options, BuildExplanation(g), rng));
    }

    // ---------- 辅助 ----------

    /// <summary>构造题目：options[0] 为正确答案，洗牌后重新定位答案下标。</summary>
    private static Question MakeQuestion(
        GrammarPoint g, QuestionType type, string stem,
        List<string> optionsWithCorrectFirst, string explanation, Random rng)
    {
        string correct = optionsWithCorrectFirst[0];
        for (int i = optionsWithCorrectFirst.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (optionsWithCorrectFirst[i], optionsWithCorrectFirst[j]) =
                (optionsWithCorrectFirst[j], optionsWithCorrectFirst[i]);
        }

        // 正确答案与干扰项互不相同（生成时已去重），可安全定位
        int answerIndex = optionsWithCorrectFirst.FindIndex(
            o => string.Equals(o, correct, StringComparison.Ordinal));

        return new Question
        {
            Id = "q:" + Guid.NewGuid().ToString("N")[..12],
            LessonId = g.LessonId,
            GrammarPointId = g.Id,
            Type = type,
            Stem = stem,
            Options = optionsWithCorrectFirst,
            AnswerIndex = answerIndex,
            Explanation = explanation,
            Source = g.Source,
            Generator = "local-notes",
            ContentHash = "",
        };
    }

    private static string BuildExplanation(GrammarPoint g)
    {
        var parts = new List<string> { $"{g.Pattern}：{g.Summary}".TrimEnd('：', ':') };
        if (!string.IsNullOrWhiteSpace(g.Structure)) parts.Add($"结构：{g.Structure.Trim()}");
        if (!string.IsNullOrWhiteSpace(g.MeaningText)) parts.Add($"意义：{g.MeaningText.Trim()}");
        if (g.Notes.Count > 0) parts.Add($"注意：{g.Notes[0].Trim()}");
        if (g.Source != null) parts.Add($"出处：{g.Source.Display}");
        return string.Join("\n", parts.Where(p => p.Length > 0));
    }

    /// <summary>从候选语法点中挑出 count 个「文本与正确答案不实质相同」的干扰项。</summary>
    private static List<string> PickDistinct(
        List<GrammarPoint> candidates, Func<GrammarPoint, string> textSelector,
        string correctText, int count, Random rng)
    {
        var picked = new List<string>();
        foreach (var c in candidates.OrderBy(_ => rng.Next()))
        {
            if (picked.Count >= count) break;
            string text = textSelector(c).Trim();
            if (text.Length == 0) continue;
            if (picked.Contains(text, StringComparer.Ordinal)) continue;
            if (QuestionValidator.Similarity(text, correctText) >= 0.92) continue;
            picked.Add(text);
        }
        return picked;
    }

    /// <summary>提取语法形式中的独立助词 token（去掉 ～ 与占位符后恰好等于某助词）。</summary>
    private static string? ExtractStandaloneParticle(string pattern)
    {
        var tokens = pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var token in tokens)
        {
            string cleaned = token.Trim('～', '~', '［', '］', '[', ']', '（', '）', '(', ')');
            if (cleaned.Length == 0) continue;
            if (ParticlePool.Contains(cleaned, StringComparer.Ordinal)) return cleaned;
        }
        return null;
    }

    private static int CountOccurrences(string text, string value)
    {
        int count = 0, idx = 0;
        while ((idx = text.IndexOf(value, idx, StringComparison.Ordinal)) >= 0)
        {
            count++;
            idx += value.Length;
        }
        return count;
    }
}