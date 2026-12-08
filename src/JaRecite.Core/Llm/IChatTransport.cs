namespace JaRecite.Core.Llm;

/// <summary>一条对话消息。</summary>
public sealed record ChatMessage(string Role, string Content);

/// <summary>一次补全请求。</summary>
public sealed record ChatRequest(string Model, IReadOnlyList<ChatMessage> Messages, double Temperature = 0.4);

/// <summary>
/// 聊天补全传输层抽象。生产实现走 HTTP（<see cref="TjuLlmClient"/>），
/// 测试使用可控的假响应，无需密钥或联网。
/// </summary>
public interface IChatTransport
{
    /// <summary>发送请求并返回模型输出文本。失败时抛出 <see cref="LlmApiException"/> 等。</summary>
    Task<string> CompleteAsync(ChatRequest request, CancellationToken cancellationToken);
}

/// <summary>API 返回了错误状态或不可解析的响应体。</summary>
public sealed class LlmApiException : Exception
{
    public int StatusCode { get; }

    public LlmApiException(int statusCode, string message) : base(message) => StatusCode = statusCode;

    /// <summary>是否为可重试的瞬时错误（限流 / 服务端错误 / 网络抖动）。</summary>
    public bool IsTransient => StatusCode == 408 || StatusCode == 429 || StatusCode >= 500;
}

/// <summary>网络层瞬时故障（连接失败、超时等），可重试。</summary>
public sealed class LlmTransientException : Exception
{
    public LlmTransientException(string message, Exception? inner = null) : base(message, inner) { }
}