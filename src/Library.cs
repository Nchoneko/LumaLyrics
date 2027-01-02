using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Text.RegularExpressions;

partial class Luma
{
    const string separator = "\n[LumaTranslation]\n";
    List<Line> translations = new List<Line>();
    const string LyricEndpoint = "https://music.163.com/api/song/lyric/v1?lv=-1&kv=-1&tv=-1&yv=-1&ytv=-1&yrv=-1&id=";
    string translationStatus = "";
    int translationJob = -1;
    static string FieldText(dynamic result, string field)
    {
        try
        {
            return result.ContainsKey(field) && result[field] != null ? (string)result[field]["lyric"] ?? "" : "";
        }
        catch
        {
            return "";
        }
    }

    static string WithTranslation(string raw, dynamic result)
    {
        var original = Line.Parse(raw);
        string best = "";
        int score = 0;
        foreach (string field in new[]
        {
            "ytlrc",
            "tlyric"
        }

        )
        {
            string tr = FieldText(result, field);
            if (string.IsNullOrWhiteSpace(tr))
                continue;
            try
            {
                var candidate = Line.Parse(tr);
                int hits = PairTranslations(original, candidate).Count;
                if (hits > score)
                {
                    score = hits;
                    best = tr;
                }
            }
            catch
            {
            }
        }

        return score == 0 ? raw : raw + separator + best;
    }

    string TranslationFile(string path)
    {
        return Path.Combine(dir, "Matched", Path.GetFileName(path) + ".tr");
    }

    bool ShowTitleRow
    {
        get
        {
            return !demo && titleRow && lines.Count > 0 && !(lines[0].t > 0 && Translation(lines[0]) != "");
        }
    }

    List<Line> mappedLyrics, mappedTranslations;
    Dictionary<Line, string> pairsByLine;
    int mappedCount, mappedTrCount;
    Dictionary<Line, string> TranslationMap()
    {
        if (mappedLyrics != lines || mappedTranslations != translations ||
            mappedCount != lines.Count || mappedTrCount != translations.Count)
        {
            mappedLyrics = lines;
            mappedTranslations = translations;
            mappedCount = lines.Count;
            mappedTrCount = translations.Count;
            pairsByLine = PairTranslations(lines, translations);
        }
        return pairsByLine;
    }

    int MatchedRows()
    {
        return TranslationMap().Count;
    }

    string TranslationStatus()
    {
        if (translationJob == version)
            return "正在获取同步译文…";
        if (translationStatus != "")
            return translationStatus;
        if (translations.Count > 0)
        {
            int count = MatchedRows();
            return count > 0 ? "已匹配 " + count + " 行译文" : "译文时间戳与原文未对齐，请导入对应版本";
        }

        if (demo || key == "")
            return "播放歌曲后自动匹配译文";
        if (!online || B("noNetease"))
            return "自动获取译文需开启联网匹配和网易云来源，也可导入译文";
        return "未找到同步译文，可导入带时间戳的译文";
    }

    async void EnsureTranslation(bool force = false)
    {
        if (!B("translate") || demo || offline || !online || B("noNetease") || key == "" || lines.Count == 0 || translationJob == version)
            return;
        int n = version;
        string path = PathFor(key);
        if (File.Exists(Sidecar(path, ".translation")) || (!force && MatchedRows() > 0))
            return;
        translationJob = n;
        translationStatus = "";
        try
        {
            string song = title, singer = artist;
            if (B("clean"))
                song = Regex.Replace(song, @"\s*[\(（【\[].*?[\)）】\]]", "").Trim();
            if (File.Exists(Sidecar(path, ".query")))
            {
                var q = File.ReadAllLines(Sidecar(path, ".query"));
                if (q.Length > 0 && q[0] != "")
                    song = q[0];
                if (q.Length > 1 && q[1] != "")
                    singer = q[1];
            }

            string raw = await Lookup(song, singer, trackLength);
            if (n != version || !B("translate") || !online || B("noNetease") || File.Exists(Sidecar(path, ".translation")))
                return;
            var pair = raw.Split(new[] { separator }, StringSplitOptions.None);
            if (pair.Length < 2)
            {
                translationStatus = raw == "" ? "未能获取译文，请检查网络或重试" : "该版本暂未提供同步译文，可手动导入";
                return;
            }

            var candidate = Line.Parse(pair[1]);
            if (PairTranslations(lines, candidate).Count == 0)
            {
                translationStatus = "译文时间轴与原文不匹配";
                return;
            }

            translations = candidate;
            ResizeLyrics();
            InvalidateVisual();
            try
            {
                var target = TranslationFile(path);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                StoreText(target, pair[1]);
            }
            catch
            {
                translationStatus = "本次已显示，写入译文缓存失败";
            }
        }
        catch
        {
            if (n == version)
                translationStatus = "获取译文失败，请重试";
        }
        finally
        {
            if (n == translationJob)
                translationJob = -1;
        }
    }

    async Task<string> CxLookup(string song, string singer)
    {
        if (!B("cx") || offline || !online)
            return "";
        try
        {
            var data = await Json("https://api.lrc.cx/api/v1/lyrics/advance?title=" + Uri.EscapeDataString(song) + "&artist=" + Uri.EscapeDataString(singer));
            foreach (dynamic item in data)
            {
                if (Clean(item["title"]) != Clean(song) || singer != "" && !Clean(item["artist"]).Contains(Clean(singer)))
                    continue;
                string raw = item["lyrics"];
                if (Line.Parse(raw).Count > 0)
                    return raw;
            }
        }
        catch
        {
        }

        return "";
    }

    static List<Line> CachedLyrics(string[] paths)
    {
        foreach (string path in paths)
        {
            if (!File.Exists(path)) continue;
            try
            {
                var parsed = Line.Parse(File.ReadAllText(path));
                if (parsed.Any(x => !string.IsNullOrWhiteSpace(x.s))) return parsed;
            }
            catch (FormatException) { }
            catch (OverflowException) { }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return null;
    }

    async Task<List<Line>> ReadLyrics(string path, double duration, bool refresh, int n)
    {
        string manual = Sidecar(path, ".manual"), cacheDir = Path.Combine(dir, "Matched");
        string file = Path.Combine(cacheDir, Path.GetFileName(path));
        if (!refresh)
        {
            var cached = await Task.Run(() => CachedLyrics(new[] { manual, file, path }));
            if (n != version) return new List<Line>();
            if (cached != null) return cached;
        }
        if (!online || offline)
            return new List<Line>();
        string song = title, singer = artist;
        if (B("clean"))
            song = Regex.Replace(song, @"\s*[\(（【\[].*?[\)）】\]]", "").Trim();
        if (File.Exists(Sidecar(path, ".query")))
        {
            var q = File.ReadAllLines(Sidecar(path, ".query"));
            if (q.Length > 0 && q[0] != "")
                song = q[0];
            if (q.Length > 1 && q[1] != "")
                singer = q[1];
        }

        bool first = N("order", 0) != 1;
        string raw = N("order", 0) == 2 ? await CxLookup(song, singer) : "";
        if (n != version || !online)
            return new List<Line>();
        if (raw == "")
            raw = first ? await Lookup(song, singer, duration) : await LrcLookup(song, singer, duration);
        if (n != version || !online)
            return new List<Line>();
        if (string.IsNullOrWhiteSpace(raw))
            raw = first ? await LrcLookup(song, singer, duration) : await Lookup(song, singer, duration);
        if (n == version && string.IsNullOrWhiteSpace(raw) && N("order", 0) != 2)
            raw = await CxLookup(song, singer);
        if (n != version || !online || string.IsNullOrWhiteSpace(raw))
            return new List<Line>();
        return Line.Parse(CommitLyrics(path, raw, refresh));
    }

    static bool Usable(string raw)
    {
        return !string.IsNullOrWhiteSpace(raw) && Line.Parse(raw).Any(x => !string.IsNullOrWhiteSpace(x.s));
    }

    static void StoreText(string path, string text)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, text);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    static readonly Regex cacheName = new Regex(@"^(?:[A-F0-9]{64}|[A-F0-9]{2}(?:-[A-F0-9]{2}){31})\.lrc$", RegexOptions.IgnoreCase);
    static void TrimCache(string folder, int limit, string current)
    {
        var files = new DirectoryInfo(folder).GetFiles("*.lrc")
            .Where(x => cacheName.IsMatch(x.Name) && !x.FullName.Equals(current, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(x => x.LastWriteTimeUtc).Skip(limit - 1);
        foreach (var old in files)
        {
            File.Delete(old.FullName);
            File.Delete(old.FullName + ".tr");
        }
    }

    string CommitLyrics(string path, string raw, bool refresh)
    {
        var pair = raw.Split(new[] { separator }, StringSplitOptions.None);
        if (!Usable(pair[0])) return "";
        string folder = Path.Combine(dir, "Matched");
        string file = Path.Combine(folder, Path.GetFileName(path));
        string manual = Sidecar(path, ".manual");
        string backup = file + "." + Guid.NewGuid().ToString("N") + ".old";
        bool originalSaved = false, trSaved = false, written = false;
        try
        {
            Directory.CreateDirectory(folder);
            if (File.Exists(file + ".tr"))
            {
                File.Move(file + ".tr", backup + ".tr");
                trSaved = true;
            }
            if (File.Exists(file))
            {
                File.Copy(file, backup);
                originalSaved = true;
            }
            StoreText(file, pair[0]);
            written = true;
            if (pair.Length > 1 && Usable(pair[1])) StoreText(file + ".tr", pair[1]);
            // Do not deactivate a manual import until the complete replacement is readable.
            if (refresh && File.Exists(manual))
                File.Move(manual, manual + "." + DateTime.UtcNow.Ticks);
        }
        catch
        {
            if (written)
            {
                if (originalSaved) File.Replace(backup, file, null);
                else File.Delete(file);
                File.Delete(file + ".tr");
            }
            if (trSaved) File.Move(backup + ".tr", file + ".tr");
            if (originalSaved && !written) File.Delete(backup);
            return refresh ? "" : pair[0];
        }
        try
        {
            if (trSaved) File.Delete(backup + ".tr");
            if (originalSaved) File.Delete(backup);
            TrimCache(folder, N("limit", 200), file);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return pair[0];
    }

    void SplitBilingual()
    {
        var pairs = lines.GroupBy(l => l.t).Where(g => g.Count() == 2).Select(g => g.ToArray()).Where(a => a[0].s.Trim().Length > 0 && a[1].s.Trim().Length > 0 && a[0].s != a[1].s && a[1].words.Count == 0).ToList();
        if (pairs.Count == 0)
            return;
        var extra = new HashSet<Line>(pairs.Select(a => a[1]));
        lines = lines.Where(l => !extra.Contains(l)).ToList();
        translations = pairs.Select(a => a[1]).ToList();
    }

    void ReadTranslations(string path)
    {
        var tr = Sidecar(path, ".translation");
        if (!File.Exists(tr) && translations.Count == 0)
            tr = Path.Combine(dir, "Matched", Path.GetFileName(path) + ".tr");
        if (File.Exists(tr))
            translations = Line.Parse(File.ReadAllText(tr));
        ResizeLyrics();
    }

    string Translation(Line line)
    {
        string text;
        return TranslationMap().TryGetValue(line, out text) ? text : "";
    }

    // Both inputs are sorted. Consume each translation at most once, in time order.
    static Dictionary<Line, string> PairTranslations(List<Line> original, List<Line> translated)
    {
        var result = new Dictionary<Line, string>();
        int i = 0, j = 0;
        while (i < original.Count && j < translated.Count)
        {
            Line a = original[i], b = translated[j];
            if (string.IsNullOrWhiteSpace(a.s) || a.t < b.t - 450) { i++; continue; }
            if (string.IsNullOrWhiteSpace(b.s) || b.t < a.t - 450) { j++; continue; }
            double gap = Math.Abs(a.t - b.t);
            if (i + 1 < original.Count && !string.IsNullOrWhiteSpace(original[i + 1].s) &&
                Math.Abs(original[i + 1].t - b.t) < gap &&
                (j + 1 == translated.Count || translated[j + 1].t > original[i + 1].t + 450))
            { i++; continue; }
            if (j + 1 < translated.Count && !string.IsNullOrWhiteSpace(translated[j + 1].s) &&
                Math.Abs(translated[j + 1].t - a.t) < gap &&
                (i + 1 == original.Count || original[i + 1].t > translated[j + 1].t + 450))
            { j++; continue; }
            if (a.s.Trim() != b.s.Trim()) result[a] = b.s.Trim();
            i++;
            j++;
        }
        return result;
    }

    void ImportTranslation()
    {
        string id = key;
        if (id == "" || demo)
        {
            System.Windows.MessageBox.Show("请先播放歌曲。");
            return;
        }

        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "带时间的译文|*.lrc;*.txt;*.yrc"
        };
        if (dlg.ShowDialog() != true || key != id)
            return;
        var raw = File.ReadAllText(dlg.FileName);
        var list = Line.Parse(raw);
        if (list.Count == 0)
            throw new Exception("译文需包含时间戳。");
        StoreText(Sidecar(PathFor(id), ".translation"), raw);
        translations = list;
        translationStatus = "";
        Put("translate", "1");
    }

    void ExportLyrics()
    {
        if (lines.Count == 0 || demo || key == "")
            throw new Exception("请先加载歌曲歌词。");
        string id = key, path = PathFor(id);
        string file = new[]
        {
            Sidecar(path, ".manual"),
            Path.Combine(dir, "Matched", Path.GetFileName(path)),
            path
        }.FirstOrDefault(File.Exists);
        if (file == null)
            throw new Exception("未找到可导出的本地文件。");
        string raw = File.ReadAllText(file);
        string name = N("filename", 0) == 0 ? artist + " - " + title : N("filename", 0) == 1 ? title + " - " + artist : title;
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            FileName = string.Concat(name.Split(Path.GetInvalidFileNameChars())),
            Filter = Regex.IsMatch(raw, @"\[\d+,\d+\]") ? "YRC|*.yrc" : "LRC|*.lrc"
        };
        if (dlg.ShowDialog() == true)
            File.WriteAllText(dlg.FileName, raw);
    }
}
