using System;
using System.Linq;

partial class Luma
{
    static void TestSpectrum()
    {
        if (ProcessNameFor("cloudmusic.exe") != "cloudmusic" || ProcessNameFor("QQMusic") != "QQMusic" ||
            ProcessNameFor("custom.exe") != "custom" || ProcessNameFor("") != null || ProcessNameFor(".exe") != null)
            throw new Exception("audio app mapping");
        using (var self = System.Diagnostics.Process.GetCurrentProcess())
        {
            string path = self.MainModule.FileName;
            string identity = SpectrumCapture.ProgramKey(path);
            if (identity != SpectrumCapture.ProgramKey(path.ToUpperInvariant()))
                throw new Exception("process case mismatch");
            using (var found = SpectrumCapture.Root(self.ProcessName, identity))
                if (found.Id != self.Id) throw new Exception("wrong process");
            try
            {
                using (SpectrumCapture.Root(self.ProcessName, SpectrumCapture.ProgramKey(path + ".other")))
                    throw new Exception("same-name program selected from another folder");
            }
            catch (System.IO.FileNotFoundException) { }
        }
        var fft = new Spectrum();
        var input = new float[8192];
        var values = new double[160];
        foreach (int rate in new[] { 44100, 48000, 96000 })
        foreach (int count in new[] { 12, 22, 96, 160 })
        {
            int previous = -1;
            foreach (int frequency in new[] { 110, 1000, 8000 })
            {
                for (int i = 0; i < input.Length / 2; i++)
                {
                    input[2*i] = (float)(.5 * Math.Sin(2 * Math.PI * i * frequency / rate));
                    input[2*i+1] = -input[2*i];
                }
                fft.Push(input, 4096, 2);
                fft.Analyze(rate, count, values);
                double loud = values.Take(count).Max();
                int index = Array.IndexOf(values, loud);
                if (loud < .4 || loud > .51 || index <= previous) throw new Exception("FFT channel or band");
                previous = index;
                for (int i = 0; i < input.Length; i++) input[i] /= 10;
                fft.Push(input, 4096, 2);
                fft.Analyze(rate, count, values);
                if (Math.Abs(values[index] * 10 - loud) > .0001 ||
                    Spectrum.Height(values[index], 1) >= Spectrum.Height(loud, 1) ||
                    Spectrum.Height(values[index], .5) >= Spectrum.Height(values[index], 1))
                    throw new Exception("spectrum gain");
                fft.Push(null, 4096, 1);
                fft.Analyze(rate, count, values);
                if (values.Take(count).Max() != 0) throw new Exception("spectrum silence");
            }
        }
    }
}
