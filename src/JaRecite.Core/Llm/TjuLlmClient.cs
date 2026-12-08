using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace JaRecite.Core.Llm;

/// <summary>
/// 学校 OpenAI 兼容 API（TJU-LLM）的聊天补全客户端。
/// Base URL 默认 https://ai.tju.edu.cn/api/v3/（可在设置中覆盖），模型默认 tju-llm。
/// 密钥仅存在于请求头，不写入日志或持久化文件。
/// </summary>
public sealed class TjuLlmClient : IChatTransport, IDisposable
{
    private readonly HttpClient _http;
    private readonly string _apiKey;
    private readonly string _baseUrl;
    private readonly TimeSpan _timeout;

    public TjuLlmClient(string apiKey, string baseUrl, TimeSpan? timeout = null, HttpMessageHandler? handler = null)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new ArgumentException("缺少 API Key", nameof(apiKey));

        _apiKey = apiKey.Trim();
        _baseUrl = NormalizeBaseUrl(baseUrl);
        _timeout = timeout ?? TimeSpan.FromSeconds(120);
        _http = handler == null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = _timeout;
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
    }

    /// <summary>确保 Base URL 以 / 结尾，便于拼接 chat/completions。</summary>
    public static string NormalizeBaseUrl(string baseUrl)
    {
        var trimmed = (baseUrl ?? "").Trim();
        if (trimmed.Length == 0) trimmed = Settings.AppSettings.DefaultBaseUrl;
        return trimmed.EndsWith('/') ? trimmed : trimmed + "/";
    }

    public async Task<string> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
    {
        var payload = new
        {
            model = request.Model,
            messages = request.Messages.Select(m => new { role = m.Role, content = m.Content }),
            temperature = request.Temperature,
        };

        using var content = new StringContent(
            JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        HttpResponseMessage response;
        try
        {
            response = await _http.PostAsync(_baseUrl + "chat/completions", content, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new LlmTransientException("请求超时");
        }
        catch (HttpRequestException ex)
        {
            throw new LlmTransientException($"网络请求失败：{ex.Message}", ex);
        }

        using (response)
        {
            string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new LlmApiException((int)response.StatusCode, $"API 返回 {(int)response.StatusCode}：{Truncate(body)}");

            return ExtractContent(body);
        }
    }

    /// <summary>从 OpenAI 兼容响应体中取出 choices[0].message.content。</summary>
    internal static string ExtractContent(string body)
    {
        using var doc = JsonDocument.Parse(body);
        if (!doc.RootElement.TryGetProperty("choices", out var choices)
            || choices.GetArrayLength() == 0)
            throw new LlmApiException(200, "响应缺少 choices 字段");

        var message = choices[0].GetProperty("message");
        if (!message.TryGetProperty("content", out var contentEl))
            throw new LlmApiException(200, "响应缺少 message.content 字段");

        return contentEl.GetString() ?? "";
    }

    private static string Truncate(string s) => s.Length <= 200 ? s : s[..200] + "…";

    public void Dispose() => _http.Dispose();
}