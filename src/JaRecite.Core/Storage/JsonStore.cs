using System.Text.Json;
using System.Text.Json.Serialization;

namespace JaRecite.Core.Storage;

/// <summary>
/// 简单的 JSON 持久化：原子写入（先写临时文件再替换），加载失败返回默认值。
/// 供 StudyData / QuestionBank / AppSettings / 生成状态共用。
/// </summary>
public static class JsonStore
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Converters = { new JsonStringEnumConverter() },
    };

    public static void Save<T>(string path, T value)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        string temp = path + ".tmp";
        // 无 BOM 的 UTF-8，便于其他工具直接读取
        File.WriteAllText(temp, JsonSerializer.Serialize(value, Options), new System.Text.UTF8Encoding(false));
        if (File.Exists(path)) File.Delete(path);
        File.Move(temp, path);
    }

    public static T? Load<T>(string path) where T : class
    {
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }
}