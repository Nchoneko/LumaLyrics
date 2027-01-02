using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Globalization;
using System.Security.Cryptography;

partial class Luma
{
    bool autoVoice, analyzing;
    int? learned;
    int voiceToken, attempts, voiceFailures;
    double nextVoice, voiceCheck;
    string voiceStatus = "";
    Process worker;
    readonly List<double> sampledAt = new List<double>();
    readonly List<double[]> estimates = new List<double[]>();
    readonly Queue<double[]> history = new Queue<double[]>();
    static double Qpc()
    {
        return Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
    }

    static string Digest(Stream s)
    {
        using (var h = SHA256.Create())
            return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "");
    }

    static string PrepareWorker()
    {
        string folder = Path.Combine(dir, "Voice", VoiceFiles.Hashes[0].Substring(0, 12) + "-" + VoiceFiles.Hashes[2].Substring(0, 12));
        Directory.CreateDirectory(folder);
        for (int i = 0; i < VoiceFiles.Names.Length; i++)
        {
            string name = VoiceFiles.Names[i], path = Path.Combine(folder, name);
            if (File.Exists(path))
                using (var existing = File.OpenRead(path))
                    if (Digest(existing) == VoiceFiles.Hashes[i])
                        continue;
            string tmp = path + "." + Guid.NewGuid().ToString("N");
            try
            {
                using (var stream = typeof(Luma).Assembly.GetManifestResourceStream(name))
                using (var file = File.Create(tmp))
                {
                    stream.CopyTo(file);
                    file.Position = 0;
                    if (Digest(file) != VoiceFiles.Hashes[i])
                        throw new InvalidDataException();
                }

                if (File.Exists(path))
                    File.Replace(tmp, path, null);
                else
                    File.Move(tmp, path);
            }
            finally
            {
                if (File.Exists(tmp))
                    File.Delete(tmp);
            }
        }

        return Path.Combine(folder, "LumaVoice.exe");
    }

    string AutoFile()
    {
        string path = TrackPath(Path.GetFileName(Path.ChangeExtension(PathFor(key), ".voice1")));
        return path;
    }

    void CancelVoice()
    {
        voiceToken++;
        history.Clear();
        try
        {
            if (worker != null && !worker.HasExited)
                worker.Kill();
        }
        catch
        {
        }
    }

    void ResetVoice(bool clear)
    {
        CancelVoice();
        learned = null;
        voiceFailures = attempts = 0;
        estimates.Clear();
        sampledAt.Clear();
        nextVoice = Now() + 1400;
        if (!string.IsNullOrWhiteSpace(key))
        {
            try
            {
                int n;
                string file = AutoFile();
                if (clear)
                {
                    if (File.Exists(file))
                        File.Delete(file);
                }
                else if (File.Exists(file) && int.TryParse(File.ReadAllText(file), out n) && Math.Abs((long)n) <= 300)
                    learned = n;
            }
            catch
            {
                voiceStatus = "校准记录不可访问";
                return;
            }
        }

        voiceStatus = "等待稳定播放";
        InvalidateVisual();
    }

    string VoiceLabel()
    {
        if (!VoiceFiles.Enabled)
            return "标准版未包含模型";
        if (!autoVoice)
            return "关闭";
        if (voiceFailures >= 3)
            return "分析暂停，可重试";
        if (demo || string.IsNullOrWhiteSpace(key))
            return "等待歌曲";
        if (songDelay != 0)
            return "手动优先";
        if (learned.HasValue)
            return "已记忆  " + learned.Value + " ms";
        if (lines.Count == 0)
            return "等待歌词";
        if (!lines.Any(l => l.words.Count > 0))
            return "需要逐词歌词";
        if (mode != "网易云直读" && mode != "系统时间轴")
            return "等待可靠进度";
        if (speed != 1)
            return "等待正常速度播放";
        return voiceStatus;
    }

    void BindVoice()
    {
        var box = (CheckBox)panel.FindName("VoiceOn");
        box.IsChecked = VoiceFiles.Enabled && autoVoice;
        box.IsEnabled = VoiceFiles.Enabled;
        box.Click += (s, e) =>
        {
            autoVoice = box.IsChecked == true;
            ResetVoice(false);
            Save();
        };
        var reset = (Button)panel.FindName("Recheck");
        reset.Click += (s, e) =>
        {
            if (autoVoice && !demo && key != "" && songDelay == 0)
                ResetVoice(true);
        };
    }

    void ShowVoice()
    {
        ((TextBlock)panel.FindName("VoiceState")).Text = VoiceLabel();
        ((Button)panel.FindName("Recheck")).IsEnabled = VoiceFiles.Enabled && autoVoice && songDelay == 0 && !demo && key != "";
    }

    void TickVoice()
    {
        if (!VoiceFiles.Enabled || !autoVoice || demo || learned.HasValue || key == "" || songDelay != 0 || attempts >= 6 || voiceFailures >= 3)
            return;
        double now = Now();
        if (speed != 1 || held || !(mode == "网易云直读" || mode == "系统时间轴") || now - seekAt < 650)
        {
            if (analyzing && worker != null)
            {
                CancelVoice();
                voiceStatus = "已中止，等待播放稳定";
            }

            nextVoice = now + 1100;
            return;
        }

        CheckLoad(now);
        if (now < voiceCheck)
            return;
        voiceCheck = now + 40;
        history.Enqueue(new[] { Qpc(), Pos() });
        while (history.Count > 310)
            history.Dequeue();
        if (analyzing || attempts >= 6 || voiceFailures >= 3 || now < nextVoice || lines.Count == 0)
            return;
        nextVoice = now + 700;
        var pos = Pos();
        if (sampledAt.Any(old => Math.Abs(old - pos) < 5600))
        {
            voiceStatus = "等待新片段";
            return;
        }

        var starts = lines.SelectMany(l => l.words).Where(w => w.Item2 >= 75 && w.Item4 > 0 && w.Item1 > pos + 400 && w.Item1 < pos + 5800).Select(w => w.Item1).Distinct().OrderBy(v => v).ToArray();
        if (starts.Length < 6)
        {
            voiceStatus = "等待演唱段";
            return;
        }

        if (!ResourceReady())
        {
            nextVoice = now + 5000;
            return;
        }

        AnalyzeVoice(starts, voiceToken, generation, version);
    }

    static double[] Estimate(double[] flux, double[] starts, double origin)
    {
        var indices = starts.Select(t => t - origin).Where(t => t > 460 && t < 5540).ToArray();
        if (indices.Length < 5 || flux.Length != 255 || flux.Any(v => double.IsNaN(v) || double.IsInfinity(v)))
            return null;
        var curve = new double[61];
        for (int i = 0; i < curve.Length; i++)
        {
            foreach (double ms in indices)
            {
                double p = (ms + i * 10 - 300 - 3072 / 44.1) * 44.1 / 1024 - .5;
                int k = (int)Math.Floor(p);
                if (k >= 0 && k + 1 < flux.Length)
                    curve[i] += flux[k] + (p - k) * (flux[k + 1] - flux[k]);
            }
        }

        var f = new double[55];
        for (int i = 0; i < f.Length; i++)
            f[i] = (curve[i + 1] + 3 * curve[i + 2] + 4 * curve[i + 3] + 3 * curve[i + 4] + curve[i + 5]) / 12;
        double mean = f.Average(), sd = Math.Sqrt(f.Average(v => (v - mean) * (v - mean)));
        if (mean <= 0 || sd / mean < .045)
            return null;
        int peakIndex = Array.IndexOf(f, f.Max());
        double score = (f[peakIndex] - mean) / sd;
        if (score < 1.65 || peakIndex <= 1 || peakIndex >= 53)
            return null;
        return new[]
        {
            (27 - peakIndex) * 10.0,
            score,
            (double)indices.Length
        };
    }

    static int? Consensus(List<double[]> values)
    {
        foreach (var item in values.OrderByDescending(x => x[1]))
        {
            var group = values.Where(x => Math.Abs(x[0] - item[0]) <= 45).ToList();
            if (group.Count < 3 || group.Count * 2 <= values.Count || group.Sum(x => x[2]) < 19 || group.Average(x => x[1]) < 1.85)
                continue;
            double avg = group.Average(x => x[0]);
            return Math.Abs(avg) < 20 ? 0 : (int)Math.Round(avg / 10) * 10;
        }

        return null;
    }

    void SaveLearned(int value)
    {
        string file = AutoFile(), tmp = file + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(tmp, value.ToString());
            if (File.Exists(file))
                File.Replace(tmp, file, null);
            else
                File.Move(tmp, file);
            learned = value;
            generation++;
            InvalidateVisual();
        }
        finally
        {
            if (File.Exists(tmp))
                File.Delete(tmp);
        }
    }

    async void AnalyzeVoice(double[] starts, int token, int gen, int revision)
    {
        analyzing = true;
        voiceStatus = "采样中  " + (attempts + 1) + " / 6";
        Process p = null;
        System.Threading.Semaphore gate = null;
        bool acquired = false;
        try
        {
            gate = new System.Threading.Semaphore(1, 1, "Local" + (char)92 + "LumaVoiceSingleJob");
            if (!(acquired = gate.WaitOne(0)))
            {
                voiceStatus = "已有分析任务";
                return;
            }

            string exe = await Task.Run(() => PrepareWorker());
            if (token != voiceToken || gen != generation || version != revision || speed != 1 || !ResourceReady())
                return;
            p = new Process
            {
                StartInfo = new ProcessStartInfo(exe)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    WorkingDirectory = Path.GetDirectoryName(exe)
                }
            };
            p.Start();
            worker = p;
            var timeout = Task.Delay(30000);
            var read = p.StandardOutput.ReadLineAsync();
            if (await Task.WhenAny(read, timeout) != read)
                throw new TimeoutException();
            string first = await read;
            if (token != voiceToken || gen != generation || revision != version)
                return;
            if (first == null || !first.StartsWith("READY "))
                throw new IOException();
            double begin = double.Parse(first.Substring(6), CultureInfo.InvariantCulture);
            var samples = history.Where(h => h[0] >= begin && h[0] <= begin + 5980).ToArray();
            if (samples.Length < 40 || samples.Last()[0] - samples.First()[0] < 5050)
            {
                voiceFailures++;
                voiceStatus = "时钟不稳定，等待重试";
                return;
            }

            var map = samples.Select(h => h[1] - (h[0] - begin)).OrderBy(x => x).ToArray();
            double origin = map[map.Length / 2];
            if (map[map.Length * 9 / 10] - map[map.Length / 10] > 130)
            {
                voiceStatus = "进度波动，等待重试";
                voiceFailures++;
                return;
            }

            voiceStatus = "分离人声  " + (attempts + 1) + " / 6";
            var end = p.StandardOutput.ReadLineAsync();
            if (await Task.WhenAny(end, timeout) != end)
                throw new TimeoutException();
            string data = await end;
            if (token != voiceToken || gen != generation || revision != version || !autoVoice || speed != 1 || songDelay != 0)
                return;
            if (data == null || !data.StartsWith("FLUX "))
                throw new IOException();
            double[] flux = data.Substring(5).Split(' ').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            sampledAt.Add(origin);
            attempts++;
            var result = Estimate(flux, starts, origin);
            if (result != null)
                estimates.Add(result);
            var answer = Consensus(estimates);
            if (answer.HasValue)
                SaveLearned(answer.Value);
            voiceStatus = attempts >= 6 ? "结果不一致，未调整" : "已分析 " + attempts + " 段 · 等待下一段";
        }
        catch (Exception ex)
        {
            log.Fault("voice", ex);
            System.Diagnostics.Debug.WriteLine(ex.Message);
            if (token == voiceToken)
            {
                voiceFailures++;
                voiceStatus = voiceFailures >= 3 ? "设备不可用，请重试" : "采样失败，等待重试";
            }
        }
        finally
        {
            if (p != null)
            {
                try
                {
                    if (!p.HasExited && !p.WaitForExit(15))
                        p.Kill();
                }
                catch
                {
                }

                p.Dispose();
            }

            if (acquired)
                gate.Release();
            if (gate != null)
                gate.Dispose();
            worker = null;
            analyzing = false;
            nextVoice = Now() + 2400;
        }
    }
}
