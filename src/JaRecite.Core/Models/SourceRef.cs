namespace JaRecite.Core.Models;

/// <summary>
/// 数据来源定位：文件名 + 可定位的标题 + 行号（1 起）。
/// 用于在应用中展示「出处」，也用于校验题目是否关联到真实笔记。
/// </summary>
public sealed record SourceRef(string File, string? Heading, int Line)
{
    /// <summary>界面展示用的出处摘要，例如「01.第1课….md › 三、语法 › L42」。</summary>
    public string Display
    {
        get
        {
            var parts = new List<string> { File };
            if (!string.IsNullOrWhiteSpace(Heading)) parts.Add(Heading!);
            if (Line > 0) parts.Add($"L{Line}");
            return string.Join(" › ", parts);
        }
    }
}