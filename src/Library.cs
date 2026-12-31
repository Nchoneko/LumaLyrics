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
                int hits = original.Count(l => FindTranslation(candidate, l) != "");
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

    int MatchedRows()
    {
        return lines.Count(l => Translation(l) != "");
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

    async void EnsureTranslation()
    {
        if (!B("translate") || demo || offline || !online || B("noNetease") || key == "" || lines.Count == 0 || translationJob == version)
            return;
        int n = version;
        string path = PathFor(key);
        if (File.Exists(path + ".translation") || MatchedRows() > 0)
            return;
        translationJob = n;
        translationStatus = "";
        try
        {
            string song = title, singer = artist;
            if (B("clean"))
                song = Regex.Replace(song, @"\s*[\(（【\[].*?[\)）】\]]", "").Trim();
            if (File.Exists(path + ".query"))
            {
                var q = File.ReadAllLines(path + ".query");
                if (q.Length > 0 && q[0] != "")
                    song = q[0];
                if (q.Length > 1 && q[1] != "")
                    singer = q[1];
            }

            string raw = await Lookup(song, singer, trackLength);
            if (n != version || !B("translate") || !online || B("noNetease") || File.Exists(path + ".translation"))
                return;
            var pair = raw.Split(new[] { separator }, StringSplitOptions.None);
            if (pair.Length < 2)
            {
                translationStatus = raw == "" ? "未能获取译文，请检查网络或重试" : "该版本暂未提供同步译文，可手动导入";
                return;
            }

            var candidate = Line.Parse(pair[1]);
            if (!lines.Any(l => FindTranslation(candidate, l) != ""))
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
                File.WriteAllText(target, pair[1]);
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

    async Task<string> ReadLyrics(string path, double duration, bool refresh, int n)
    {
        string manual = path + ".manual", cacheDir = Path.Combine(dir, "Matched");
        string file = Path.Combine(cacheDir, Path.GetFileName(path));
        if (!refresh && File.Exists(manual))
            return File.ReadAllText(manual);
        if (!refresh && File.Exists(file))
            return File.ReadAllText(file);
        if (!refresh && File.Exists(path))
            return File.ReadAllText(path);
        if (!online || offline)
            return "";
        string song = title, singer = artist;
        if (B("clean"))
            song = Regex.Replace(song, @"\s*[\(（【\[].*?[\)）】\]]", "").Trim();
        if (File.Exists(path + ".query"))
        {
            var q = File.ReadAllLines(path + ".query");
            if (q.Length > 0 && q[0] != "")
                song = q[0];
            if (q.Length > 1 && q[1] != "")
                singer = q[1];
        }

        bool first = N("order", 0) != 1;
        string raw = N("order", 0) == 2 ? await CxLookup(song, singer) : "";
        if (n != version || !online)
            return "";
        if (raw == "")
            raw = first ? await Lookup(song, singer, duration) : await LrcLookup(song, singer, duration);
        if (n != version || !online)
            return "";
        if (string.IsNullOrWhiteSpace(raw))
            raw = first ? await LrcLookup(song, singer, duration) : await Lookup(song, singer, duration);
        if (n == version && string.IsNullOrWhiteSpace(raw) && N("order", 0) != 2)
            raw = await CxLookup(song, singer);
        if (n != version || string.IsNullOrWhiteSpace(raw))
            return "";
        var pair = raw.Split(new[] { separator }, StringSplitOptions.None);
        try
        {
            Directory.CreateDirectory(cacheDir);
            File.WriteAllText(file, pair[0]);
            if (pair.Length > 1 && !string.IsNullOrWhiteSpace(pair[1]))
                File.WriteAllText(file + ".tr", pair[1]);
            if (refresh && File.Exists(manual))
                File.Move(manual, manual + "." + DateTime.UtcNow.Ticks);
            foreach (var old in new DirectoryInfo(cacheDir).GetFiles("*.lrc").Where(x => Regex.IsMatch(x.Name, @"^[A-F0-9]{64}\.lrc$")).OrderByDescending(x => x.LastWriteTimeUtc).Skip(N("limit", 200)))
            {
                File.Delete(old.FullName);
                File.Delete(old.FullName + ".tr");
            }
        }
        catch
        {
        }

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
        var tr = path + ".translation";
        if (!File.Exists(tr) && translations.Count == 0)
            tr = Path.Combine(dir, "Matched", Path.GetFileName(path) + ".tr");
        if (File.Exists(tr))
            translations = Line.Parse(File.ReadAllText(tr));
        ResizeLyrics();
    }

    string Translation(Line line)
    {
        return FindTranslation(translations, line);
    }

    static string FindTranslation(List<Line> translations, Line line)
    {
        if (translations.Count == 0 || string.IsNullOrWhiteSpace(line.s))
            return "";
        int first = 0, last = translations.Count;
        while (first < last)
        {
            int mid = (first + last) / 2;
            if (translations[mid].t < line.t)
                first = mid + 1;
            else
                last = mid;
        }

        if (first == translations.Count || first > 0 && Math.Abs(translations[first - 1].t - line.t) < Math.Abs(translations[first].t - line.t))
            first--;
        var tr = translations[first];
        return Math.Abs(tr.t - line.t) <= 450 && tr.s.Trim() != line.s.Trim() ? tr.s.Trim() : "";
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
        File.WriteAllText(PathFor(id) + ".translation", raw);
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
            path + ".manual",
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
