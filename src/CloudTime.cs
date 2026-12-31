using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Collections.Generic;

// Schedule signature from AF-Media-Bar NetEase.cs (MIT, see licenses/AF-Media-Bar.txt).
sealed class CloudTime : IDisposable
{
    [DllImport("kernel32.dll")]
    static extern IntPtr OpenProcess(int access, bool inherit, int id);
    [DllImport("kernel32.dll")]
    static extern bool ReadProcessMemory(IntPtr h, IntPtr address, out double seconds, IntPtr length, out IntPtr read);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr h);
    readonly List<Tuple<IntPtr, IntPtr>> clocks = new List<Tuple<IntPtr, IntPtr>>();
    static int Schedule(string path)
    {
        byte[] b = File.ReadAllBytes(path);
        int pe = BitConverter.ToInt32(b, 60), sections = BitConverter.ToUInt16(b, pe + 6), first = pe + 24 + BitConverter.ToUInt16(b, pe + 20), result = 0;
        for (int n = 0; n < sections; n++)
        {
            int h = first + n * 40;
            if ((b[h + 39] & 32) == 0)
                continue;
            int start = BitConverter.ToInt32(b, h + 20), end = start + BitConverter.ToInt32(b, h + 16), rva = BitConverter.ToInt32(b, h + 12);
            for (int i = start; i + 16 <= end; i++)
            {
                if (b[i] != 102 || b[i + 1] != 15 || b[i + 2] != 46 || b[i + 3] != 13 || b[i + 8] != 122 || b[i + 10] != 117 || b[i + 12] != 102 || b[i + 13] != 15 || b[i + 14] != 46 || b[i + 15] != 21)
                    continue;
                if (result != 0)
                    return 0;
                result = rva + i - start + 8 + BitConverter.ToInt32(b, i + 4);
            }
        }

        return result;
    }

    public CloudTime()
    {
        var offsets = new Dictionary<string, int>();
        foreach (var p in Process.GetProcessesByName("cloudmusic"))
            using (p)
                try
                {
                    foreach (ProcessModule mod in p.Modules)
                    {
                        if (!string.Equals(mod.ModuleName, "cloudmusic.dll", StringComparison.OrdinalIgnoreCase))
                            continue;
                        int offset;
                        if (!offsets.TryGetValue(mod.FileName, out offset))
                            offsets[mod.FileName] = offset = Schedule(mod.FileName);
                        if (offset <= 0 || offset > mod.ModuleMemorySize - 8)
                            continue;
                        IntPtr handle = OpenProcess(16, false, p.Id);
                        if (handle != IntPtr.Zero)
                            clocks.Add(Tuple.Create(handle, IntPtr.Add(mod.BaseAddress, offset)));
                    }
                }
                catch
                {
                }
    }

    public double Get()
    {
        double value = -1;
        foreach (var c in clocks)
        {
            double seconds;
            IntPtr count;
            if (ReadProcessMemory(c.Item1, c.Item2, out seconds, (IntPtr)8, out count) && count == (IntPtr)8 && seconds > 0 && seconds < 86400)
            {
                if (value >= 0)
                    return -1;
                value = seconds * 1000;
            }
        }

        return value;
    }

    public void Dispose()
    {
        foreach (var c in clocks)
            CloseHandle(c.Item1);
        clocks.Clear();
    }
}
