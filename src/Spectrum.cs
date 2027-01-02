using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

// Two real channels packed into a complex FFT. Summing mirrored powers avoids
// cancellation for out-of-phase stereo. No allocation in the analysis loop.
sealed class Spectrum
{
    const int Size = 4096, Mask = Size - 1;
    readonly double[] left = new double[Size], right = new double[Size],
        re = new double[Size], im = new double[Size], window = new double[Size],
        cos = new double[Size/2], sin = new double[Size/2];
    readonly int[] reversed = new int[Size], edge = new int[161];
    int cursor, lastBands, lastRate;
    public static double Height(double amplitude, double gain)
    {
        if (!(amplitude > .0001)) return 0;
        return Math.Min(1, Math.Max(0, (72 + 20 * Math.Log10(amplitude)) / 72) * gain);
    }

    public Spectrum()
    {
        for (int i = 0; i < Size; i++)
        {
            reversed[i] = (reversed[i >> 1] >> 1) | ((i & 1) * (Size / 2));
            window[i] = .5 - .5 * Math.Cos(2 * Math.PI * i / Size);
            if (i >= Size / 2) continue;
            cos[i] = Math.Cos(-2 * Math.PI * i / Size);
            sin[i] = Math.Sin(-2 * Math.PI * i / Size);
        }
    }

    public double Push(float[] samples, int frames, int channels)
    {
        double peak = 0;
        for (int i = 0; i < frames; i++)
        {
            int p = i * channels;
            double l = samples == null ? 0 : samples[p];
            double r = samples == null || channels == 1 ? l : samples[p + 1];
            for (int c = 2; samples != null && c < channels; c++)
            {
                if ((c & 1) == 0) l += samples[p + c] * .5;
                else r += samples[p + c] * .5;
            }
            peak = Math.Max(peak, Math.Max(Math.Abs(l), Math.Abs(r)));
            left[cursor] = l;
            right[cursor] = r;
            cursor = (cursor + 1) & Mask;
        }
        return peak;
    }

    public void Analyze(int rate, int bands, double[] values)
    {
        if (lastBands != bands || lastRate != rate)
        {
            lastBands = bands;
            lastRate = rate;
            double end = Math.Min(18000, rate * .48);
            // Log-like spacing with at least one FFT bin in every band.
            edge[0] = Math.Max(1, (int)(35.0 * Size / rate));
            for (int i = 1; i <= bands; i++)
            {
                double f = 235 * Math.Pow((end + 200) / 235, (double)i / bands) - 200;
                edge[i] = Math.Max(edge[i-1] + 1, (int)Math.Round(f * Size / rate));
            }
        }
        for (int i = 0; i < Size; i++)
        {
            int p = (cursor + i) & Mask;
            re[reversed[i]] = left[p] * window[i];
            im[reversed[i]] = right[p] * window[i];
        }
        for (int half = 1; half < Size; half *= 2)
        {
            int step = Size / (2 * half);
            for (int p = 0; p < Size; p += half * 2)
                for (int j = 0; j < half; j++)
                {
                    int a = p + j, b = a + half, k = j * step;
                    double x = re[b] * cos[k] - im[b] * sin[k];
                    double y = re[b] * sin[k] + im[b] * cos[k];
                    re[b] = re[a] - x; im[b] = im[a] - y;
                    re[a] += x; im[a] += y;
                }
        }
        for (int i = 0; i < bands; i++)
        {
            double power = 0;
            for (int k = edge[i]; k < edge[i+1]; k++)
            {
                int m = Size - k;
                power = Math.Max(power, re[k]*re[k] + im[k]*im[k] + re[m]*re[m] + im[m]*im[m]);
            }
            values[i] = 2 * Math.Sqrt(power) / Size;
        }
    }
}

sealed class SpectrumCapture : IDisposable
{
    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Client
    {
        void Initialize(int mode, uint flags, long duration, long period, IntPtr format, IntPtr session);
        void GetBufferSize(out uint frames);
        void GetStreamLatency(out long latency);
        void GetCurrentPadding(out uint padding);
        void IsFormatSupported(int mode, IntPtr format, IntPtr closest);
        void GetMixFormat(out IntPtr format);
        void GetDevicePeriod(out long normal, out long min);
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle(IntPtr handle);
        void GetService(ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Reader
    {
        void GetBuffer(out IntPtr data, out int frames, out uint flags, IntPtr device, IntPtr clock);
        void ReleaseBuffer(int frames);
        void GetNextPacketSize(out int frames);
    }

    readonly double[] latest = new double[160];
    volatile int count, hz;
    volatile bool quit;
    int published;
    double peak = -1;
    bool consumed;
    public readonly string Target, PathKey;
    public static string ProgramKey(string path)
    {
        string full = System.IO.Path.GetFullPath(path).ToUpperInvariant();
        using (var sha = System.Security.Cryptography.SHA256.Create())
            return Convert.ToBase64String(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(full)));
    }
    public volatile string Status = "连接中";
    public SpectrumCapture(int bands, int speed, string target = "", string pathKey = "")
    {
        Target = target;
        PathKey = pathKey;
        count = bands;
        hz = speed;
        var worker = new Thread(Run) { IsBackground = true, Name = "Output spectrum" };
        worker.SetApartmentState(ApartmentState.MTA);
        worker.Start();
    }

    public double Read(double[] output, int bands, int speed)
    {
        count = bands;
        hz = speed;
        lock (latest)
        {
            if (published != bands) { Array.Clear(output, 0, output.Length); return -1; }
            Array.Copy(latest, output, bands);
            consumed = true;
            return peak;
        }
    }

    public void Dispose() { quit = true; }

    void Run()
    {
        while (!quit)
        {
            try { Capture(); }
            catch (Exception ex)
            {
                Status = ex is System.IO.FileNotFoundException ? "等待程序启动" :
                    (Target == "" ? "输出设备不可用" : "程序回环不可用") + " · " + ex.HResult.ToString("X8");
                lock (latest) { published = 0; peak = -1; }
                for (int i = 0; i < 40 && !quit; i++) Thread.Sleep(50);
            }
        }
    }

    static string DefaultId(OutputPeak.Devices list)
    {
        OutputPeak.Device endpoint;
        list.GetDefaultAudioEndpoint(0, 1, out endpoint);
        try { string id; endpoint.GetId(out id); return id; }
        finally { Marshal.ReleaseComObject(endpoint); }
    }

    // A player can launch several audio helpers. Capture its oldest live
    // process tree in this session and resolve it again after exit.
    internal static Process Root(string name, string pathKey)
    {
        Process best = null;
        DateTime first = DateTime.MaxValue;
        int session;
        using (var self = Process.GetCurrentProcess()) session = self.SessionId;
        foreach (Process p in Process.GetProcessesByName(name))
        {
            try
            {
                if (p.SessionId != session || p.StartTime >= first || p.HasExited) continue;
                if (pathKey.Length != 0 && ProgramKey(p.MainModule.FileName) != pathKey) continue;
                first = p.StartTime;
                if (best != null) best.Dispose();
                best = p;
            }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            finally { if (best != p) p.Dispose(); }
        }
        if (best == null) throw new System.IO.FileNotFoundException();
        return best;
    }

    void Capture()
    {
        Process process = null;
        var list = (OutputPeak.Devices)new OutputPeak.Enumerator();
        OutputPeak.Device endpoint = null;
        Client client = null;
        Reader reader = null;
        try
        {
            string current = null;
            Guid id = typeof(Client).GUID;
            object obj;
            IntPtr fmt;
            if (Target.Length == 0)
            {
                list.GetDefaultAudioEndpoint(0, 1, out endpoint);
                endpoint.GetId(out current);
                endpoint.Activate(ref id, 23, IntPtr.Zero, out obj);
                client = (Client)obj;
                client.GetMixFormat(out fmt);
            }
            else
            {
                process = Root(Target, PathKey);
                client = (Client)ProcessAudio.Open(process.Id, id);
                // The virtual process endpoint does not implement GetMixFormat.
                fmt = Marshal.AllocCoTaskMem(18);
                Marshal.WriteInt16(fmt, 0, 3); // IEEE float, stereo
                Marshal.WriteInt16(fmt, 2, 2);
                Marshal.WriteInt32(fmt, 4, 48000);
                Marshal.WriteInt32(fmt, 8, 48000 * 8);
                Marshal.WriteInt16(fmt, 12, 8);
                Marshal.WriteInt16(fmt, 14, 32);
                Marshal.WriteInt16(fmt, 16, 0);
            }
            int channels, rate;
            try
            {
                int tag = (ushort)Marshal.ReadInt16(fmt);
                channels = Marshal.ReadInt16(fmt, 2);
                rate = Marshal.ReadInt32(fmt, 4);
                if (tag == 65534 && Marshal.ReadInt16(fmt, 16) >= 22) tag = Marshal.ReadInt32(fmt, 24);
                if (tag != 3 || Marshal.ReadInt16(fmt, 14) != 32 || channels < 1 || channels > 32 ||
                    rate < 8000 || rate > 384000 || Marshal.ReadInt16(fmt, 12) != channels * 4)
                    throw new NotSupportedException();
                client.Initialize(0, 0x20000, 1500000, 0, fmt, IntPtr.Zero);
            }
            finally { Marshal.FreeCoTaskMem(fmt); }
            id = typeof(Reader).GUID;
            client.GetService(ref id, out obj);
            reader = (Reader)obj;
            var samples = new float[rate * channels / 5];
            var fft = new Spectrum();
            var result = new double[160];
            var clock = Stopwatch.StartNew();
            double check = 2000, last = -1000;
            double next = 0, maximum = 0;
            int scheduledRate = 0;
            double lastPeak = 0;
            bool silent = true, changed = false;
            double silenceMs = Math.Max(75, 4096000.0 / rate);
            if (quit) return;
            client.Start();
            using (var timer = new SpectrumTimer())
            while (!quit)
            {
                double wait = next - clock.Elapsed.TotalMilliseconds;
                timer.Wait(Math.Min(18, wait));
                double now = clock.Elapsed.TotalMilliseconds;
                if (quit) break;
                if (process != null && process.HasExited) { Status = "等待程序启动"; break; }
                if (process == null && now >= check)
                {
                    if (DefaultId(list) != current) break;
                    check = now + 2000;
                }
                int frames;
                reader.GetNextPacketSize(out frames);
                while (frames > 0 && !quit)
                {
                    IntPtr buffer;
                    uint flags;
                    reader.GetBuffer(out buffer, out frames, out flags, IntPtr.Zero, IntPtr.Zero);
                    bool empty = (flags & 2) != 0;
                    try
                    {
                        if (!empty) Marshal.Copy(buffer, samples, 0, checked(frames * channels));
                    }
                    finally { reader.ReleaseBuffer(frames); }
                    double value = fft.Push(empty ? null : samples, frames, channels);
                    if (value > 0) { last = now; silent = false; }
                    maximum = Math.Max(maximum, value);
                    lastPeak = maximum;
                    changed = true;
                    reader.GetNextPacketSize(out frames);
                }
                int refresh = hz;
                if (now + .15 < next && published == count && refresh == scheduledRate) continue;
                double period = 1000.0 / refresh;
                next = refresh != scheduledRate || Math.Abs(now - next) > period ? now + period : next + period;
                scheduledRate = refresh;
                int bands = count;
                if (!silent && now - last > silenceMs)
                {
                    fft.Push(null, 4096, 1);
                    Array.Clear(result, 0, result.Length);
                    silent = true;
                }
                if (silent)
                {
                    lastPeak = 0;
                    // Keep draining WASAPI, but do not wake 120 times/s for empty packets.
                    next = Math.Max(next, now + 16);
                }
                if (!silent && (changed || published != bands)) fft.Analyze(rate, bands, result);
                changed = false;
                lock (latest)
                {
                    Array.Copy(result, latest, bands);
                    published = bands;
                    peak = consumed ? lastPeak : Math.Max(peak, lastPeak);
                    consumed = false;
                }
                maximum = 0;
            }
            client.Stop();
        }
        finally
        {
            lock (latest) { published = 0; peak = -1; consumed = true; }
            if (process != null) process.Dispose();
            if (reader != null) Marshal.ReleaseComObject(reader);
            if (client != null) Marshal.ReleaseComObject(client);
            if (endpoint != null) Marshal.ReleaseComObject(endpoint);
            Marshal.ReleaseComObject(list);
        }
    }
}

// Per-thread high resolution waits, without changing the global timer period.
sealed class SpectrumTimer : IDisposable
{
    [DllImport("kernel32.dll")]
    static extern IntPtr CreateWaitableTimerExW(IntPtr attr, IntPtr name, uint flags, uint access);
    [DllImport("kernel32.dll")]
    static extern bool SetWaitableTimer(IntPtr timer, ref long due, int period, IntPtr callback, IntPtr arg, bool resume);
    [DllImport("kernel32.dll")]
    static extern uint WaitForSingleObject(IntPtr handle, uint timeout);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);
    readonly IntPtr timer = CreateWaitableTimerExW(IntPtr.Zero, IntPtr.Zero, 2, 0x100002);
    public void Wait(double ms)
    {
        if (ms <= 0) return;
        long due = -Math.Max(1, (long)(ms * 10000));
        if (timer != IntPtr.Zero && SetWaitableTimer(timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false))
            WaitForSingleObject(timer, 40);
        else Thread.Sleep(Math.Max(1, (int)ms));
    }
    public void Dispose() { if (timer != IntPtr.Zero) CloseHandle(timer); }
}
