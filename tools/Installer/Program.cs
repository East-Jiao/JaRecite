using System.IO.Compression;
using System.Reflection;

// 日语练习簿 安装器：
// 解包内嵌的 payload.zip（应用 + notes）到 %LOCALAPPDATA%\JaRecite，
// 写入默认设置（笔记目录指向已安装的 notes），并创建桌面 / 开始菜单快捷方式。
// 无需 .NET 运行时（安装器自包含单文件发布）。

const string AppExeName = "JaRecite.App.exe";

string root = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "JaRecite");
string appDir = Path.Combine(root, "app");
string notesDir = Path.Combine(root, "notes");
string exePath = Path.Combine(appDir, AppExeName);

Console.WriteLine("日语练习簿 安装程序");
Console.WriteLine($"安装目标：{root}");
Console.WriteLine();

// 1) 解包 payload
Console.WriteLine("正在解包应用与笔记…");
Directory.CreateDirectory(root);
ExtractPayload(root);
Console.WriteLine("解包完成。");

// 2) 写入默认设置（不覆盖已有设置，保护用户的 API Key 等配置）
string settingsPath = Path.Combine(root, "settings.json");
if (!File.Exists(settingsPath))
{
    File.WriteAllText(settingsPath,
        $$"""
        {
          "ApiKey": "",
          "BaseUrl": "https://ai.tju.edu.cn/api/v3/",
          "Model": "tju-llm",
          "NotesDirectory": "{{notesDir.Replace("\\", "\\\\")}}",
          "Theme": "auto"
        }
        """);
    Console.WriteLine("已写入默认设置（笔记目录指向已安装的 notes）。");
}
else
{
    Console.WriteLine("检测到已有设置文件，保留不动。");
}

// 3) 创建快捷方式
TryCreateShortcut(
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "日语练习簿.lnk"),
    exePath, appDir);
TryCreateShortcut(
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "日语练习簿.lnk"),
    exePath, appDir);

Console.WriteLine();
Console.WriteLine("安装完成。可通过桌面或开始菜单的「日语练习簿」启动。");

// ---- 辅助 ----

static void ExtractPayload(string targetRoot)
{
    var assembly = Assembly.GetExecutingAssembly();
    using var stream = assembly.GetManifestResourceStream("payload.zip")
        ?? throw new InvalidOperationException("内嵌 payload.zip 缺失");
    using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
    foreach (var entry in archive.Entries)
    {
        string dest = Path.GetFullPath(Path.Combine(targetRoot, entry.FullName));
        if (!dest.StartsWith(targetRoot, StringComparison.Ordinal)) continue; // 防目录穿越
        if (string.IsNullOrEmpty(entry.Name))
        {
            Directory.CreateDirectory(dest);
            continue;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        entry.ExtractToFile(dest, overwrite: true);
    }
}

static void TryCreateShortcut(string lnkPath, string target, string workDir)
{
    try
    {
        Directory.CreateDirectory(Path.GetDirectoryName(lnkPath)!);
        Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType == null) return;
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic link = shell.CreateShortcut(lnkPath);
        link.TargetPath = target;
        link.WorkingDirectory = workDir;
        link.Description = "日语练习簿";
        link.Save();
        Console.WriteLine($"已创建快捷方式：{lnkPath}");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"创建快捷方式失败（不影响安装）：{ex.Message}");
    }
}