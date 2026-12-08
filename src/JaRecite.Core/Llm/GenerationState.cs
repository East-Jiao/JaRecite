namespace JaRecite.Core.Llm;

/// <summary>
/// 生成进度状态（持久化），用于中断后续跑：
/// 记录已完成的批次、失败批次与已入库数量。
/// </summary>
public sealed class GenerationState
{
    public List<string> CompletedBatches { get; set; } = new();

    public List<string> FailedBatches { get; set; } = new();

    public int SavedCount { get; set; }

    public DateTimeOffset LastUpdated { get; set; } = DateTimeOffset.Now;
}