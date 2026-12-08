namespace JaRecite.Core.Settings;

/// <summary>
/// 应用设置：TJU-LLM API 配置与笔记目录。
/// 密钥只保存在本机设置文件中，绝不写入源码、文档或日志；
/// 环境变量 TJU_LLM_API_KEY / TJU_LLM_BASE_URL 作为未配置时的回退默认值。
/// </summary>
public sealed class AppSettings
{
    /// <summary>普通校内额度的默认 Base URL，允许在设置中覆盖。</summary>
    public const string DefaultBaseUrl = "https://ai.tju.edu.cn/api/v3/";

    /// <summary>默认模型。</summary>
    public const string DefaultModel = "tju-llm";

    public string ApiKey { get; set; } = "";

    public string BaseUrl { get; set; } = DefaultBaseUrl;

    public string Model { get; set; } = DefaultModel;

    public string NotesDirectory { get; set; } = "";

    /// <summary>界面主题：auto / light / dark。</summary>
    public string Theme { get; set; } = "auto";

    /// <summary>实际生效的 API Key：设置值优先，其次环境变量。</summary>
    public string EffectiveApiKey =>
        !string.IsNullOrWhiteSpace(ApiKey) ? ApiKey.Trim()
        : (Environment.GetEnvironmentVariable("TJU_LLM_API_KEY") ?? "").Trim();

    /// <summary>实际生效的 Base URL：设置值优先，其次环境变量，最后默认值。</summary>
    public string EffectiveBaseUrl
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(BaseUrl) && BaseUrl != DefaultBaseUrl) return BaseUrl.Trim();
            var env = (Environment.GetEnvironmentVariable("TJU_LLM_BASE_URL") ?? "").Trim();
            return env.Length > 0 ? env : DefaultBaseUrl;
        }
    }

    /// <summary>是否已配置可用的 API Key。</summary>
    public bool HasApiKey => EffectiveApiKey.Length > 0;

    /// <summary>用于界面展示的被掩码密钥（永不暴露完整密钥）。</summary>
    public string MaskedApiKey
    {
        get
        {
            string key = EffectiveApiKey;
            if (key.Length == 0) return "（未配置）";
            if (key.Length <= 8) return new string('•', key.Length);
            return key[..4] + new string('•', Math.Min(12, key.Length - 8)) + key[^4..];
        }
    }

    public static AppSettings Load(string path) =>
        Storage.JsonStore.Load<AppSettings>(path) ?? new AppSettings();

    public void Save(string path) => Storage.JsonStore.Save(path, this);
}