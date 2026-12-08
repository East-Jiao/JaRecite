using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using JaRecite_App.Navigation;
using JaRecite_App.Services;
using JaRecite.Core.Llm;
using JaRecite.Core.Models;
using JaRecite.Core.Questions;
using JaRecite.Core.Storage;
using Microsoft.UI.Dispatching;

namespace JaRecite_App.ViewModels;

public partial class ImportPageViewModel : ObservableObject
{
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private CancellationTokenSource? _cts;
    private GenerationOrchestrator? _orchestrator;

    [ObservableProperty]
    public partial string NotesDirectory { get; set; } = "";

    [ObservableProperty]
    public partial string SummaryText { get; set; } = "";

    [ObservableProperty]
    public partial ObservableCollection<SkippedFile> Skipped { get; set; } = new();

    [ObservableProperty]
    public partial string BankStatsText { get; set; } = "";

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = "";

    [ObservableProperty]
    public partial double ProgressValue { get; set; }

    [ObservableProperty]
    public partial double ProgressMax { get; set; } = 100;

    public void Load()
    {
        NotesDirectory = AppServices.Settings.NotesDirectory;
        RefreshFromData();
        SetRootTrail();
    }

    public void RefreshFromData()
    {
        var report = AppServices.LastReport;
        if (report != null)
        {
            SummaryText =
                $"上次导入：{report.FilesImported}/{report.FilesScanned} 个文件，" +
                $"课时 {report.LessonCount}，单词 {report.VocabularyTotal}（待核对 {report.VocabularyNeedsReview}），" +
                $"语法点 {report.GrammarPointCount}";
            Skipped.Clear();
            foreach (var s in report.Skipped) Skipped.Add(s);
        }
        else
        {
            SummaryText = "尚未导入笔记。";
            Skipped.Clear();
        }

        var byLesson = AppServices.Bank.CountByLesson();
        var byGen = AppServices.Bank.CountByGenerator();
        BankStatsText =
            $"题库共 {AppServices.Bank.Count} 题，覆盖 {byLesson.Count} 个课时；" +
            string.Join("，", byGen.Select(kv => $"{kv.Key} {kv.Value}"));
    }

    public void SetNotesDirectory(string path)
    {
        AppServices.Settings.NotesDirectory = path;
        AppServices.SaveSettings();
        NotesDirectory = path;
    }

    /// <summary>从当前设置的笔记目录导入（合并去重）。</summary>
    public async Task ImportAsync(string notesDirectory)
    {
        if (notesDirectory.Trim().Length == 0)
        {
            StatusText = "请先选择笔记目录。";
            return;
        }

        IsBusy = true;
        StatusText = "正在导入笔记…";
        try
        {
            var report = await Task.Run(() => AppServices.ImportNotes(notesDirectory));
            RefreshFromData();
            StatusText =
                $"导入完成：{report.FilesImported} 个文件，课时 {report.LessonCount}，" +
                $"单词 {report.VocabularyTotal}，语法点 {report.GrammarPointCount}，跳过 {report.FilesSkipped}";
        }
        catch (Exception ex)
        {
            StatusText = $"导入失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>离线本地生成：从笔记语法点直接出题入库。</summary>
    public async Task GenerateLocalAsync()
    {
        IsBusy = true;
        StatusText = "正在从笔记语法点生成本地题目…";
        try
        {
            var (saved, rejected, total) = await Task.Run(() =>
            {
                int s = 0, r = 0;
                var candidates = new LocalQuestionGenerator().Generate(AppServices.Data);
                foreach (var q in candidates)
                {
                    if (AppServices.Bank.Add(q, AppServices.Data, out _)) s++;
                    else r++;
                }
                AppServices.SaveAll();
                return (s, r, AppServices.Bank.Count);
            });
            RefreshFromData();
            StatusText = $"本地生成完成：入库 {saved}，拒收 {rejected}，题库总数 {total}";
        }
        catch (Exception ex)
        {
            StatusText = $"本地生成失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>调用 TJU-LLM 后台分批生成（可取消、可续跑、可重试失败批次）。</summary>
    public async Task GenerateApiAsync()
    {
        var settings = AppServices.Settings;
        if (!settings.HasApiKey)
        {
            StatusText = "未配置 API Key，请先在「设置」中填写，或设置环境变量 TJU_LLM_API_KEY。";
            return;
        }

        IsBusy = true;
        ProgressValue = 0;
        StatusText = "正在连接 TJU-LLM 生成题目…";
        _cts = new CancellationTokenSource();

        try
        {
            using var client = new TjuLlmClient(settings.EffectiveApiKey, settings.EffectiveBaseUrl);
            _orchestrator = new GenerationOrchestrator(client, settings, AppServices.Data, AppServices.Bank);
            _orchestrator.ProgressChanged += OnProgress;

            var result = await Task.Run(() =>
                _orchestrator.RunAsync(AppServices.Data.GrammarPoints,
                    AppPaths.GenerationStateFile, _cts.Token));

            AppServices.SaveAll();
            RefreshFromData();
            StatusText = result.Cancelled
                ? $"已取消。本次入库 {result.Saved}，题库总数 {AppServices.Bank.Count}（可继续生成续跑）"
                : $"生成结束：本次入库 {result.Saved}，拒收 {result.Rejected}，题库总数 {AppServices.Bank.Count}";
        }
        catch (Exception ex)
        {
            StatusText = $"生成失败：{ex.Message}";
        }
        finally
        {
            _orchestrator = null;
            _cts?.Dispose();
            _cts = null;
            IsBusy = false;
            ProgressValue = 0;
        }
    }

    private void OnProgress(GenerationProgress p)
    {
        _dispatcher.TryEnqueue(() =>
        {
            ProgressMax = Math.Max(1, p.BatchesTotal);
            ProgressValue = p.BatchesDone;
            StatusText = p.CurrentInfo ?? "";
        });
    }

    public void CancelGeneration() => _cts?.Cancel();

    /// <summary>重试：续跑会跳过已完成批次、重试失败批次。</summary>
    public Task RetryAsync() => GenerateApiAsync();

    private void SetRootTrail() => AppShell.SetTrail(new BreadcrumbEntry("导入与题库"));
}