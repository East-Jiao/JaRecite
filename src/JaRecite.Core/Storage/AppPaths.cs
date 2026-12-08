namespace JaRecite.Core.Storage;

/// <summary>
/// 应用数据目录。打包与非打包模式下都使用
/// <c>%LOCALAPPDATA%\JaRecite</c>（打包时即包内的 LocalCache），保证两种运行方式数据一致可写。
/// </summary>
public static class AppPaths
{
    public static string DataDirectory { get; set; } =
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "JaRecite");

    public static string StudyDataFile => Path.Combine(DataDirectory, "study-data.json");
    public static string QuestionBankFile => Path.Combine(DataDirectory, "question-bank.json");
    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");
    public static string GenerationStateFile => Path.Combine(DataDirectory, "generation-state.json");
    public static string ImportReportFile => Path.Combine(DataDirectory, "import-report.json");

    public static void EnsureCreated() => Directory.CreateDirectory(DataDirectory);
}