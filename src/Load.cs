using System;
using System.Runtime.InteropServices;

partial class Luma
{
    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStats
    {
        public uint size, percent;
        public ulong total, available, totalFile, availableFile, totalVirtual, availableVirtual, extended;
    }

    [DllImport("kernel32")]
    static extern bool GlobalMemoryStatusEx(ref MemoryStats m);
    [DllImport("kernel32")]
    static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    ulong lastIdle, lastCpu;
    double sampleCpuAt;
    bool overloaded;
    bool ResourceReady()
    {
        var m = new MemoryStats
        {
            size = (uint)Marshal.SizeOf(typeof(MemoryStats))
        };
        if (GlobalMemoryStatusEx(ref m) && (m.available < 2400UL * 1024 * 1024 || m.availableFile < 1800UL * 1024 * 1024))
        {
            voiceStatus = "可用内存不足，稍后重试";
            return false;
        }

        if (overloaded)
        {
            voiceStatus = "系统繁忙，稍后重试";
            return false;
        }

        return true;
    }

    void CheckLoad(double now)
    {
        if (now < sampleCpuAt)
            return;
        sampleCpuAt = now + 1500;
        ulong idle, kernel, user;
        if (GetSystemTimes(out idle, out kernel, out user))
        {
            var cpu = kernel + user;
            if (lastCpu > 0 && cpu > lastCpu)
                overloaded = (idle - lastIdle) * 1.0 / (cpu - lastCpu) < .22;
            lastIdle = idle;
            lastCpu = cpu;
        }
    }

    // Draw only while the visible content changes. Retain the final frame after each sweep.
    Line paintedLine;
    double lastPaint = -1000, previousT = -1;
    double dueAt;
    static readonly int[] rates =
    {
        0,
        30,
        60,
        90,
        120
    };
    bool FrameDue(double now)
    {
        int cap = rates[Math.Max(0, Math.Min(rates.Length - 1, N("fps", 0)))];
        if (cap == 0)
            return true;
        double period = 1000.0 / cap;
        if (dueAt > now + period * 2 || now > dueAt + period)
            dueAt = now;
        if (now + 1.6 < dueAt)
            return false;
        dueAt += period;
        return true;
    }

    void Frame()
    {
        double now = Now();
        if (!FrameDue(now))
            return;
        if (HideBoard || pausedHidden)
            return;
        if (dirty != hint + color + font + size + bg + back + adjust + version + lines.Count)
        {
            InvalidateVisual();
            return;
        }

        if (lines.Count == 0 || (!demo && speed == 0))
            return;
        if (demo)
        {
            InvalidateVisual();
            return;
        }

        double t = Pos() + Effective;
        if (t < previousT || (lineEnd > previousT && t >= lineEnd) || paintedLine != null && (t - paintedLine.t < transition + 40 || previousT - paintedLine.t < transition))
        {
            InvalidateVisual();
            return;
        }

        if (paintedLine == null || string.IsNullOrWhiteSpace(paintedLine.s) || ShowTitleRow && paintedLine == lines[0])
            return;
        if ((UniformSweep || scrollLine == paintedLine) && paintedLine.words.Count == 0 && t < lineEnd + 35)
        {
            InvalidateVisual();
            return;
        }

        if (t < lineEnd && scrollLine == paintedLine && N("fit", 0) == 0)
        {
            InvalidateVisual();
            return;
        }

        if (B("plain"))
            return;
        foreach (var w in paintedLine.words)
        {
            if (w.Item1 > t)
                break;
            if (w.Item1 + w.Item2 >= previousT)
            {
                InvalidateVisual();
                return;
            }
        }
    }
}
