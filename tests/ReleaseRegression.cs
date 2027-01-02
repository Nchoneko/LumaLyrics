using System;
using System.IO;
using System.Linq;

partial class Luma
{
    void ReleaseRegression()
    {
        using (var recorder = new LocalLog(Path.Combine(dir, "logtest")))
        {
            recorder.Switch(true);
            recorder.Record("MARK");
            recorder.Fault("test", new IOException("private-title"));
            string zip = Path.Combine(dir, "test.zip");
            recorder.Flush();
            File.WriteAllText(Path.Combine(recorder.Folder, "other.log"), "private-title");
            recorder.Export(zip);
            using (var file = File.OpenRead(zip))
            using (var archive = new System.IO.Compression.ZipArchive(file))
            using (var reader = new StreamReader(archive.Entries[0].Open()))
            {
                string data = reader.ReadToEnd();
                if (archive.Entries.Count != 1 || data.Contains("private-title") ||
                    !data.Contains("MARK") || !data.Contains("IOException")) throw new Exception("log privacy");
            }
            for (int i = 0; i < 70; i++)
            {
                recorder.Record(new string('x', 30000));
                recorder.Flush();
            }
            var saved = new DirectoryInfo(recorder.Folder).GetFiles("Luma-*.log");
            if (saved.Length != 3 || saved.Any(x => x.Length > 524288)) throw new Exception("log limits");
            recorder.Switch(false);
            recorder.Clear();
            recorder.Record("disabled");
            recorder.Flush();
            if (Directory.GetFiles(recorder.Folder).Length != 1 ||
                !File.Exists(Path.Combine(recorder.Folder, "other.log"))) throw new Exception("log clearing");
        }
        for (int align = 0; align <= 2; align++)
        {
            double y = RowAnchor(align, 500, 62) - 132;
            double expected = new[] { 250.0, 80.0, 420.0 }[align];
            if (y + TransitionShift(align, 500, 146, y, 1) != expected ||
                TransitionShift(align, 500, 146, y, 0) != 0)
                throw new Exception("bilingual scroll anchor");
        }
        var virtualArea = new System.Windows.Rect(-1920, -1080, 3840, 2160);
        if (!OnDesktop(virtualArea, -1500, 150, 950, 230) ||
            !OnDesktop(virtualArea, 120, -600, 950, 230) ||
            OnDesktop(virtualArea, 2400, 0, 950, 230) ||
            OnDesktop(virtualArea, -3000, 0, 950, 230))
            throw new Exception("negative display coordinates");
        if (ReadSetting("-123,25", 0) != -123.25 || ReadSetting("32.5", 0) != 32.5 ||
            ReadSetting("NaN", 9) != 9 || ReadSetting("Infinity", 9) != 9)
            throw new Exception("settings numbers");
        string stagedFile = Path.Combine(dir, "staged-test.bin");
        string finalFile = Path.Combine(dir, "final-test.bin");
        File.WriteAllText(stagedFile, "validated");
        File.WriteAllText(finalFile, "different");
        using (var stage = File.OpenRead(stagedFile))
        {
            try { StartVerified(finalFile, "test", stage); throw new Exception("mismatched update image"); }
            catch (InvalidDataException) { }
        }
        RestoreOptions("{}");
        if (!B("noDirect")) throw new Exception("missing direct option");
        RestoreOptions("{\"noDirect\":\"0\"}");
        if (B("noDirect")) throw new Exception("explicit direct option");
        RestoreOptions("{\"noDirect\":\"invalid\"}");
        if (!B("noDirect")) throw new Exception("invalid direct option");
        mode = Estimated;
        if (!NeedsDirect(true, true) || NeedsDirect(false, true) || NeedsDirect(true, false))
            throw new Exception("missing cloud timeline");
        opts["directChoice"] = "1";
        if (NeedsDirect(true, true)) throw new Exception("respect declined direct access");
        opts.Remove("directChoice");
        mode = "系统时间轴";
        if (NeedsDirect(true, true)) throw new Exception("valid timeline");
        mode = Estimated;
        Sync(0, 0, 1, true);
        at -= 42000;
        mode = "网易云直读";
        Sync(125000, 0, 1, true);
        if (Math.Abs(Pos() - 125000) > 100) throw new Exception("direct takeover");
        Sync(18000, 0, 1, false);
        if (Math.Abs(Pos() - 18000) > 100) throw new Exception("direct rewind");

        var sample = Line.Parse("[00:01.00]<00:01.00>A<00:02.00>B\n[00:03.00]C")[0];
        if (sample.words.Count != 2 || sample.words[1].Item1 != 2000 || sample.words[1].Item2 != 1000)
            throw new Exception("open last syllable");
        var original = Line.Parse("[00:01.00]A\n[00:01.65]B");
        var map = PairTranslations(original, Line.Parse("[00:01.31]X"));
        if (map.Count != 1 || map[original[0]] != "X") throw new Exception("duplicate translation");
        if (ArtistMatches("Artist", "Other") || !ArtistMatches("Artist", "Artist feat. Guest"))
            throw new Exception("artist match");

        mode = "系统时间轴";
        long stamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Sync(60000, stamp - 10, 1, true);
        at -= 8000;
        Sync(60000, stamp - 10, 1, false);
        if (Pos() < 67000) throw new Exception("unchanged timestamp");
        Sync(60000, stamp, 1, false);
        Sync(90000, stamp - 10, 1, false);
        if (Math.Abs(Pos() - 60000) > 250) throw new Exception("repeated position or stale timeline");
        Sync(0, 0, 0, true);
        mode = "网易云直读";
        Sync(5000, 0, 1, true);
        seekAt = Now() - 800;
        at -= 210;
        for (int sampleIndex = 1; sampleIndex <= 3; sampleIndex++)
        {
            at -= 50;
            Sync(5000 + sampleIndex * 50, 0, 1, false);
        }
        if (Math.Abs(Pos() - rawPos) > 80) throw new Exception("direct correction");
        Sync(16000, 0, 1, true);
        Sync(16210, 0, 1, false);
        if (Math.Abs(Pos() - 16210) > 80) throw new Exception("seek settling");
        if (!IsOlder("0.0.7.0") || IsOlder(ReleaseVersion + ".0") || IsOlder("9.0.0.0"))
            throw new Exception("instance versions");
        Sync(0, 0, 0, true);
        mode = WaitingPlayer;

        string path = PathFor("regression");
        const string manual = "[00:01.00]Manual";
        StoreText(path + ".manual", manual);
        if (CommitLyrics(path, "not timed", true) != "" ||
            CachedLyrics(new[] { path + ".manual" }).Single().s != "Manual")
            throw new Exception("manual after invalid refresh");
        string folder = Path.Combine(dir, "Matched");
        Directory.CreateDirectory(folder);
        opts["limit"] = "20";
        for (int i = 0; i < 20; i++)
            StoreText(Path.Combine(folder, Path.GetFileName(PathFor("test" + i))), manual);
        StoreText(TranslationFile(path), "[00:01.00]Old");
        StoreText(path + ".translation", "[00:01.00]User");
        CommitLyrics(path, "[00:01.00]New", true);
        if (File.Exists(TranslationFile(path)) || !File.Exists(path + ".translation"))
            throw new Exception("stale automatic translation or lost manual translation");
        if (Directory.GetFiles(folder, "*.lrc").Length != 20) throw new Exception("cache pruning");

        NotifyRunning();
        var initialNotice = runningNotice;
        NotifyRunning();
        if (initialNotice == null || !initialNotice.IsVisible || runningNotice != initialNotice)
            throw new Exception("duplicate notice");
        initialNotice.Close();
        if (!Notes().Contains("## " + ReleaseVersion + "\n")) throw new Exception("missing notes");
        Welcome(true);
        if (notesWindow == null || !notesWindow.IsVisible) throw new Exception("welcome");
        notesWindow.Close();
        welcomed = false;
        Welcome(true);
        if (notesWindow != null) throw new Exception("repeat welcome");
        welcomed = false;
    }
}
