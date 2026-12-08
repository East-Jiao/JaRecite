using JaRecite.Core.Models;
using JaRecite.Core.Storage;

namespace JaRecite.Core.Questions;

/// <summary>
/// 本地题库：内存索引 + JSON 持久化。
/// 所有入库题目都必须先通过 <see cref="QuestionValidator"/>，天然拒绝无效题与重复题。
/// </summary>
public sealed class QuestionBank
{
    private readonly List<Question> _questions = new();
    private readonly Dictionary<string, Question> _byId = new();
    private readonly HashSet<string> _hashes = new(StringComparer.Ordinal);

    public IReadOnlyList<Question> Questions => _questions;

    public int Count => _questions.Count;

    public bool ContainsHash(string hash) => _hashes.Contains(hash);

    /// <summary>校验并入库。返回 false 时 rejectReason 说明拒收原因，题目不入库存。</summary>
    public bool Add(Question question, StudyData? data, out string? rejectReason)
    {
        var result = QuestionValidator.Validate(question, this, data);
        if (!result.IsValid)
        {
            rejectReason = result.Reason;
            return false;
        }

        if (string.IsNullOrEmpty(question.ContentHash))
        {
            // required init 属性无法在此修改，重建一个带哈希的副本
            question = CloneWithHash(question, QuestionValidator.ComputeContentHash(question));
        }

        _questions.Add(question);
        _byId[question.Id] = question;
        _hashes.Add(question.ContentHash);
        rejectReason = null;
        return true;
    }

    private static Question CloneWithHash(Question q, string hash) => new()
    {
        Id = q.Id,
        LessonId = q.LessonId,
        GrammarPointId = q.GrammarPointId,
        Type = q.Type,
        Stem = q.Stem,
        Options = q.Options,
        AnswerIndex = q.AnswerIndex,
        Explanation = q.Explanation,
        Source = q.Source,
        Generator = q.Generator,
        ContentHash = hash,
    };

    public IReadOnlyList<Question> ForLesson(string lessonId) =>
        _questions.Where(q => q.LessonId == lessonId).ToList();

    public IReadOnlyList<Question> ForGrammar(string grammarPointId) =>
        _questions.Where(q => q.GrammarPointId == grammarPointId).ToList();

    /// <summary>按课时统计题目数量。</summary>
    public IReadOnlyDictionary<string, int> CountByLesson() =>
        _questions.GroupBy(q => q.LessonId).ToDictionary(g => g.Key, g => g.Count());

    /// <summary>按生成来源统计。</summary>
    public IReadOnlyDictionary<string, int> CountByGenerator() =>
        _questions.GroupBy(q => q.Generator.Length == 0 ? "(unknown)" : q.Generator)
                  .ToDictionary(g => g.Key, g => g.Count());

    public void Save(string path) => JsonStore.Save(path, new BankSnapshot { Questions = _questions.ToList() });

    public static QuestionBank Load(string path)
    {
        var bank = new QuestionBank();
        var snapshot = JsonStore.Load<BankSnapshot>(path);
        if (snapshot?.Questions == null) return bank;
        foreach (var q in snapshot.Questions)
        {
            if (q.Id == null || q.Options == null || q.Options.Count == 0) continue;
            bank._questions.Add(q);
            bank._byId[q.Id] = q;
            if (!string.IsNullOrEmpty(q.ContentHash)) bank._hashes.Add(q.ContentHash);
        }
        return bank;
    }

    public sealed class BankSnapshot
    {
        public List<Question> Questions { get; set; } = new();
    }
}