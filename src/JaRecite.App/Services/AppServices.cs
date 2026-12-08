using JaRecite.Core.Import;
using JaRecite.Core.Models;
using JaRecite.Core.Questions;
using JaRecite.Core.Settings;
using JaRecite.Core.Storage;

namespace JaRecite_App.Services;

/// <summary>
/// 应用级服务持有者：学习数据、题库、设置，以及首启动种子加载与持久化。
/// 数据目录为 %LOCALAPPDATA%\JaRecite，打包与非打包模式一致。
/// </summary>
public static class AppServices
{
    public static StudyData Data { get; private set; } = new();
    public static QuestionBank Bank { get; private set; } = new();
    public static AppSettings Settings { get; private set; } = new();
    public static ImportReport? LastReport { get; private set; }

    /// <summary>数据是否已从磁盘加载（避免重复加载）。</summary>
    public static bool Loaded { get; private set; }

    public static void EnsureLoaded()
    {
        if (Loaded) return;
        Loaded = true;
        AppPaths.EnsureCreated();

        Settings = AppSettings.Load(AppPaths.SettingsFile);

        Data = JsonStore.Load<StudyData>(AppPaths.StudyDataFile) ?? new StudyData();
        Data.RebuildIndexes();
        Bank = QuestionBank.Load(AppPaths.QuestionBankFile);
        LastReport = JsonStore.Load<ImportReport>(AppPaths.ImportReportFile);

        // 首启动：若本地无数据而随包种子存在，则用种子初始化（真实笔记提取结果）
        if (Data.Lessons.Count == 0 && Bank.Count == 0)
        {
            TrySeedFromBundled();
        }
    }

    private static void TrySeedFromBundled()
    {
        string baseDir = AppContext.BaseDirectory;
        string seedDir = Path.Combine(baseDir, "data", "seed");
        if (!Directory.Exists(seedDir)) return;

        var seeded = JsonStore.Load<StudyData>(Path.Combine(seedDir, "study-data.json"));
        if (seeded != null)
        {
            Data = seeded;
            Data.RebuildIndexes();
        }
        var seededBank = QuestionBank.Load(Path.Combine(seedDir, "question-bank.json"));
        if (seededBank != null && seededBank.Count > 0) Bank = seededBank;
        LastReport = JsonStore.Load<ImportReport>(Path.Combine(seedDir, "import-report.json"));

        SaveAll();
    }

    public static void SaveAll()
    {
        AppPaths.EnsureCreated();
        JsonStore.Save(AppPaths.StudyDataFile, Data);
        Bank.Save(AppPaths.QuestionBankFile);
        JsonStore.Save(AppPaths.ImportReportFile, LastReport ?? new ImportReport());
    }

    public static void SaveSettings() => Settings.Save(AppPaths.SettingsFile);

    /// <summary>从指定笔记目录导入（合并去重），返回报告。</summary>
    public static ImportReport ImportNotes(string notesDirectory)
    {
        var report = new NoteImporter().Import(notesDirectory, Data);
        LastReport = report;
        SaveAll();
        return report;
    }
}