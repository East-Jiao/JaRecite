using JaRecite.Core.Import;
using JaRecite.Core.Models;

namespace JaRecite.Core.Storage;

/// <summary>
/// 应用的学习数据内存模型：课时、全局单词表、语法点。
/// 负责跨文件 / 跨次导入的去重与合并（同一单词可属于多课；重复导入不产生重复条目）。
/// </summary>
public sealed class StudyData
{
    public List<Lesson> Lessons { get; set; } = new();
    public List<VocabularyEntry> Vocabulary { get; set; } = new();
    public List<GrammarPoint> GrammarPoints { get; set; } = new();

    private readonly Dictionary<string, Lesson> _lessonById = new();
    private readonly Dictionary<string, VocabularyEntry> _vocabById = new();
    private readonly Dictionary<string, VocabularyEntry> _vocabBySurface = new(StringComparer.Ordinal);
    private readonly Dictionary<string, GrammarPoint> _grammarById = new();

    /// <summary>重建内部索引（加载 JSON 后调用）。</summary>
    public void RebuildIndexes()
    {
        _lessonById.Clear();
        _vocabById.Clear();
        _vocabBySurface.Clear();
        _grammarById.Clear();
        foreach (var l in Lessons) _lessonById[l.Id] = l;
        foreach (var v in Vocabulary)
        {
            _vocabById[v.Id] = v;
            _vocabBySurface[NormalizeSurface(v.Surface)] = v;
        }
        foreach (var g in GrammarPoints) _grammarById[g.Id] = g;
    }

    /// <summary>词面规范化：去首尾空白、折叠内部空白、去零宽字符。</summary>
    public static string NormalizeSurface(string surface)
    {
        var sb = new System.Text.StringBuilder(surface.Length);
        foreach (var ch in surface)
        {
            if (ch is '​' or '‌' or '‍') continue;
            sb.Append(ch);
        }
        return System.Text.RegularExpressions.Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
    }

    /// <summary>合并一个解析结果，返回（新增单词数, 合并单词数）。</summary>
    public (int NewWords, int MergedWords) MergeParsedNote(ParsedNote note)
    {
        var lesson = UpsertLesson(note);
        int newWords = 0, mergedWords = 0;

        foreach (var w in note.Words)
        {
            string surface = NormalizeSurface(w.Surface);
            if (surface.Length == 0) continue;

            if (_vocabBySurface.TryGetValue(surface, out var existing))
            {
                mergedWords++;
                MergeWordFields(existing, w, lesson.Id, note.FileName, w.Line);
            }
            else
            {
                var entry = new VocabularyEntry
                {
                    Id = "v:" + StableHash(surface),
                    Surface = surface,
                    Reading = w.Reading.Trim(),
                    Meaning = w.Meaning.Trim(),
                    PitchAccent = w.PitchAccent.Trim(),
                    PartOfSpeech = w.PartOfSpeech.Trim(),
                };
                MergeWordFields(entry, w, lesson.Id, note.FileName, w.Line, isNew: true);
                Vocabulary.Add(entry);
                _vocabById[entry.Id] = entry;
                _vocabBySurface[surface] = entry;
                newWords++;
            }
        }

        int index = 0;
        foreach (var g in note.Grammar)
        {
            string id = $"{lesson.Id}#{index}";
            index++;
            var gp = new GrammarPoint
            {
                Id = id,
                LessonId = lesson.Id,
                Pattern = g.Pattern,
                Summary = g.Summary,
                Structure = g.Structure,
                MeaningText = g.MeaningText,
                Source = new SourceRef(note.FileName, note.Title, g.Line),
            };
            gp.Examples.AddRange(g.Examples);
            gp.Notes.AddRange(g.Notes);

            if (_grammarById.TryGetValue(id, out var existingGp))
            {
                // 重导入：原位更新内容，保持 id 稳定
                existingGp.Pattern = gp.Pattern;
                existingGp.Summary = gp.Summary;
                existingGp.Structure = gp.Structure;
                existingGp.MeaningText = gp.MeaningText;
                existingGp.Source = gp.Source;
                existingGp.Examples.Clear();
                existingGp.Examples.AddRange(gp.Examples);
                existingGp.Notes.Clear();
                existingGp.Notes.AddRange(gp.Notes);
            }
            else
            {
                GrammarPoints.Add(gp);
                _grammarById[id] = gp;
            }
        }

        RebuildLessonMembership(lesson.Id);
        return (newWords, mergedWords);
    }

    private static void MergeWordFields(
        VocabularyEntry entry, ParsedWord w, string lessonId, string fileName, int line, bool isNew = false)
    {
        if (!entry.LessonIds.Contains(lessonId)) entry.LessonIds.Add(lessonId);
        if (isNew || entry.Reading.Length == 0) entry.Reading = w.Reading.Trim();
        if (isNew || entry.Meaning.Length == 0) entry.Meaning = w.Meaning.Trim();
        if (isNew || entry.PitchAccent.Length == 0) entry.PitchAccent = w.PitchAccent.Trim();
        if (isNew || entry.PartOfSpeech.Length == 0) entry.PartOfSpeech = w.PartOfSpeech.Trim();

        var source = new SourceRef(fileName, null, line);
        if (!entry.Sources.Any(s => s.File == source.File && s.Line == source.Line))
            entry.Sources.Add(source);
    }

    private Lesson UpsertLesson(ParsedNote note)
    {
        string id = note.Lesson.Id;
        if (_lessonById.TryGetValue(id, out var lesson))
        {
            if (note.Title.Length > 0) lesson.Title = note.Title;
            lesson.SourceFile = note.FileName;
            return lesson;
        }

        lesson = new Lesson
        {
            Id = id,
            Textbook = note.Lesson.Textbook,
            Number = note.Lesson.Number,
            Title = note.Title,
            SourceFile = note.FileName,
        };
        Lessons.Add(lesson);
        _lessonById[id] = lesson;
        return lesson;
    }

    /// <summary>由全局单词表 / 语法点反推某课的归属列表，保持一致。</summary>
    private void RebuildLessonMembership(string lessonId)
    {
        if (!_lessonById.TryGetValue(lessonId, out var lesson)) return;
        lesson.VocabularyIds = Vocabulary
            .Where(v => v.LessonIds.Contains(lessonId))
            .Select(v => v.Id)
            .ToList();
        lesson.GrammarPointIds = GrammarPoints
            .Where(g => g.LessonId == lessonId)
            .Select(g => g.Id)
            .ToList();
    }

    /// <summary>全部课时重算归属列表（加载后或全量导入后调用）。</summary>
    public void RebuildAllMembership()
    {
        foreach (var lesson in Lessons) RebuildLessonMembership(lesson.Id);
    }

    // ---------- 查询 ----------

    public IReadOnlyList<Lesson> LessonsSorted =>
        Lessons.OrderBy(l => l.SortOrder).ThenBy(l => l.Number).ToList();

    public Lesson? FindLesson(string lessonId) =>
        _lessonById.TryGetValue(lessonId, out var l) ? l : null;

    public IReadOnlyList<VocabularyEntry> VocabularyForLesson(string lessonId) =>
        Vocabulary.Where(v => v.LessonIds.Contains(lessonId))
                  .OrderBy(v => v.Surface, StringComparer.Ordinal)
                  .ToList();

    public IReadOnlyList<GrammarPoint> GrammarForLesson(string lessonId) =>
        GrammarPoints.Where(g => g.LessonId == lessonId).ToList();

    public GrammarPoint? FindGrammar(string grammarId) =>
        _grammarById.TryGetValue(grammarId, out var g) ? g : null;

    public IReadOnlySet<string> LessonIds => _lessonById.Keys.ToHashSet();
    public IReadOnlySet<string> GrammarIds => _grammarById.Keys.ToHashSet();

    /// <summary>FNVV 稳定哈希（用于词条 id 与题目内容哈希）。</summary>
    public static string StableHash(string value)
    {
        // FNV-1a 64 位， hex 表示。仅用于去重标识，不用于安全用途。
        ulong hash = 14695981039346656037UL;
        foreach (char c in value)
        {
            hash ^= c;
            hash *= 1099511628211UL;
        }
        return hash.ToString("x16");
    }
}