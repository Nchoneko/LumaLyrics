using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

partial class Luma
{
    // Only fixed event names, counters and app frames enter this log. Never log exception messages.
    sealed class LocalLog : IDisposable
    {
        readonly object disk = new object(), buffer = new object();
        readonly StringBuilder pending = new StringBuilder();
        readonly Timer writer;
        public readonly string Folder;
        public volatile bool Enabled, Failed;
        const int Limit = 512 * 1024;
        public LocalLog(string root)
        {
            Folder = Path.Combine(root, "Diagnostics");
            writer = new Timer(_ => Flush(), null, Timeout.Infinite, Timeout.Infinite);
        }
        string FileAt(int i) { return Path.Combine(Folder, "Luma-" + i + ".log"); }
        public void Switch(bool on)
        {
            Enabled = on;
            writer.Change(on ? 2000 : Timeout.Infinite, on ? 2000 : Timeout.Infinite);
            if (!on) Flush();
        }
        public void Record(string data)
        {
            if (!Enabled) return;
            lock (buffer)
            {
                if (!Enabled || pending.Length >= 32768) return;
                pending.Append(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture))
                    .Append(' ').AppendLine(data);
            }
        }
        public void Fault(string area, Exception ex)
        {
            if (!Enabled || ex == null) return;
            try
            {
                string frames = "";
                var trace = new StackTrace(ex, false);
                for (int i = 0, n = 0; i < trace.FrameCount && n < 6; i++)
                {
                    var method = trace.GetFrame(i).GetMethod();
                    if (method == null || method.Module.Assembly != typeof(Luma).Assembly) continue;
                    frames += " " + method.Name + "+" + trace.GetFrame(i).GetILOffset();
                    n++;
                }
                Record("error " + area + " " + ex.GetType().Name + " code=" + ex.HResult.ToString("X8") + frames);
            }
            catch { Record("error " + area); }
        }
        public void Flush()
        {
            lock (disk)
            {
                string batch;
                lock (buffer)
                {
                    if (pending.Length == 0) return;
                    batch = pending.ToString();
                    pending.Clear();
                }
                try
                {
                    Directory.CreateDirectory(Folder);
                    var current = new FileInfo(FileAt(0));
                    if (current.Exists && current.Length + Encoding.UTF8.GetByteCount(batch) > Limit)
                    {
                        File.Delete(FileAt(2));
                        if (File.Exists(FileAt(1))) File.Move(FileAt(1), FileAt(2));
                        File.Move(FileAt(0), FileAt(1));
                    }
                    File.AppendAllText(FileAt(0), batch, Encoding.UTF8);
                    Failed = false;
                }
                catch (Exception) { Failed = true; }
            }
        }
        public void Clear()
        {
            lock (disk)
            {
                lock (buffer) pending.Clear();
                for (int i = 0; i < 3; i++) File.Delete(FileAt(i));
                Failed = false;
            }
        }
        public void Export(string path)
        {
            lock (disk)
            {
                Flush();
                if (Failed || (!File.Exists(FileAt(0)) && !File.Exists(FileAt(1)) && !File.Exists(FileAt(2))))
                    throw new IOException("暂无可导出的日志，或日志目录不可写。");
                using (var output = File.Create(path))
                using (var zip = new ZipArchive(output, ZipArchiveMode.Create))
                    for (int i = 0; i < 3; i++)
                    {
                        string file = FileAt(i);
                        if (!File.Exists(file)) continue;
                        var info = new FileInfo(file);
                        if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length > Limit)
                            throw new IOException("日志文件异常，导出已停止。");
                        using (var input = File.OpenRead(file))
                        using (var stream = zip.CreateEntry(info.Name).Open()) input.CopyTo(stream);
                    }
            }
        }
        public void Dispose() { Enabled = false; writer.Dispose(); Flush(); }
    }

    readonly LocalLog log = new LocalLog(dir);
    TextBlock logState;
    double statsAt, peakGap, lastPollFault = -10000;
    int callbacks, paints, longGaps;
    string lastSummary;
    string Stats()
    {
        return "cap=" + rates[Math.Max(0, Math.Min(rates.Length - 1, N("fps", 0)))] +
            " software=" + B("cpuBoard") + " game=" + gaming + " rows=" + rows +
            " blur=" + N("blur", B("rotate") ? 7 : 0) + " clock=" + mode +
            " rate=" + speed.ToString("0.##", CultureInfo.InvariantCulture) +
            " lines=" + lines.Count + " translations=" + translations.Count + " offsetMs=" + Effective;
    }
    void ConfigureLog()
    {
        bool active = !B("noLog") && !instanceTest && !selfTesting;
        log.Switch(active);
        statsAt = Now();
        callbacks = paints = longGaps = 0;
        peakGap = 0;
        lastSummary = "";
        if (active)
            log.Record("start version=" + ReleaseVersion + " windows=" + Environment.OSVersion.Version +
                " tier=" + (System.Windows.Media.RenderCapability.Tier >> 16) + " " + Stats());
    }
    void FatalLog(object sender, UnhandledExceptionEventArgs e)
    {
        log.Fault("fatal", e.ExceptionObject as Exception);
        log.Flush();
    }
    void LogFrame(double now)
    {
        if (!log.Enabled) return;
        double gap = now - lastComposition;
        if (lastComposition > 0 && gap > 0)
        {
            peakGap = Math.Max(peakGap, gap);
            if (gap >= 50) longGaps++;
        }
        callbacks++;
    }
    void LogTick()
    {
        if (!log.Enabled) return;
        double now = Now(), elapsed = now - statsAt;
        if (elapsed < 10000) return;
        if (speed > 0 || demo || paints > 1)
        {
            int hz = (int)Math.Round(callbacks * 1000 / elapsed);
            lastSummary = "合成回调 " + hz + " 次/秒   ·   最长间隔 " + Math.Round(peakGap) + " ms   ·   ≥50 ms " + longGaps + " 次";
            log.Record("render spanMs=" + Math.Round(elapsed) + " callbacks=" + callbacks +
                " paints=" + paints + " maxGapMs=" + Math.Round(peakGap) + " gaps50=" + longGaps + " " + Stats());
        }
        callbacks = paints = longGaps = 0;
        peakGap = 0;
        statsAt = now;
    }
    void MarkIssue()
    {
        if (!log.Enabled) return;
        log.Record("MARK " + Stats());
        lastSummary = "已标记问题时间 " + DateTime.Now.ToString("HH:mm:ss");
    }
    void LogCard()
    {
        Card(6, "诊断日志", "仅保存在本机，最多 3 份，每份 512 KB。记录时间、渲染统计、同步与错误，不收集歌曲信息、歌词或音频。");
        Flags("!noLog 启用本地日志");
        logState = StatusLine();
        group.Children.Add(logState);
        var row = Row();
        Btn(row, "标记问题", () => {
            if (log.Enabled) MarkIssue();
            else MessageBox.Show(panel, "请先启用本地日志。");
        });
        Btn(row, "打开目录", () => {
            log.Flush();
            Directory.CreateDirectory(log.Folder);
            Process.Start(new ProcessStartInfo(log.Folder) { UseShellExecute = true });
        });
        Btn(row, "导出 ZIP", () => {
            var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "ZIP 压缩包|*.zip",
                FileName = "LumaLyrics-" + ReleaseVersion + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip" };
            if (dialog.ShowDialog(panel) != true) return;
            if (log.Enabled) log.Record("export " + Stats());
            log.Export(dialog.FileName);
            MessageBox.Show(panel, "日志已导出到本机。分享前请先检查内容。");
        });
        Btn(row, "清空日志", () => {
            if (MessageBox.Show(panel, "删除本机的诊断日志？已导出的文件会保留。", "浮光歌词",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            log.Clear();
            lastSummary = "日志已清空";
        });
        Note("播放时每 10 秒汇总。合成回调频率不代表实际屏幕帧率。遇到卡顿可在此标记，再导出日志。");
    }
}
