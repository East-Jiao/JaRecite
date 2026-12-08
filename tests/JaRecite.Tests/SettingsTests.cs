using JaRecite.Core.Llm;
using JaRecite.Core.Settings;
using Xunit;

namespace JaRecite.Tests;

public class SettingsTests
{
    [Fact]
    public void 默认BaseURL与模型()
    {
        Assert.Equal("https://ai.tju.edu.cn/api/v3/", AppSettings.DefaultBaseUrl);
        Assert.Equal("tju-llm", AppSettings.DefaultModel);
        var s = new AppSettings();
        Assert.Equal(AppSettings.DefaultBaseUrl, s.BaseUrl);
        Assert.Equal(AppSettings.DefaultModel, s.Model);
    }

    [Fact]
    public void 未配置密钥时回退环境变量()
    {
        var s = new AppSettings { ApiKey = "" };
        // 环境变量在测试环境通常未设置；无论是否设置，EffectiveApiKey 不应抛异常
        _ = s.EffectiveApiKey;
        _ = s.EffectiveBaseUrl;
    }

    [Fact]
    public void 掩码不暴露完整密钥()
    {
        var s = new AppSettings { ApiKey = "sk-1234567890abcdef" };
        string masked = s.MaskedApiKey;
        Assert.DoesNotContain("1234567890abcdef", masked);
        Assert.Contains("•", masked);
    }

    [Fact]
    public void BaseURL规范化补斜杠()
    {
        Assert.Equal("https://ai.tju.edu.cn/api/v3/", TjuLlmClient.NormalizeBaseUrl("https://ai.tju.edu.cn/api/v3"));
        Assert.Equal("https://ai.tju.edu.cn/api/v3/", TjuLlmClient.NormalizeBaseUrl("https://ai.tju.edu.cn/api/v3/"));
        Assert.Equal(AppSettings.DefaultBaseUrl, TjuLlmClient.NormalizeBaseUrl(""));
    }

    [Fact]
    public void 设置持久化往返()
    {
        string path = Path.Combine(Path.GetTempPath(), "settings-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var s = new AppSettings { ApiKey = "k", BaseUrl = "https://x/api/", Model = "m", NotesDirectory = "d" };
            s.Save(path);
            var loaded = AppSettings.Load(path);
            Assert.Equal("k", loaded.ApiKey);
            Assert.Equal("https://x/api/", loaded.BaseUrl);
            Assert.Equal("m", loaded.Model);
            Assert.Equal("d", loaded.NotesDirectory);
        }
        finally
        {
            File.Delete(path);
        }
    }
}

