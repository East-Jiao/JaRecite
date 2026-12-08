using JaRecite.Core.Import;
using JaRecite.Core.Llm;
using JaRecite.Core.Questions;
using JaRecite.Core.Settings;
using JaRecite.Core.Storage;

// 日语练习簿 命令行工具：
//   seed          从笔记目录导入并生成离线初始题库（不联网）
//   generate-api  调用 TJU-LLM 补生成题目（可续跑 / 取消）
//   stats         打印数据目录统计
if (args.Length == 0)
{
    PrintUsage();
    return 1;
}

string command = args[0].ToLowerInvariant();
var options = ParseOptions(args.Skip(1).ToArray());

switch (command)
{
    case "seed":
        return RunSeed(options);
    case "generate-api":
        return await RunGenerateApiAsync(options);
    case "stats":
        return RunStats(options);
    default:
        PrintUsage();
        return 1;
}

static int RunSeed(Dictionary<string, string> o)
{
    string notesDir = Get(o, "notes");
    string outDir = Get(o, "out");
    if (notesDir.Length == 0 || outDir.Length == 0)
    {
        Console.Error.WriteLine("seed 需要 --notes 与 --out 参数");
        return 1;
    }

    var data = new StudyData();
    var report = new NoteImporter().Import(notesDir, data);
    Directory.CreateDirectory(outDir);
    JsonStore.Save(Path.Combine(outDir, "study-data.json"), data);
    JsonStore.Save(Path.Combine(outDir, "import-report.json"), report);

    var bank = QuestionBank.Load(Path.Combine(outDir, "question-bank.json"));
    var candidates = new LocalQuestionGenerator().Generate(data);
    int accepted = 0, rejected = 0;
    foreach (var q in candidates)
    {
        if (bank.Add(q, data, out _)) accepted++;
        else rejected++;
    }
    bank.Save(Path.Combine(outDir, "question-bank.json"));

    Console.WriteLine($"导入文件 {report.FilesImported}/{report.FilesScanned}，跳过 {report.FilesSkipped}");
    Console.WriteLine($"课时 {report.LessonCount}，单词 {report.VocabularyTotal}（待核对 {report.VocabularyNeedsReview}），语法点 {report.GrammarPointCount}");
    Console.WriteLine($"本地生成候选 {candidates.Count}，入库 {accepted}，拒收 {rejected}，题库总数 {bank.Count}");
    foreach (var s in report.Skipped) Console.WriteLine($"  跳过 {s.FileName}：{s.Reason}");
    return 0;
}

static async Task<int> RunGenerateApiAsync(Dictionary<string, string> o)
{
    string dataDir = Get(o, "data");
    if (dataDir.Length == 0) dataDir = AppPaths.DataDirectory;

    var settings = AppSettings.Load(Path.Combine(dataDir, "settings.json"));
    if (!settings.HasApiKey)
    {
        Console.Error.WriteLine("未配置 API Key（设置文件或环境变量 TJU_LLM_API_KEY）");
        return 2;
    }

    var data = JsonStore.Load<StudyData>(Path.Combine(dataDir, "study-data.json")) ?? new StudyData();
    data.RebuildIndexes();
    var bank = QuestionBank.Load(Path.Combine(dataDir, "question-bank.json"));

    using var client = new TjuLlmClient(settings.EffectiveApiKey, settings.EffectiveBaseUrl);
    var orch = new GenerationOrchestrator(client, settings, data, bank);
    orch.ProgressChanged += p =>
        Console.WriteLine($"[{p.BatchesDone}/{p.BatchesTotal}] 入库 {p.ValidSaved} 拒收 {p.Rejected} 失败批 {p.FailedBatches} {p.CurrentInfo}");

    using var cts = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

    var result = await orch.RunAsync(data.GrammarPoints,
        Path.Combine(dataDir, "generation-state.json"), cts.Token);

    bank.Save(Path.Combine(dataDir, "question-bank.json"));
    Console.WriteLine($"完成：取消={result.Cancelled} 本次入库={result.Saved} 拒收={result.Rejected} 题库总数={bank.Count}");
    return result.Cancelled ? 3 : 0;
}

static int RunStats(Dictionary<string, string> o)
{
    string dataDir = Get(o, "data");
    if (dataDir.Length == 0) dataDir = AppPaths.DataDirectory;

    var data = JsonStore.Load<StudyData>(Path.Combine(dataDir, "study-data.json"));
    var bank = QuestionBank.Load(Path.Combine(dataDir, "question-bank.json"));
    Console.WriteLine($"数据目录：{dataDir}");
    Console.WriteLine($"课时 {data?.Lessons.Count ?? 0}，单词 {data?.Vocabulary.Count ?? 0}，语法点 {data?.GrammarPoints.Count ?? 0}");
    Console.WriteLine($"题库 {bank.Count}");
    foreach (var (gen, n) in bank.CountByGenerator()) Console.WriteLine($"  来源 {gen}: {n}");
    return 0;
}

static void PrintUsage()
{
    Console.WriteLine("""
        用法：
          JaRecite.Cli seed --notes <笔记目录> --out <输出目录>
          JaRecite.Cli generate-api [--data <数据目录>]
          JaRecite.Cli stats [--data <数据目录>]
        """);
}

static Dictionary<string, string> ParseOptions(string[] args)
{
    var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (int i = 0; i < args.Length - 1; i++)
    {
        if (args[i].StartsWith("--")) dict[args[i][2..]] = args[i + 1];
    }
    return dict;
}

static string Get(Dictionary<string, string> o, string key) =>
    o.TryGetValue(key, out var v) ? v : "";