using JaRecite.Core.Models;
using JaRecite.Core.Storage;

namespace JaRecite.Core.Questions;

/// <summary>校验结果。</summary>
public readonly record struct ValidationResult(bool IsValid, string? Reason)
{
    public static ValidationResult Ok() => new(true, null);
    public static ValidationResult Fail(string reason) => new(false, reason);
}

/// <summary>
/// 题目入库前的校验：字段完整性、选项与答案合法性、来源关联、去重、多解排查。
/// 只有全部通过的题目才允许进入题库。
/// </summary>
public static class QuestionValidator
{
    private const int MinOptions = 2;
    private const int MaxOptions = 6;
    private const int MinStemLength = 4;
    private const int MinExplanationLength = 6;

    /// <summary>两个选项被视为「实质相同」的相似度阈值（字符二元组 Jaccard）。</summary>
    private const double AmbiguityThreshold = 0.92;

    public static ValidationResult Validate(
        Question question,
        QuestionBank bank,
        StudyData? data = null)
    {
        // --- 题干 ---
        if (string.IsNullOrWhiteSpace(question.Stem) || question.Stem.Trim().Length < MinStemLength)
            return ValidationResult.Fail("题干过短或为空");

        // --- 选项 ---
        var options = question.Options.Select(o => (o ?? "").Trim()).ToList();
        if (options.Count < MinOptions || options.Count > MaxOptions)
            return ValidationResult.Fail($"选项数量需在 {MinOptions}–{MaxOptions} 之间");
        if (options.Any(string.IsNullOrEmpty))
            return ValidationResult.Fail("存在空选项");
        for (int i = 0; i < options.Count; i++)
        {
            for (int j = i + 1; j < options.Count; j++)
            {
                if (string.Equals(options[i], options[j], StringComparison.Ordinal))
                    return ValidationResult.Fail($"选项 {i + 1} 与 {j + 1} 重复");
            }
        }

        // --- 答案 ---
        if (question.AnswerIndex < 0 || question.AnswerIndex >= options.Count)
            return ValidationResult.Fail("答案下标越界");
        if (string.IsNullOrEmpty(options[question.AnswerIndex]))
            return ValidationResult.Fail("正确答案为空");

        // --- 填空题：空位与答案自洽 ---
        if (question.Type == QuestionType.FillBlank)
        {
            if (!question.Stem.Contains("____", StringComparison.Ordinal))
                return ValidationResult.Fail("填空题题干缺少 ____ 空位");
            string stemWithoutBlank = question.Stem.Replace("____", "", StringComparison.Ordinal);
            if (stemWithoutBlank.Contains(options[question.AnswerIndex], StringComparison.Ordinal))
                return ValidationResult.Fail("答案已出现在题干中，空位无意义");
        }

        // --- 解析 ---
        if (string.IsNullOrWhiteSpace(question.Explanation)
            || question.Explanation.Trim().Length < MinExplanationLength)
            return ValidationResult.Fail("中文解析缺失或过短");

        // --- 出处与来源关联 ---
        if (question.Source is null)
            return ValidationResult.Fail("缺少笔记出处");
        if (data != null)
        {
            if (!data.LessonIds.Contains(question.LessonId))
                return ValidationResult.Fail($"课时 {question.LessonId} 不存在于笔记数据");
            if (!string.IsNullOrEmpty(question.GrammarPointId)
                && !data.GrammarIds.Contains(question.GrammarPointId))
                return ValidationResult.Fail($"语法点 {question.GrammarPointId} 不存在于笔记数据");
        }

        // --- 多解排查：干扰项不得与答案实质相同 ---
        string answer = options[question.AnswerIndex];
        string answerNormalized = NormalizeForCompare(answer);
        for (int i = 0; i < options.Count; i++)
        {
            if (i == question.AnswerIndex) continue;
            if (NormalizeForCompare(options[i]) == answerNormalized)
                return ValidationResult.Fail($"选项 {i + 1} 与正确答案实质相同（多解风险）");
            if (Similarity(answer, options[i]) >= AmbiguityThreshold)
                return ValidationResult.Fail($"选项 {i + 1} 与正确答案实质相同（多解风险）");
        }

        // --- 去重 ---
        string hash = string.IsNullOrEmpty(question.ContentHash)
            ? ComputeContentHash(question)
            : question.ContentHash;
        if (bank.ContainsHash(hash))
            return ValidationResult.Fail("与题库中已有题目重复");

        return ValidationResult.Ok();
    }

    /// <summary>内容哈希：题型 + 题干 + 规范化选项 + 答案下标。</summary>
    public static string ComputeContentHash(Question question)
    {
        var normalized = string.Join('',
            question.Options.Select(o => (o ?? "").Trim()));
        string payload = $"{question.Type}|{question.Stem.Trim()}|{normalized}|{question.AnswerIndex}";
        return StudyData.StableHash(payload);
    }

    /// <summary>
    /// 比较用规范化：去掉标点、空白与全角符号，只保留文字与数字。
    /// 用于识别「仅标点不同」的实质相同选项（多解风险）。
    /// </summary>
    public static string NormalizeForCompare(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (var ch in s)
        {
            if (char.IsLetterOrDigit(ch)) sb.Append(ch);
        }
        return sb.ToString();
    }

    /// <summary>字符二元组 Jaccard 相似度，用于排查实质相同的选项。</summary>
    public static double Similarity(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0) return 0;
        var setA = Bigrams(a);
        var setB = Bigrams(b);
        int inter = setA.Count(setB.Contains);
        int union = setA.Count + setB.Count - inter;
        return union == 0 ? 0 : (double)inter / union;
    }

    private static HashSet<string> Bigrams(string s)
    {
        var set = new HashSet<string>();
        string t = s.Replace(" ", "");
        for (int i = 0; i + 1 < t.Length; i++) set.Add(t.Substring(i, 2));
        if (set.Count == 0 && t.Length == 1) set.Add(t);
        return set;
    }
}