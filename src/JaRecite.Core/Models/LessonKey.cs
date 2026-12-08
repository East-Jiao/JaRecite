namespace JaRecite.Core.Models;

/// <summary>
/// 课时标识。初级上 / 中级上 / 中级下 各自拥有独立的课号序列，
/// 因此「教材 + 课号」才能唯一确定一个课时。
/// </summary>
public sealed record LessonKey(string Textbook, int Number)
{
    /// <summary>无法判断课时时的教材占位名。</summary>
    public const string UnclassifiedTextbook = "未归类";

    /// <summary>稳定唯一 id，用于存储与去重，例如「初级上#1」。</summary>
    public string Id => $"{Textbook}#{Number}";

    /// <summary>是否未能识别出课时。</summary>
    public bool IsUnclassified => Textbook == UnclassifiedTextbook;

    /// <summary>界面展示名，例如「初级上 第1课」「未归类」。</summary>
    public string DisplayName =>
        IsUnclassified ? UnclassifiedTextbook : $"{Textbook} 第{Number}课";

    /// <summary>
    /// 排序权重：先按教材（初级上 → 中级上 → 中级下 → 未归类），再按课号自然排序。
    /// </summary>
    public int SortOrder
    {
        get
        {
            int textbookIndex = Textbook switch
            {
                "初级上" => 0,
                "中级上" => 1,
                "中级下" => 2,
                _ => 9,
            };
            return textbookIndex * 10000 + Number;
        }
    }

    public override string ToString() => DisplayName;
}