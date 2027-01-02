using System;
using System.Runtime.InteropServices;

// Read only the default playback endpoint's peak level. No PCM stream or microphone.
sealed class OutputPeak : IDisposable
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    internal class Enumerator
    {
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface Devices
    {
        void EnumAudioEndpoints(int f, int m, out IntPtr collection);
        void GetDefaultAudioEndpoint(int flow, int role, out Device endpoint);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface Device
    {
        void Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
        void OpenPropertyStore(int mode, out IntPtr store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Meter
    {
        void GetPeakValue(out float peak);
    }

    Meter meter;
    double reconnect = -1;
    public float Level(double now)
    {
        try
        {
            if (meter == null || now >= reconnect)
            {
                if (now < reconnect)
                    return -1;
                Dispose();
                reconnect = now + 15000;
                Devices list = (Devices)new Enumerator();
                Device endpoint = null;
                try
                {
                    list.GetDefaultAudioEndpoint(0, 1, out endpoint);
                    Guid id = typeof(Meter).GUID;
                    object instance;
                    endpoint.Activate(ref id, 23, IntPtr.Zero, out instance);
                    meter = (Meter)instance;
                }
                finally
                {
                    if (endpoint != null)
                        Marshal.ReleaseComObject(endpoint);
                    Marshal.ReleaseComObject(list);
                }
            }

            float level;
            meter.GetPeakValue(out level);
            return level;
        }
        catch
        {
            Dispose();
            reconnect = now + 3500;
            return -1;
        }
    }

    public void Dispose()
    {
        if (meter != null)
        {
            Marshal.ReleaseComObject(meter);
            meter = null;
        }
    }
}
