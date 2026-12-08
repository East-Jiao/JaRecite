using JaRecite.Core.Models;

namespace JaRecite.Core.Sampling;

/// <summary>
/// 抽背 / 抽题抽样。全局与课时模式共用：每轮随机抽取不超过 count 个不同条目；
/// 池不足 count 时抽完全部并如实返回实际数量。
/// </summary>
public sealed class SamplingService
{
    /// <summary>每轮默认抽背 / 抽题数量。</summary>
    public const int DefaultRoundSize = 10;

    /// <summary>从池中随机抽取 count 个不同词条（按 Id 去重）。</summary>
    public IReadOnlyList<VocabularyEntry> PickVocabulary(
        IReadOnlyList<VocabularyEntry> pool, int count = DefaultRoundSize, Random? rng = null)
    {
        rng ??= Random.Shared;
        var distinct = pool
            .GroupBy(v => v.Id, StringComparer.Ordinal)
            .Select(g => g.First())
            .ToList();
        Shuffle(distinct, rng);
        int take = Math.Min(count, distinct.Count);
        return distinct.GetRange(0, take);
    }

    /// <summary>从题库中随机抽取 count 道不同的题。</summary>
    public IReadOnlyList<Question> PickQuestions(
        IReadOnlyList<Question> pool, int count = DefaultRoundSize, Random? rng = null)
    {
        rng ??= Random.Shared;
        var distinct = pool
            .GroupBy(q => q.Id, StringComparer.Ordinal)
            .Select(g => g.First())
            .ToList();
        Shuffle(distinct, rng);
        int take = Math.Min(count, distinct.Count);
        return distinct.GetRange(0, take);
    }

    /// <summary>Fisher–Yates 洗牌（原地）。</summary>
    public static void Shuffle<T>(IList<T> items, Random rng)
    {
        for (int i = items.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }
}