using System;
using System.IO;
using System.Windows.Controls;

partial class Luma
{
    int songDelay;
    bool unsaved;
    string SongFile(string id)
    {
        return Path.ChangeExtension(PathFor(id), ".offset");
    }

    double Effective
    {
        get
        {
            return adjust + (demo || key == "" ? 0 : (songDelay != 0 ? songDelay : (autoVoice ? learned.GetValueOrDefault() : 0)));
        }
    }

    void SelectTrack(string id)
    {
        DropTiles();
        translationStatus = "";
        artAttempts = 0;
        nextArt = 0;
        art = null;
        localLength = trackLength = 0;
        canSeek = canNext = canPrev = canToggle = false;
        Array.Clear(levels, 0, levels.Length);
        translations.Clear();
        key = id;
        songDelay = 0;
        unsaved = false;
        if (!string.IsNullOrWhiteSpace(key))
        {
            try
            {
                string path = SongFile(id);
                int v;
                if (File.Exists(path) && int.TryParse(File.ReadAllText(path), out v) && Math.Abs((long)v) <= 5000)
                    songDelay = v;
            }
            catch
            {
                unsaved = true;
            }
        }

        ResetVoice(false);
        generation++;
        InvalidateVisual();
    }

    void SetSongDelay(int ms)
    {
        if (demo || string.IsNullOrWhiteSpace(key))
            return;
        songDelay = Math.Max(-5000, Math.Min(5000, ms));
        try
        {
            string path = SongFile(key), temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temp, songDelay.ToString());
            if (File.Exists(path))
                File.Replace(temp, path, null);
            else
                File.Move(temp, path);
            unsaved = false;
        }
        catch
        {
            unsaved = true;
        }

        ResetVoice(false);
        generation++;
        InvalidateVisual();
    }

    Action BindCalibration()
    {
        var single = (Slider)panel.FindName("SongDelay");
        var global = (Slider)panel.FindName("Delay");
        var reset = (Button)panel.FindName("SongReset");
        var caption = (TextBlock)panel.FindName("SongValue");
        var total = (TextBlock)panel.FindName("Total");
        var small = (Button)panel.FindName("Minus");
        var big = (Button)panel.FindName("Plus");
        bool updating = false;
        string shown = null;
        Action sync = () =>
        {
            bool valid = !demo && !string.IsNullOrWhiteSpace(key);
            if (shown != key && single.IsMouseCaptureWithin)
                System.Windows.Input.Mouse.Capture(null);
            shown = key;
            updating = true;
            single.IsEnabled = small.IsEnabled = big.IsEnabled = reset.IsEnabled = valid;
            single.Value = valid ? songDelay : 0;
            global.Value = adjust;
            caption.Text = valid ? songDelay + " ms" : "—";
            total.Text = !valid ? "播放歌曲后可单独校准" : (unsaved ? "未能保存 · " : "") + "当前生效 " + Effective + " ms";
            updating = false;
        };
        single.ValueChanged += (s, e) =>
        {
            if (!updating && key == shown)
            {
                SetSongDelay((int)e.NewValue);
                sync();
            }
        };
        reset.Click += (s, e) =>
        {
            if (key == shown)
            {
                SetSongDelay(0);
                sync();
            }
        };
        small.Click += (s, e) =>
        {
            if (key == shown)
            {
                SetSongDelay(songDelay - 25);
                sync();
            }
        };
        big.Click += (s, e) =>
        {
            if (key == shown)
            {
                SetSongDelay(songDelay + 25);
                sync();
            }
        };
        return sync;
    }
}
