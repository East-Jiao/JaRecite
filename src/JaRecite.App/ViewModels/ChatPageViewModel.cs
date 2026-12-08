using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using JaRecite_App.Navigation;
using JaRecite_App.Services;
using JaRecite.Core.Llm;
using JaRecite.Core.Models;
using JaRecite.Core.Questions;
using JaRecite.Core.Sampling;

namespace JaRecite_App.ViewModels;

/// <summary>对话消息（用户 / 助手）。</summary>
public sealed class ChatMessageItem
{
    public bool IsUser { get; init; }

    public string Text { get; init; } = "";
}

/// <summary>对话会话类型：空闲 / 背单词轮 / 语法题轮。</summary>
public enum ChatSession
{
    None,
    VocabRound,
    GrammarRound,
}

/// <summary>
/// 对话窗口 VM：把「背单词」「语法刷题」「题库生成 / API」收进一个对话界面。
/// 离线时由内置本地 Tutor 主持背单词与刷题；配置 API 后由 TJU-LLM 自由问答与讲解。
/// </summary>
public partial class ChatPageViewModel : ObservableObject
{
    private readonly SamplingService _sampling = new();

    // ---- 会话状态 ----
    private ChatSession _session = ChatSession.None;
    private List<VocabularyEntry> _vocabPool = new();
    private int _vocabIndex;
    private int _vocabCorrect;
    private List<VocabularyEntry> _vocabWrong = new();
    private List<Question> _grammarPool = new();
    private int _grammarIndex;
    private int _grammarCorrect;
    private List<Question> _grammarWrong = new();

    [ObservableProperty]
    public partial ObservableCollection<ChatMessageItem> Messages { get; set; } = new();

    [ObservableProperty]
    public partial string InputText { get; set; } = "";

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    // ---- 左下角 API 设置 ----
    [ObservableProperty]
    public partial string FlyoutApiKey { get; set; } = "";

    [ObservableProperty]
    public partial string FlyoutBaseUrl { get; set; } = "";

    [ObservableProperty]
    public partial string FlyoutModel { get; set; } = "";

    [ObservableProperty]
    public partial string FlyoutMasked { get; set; } = "";

    public void Load()
    {
        RefreshFlyout();
        SetRootTrail();
        if (Messages.Count == 0)
        {
            AppendAssistant(
                "你好，我是「日语练习簿」的学习助手。\n" +
                "我可以直接带你背单词、出语法题、扩充题库，也能解答语法与出处问题。\n" +
                "试试说「开始背单词」「语法练习」「生成题库」，或点左下角齿轮配置 API。");
        }
    }

    // ================= 消息收发 =================

    public void AppendUser(string text) =>
        Messages.Add(new ChatMessageItem { IsUser = true, Text = text });

    public void AppendAssistant(string text) =>
        Messages.Add(new ChatMessageItem { IsUser = false, Text = text });

    public async Task SendAsync()
    {
        string text = InputText.Trim();
        if (text.Length == 0 || IsBusy) return;
        InputText = "";
        AppendUser(text);
        try
        {
            await HandleAsync(text);
        }
        catch (Exception ex)
        {
            AppendAssistant($"处理消息时出错：{ex.Message}");
        }
    }

    public void SendSuggestion(string text)
    {
        InputText = text;
        _ = SendAsync();
    }

    private async Task HandleAsync(string text)
    {
        string t = text.Replace(" ", "");

        // 命令优先（离线也可用）
        if (t.Contains("背单词") || t.Contains("抽背") || t.Contains("开始背"))
        {
            StartVocabRound();
            return;
        }
        if (t.Contains("语法题") || t.Contains("刷题") || t.Contains("语法练习") || t.Contains("出题"))
        {
            StartGrammarRound();
            return;
        }
        if (t.Contains("生成题库") || t.Contains("生成题目") || t.Contains("扩充题库"))
        {
            await GenerateLocalAsync();
            return;
        }
        if (t.Contains("重练") || t.Contains("重做"))
        {
            RetryWrong();
            return;
        }
        if (t.Contains("停止") || t.Contains("结束"))
        {
            _session = ChatSession.None;
            AppendAssistant("好的，已退出当前轮次。随时说「开始背单词」或「语法练习」。");
            return;
        }

        // 轮次中：按答案判分
        if (_session == ChatSession.VocabRound)
        {
            GradeVocabAnswer(text);
            return;
        }
        if (_session == ChatSession.GrammarRound)
        {
            GradeGrammarAnswer(text);
            return;
        }

        // 自由问答：有 API 走 LLM，否则本地兜底
        if (AppServices.Settings.HasApiKey)
        {
            await AskLlmAsync(text);
        }
        else
        {
            AppendAssistant(
                "当前未配置 API，我只能做本地主持的背单词与刷题。\n" +
                "你可以说「开始背单词」「语法练习」「生成题库」；\n" +
                "或点左下角齿轮填写 API Key 后向我自由提问。");
        }
    }

    // ================= 背单词（本地 Tutor） =================

    private void StartVocabRound()
    {
        _vocabPool = _sampling.PickVocabulary(AppServices.Data.Vocabulary, SamplingService.DefaultRoundSize).ToList();
        if (_vocabPool.Count == 0)
        {
            AppendAssistant("还没有单词数据。请先在设置中选择笔记目录并导入，或说「生成题库」。");
            return;
        }
        _session = ChatSession.VocabRound;
        _vocabIndex = 0;
        _vocabCorrect = 0;
        _vocabWrong.Clear();
        AskVocab();
    }

    private void AskVocab()
    {
        var w = _vocabPool[_vocabIndex];
        AppendAssistant(
            $"【背单词 {_vocabIndex + 1}/{_vocabPool.Count}】\n{w.Surface}\n请给出读音或中文释义。（说「停止」结束）");
    }

    private void GradeVocabAnswer(string answer)
    {
        var w = _vocabPool[_vocabIndex];
        string a = Normalize(answer);
        bool ok =
            (w.Meaning.Length > 0 && a.Contains(Normalize(w.Meaning))) ||
            (w.Reading.Length > 0 && a.Contains(Normalize(w.Reading)));

        if (ok)
        {
            _vocabCorrect++;
            AppendAssistant($"✔ 正确。{w.Surface}（{w.Reading}）＝ {w.Meaning}");
        }
        else
        {
            _vocabWrong.Add(w);
            AppendAssistant($"✘ 不对。正确答案：{w.Surface}（{w.Reading}）＝ {w.Meaning}");
        }

        _vocabIndex++;
        if (_vocabIndex >= _vocabPool.Count)
        {
            _session = ChatSession.None;
            AppendAssistant(
                $"本轮结束：共 {_vocabPool.Count} 个，记得 {_vocabCorrect}，没记住 {_vocabWrong.Count}。\n" +
                "说「重练」可以只练没记住的词。");
        }
        else
        {
            AskVocab();
        }
    }

    // ================= 语法题（本地 Tutor） =================

    private void StartGrammarRound()
    {
        _grammarPool = _sampling.PickQuestions(AppServices.Bank.Questions, SamplingService.DefaultRoundSize).ToList();
        if (_grammarPool.Count == 0)
        {
            AppendAssistant("题库还是空的。说「生成题库」可离线生成，或配置 API 后生成。");
            return;
        }
        _session = ChatSession.GrammarRound;
        _grammarIndex = 0;
        _grammarCorrect = 0;
        _grammarWrong.Clear();
        AskGrammar();
    }

    private void AskGrammar()
    {
        var q = _grammarPool[_grammarIndex];
        var lines = new List<string>
        {
            $"【语法题 {_grammarIndex + 1}/{_grammarPool.Count}】{q.TypeText()}",
            q.Stem,
        };
        for (int i = 0; i < q.Options.Count; i++)
            lines.Add($"{i + 1}. {q.Options[i]}");
        lines.Add("请回复选项编号或内容。（说「停止」结束）");
        AppendAssistant(string.Join("\n", lines));
    }

    private void GradeGrammarAnswer(string answer)
    {
        var q = _grammarPool[_grammarIndex];
        string a = answer.Trim();
        int? picked = null;
        if (int.TryParse(a, out int num) && num >= 1 && num <= q.Options.Count) picked = num - 1;
        else
        {
            for (int i = 0; i < q.Options.Count; i++)
            {
                if (string.Equals(q.Options[i], a, StringComparison.Ordinal)
                    || Normalize(q.Options[i]).Contains(Normalize(a))) { picked = i; break; }
            }
        }

        if (picked == null)
        {
            AppendAssistant("没看懂你的回答。请回复选项编号（1-4）或选项内容。");
            return;
        }

        bool ok = picked == q.AnswerIndex;
        if (ok) _grammarCorrect++;
        else _grammarWrong.Add(q);

        var feedback = ok ? "✔ 回答正确。" : $"✘ 回答错误。正确答案：{q.AnswerText}";
        AppendAssistant($"{feedback}\n解析：{q.Explanation}\n出处：{q.Source?.Display ?? "（无）"}");

        _grammarIndex++;
        if (_grammarIndex >= _grammarPool.Count)
        {
            _session = ChatSession.None;
            AppendAssistant(
                $"本轮结束：共 {_grammarPool.Count} 题，答对 {_grammarCorrect}，答错 {_grammarWrong.Count}。\n" +
                "说「重做」可以只练错题。");
        }
        else
        {
            AskGrammar();
        }
    }

    private void RetryWrong()
    {
        if (_session == ChatSession.VocabRound || _session == ChatSession.None)
        {
            if (_vocabWrong.Count == 0) { AppendAssistant("没有需要重练的单词。"); return; }
            var retry = _vocabWrong.ToList();
            _vocabWrong.Clear();
            _vocabPool = retry;
            _session = ChatSession.VocabRound;
            _vocabIndex = 0;
            _vocabCorrect = 0;
            AskVocab();
            return;
        }
        if (_grammarWrong.Count == 0) { AppendAssistant("没有需要重做的错题。"); return; }
        var retryQ = _grammarWrong.ToList();
        _grammarWrong.Clear();
        _grammarPool = retryQ;
        _session = ChatSession.GrammarRound;
        _grammarIndex = 0;
        _grammarCorrect = 0;
        AskGrammar();
    }

    // ================= 题库生成 =================

    private async Task GenerateLocalAsync()
    {
        IsBusy = true;
        AppendAssistant("正在基于笔记语法点离线生成题目…");
        try
        {
            var (saved, rejected, total) = await Task.Run(() =>
            {
                int s = 0, r = 0;
                foreach (var q in new LocalQuestionGenerator().Generate(AppServices.Data))
                {
                    if (AppServices.Bank.Add(q, AppServices.Data, out _)) s++;
                    else r++;
                }
                AppServices.SaveAll();
                return (s, r, AppServices.Bank.Count);
            });
            AppendAssistant($"本地生成完成：入库 {saved}，拒收 {rejected}，题库总数 {total}。说「语法练习」开始刷题。");
        }
        catch (Exception ex)
        {
            AppendAssistant($"本地生成失败：{ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    // ================= LLM 自由问答 =================

    private async Task AskLlmAsync(string userText)
    {
        IsBusy = true;
        try
        {
            var settings = AppServices.Settings;
            var messages = new List<ChatMessage> { new("system", BuildSystemPrompt()) };
            // 带上最近若干轮对话作为上下文
            foreach (var m in Messages.TakeLast(12))
                messages.Add(new ChatMessage(m.IsUser ? "user" : "assistant", m.Text));
            messages.Add(new ChatMessage("user", userText));

            var reply = await Task.Run(async () =>
            {
                using var client = new TjuLlmClient(settings.EffectiveApiKey, settings.EffectiveBaseUrl);
                var request = new ChatRequest(settings.Model, messages, 0.4);
                return await client.CompleteAsync(request, CancellationToken.None);
            });
            AppendAssistant(reply.Trim());
        }
        catch (Exception ex)
        {
            AppendAssistant($"调用 API 失败：{ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>系统提示词：告知 AI 项目是什么、有哪些内容、需要做什么。</summary>
    public static string BuildSystemPrompt()
    {
        var data = AppServices.Data;
        var lessons = data.LessonsSorted.Take(6).Select(l => l.DisplayName).ToList();
        var grammarSample = data.GrammarPoints.Take(6).Select(g => g.Pattern).ToList();

        return string.Join("\n", new[]
        {
            "你是「日语练习簿」的内置学习助手。这是一个 Windows 桌面日语学习应用，",
            "帮助用户学习《新标日》风格的日语笔记（用户自行导入的 notes 目录）。",
            $"当前项目数据：课时 {data.Lessons.Count} 个、单词 {data.Vocabulary.Count} 个、",
            $"语法点 {data.GrammarPoints.Count} 个、题库 {AppServices.Bank.Count} 道题。",
            $"课时示例：{string.Join("、", lessons)}。",
            $"语法点示例：{string.Join("、", grammarSample)}。",
            "你的职责：",
            "1. 背单词：用户要求背单词/抽背时，一次只出一个日文词，等用户回答读音或释义，",
            "   判对错并简短讲解，再出下一个；一轮 10 个；结束汇总并可重练错词。",
            "2. 语法练习：用户要求练习/出题时，一次出一题（含选项），等用户作答，",
            "   判分并给中文解析与笔记出处。",
            "3. 生成题库：用户要求扩充题库时，说明将基于笔记语法点分批生成。",
            "4. 答疑：解释语法、单词、声调、出处；只依据项目内笔记数据，不要编造出处。",
            "回答用中文，保留日文原文；简洁、面向初学者。",
        });
    }

    // ================= 左下角 API 设置 =================

    public void RefreshFlyout()
    {
        var s = AppServices.Settings;
        FlyoutApiKey = "";
        FlyoutBaseUrl = s.BaseUrl;
        FlyoutModel = s.Model;
        FlyoutMasked = s.MaskedApiKey;
    }

    public void SaveFlyoutSettings()
    {
        var s = AppServices.Settings;
        if (FlyoutApiKey.Trim().Length > 0) s.ApiKey = FlyoutApiKey.Trim();
        s.BaseUrl = FlyoutBaseUrl.Trim();
        s.Model = FlyoutModel.Trim();
        AppServices.SaveSettings();
        RefreshFlyout();
        AppendAssistant($"API 设置已保存。当前密钥：{s.MaskedApiKey}");
    }

    // ================= 辅助 =================

    private static string Normalize(string s) =>
        new string(s.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToLowerInvariant();

    private void SetRootTrail() => AppShell.SetTrail(new BreadcrumbEntry("对话"));
}

internal static class ChatQuestionExtensions
{
    public static string TypeText(this Question q) =>
        q.Type == QuestionType.FillBlank ? "填空题" : "选择题";
}