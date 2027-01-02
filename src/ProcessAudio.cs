using System;
using System.Runtime.InteropServices;
using System.Threading;

[ComVisible(true), Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ILoopbackCompletion
{
    [PreserveSig] int ActivateCompleted(IntPtr operation);
}

[ComVisible(true), Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IAgileCompletion { }

[ComVisible(true), ClassInterface(ClassInterfaceType.None)]
public sealed class ProcessAudio : ILoopbackCompletion, IAgileCompletion
{
    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Operation
    {
        void GetActivateResult(out int hr, [MarshalAs(UnmanagedType.IUnknown)] out object client);
    }

    // x64 PROPVARIANT containing a VT_BLOB of AUDIOCLIENT_ACTIVATION_PARAMS.
    [StructLayout(LayoutKind.Sequential)]
    struct Blob
    {
        public long type, length;
        public IntPtr data;
    }

    [DllImport("Mmdevapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int ActivateAudioInterfaceAsync(string path, ref Guid iid, ref Blob parameters,
        ILoopbackCompletion callback, out Operation operation);

    volatile bool complete;
    int result;
    object activated;
    public int ActivateCompleted(IntPtr operation)
    {
        try
        {
            var op = (Operation)Marshal.GetObjectForIUnknown(operation);
            try { op.GetActivateResult(out result, out activated); }
            finally { Marshal.ReleaseComObject(op); }
        }
        catch (Exception ex) { result = ex.HResult; }
        complete = true;
        return 0;
    }

    internal static object Open(int pid, Guid iid)
    {
        var signal = new ProcessAudio();
        var blob = new Blob { type = 65, length = 12, data = Marshal.AllocCoTaskMem(12) };
        Operation operation = null;
        try
        {
            Marshal.Copy(new int[] { 1, pid, 0 }, 0, blob.data, 3);
            Marshal.ThrowExceptionForHR(ActivateAudioInterfaceAsync(@"VAD\Process_Loopback", ref iid, ref blob, signal, out operation));
            for (int i = 0; !signal.complete && i < 400; i++) Thread.Sleep(5);
            if (!signal.complete) throw new TimeoutException();
            Marshal.ThrowExceptionForHR(signal.result);
            return signal.activated;
        }
        finally
        {
            if (operation != null) Marshal.ReleaseComObject(operation);
            Marshal.FreeCoTaskMem(blob.data);
        }
    }
}
