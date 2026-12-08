using CommunityToolkit.Mvvm.ComponentModel;
using JaRecite_App.Navigation;
using JaRecite_App.Services;
using JaRecite.Core.Llm;

namespace JaRecite_App.ViewModels;

public partial class SettingsPageViewModel : ObservableObject
{
    [ObservableProperty]
    public partial string ApiKeyInput { get; set; } = "";

    [ObservableProperty]
    public partial string MaskedKeyText { get; set; } = "";

    [ObservableProperty]
    public partial string BaseUrl { get; set; } = "";

    [ObservableProperty]
    public partial string Model { get; set; } = "";

    [ObservableProperty]
    public partial string NotesDirectory { get; set; } = "";

    /// <summary>界面主题：auto / light / dark。</summary>
    [ObservableProperty]
    public partial string Theme { get; set; } = "auto";

    [ObservableProperty]
    public partial string StatusText { get; set; } = "";

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    public void Load()
    {
        var s = AppServices.Settings;
        ApiKeyInput = "";
        MaskedKeyText = s.MaskedApiKey;
        BaseUrl = s.BaseUrl;
        Model = s.Model;
        NotesDirectory = s.NotesDirectory;
        Theme = s.Theme;
        StatusText = s.HasApiKey
            ? "已配置 API Key（仅保存在本机设置文件，不写入源码或日志）。"
            : "未配置 API Key。可在此填写，或设置环境变量 TJU_LLM_API_KEY / TJU_LLM_BASE_URL。";
        SetRootTrail();
    }

    public void Save()
    {
        var s = AppServices.Settings;
        if (ApiKeyInput.Trim().Length > 0) s.ApiKey = ApiKeyInput.Trim();
        s.BaseUrl = BaseUrl.Trim();
        s.Model = Model.Trim();
        s.NotesDirectory = NotesDirectory.Trim();
        s.Theme = Theme;
        AppServices.SaveSettings();
        JaRecite_App.App.ApplyTheme();
        MaskedKeyText = s.MaskedApiKey;
        StatusText = "设置已保存到本机。";
    }

    public void SetNotesDirectory(string path)
    {
        NotesDirectory = path;
        AppServices.Settings.NotesDirectory = path;
        AppServices.SaveSettings();
    }

    /// <summary>用当前配置发一个极小的请求验证连通性。</summary>
    public async Task TestConnectionAsync()
    {
        var s = AppServices.Settings;
        if (!s.HasApiKey)
        {
            StatusText = "未配置 API Key，无法测试。";
            return;
        }

        IsBusy = true;
        StatusText = "正在测试连接…";
        try
        {
            var reply = await Task.Run(async () =>
            {
                using var client = new TjuLlmClient(s.EffectiveApiKey, s.EffectiveBaseUrl, TimeSpan.FromSeconds(30));
                var request = new ChatRequest(
                    string.IsNullOrWhiteSpace(s.Model) ? JaRecite.Core.Settings.AppSettings.DefaultModel : s.Model,
                    new[] { new ChatMessage("user", "回复「ok」两个字母即可。") },
                    0);
                return await client.CompleteAsync(request, CancellationToken.None);
            });
            StatusText = $"连接成功，模型返回：{Trim(reply)}";
        }
        catch (Exception ex)
        {
            StatusText = $"连接失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static string Trim(string s)
    {
        s = s.Trim();
        return s.Length <= 40 ? s : s[..40] + "…";
    }

    private void SetRootTrail() => AppShell.SetTrail(new BreadcrumbEntry("设置"));
}