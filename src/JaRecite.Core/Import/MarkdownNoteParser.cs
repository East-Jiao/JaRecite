using System.Text;
using System.Text.RegularExpressions;
using JaRecite.Core.Models;

namespace JaRecite.Core.Import;

/// <summary>
/// 解析「新标日」风格的结构化 Markdown 笔记：
/// YAML frontmatter（lesson / textbook）、单词表格、语法小节（### N. 形式 —— 简述）。
/// 纯文本文件按无 frontmatter 处理。
/// </summary>
public static partial class MarkdownNoteParser
{
    [GeneratedRegex(@"^\s*(\d+)\s*[.、．]\s*(.+)$")]
    private static partial Regex NumberedHeadingRegex();

    [GeneratedRegex(@"第\s*(\d+)\s*课")]
    private static partial Regex LessonNumberRegex();

    [GeneratedRegex(@"中级[上下]")]
    private static partial Regex TextbookRegex();

    /// <summary>
    /// 读取并解析一个笔记文件。返回 null 表示文件无法解码（调用方应记为跳过）。
    /// </summary>
    public static ParsedNote? ParseFile(string path)
    {
        string text;
        try
        {
            text = ReadTextWithEncodingFallback(path, out _);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return ParseText(Path.GetFileName(path), text);
    }

    /// <summary>解析文本内容（便于测试与从字符串导入）。</summary>
    public static ParsedNote ParseText(string fileName, string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var (frontmatter, bodyStart) = ExtractFrontmatter(lines);

        var title = ExtractTitle(lines, bodyStart);
        var lesson = ResolveLesson(frontmatter, fileName, title);

        var note = new ParsedNote { FileName = fileName, Lesson = lesson, Title = title };

        ParseWordTables(lines, bodyStart, note);
        ParseGrammarSections(lines, bodyStart, note);
        return note;
    }

    // ---------- 读取与编码 ----------

    private static readonly Encoding Gb18030 = CreateGb18030();

    private static Encoding CreateGb18030()
    {
        try
        {
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
            return System.Text.Encoding.GetEncoding("GB18030");
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            return new UTF8Encoding(false, true); // 回退：仅 UTF-8
        }
    }

    private static string ReadTextWithEncodingFallback(string path, out string usedEncoding)
    {
        var bytes = File.ReadAllBytes(path);
        foreach (var enc in new[]
        {
            new UTF8Encoding(false, true),   // 严格 UTF-8（无 BOM）
            new UTF8Encoding(true, true),    // 带 BOM
            Gb18030,                         // 中文环境常见的 GBK 系
        })
        {
            try
            {
                var text = enc.GetString(bytes);
                // 去掉 BOM
                if (text.Length > 0 && text[0] == '﻿') text = text[1..];
                usedEncoding = enc.WebName;
                return text;
            }
            catch (DecoderFallbackException)
            {
                // 换下一种编码
            }
        }

        usedEncoding = "unknown";
        throw new IOException("无法以 UTF-8 或 GB18030 解码文件内容");
    }

    // ---------- frontmatter 与课时 ----------

    private static (Dictionary<string, string> Frontmatter, int BodyStart) ExtractFrontmatter(string[] lines)
    {
        var fm = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int i = 0;
        if (lines.Length > 0 && lines[0].Trim() == "---")
        {
            i = 1;
            while (i < lines.Length && lines[i].Trim() != "---")
            {
                int colon = lines[i].IndexOf(':');
                if (colon > 0)
                {
                    string key = lines[i][..colon].Trim();
                    string value = lines[i][(colon + 1)..].Trim();
                    // 只取标量字段，跳过列表项（- xxx）
                    if (!value.StartsWith('-') && key.Length > 0 && !fm.ContainsKey(key))
                        fm[key] = value;
                }
                i++;
            }
            if (i < lines.Length) i++; // 跳过结束的 ---
        }

        return (fm, i);
    }

    private static LessonKey ResolveLesson(
        Dictionary<string, string> fm, string fileName, string title)
    {
        // 1) frontmatter 优先
        if (fm.TryGetValue("lesson", out var lessonText)
            && int.TryParse(lessonText.Trim(), out int fmNumber)
            && fm.TryGetValue("textbook", out var textbookText)
            && !string.IsNullOrWhiteSpace(textbookText))
        {
            return new LessonKey(textbookText.Trim(), fmNumber);
        }

        // 2) 文件名 / H1 标题中的「第N课」与「中级上/下」标记。
        //    只扫文件名与标题，不扫正文，避免目录类文件里的 [[第N课]] 链接造成误判。
        string haystack = fileName + "\n" + title;
        var numberMatch = LessonNumberRegex().Match(haystack);
        var textbookMatch = TextbookRegex().Match(haystack);
        if (numberMatch.Success && textbookMatch.Success)
            return new LessonKey(textbookMatch.Value, int.Parse(numberMatch.Groups[1].Value));
        if (numberMatch.Success && haystack.Contains("中级"))
            return new LessonKey("中级", int.Parse(numberMatch.Groups[1].Value));
        // 有课号但无教材标记：新标日惯例下无「中级」字样即初级
        if (numberMatch.Success)
            return new LessonKey("初级上", int.Parse(numberMatch.Groups[1].Value));

        // 3) 无法判断 → 未归类
        return new LessonKey(LessonKey.UnclassifiedTextbook, 0);
    }

    private static string ExtractTitle(string[] lines, int bodyStart)
    {
        for (int i = bodyStart; i < lines.Length; i++)
        {
            if (lines[i].StartsWith("# "))
                return lines[i][2..].Trim();
        }
        return "";
    }

    // ---------- 单词表格 ----------

    private static void ParseWordTables(string[] lines, int bodyStart, ParsedNote note)
    {
        bool inWordSection = false;
        int i = bodyStart;
        for (; i < lines.Length; i++)
        {
            string line = lines[i];
            if (line.StartsWith("## "))
            {
                inWordSection = line.Contains("单词");
                continue;
            }

            if (!inWordSection || !line.StartsWith('|')) continue;

            // 收集连续的表格行
            var tableRows = new List<(string Raw, int LineNo)>();
            while (i < lines.Length && lines[i].StartsWith('|'))
            {
                tableRows.Add((lines[i], i + 1));
                i++;
            }
            i--;
            ParseTable(tableRows, note);
        }
    }

    private static void ParseTable(List<(string Raw, int LineNo)> rows, ParsedNote note)
    {
        if (rows.Count < 3) return; // 至少表头 + 分隔行 + 一行数据

        var header = SplitRow(rows[0].Raw);
        int surfaceCol = FindColumn(header, "单词", "词汇", "語");
        int readingCol = FindColumn(header, "假名", "读音", "よみ", "かな");
        int pitchCol = FindColumn(header, "声调", "アクセント");
        int posMeaningCol = FindColumn(header, "词性", "释义", "意味");

        // 表头不可识别时按位置回退
        if (surfaceCol < 0) surfaceCol = 0;
        if (readingCol < 0 && header.Length > 1) readingCol = 1;
        if (pitchCol < 0 && header.Length > 2) pitchCol = 2;
        if (posMeaningCol < 0 && header.Length > 3) posMeaningCol = 3;

        for (int r = 2; r < rows.Count; r++) // 跳过表头与分隔行
        {
            var cells = SplitRow(rows[r].Raw);
            if (cells.Length == 0) continue;
            string surface = Cell(cells, surfaceCol);
            if (surface.Length == 0) continue;

            string posMeaning = Cell(cells, posMeaningCol);
            var (pos, meaning) = SplitPartOfSpeech(posMeaning);

            note.Words.Add(new ParsedWord
            {
                Surface = surface,
                Reading = Cell(cells, readingCol),
                PitchAccent = Cell(cells, pitchCol),
                PartOfSpeech = pos,
                Meaning = meaning,
                Line = rows[r].LineNo,
            });
        }
    }

    private static string[] SplitRow(string raw)
    {
        // 去掉首尾的 | 后按 | 切分
        string trimmed = raw.Trim();
        if (trimmed.StartsWith('|')) trimmed = trimmed[1..];
        if (trimmed.EndsWith('|')) trimmed = trimmed[..^1];
        return trimmed.Split('|').Select(c => c.Trim()).ToArray();
    }

    private static int FindColumn(string[] header, params string[] keywords)
    {
        for (int c = 0; c < header.Length; c++)
        {
            foreach (var kw in keywords)
            {
                if (header[c].Contains(kw, StringComparison.Ordinal)) return c;
            }
        }
        return -1;
    }

    private static string Cell(string[] cells, int index) =>
        index >= 0 && index < cells.Length ? cells[index] : "";

    /// <summary>「名词·中国人」拆成（名词, 中国人）；只按第一个分隔符拆。</summary>
    private static (string Pos, string Meaning) SplitPartOfSpeech(string text)
    {
        text = text.Trim();
        foreach (char sep in new[] { '·', '•', '・', ':' , '：' })
        {
            int idx = text.IndexOf(sep);
            if (idx > 0)
                return (text[..idx].Trim(), text[(idx + 1)..].Trim());
        }
        return ("", text);
    }

    // ---------- 语法小节 ----------

    private static void ParseGrammarSections(string[] lines, int bodyStart, ParsedNote note)
    {
        bool inGrammarSection = false;
        ParsedGrammar? current = null;
        string currentField = ""; // structure / meaning / examples / notes

        void Flush()
        {
            if (current != null)
            {
                note.Grammar.Add(current);
                current = null;
            }
            currentField = "";
        }

        for (int i = bodyStart; i < lines.Length; i++)
        {
            string line = lines[i];

            if (line.StartsWith("## "))
            {
                bool wasGrammar = inGrammarSection;
                inGrammarSection = line.Contains("语法");
                if (wasGrammar) Flush();
                continue;
            }

            if (!inGrammarSection) continue;

            if (line.StartsWith("### "))
            {
                Flush();
                var m = NumberedHeadingRegex().Match(line[4..].Trim());
                string headingText = m.Success ? m.Groups[2].Value.Trim() : line[4..].Trim();
                var (pattern, summary) = SplitPatternAndSummary(headingText);
                current = new ParsedGrammar { Pattern = pattern, Summary = summary, Line = i + 1 };
                continue;
            }

            if (current == null) continue;

            string trimmed = line.Trim();
            if (trimmed.StartsWith("**结构**") || trimmed.StartsWith("**構造**"))
            {
                current.Structure = StripBoldPrefix(trimmed);
                currentField = "structure";
            }
            else if (trimmed.StartsWith("**意义**") || trimmed.StartsWith("**意味**"))
            {
                current.MeaningText = StripBoldPrefix(trimmed);
                currentField = "meaning";
            }
            else if (trimmed.StartsWith("**例句**") || trimmed.StartsWith("**例文**"))
            {
                currentField = "examples";
                string inline = StripBoldPrefix(trimmed);
                if (inline.Length > 0) AddExample(current, inline);
            }
            else if (trimmed.StartsWith("**注意**") || trimmed.StartsWith("**注意**："))
            {
                currentField = "notes";
            }
            else if (trimmed.StartsWith('-') || trimmed.StartsWith('*'))
            {
                string body = trimmed[1..].Trim();
                if (body.Length == 0) continue;
                if (currentField == "examples") AddExample(current, body);
                else if (currentField == "notes") current.Notes.Add(body);
            }
            else if (trimmed.Length == 0)
            {
                currentField = "";
            }
        }

        Flush();
    }

    private static string StripBoldPrefix(string line)
    {
        int close = line.IndexOf("**", 2);
        if (close < 0) return line;
        string rest = line[(close + 2)..].TrimStart();
        return rest.TrimStart('：', ':').Trim();
    }

    private static void AddExample(ParsedGrammar g, string body)
    {
        // 「李さんは中国人です。（小李是中国人。）」。
        int open = body.IndexOf('（');
        int close = body.LastIndexOf('）');
        if (open >= 0 && close > open)
        {
            g.Examples.Add(new ExampleSentence(body[..open].Trim(), body[(open + 1)..close].Trim()));
        }
        else
        {
            g.Examples.Add(new ExampleSentence(body.Trim(), ""));
        }
    }

    private static (string Pattern, string Summary) SplitPatternAndSummary(string heading)
    {
        foreach (string sep in new[] { "——", "—", "──", "--" })
        {
            int idx = heading.IndexOf(sep, StringComparison.Ordinal);
            if (idx > 0)
                return (heading[..idx].Trim(), heading[(idx + sep.Length)..].Trim());
        }
        return (heading.Trim(), "");
    }
}