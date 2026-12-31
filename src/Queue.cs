using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

partial class Luma
{
    static string queueText;
    static DateTime queueDate;
    static readonly object gate = new object ();
    static string QueueId(string song, string singer)
    {
        double ignored;
        return QueueId(song, singer, out ignored);
    }

    static string QueueId(string song, string singer, out double length)
    {
        length = 0;
        if (string.IsNullOrEmpty(singer))
            return null;
        lock (gate)
        {
            string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Netease\CloudMusic\webdata\file\playingList");
            var info = new FileInfo(file);
            if (!info.Exists || info.Length > 64000000)
                return null;
            if (queueText == null || queueDate != info.LastWriteTimeUtc)
            {
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs))
                    queueText = sr.ReadToEnd();
                queueDate = info.LastWriteTimeUtc;
            }

            string token = "\"name\":" + new JavaScriptSerializer().Serialize(song);
            int i = 0;
            string found = null;
            while ((i = queueText.IndexOf(token, i, StringComparison.Ordinal)) >= 0)
            {
                int start = queueText.LastIndexOf("\"track\":{", i, Math.Min(i + 1, 1500), StringComparison.Ordinal);
                i += token.Length;
                if (start < 0)
                    continue;
                string head = queueText.Substring(start, i - start);
                if (head.IndexOf("\"name\":", StringComparison.Ordinal) != head.Length - token.Length)
                    continue;
                var id = Regex.Match(head, "\\\"id\\\":\\\"?([0-9]+)");
                if (!id.Success)
                    continue;
                int art = queueText.IndexOf("\"artists\":[", i, Math.Min(1200, queueText.Length - i), StringComparison.Ordinal);
                if (art < 0)
                    continue;
                string part = queueText.Substring(art, Math.Min(1600, queueText.Length - art)).Split(new[] { "\"privilege\":", "\"album\":" }, StringSplitOptions.None)[0];
                bool ok = false;
                foreach (Match m in Regex.Matches(part, "\\\"name\\\":\\\"([^\\\"]+)\\\""))
                    if (Clean(singer).Contains(Clean(m.Groups[1].Value)))
                        ok = true;
                if (!ok)
                    continue;
                if (found != null && found != id.Groups[1].Value)
                    return null;
                found = id.Groups[1].Value;
                int end = queueText.IndexOf("\"track\":{", i, StringComparison.Ordinal);
                int count = Math.Min(8192, (end < 0 ? queueText.Length : end) - start);
                var duration = Regex.Match(queueText.Substring(start, count), "\"duration\"\\s*:\\s*(\\d+)");
                double.TryParse(duration.Groups[1].Value, out length);
            }

            return found;
        }
    }

    double localLength;
    async void ReadDuration(string id, string song, string singer)
    {
        try
        {
            var result = await Task.Run(() =>
            {
                double duration;
                return QueueId(song, singer, out duration) == null ? 0 : duration;
            });
            if (id == key && result > 0 && result < 86400000)
                localLength = result;
        }
        catch
        {
        }
    }

    async Task<string> FromQueue(string song, string singer)
    {
        try
        {
            string id = await Task.Run(() => QueueId(song, singer));
            if (!online || B("noNetease") || id == null)
                return "";
            dynamic result = await Json(LyricEndpoint + id);
            foreach (string field in new[]
            {
                "yrc",
                "lrc"
            }

            )
                if (result.ContainsKey(field) && result[field] != null)
                {
                    string raw = result[field]["lyric"];
                    if (!string.IsNullOrEmpty(raw) && Line.Parse(raw).Count > 0)
                        return WithTranslation(raw, result);
                }
        }
        catch
        {
        }

        return "";
    }
}
