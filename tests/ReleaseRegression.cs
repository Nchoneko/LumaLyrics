using System;
using System.IO;
using System.Linq;

partial class Luma
{
    void ReleaseRegression()
    {
        RestoreOptions("{}");
        if (!B("noDirect")) throw new Exception("missing direct option");
        RestoreOptions("{\"noDirect\":\"0\"}");
        if (B("noDirect")) throw new Exception("explicit direct option");
        RestoreOptions("{\"noDirect\":\"invalid\"}");
        if (!B("noDirect")) throw new Exception("invalid direct option");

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
