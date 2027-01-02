using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using Windows.Media.Control;

partial class Luma
{
    static void DoubleClickThumb(Slider bar)
    {
        bar.ApplyTemplate();
        var track = (System.Windows.Controls.Primitives.Track)bar.Template.FindName("PART_Track", bar);
        foreach (int clicks in new[] { 1, 2 })
        {
            var mouse = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
                Environment.TickCount, System.Windows.Input.MouseButton.Left);
            typeof(System.Windows.Input.MouseButtonEventArgs).GetProperty("ClickCount").SetValue(mouse, clicks, null);
            mouse.RoutedEvent = System.Windows.Input.Mouse.PreviewMouseDownEvent;
            track.Thumb.RaiseEvent(mouse);
        }
    }

    static void CheckSwitcher(Window window, bool overlay)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        int style = GetWindowLong(hwnd, -20);
        if (hwnd == IntPtr.Zero || window.ShowInTaskbar == overlay ||
            ((style & 0x80) != 0) != overlay ||
            (overlay && ((style & 0x40000) != 0 || window.ShowActivated)) ||
            (!overlay && window.Owner != null))
            throw new Exception("Unexpected Alt+Tab style " + window.Title + " " + style.ToString("X"));
    }

    static void SelfTest()
    {
        try
        {
            dir = Path.Combine(Environment.CurrentDirectory, "test-work");
            Directory.CreateDirectory(dir);
            TestSpectrum();
            var release = new Release { tag_name = "v0.0.10" };
            if (!release.NewerThan("0.0.9") || release.NewerThan("0.0.10") || release.NewerThan("1.0.0"))
                throw new Exception("update ordering");
            var asset = new Asset { name = "Luma-0.0.10.exe", size = 3,
                digest = "sha256:ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad" };
            release.assets = new[] { asset };
            VerifyUpdate(release.Standard(), new byte[] { 97, 98, 99 });
            try { VerifyUpdate(asset, new byte[] { 97, 98, 100 }); throw new Exception("tampered update"); }
            catch (InvalidDataException) { }
            release.tag_name = "v0.0.11-beta";
            try { release.NewerThan("0.0.10"); throw new Exception("unstable tag"); }
            catch (InvalidDataException) { }
            string stem = string.Join("-", Enumerable.Repeat("AB", 32));
            string[] tails = { ".lrc", ".lrc.manual", ".lrc.translation", ".lrc.query", ".offset", ".voice1" };
            foreach (string tail in tails) File.WriteAllText(Path.Combine(dir, stem + tail), tail);
            File.WriteAllText(Path.Combine(dir, stem + ".personal"), "keep");
            var a = new Luma();
            foreach (string tail in tails)
                if (File.Exists(Path.Combine(dir, stem + tail)) || File.ReadAllText(Path.Combine(dir, "Tracks", stem + tail)) != tail)
                    throw new Exception("track migration " + tail);
            File.WriteAllText(Path.Combine(dir, stem + ".offset"), "old");
            OrganizeTracks();
            if (File.ReadAllText(TrackPath(stem + ".offset")) != ".offset" ||
                File.ReadAllText(Directory.GetFiles(tracksRoot, stem + ".offset.*.previous").Single()) != "old" ||
                File.ReadAllText(Path.Combine(dir, stem + ".personal")) != "keep")
                throw new Exception("track conflict");
            if (a.online || !a.B("noDirect")) throw new Exception("privacy defaults");
            a.ReleaseRegression();
            a.opts["bands"] = "9999";
            a.opts["waveSource"] = "1";
            if (a.SpectrumTarget() != null) throw new Exception("unresolved player must stay silent");
            a.opts["waveSource"] = "4";
            if (a.SpectrumTarget() != null) throw new Exception("unselected EXE must stay silent");
            a.opts.Remove("waveSource");
            a.samplePeak = a.levels[0] = a.maxima[1] = 1;
            a.ClearSpectrum();
            if (a.samplePeak >= 0 || a.levels[0] != 0 || a.maxima[1] != 0) throw new Exception("stale spectrum");
            a.opts["waveSpeed"] = "240";
            if (a.N("waveSpeed", 24) != 120) throw new Exception("spectrum refresh limit");
            a.opts["waveSpeed"] = "0";
            if (a.N("bands", 96) > 160 || a.N("waveSpeed", 24) < 1) throw new Exception("invalid options");
            a.opts.Clear();
            a.opts["noDirect"] = "1";
            a.locked = true;
            a.Preview();
            a.Left = -20000;
            a.Show();
            CheckSwitcher(a, true);
            a.UpdateLayout();
            a.Measure(new Size(a.Width, a.Height));
            a.Arrange(new Rect(0, 0, a.Width, a.Height));
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)a.Width, 184, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(a);
            var pixels = new byte[(int)a.Width * 184 * 4];
            bmp.CopyPixels(pixels, (int)a.Width * 4, 0);
            if (!pixels.Any(x => x != 0) || pixels[3] != 0 || a.lines.Count != 5 || a.lines[0].words.Count != 5)
                throw new Exception("render " + pixels.Max() + " " + pixels[3] + " " + a.lines.Count + " " + a.lines[0].words.Count);
            if (Line.Parse("[00:01.25]<00:01.25>A<00:01.75>B<00:02.00>")[0].words[0].Item2 != 500)
                throw new Exception("lrc");
            a.OverlayTest();
            var saved = a.lines;
            a.title = "第一次";
            a.artist = "示例";
            foreach (string v in new[]
            {
                "第一次",
                "曲名：第一次",
                "第一次 - 示例",
                "示例 - 第一次",
                "真正的第一句"
            }

            )
            {
                a.lines = Line.Parse("[00:00.00]" + v);
                a.DetectTitle();
                if (a.Caption != "曲名：第一次" || a.titleRow == (v == "真正的第一句"))
                    throw new Exception("title detection");
            }

            a.lines = saved;
            a.title = a.artist = "";
            a.titleRow = false;
            a.Lock(false);
            if ((GetWindowLong(new WindowInteropHelper(a).Handle, -20) & 32) != 0)
                throw new Exception("unlock");
            CheckSwitcher(a, true);
            a.Settings();
            CheckSwitcher(a.panel, false);
            a.panel.Close();
            a.Sync(1000, 0, 1, true);
            a.Sync(5000, 0, 0, false);
            if (a.Pos() != 5000)
                throw new Exception("pause");
            a.Sync(200, 0, 1, false);
            if (a.Pos() > 300)
                throw new Exception("seek");
            a.mode = "网易云直读";
            a.audioAssist = true;
            a.Sync(20000, 0, 1, true);
            a.lastSample = a.Now() - 310;
            a.quietSince = 0;
            a.watch.Start();
            if (a.Now() < 200)
                System.Threading.Thread.Sleep(210);
            a.Sync(20000, 0, 1, false);
            if (!a.held || a.speed != 0)
                throw new Exception("audio hold");
            a.Sync(46000, 0, 1, false);
            if (a.held || Math.Abs(a.Pos() - 46000) > 80)
                throw new Exception("audio recovery");
            a.lastSample = a.Now() - 320;
            a.quietSince = -1;
            a.Sync(46000, 0, 1, false);
            if (a.held)
                throw new Exception("false hold");
            a.Sync(4500, 0, 1, false);
            if (Math.Abs(a.Pos() - 4500) > 80)
                throw new Exception("backward");
            dir = Path.Combine(Environment.CurrentDirectory, "test-work", "offsets");
            Directory.CreateDirectory(dir);
            OrganizeTracks();
            a.demo = false;
            a.adjust = 50;
            a.SelectTrack("Artist A\nSong");
            a.SetSongDelay(-125);
            a.SelectTrack("Artist B\nSong");
            a.SetSongDelay(250);
            a.SelectTrack("Artist A\nSong");
            if (a.Effective != -75 || a.unsaved)
                throw new Exception("offset restore");
            a.SetSongDelay(0);
            a.SelectTrack("Artist B\nSong");
            if (a.Effective != 300)
                throw new Exception("offset isolation");
            a.SelectTrack("Artist A\nSong");
            if (a.Effective != 50)
                throw new Exception("offset reset");
            a.Settings();
            var slider = (System.Windows.Controls.Slider)a.panel.FindName("SongDelay");
            slider.Value = 175;
            if (a.Effective != 225 || a.unsaved)
                throw new Exception("slider");
            a.panel.Close();
            a.SelectTrack("Artist B\nSong");
            a.SelectTrack("Artist A\nSong");
            a.Settings();
            if (((System.Windows.Controls.Slider)a.panel.FindName("SongDelay")).Value != 175)
                throw new Exception("reopen");
            a.panel.Close();
            a.SetSongDelay(0);
            a.autoVoice = true;
            a.ResetVoice(true);
            a.SaveLearned(-70);
            a.SelectTrack("Artist B\nSong");
            a.SelectTrack("Artist A\nSong");
            if (a.Effective != -20)
                throw new Exception("auto rememory");
            a.SetSongDelay(100);
            if (a.Effective != 150)
                throw new Exception("manual priority");
            a.SetSongDelay(0);
            a.autoVoice = false;
            if (a.Effective != 50)
                throw new Exception("disable");
            a.ResetVoice(true);
            var checks = new List<double[]>
            {
                new double[]
                {
                    -110,
                    2,
                    9
                },
                new double[]
                {
                    130,
                    2,
                    10
                },
                new double[]
                {
                    -90,
                    2.6,
                    9
                }
            };
            if (Consensus(checks).HasValue)
                throw new Exception("reject inconsistent");
            checks.Add(new double[] { -100, 2.1, 9 });
            if (Consensus(checks) != -100)
                throw new Exception("consensus");
            double[] onset =
            {
                670,
                1090,
                1910,
                2430,
                3030,
                3830,
                4710,
                5240
            };
            foreach (double lag in new[]
            {
                -120.0,
                80.0
            }

            )
            {
                double[] profile = new double[255];
                for (int j = 0; j < profile.Length; j++)
                {
                    double ms = (3072 + (j + .5) * 1024) / 44.1;
                    profile[j] = 1 + onset.Sum(word => Math.Exp(-Math.Pow((ms - word - lag) / 22, 2)));
                }

                var estimated = Estimate(profile, onset, 0);
                if (estimated == null || Math.Abs(estimated[0] + lag) > 15)
                    throw new Exception("lag estimate");
            }

            if (Estimate(new double[255], onset, 0) != null)
                throw new Exception("silent signal");
            if (Environment.GetCommandLineArgs().Contains("--test-smtc"))
            {
                var op = GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask();
                if (!op.Wait(4000))
                    throw new Exception("timeout");
                a.TestPlayers(op.Result);
            }
            else
                a.TestPlayers(null);
            File.WriteAllText("check.txt", "OK translation source, bilingual, pivot mirror, plain, word wrap, translation, pause visibility, controls, game, player selection, settings, unlock, transparent render, YRC, enhanced LRC, pause, seek, audio hold, recovery, non-silent stall, backward seek, offsets, slider, reopen, voice persistence, manual priority, consensus, +/- lag, silence, categories, hover, lock, multirow, title");
            a.TestTray();
            a.tray.Dispose();
        }
        catch (Exception e)
        {
            Environment.ExitCode = 1;
            File.WriteAllText("check.txt", e.ToString());
        }

        return;
    }

    void TestTray()
    {
        // Block the lyric dispatcher until the menu has opened, painted and closed.
        var timings = new List<long>();
        for (int i = 0; i < 6; i++)
        {
            bool hidden = (i & 1) != 0;
            opts["off"] = hidden ? "1" : "0";
            locked = !hidden;
            tray.Sync();
            var done = new System.Threading.Tasks.TaskCompletionSource<bool>();
            var timer = System.Diagnostics.Stopwatch.StartNew();
            tray.Post(menu =>
            {
                try
                {
                    menu.Show(new System.Drawing.Point(5, 5));
                    menu.Refresh();
                    timings.Add(timer.ElapsedMilliseconds);
                    bool correct = menu.Visible && menu.Items.Count == 5 &&
                        menu.Items[1].Text == (hidden ? "显示桌面歌词" : "隐藏桌面歌词") &&
                        menu.Items[2].Text == (hidden ? "锁定桌面歌词" : "解锁桌面歌词");
                    menu.Close();
                    done.SetResult(correct);
                }
                catch (Exception ex) { done.SetException(ex); }
            });
            if (!done.Task.Wait(3000) || !done.Task.Result) throw new Exception("tray responsiveness");
        }
        File.WriteAllText("tray-ms.txt", string.Join(",", timings));
    }

    void TestPlayers(GlobalSystemMediaTransportControlsSessionManager actual)
    {
        var apps = new[]
        {
            "browser.exe",
            "cloudmusic.exe",
            "Tencent.QQMusic_abc!App"
        };
        if (ChooseSession("qq", apps[0], apps, x => x) != apps[2] || ChooseSession("netease", apps[2], apps, x => x) != apps[1] || ChooseSession("qq", apps[0], apps.Take(2), x => x) != null || ChooseSession("", apps[1], apps, x => x) != apps[1] || ChooseSession("app:browser.exe", null, apps, x => x) != apps[0])
            throw new Exception("player filter");
        manager = actual;
        busy = true;
        demo = false;
        playerChoice = "";
        Settings();
        ((ListBox)panel.FindName("Navigation")).SelectedIndex = 4;
        AdvanceUI(400);
        var list = (ListBox)panel.FindName("Players");
        source = "cloudmusic.exe";
        key = "test";
        speed = 1;
        list.SelectedIndex = 2;
        if (playerChoice != "qq" || speed != 0 || key != "" || source != "" || lines.Count > 0)
            throw new Exception("switch reset");
        if (actual != null)
        {
            var result = new List<string>();
            foreach (var id in new[]
            {
                "netease",
                "qq"
            }

            )
            {
                playerChoice = id;
                var item = SelectedSession();
                if (item != null && PlayerId(item.SourceAppUserModelId) != id)
                    throw new Exception("wrong player");
                result.Add(id + " " + (item == null ? "waiting" : "matched"));
            }

            System.IO.File.WriteAllLines("test-work/players.txt", result);
        }

        list.SelectedIndex = 1;
        AdvanceUI(200);
        Snapshot((FrameworkElement)panel.Content, "test-work/players.png");
        panel.Close();
    }

    void Snapshot(FrameworkElement target, string file)
    {
        target.UpdateLayout();
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)target.ActualWidth, (int)target.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(target);
        var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using (var output = System.IO.File.Create(file))
            png.Save(output);
    }

    static void AdvanceUI(int ms)
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(ms)
        };
        timer.Tick += (s, e) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    void OverlayTest()
    {
        foreach (int rate in new[]
        {
            1,
            2,
            3,
            4
        }

        )
        {
            opts["fps"] = rate.ToString();
            dueAt = 0;
            int ticks = 0;
            for (int j = 0; j < 1600; j++)
                if (FrameDue(j * 6.25))
                    ticks++;
            if (Math.Abs(ticks - 10 * rates[rate]) > 1)
                throw new Exception("cap " + ticks);
        }

        opts.Remove("fps");
        opts["blur"] = "30";
        var layers = new System.Windows.Media.DrawingVisual();
        using (var dc = layers.RenderOpen())
            ComposeRows(dc, examples, 1, 5100, 0, 900, 240, 3, false);
        int firstPixels = softPixels;
        using (var dc = layers.RenderOpen())
            ComposeRows(dc, examples, 1, 5200, 0, 900, 240, 3, false);
        if (firstPixels <= 0 || firstPixels != softPixels || softRows.Count == 0)
            throw new Exception("static row cache");
        opts.Remove("blur");
        DropTiles();
        if (softRows.Count != 0 || softPixels != 0) throw new Exception("row cache invalidation");
        Put("cpuBoard", "1");
        Put("cpuBoard", "0");
        dueAt = 0;
        Lock(true);
        entered = -1;
        var q = new Point(50, 45);
        UpdateHover(q, 10);
        UpdateHover(q, 1009);
        if (strip != null && strip.IsVisible)
            throw new Exception("early hover");
        UpdateHover(q, 1010);
        Snapshot(stripShell, "test-work/unlock.png");
        if (strip == null || !strip.IsVisible || !strip.Topmost || !Topmost || Shade(1010) != 0)
            throw new Exception("locked hover");
        if (stripGroup.Children.Cast<UIElement>().Count(x => x.IsVisible) != 1 ||
            !toggle.IsVisible || strip.ActualWidth > 60) throw new Exception("unlock only");
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (locked || Shade(shadeUntil - 5000) <= 0 || Shade(shadeUntil) != 0)
            throw new Exception("unlock timer");
        UpdateHover(q, 2000);
        UpdateHover(q, 2200);
        Snapshot(stripShell, "test-work/hover.png");
        CheckSwitcher(this, true);
        CheckSwitcher(strip, true);
        if (!stripPlay.IsVisible || !plusHalf.IsVisible || !minusHalf.IsVisible || strip.ActualWidth < 220)
            throw new Exception("hover commands " + strip.ActualWidth + " " + stripPlay.IsVisible + " " + plusHalf.IsVisible);
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!locked || Shade(2200) != 0)
            throw new Exception("lock timer");
        Reopen();
        if (panel == null || runningNotice != null) throw new Exception("second launch");
        var openedPanel = panel;
        Reopen();
        if (panel != openedPanel || runningNotice == null) throw new Exception("third launch");
        runningNotice.Close();
        panel.UpdateLayout();
        if (panel.Topmost)
            throw new Exception("settings topmost");
        var nav = (ListBox)panel.FindName("Navigation");
        for (int k = 0; k < sections.Length; k++)
        {
            nav.SelectedIndex = k;
            panel.UpdateLayout();
            for (int j = 0; j < sections.Length; j++)
                if (((StackPanel)panel.FindName("Page" + j)).IsVisible != (j == k))
                    throw new Exception("navigation");
        }

        System.IO.Directory.CreateDirectory("test-work");
        AdvanceUI(360);
        nav.SelectedIndex = 1;
        AdvanceUI(70);
        Snapshot((FrameworkElement)panel.Content, "test-work/mid.png");
        AdvanceUI(400);
        Snapshot((FrameworkElement)panel.Content, "test-work/style.png");
        var tabs = (ListBox)panel.FindName("StyleTabs");
        if (tabs.Items.Count != 8 || nav.Items.Count != 7) throw new Exception("settings groups");
        var shots = new[] { "style", "translation", "colors", "layout", "rates", "song", "media", "wave" };
        for (int k = 1; k < tabs.Items.Count; k++)
        {
            tabs.SelectedIndex = k;
            AdvanceUI(370);
            for (int j = 0; j < tabs.Items.Count; j++)
            {
                var tab = (StackPanel)panel.FindName("Style" + j);
                if (tab.IsVisible != (j == k) || tab.Children.Count == 0) throw new Exception("style tab " + j);
            }
            if (((Slider)panel.FindName("Rows")).IsVisible != (k == 3)) throw new Exception("layout controls");
            Snapshot((FrameworkElement)panel.Content, "test-work/" + shots[k] + ".png");
        }
        var rowSlider = (Slider)panel.FindName("Rows");
        double originalRows = rowSlider.Value;
        rowSlider.Value = 7;
        DoubleClickThumb(rowSlider);
        if (rows != 3 || rowSlider.Value != 3) throw new Exception("row reset " + rows + "/" + rowSlider.Value);
        rowSlider.Value = originalRows;
        var waveSliders = ((StackPanel)panel.FindName("Style7")).Children.OfType<Border>()
            .SelectMany(b => ((StackPanel)b.Child).Children.OfType<DockPanel>())
            .SelectMany(p => p.Children.OfType<Slider>()).ToArray();
        var refreshSlider = waveSliders.Single(s => s.Maximum == 120 && s.Minimum == 2);
        refreshSlider.Value = 120;
        DoubleClickThumb(refreshSlider);
        if (refreshSlider.Value != 24 || opts.ContainsKey("waveSpeed")) throw new Exception("wave reset");
        tabs.SelectedIndex = 1;
        var savedStyles = new Dictionary<string,string>(opts);
        opts["trFont"] = "Arial";
        opts["trOtherFont"] = "Calibri";
        opts["trSize"] = "24";
        opts["trOtherSize"] = "16";
        opts["otherSize"] = "21";
        opts["otherFont"] = "Consolas";
        opts["trScale"] = "125";
        opts["trNeighbor"] = "75";
        opts["trCurrent"] = "#FF8844";
        opts["trOther"] = "#77DDFF";
        if (TrOtherSize != 24 || OtherSize != size || RowFamily(true, false) != "Arial" ||
            RowFamily(false, false) != font) throw new Exception("linked row styles");
        foreach (var flag in new[] { "trOwnFont", "trOwnSize", "otherOwnFont", "otherOwnSize" })
            Put(flag, "1");
        if (RowFamily(false, false) != "Consolas" || OtherSize != 21 ||
            RowFamily(true, false) != "Calibri" || TrOtherSize != 16 ||
            RowScale(true, 0, false) != .75 || RowScale(true, 1, true) != 1.25 ||
            Math.Abs(RowScale(true, .5, true) * TrSize - 21) > .01)
            throw new Exception("independent row styles");
        if (!tiles.Keys.Any(k => k.Item2 == "#FF8844") || !tiles.Keys.Any(k => k.Item2 == "#77DDFF"))
            throw new Exception("translation palette");
        AdvanceUI(300);
        Snapshot((FrameworkElement)panel.Content, "test-work/linked.png");
        Put("trFollowScale", "1");
        if (RowScale(true, 0, false) != RowScale(false, 0, false)) throw new Exception("translation scale link");
        Put("trOwnFont", "0");
        Put("trOwnSize", "0");
        if (TrOtherSize != TrSize || RowFamily(true, false) != "Arial") throw new Exception("relink");
        Put("trOwnFont", "1");
        Put("trOwnSize", "1");
        if (TrOtherSize != 16 || RowFamily(true, false) != "Calibri") throw new Exception("restore after relink");
        opts = savedStyles;
        updateType();
        Apply();
        var footer = (ListBoxItem)nav.Items[6];
        var host = (Grid)panel.FindName("NavHost");
        double oldWidth = panel.Width, oldHeight = panel.Height;
        panel.Width = panel.MinWidth;
        panel.Height = panel.MinHeight;
        tabs.SelectedIndex = 3;
        AdvanceUI(400);
        Snapshot((FrameworkElement)panel.Content, "test-work/narrow.png");
        if (Math.Abs(footer.TranslatePoint(new Point(0, footer.ActualHeight), host).Y - host.ActualHeight) > 3)
            throw new Exception("footer anchor");
        panel.Width = oldWidth;
        panel.Height = oldHeight;
        AdvanceUI(100);
        nav.SelectedIndex = 3;
        nav.SelectedIndex = 0;
        AdvanceUI(380);
        var mark = (Border)panel.FindName("SelectedMark");
        var pg = (StackPanel)panel.FindName("Page0");
        if (pg.Children[0].Opacity < .999 || Math.Abs(((TranslateTransform)mark.RenderTransform).Y - (((ListBoxItem)nav.Items[0]).ActualHeight - 22) / 2) > 4)
            throw new Exception("motion settlement");
        Snapshot((FrameworkElement)panel.Content, "test-work/desktop.png");
        foreach (int n in new[]
        {
            1,
            2,
            5,
            9
        }

        )
        {
            ((Slider)panel.FindName("Rows")).Value = n;
            if (rows != n)
                throw new Exception("rows");
            UpdateLayout();
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
                PaintRows(dc, 2, 7000);
            if (visual.ContentBounds.IsEmpty || visual.ContentBounds.Height > Height + 10)
                throw new Exception("row bounds");
        }

        var original = lines;
        busy = true;
        demo = false;
        key = "clock-test";
        title = "微光测试曲";
        artist = "示例歌手";
        mode = "网易云直读";
        lines = Line.Parse("[00:00.00]测试");
        Sync(62000, 0, 1, true);
        AdvanceUI(250);
        var whole = (TextBlock)panel.FindName("Time");
        var part = (TextBlock)panel.FindName("Fraction");
        int changes = 0;
        double paint = lastPaint, start = Now();
        var descriptor = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
        EventHandler count = (s, e) => changes++;
        descriptor.AddValueChanged(part, count);
        AdvanceUI(1000);
        descriptor.RemoveValueChanged(part, count);
        System.IO.File.WriteAllText("test-work/clock.txt", changes + " changes in " + (Now() - start) + " ms, static lyrics: " + (lastPaint == paint));
        if (changes < 12 || lastPaint != paint)
            throw new Exception("clock independence");
        Snapshot((FrameworkElement)panel.Content, "test-work/desktop.png");
        Sync(65430, 0, 0, false);
        AdvanceUI(120);
        if (whole.Text + part.Text != "01:05.43")
            throw new Exception("clock pause");
        AdvanceUI(180);
        if (whole.Text + part.Text != "01:05.43")
            throw new Exception("clock drift");
        Sync(12340, 0, 0, false);
        AdvanceUI(120);
        if (whole.Text + part.Text != "00:12.34")
            throw new Exception("clock rewind");
        Sync(3621560, 0, 0, false);
        AdvanceUI(120);
        if (whole.Text + part.Text != "60:21.56")
            throw new Exception("clock forward");
        opts["simulate"] = "1";
        opts["fit"] = "2";
        opts["blur"] = "13";
        opts["translate"] = "1";
        opts["info"] = "1";
        rows = 3;
        Width = 420;
        ResizeLyrics();
        lines = Line.Parse("[00:00.00]第一行测试\n[00:01.00]这是一段用于测试自动换行和逐字涂色的长文本\n[00:06.00]第三行测试");
        translations = Line.Parse("[00:01.01]Translation test");
        ResizeLyrics();
        if (Translation(lines[1]) != "Translation test")
            throw new Exception("translation");
        Sync(3700, 0, 0, true);
        InvalidateVisual();
        AdvanceUI(150);
        if (Progress(lines[1], lines[1].s, size, Label(lines[1].s, size), 3700) <= 0)
            throw new Exception("fallback progress");
        Snapshot(this, "test-work/board.png");
        if (BreakText(lines[1].s, Width - 60).Count < 3)
            throw new Exception("wrap count");
        foreach (string sample in new[]
        {
            "A really long sentence with many words to wrap",
            "组合e\u0301与表情\U0001F338一起测试换行"
        }

        )
        {
            foreach (var piece in BreakText(sample, 180))
                if (piece.text.Width > 181)
                    throw new Exception("word wrap width");
        }

        opts["rotate"] = "1";
        opts["align"] = "0";
        opts["info"] = "0";
        opts["fit"] = "1";
        opts["fan"] = "4";
        if (Anchor != 1 || Fan(0) != 0 || Fan(1) != 4)
            throw new Exception("left pivot");
        lines = Line.Parse("[00:00.00]前一句轻轻展开\\n[00:01.00]听见每一刻的光\\n[00:06.00]下一句渐渐靠近".Replace("\\n", "\n"));
        Width = 590;
        ResizeLyrics();
        AdvanceUI(120);
        Snapshot(this, "test-work/fan-left.png");
        opts["align"] = "2";
        if (Anchor != 2 || Fan(1) != -4)
            throw new Exception("right pivot");
        ResizeLyrics();
        AdvanceUI(120);
        Snapshot(this, "test-work/fan-right.png");
        opts["plain"] = "1";
        if (Progress(lines[1], lines[1].s, size, Label(lines[1].s, size), 3700) != 0)
            throw new Exception("plain mode");
        opts["rotate"] = "0";
        opts["plain"] = "0";
        opts["vertical"] = "1";
        opts["fit"] = "2";
        ResizeLyrics();
        AdvanceUI(120);
        Snapshot(this, "test-work/top.png");
        opts["vertical"] = "0";
        lines = Line.Parse("[00:01.00]First line\n[00:01.00]第一句\n[00:03.00]Second line\n[00:03.00]第二句");
        SplitBilingual();
        if (lines.Count != 2 || translations.Count != 2 || Translation(lines[1]) != "第二句")
            throw new Exception("bilingual");
        var demoResult = new System.Collections.Generic.Dictionary<string, object>();
        demoResult["ytlrc"] = new System.Collections.Generic.Dictionary<string, string>
        {
            {
                "lyric",
                "[00:22.00]时间不符"
            }
        };
        demoResult["tlyric"] = new System.Collections.Generic.Dictionary<string, string>
        {
            {
                "lyric",
                "[00:01.00]同步译文"
            }
        };
        if (!WithTranslation("[00:01.00]Test", demoResult).EndsWith("同步译文"))
            throw new Exception("translation track choice");
        opts["pause"] = "1";
        opts["pauseSec"] = "0";
        StageTick();
        if (!pausedHidden)
            throw new Exception("hide pause");
        opts["pause"] = "0";
        opts["media"] = "1";
        opts["alwaysMedia"] = "1";
        StageTick();
        if (pausedHidden || controls == null || !controls.IsVisible)
            throw new Exception("media");
        CheckSwitcher(controls, true);
        opts["disableMedia"] = "1";
        gaming = true;
        UpdateControls(500);
        if (controls.IsVisible)
            throw new Exception("game media");
        controls.Close();
        controls = null;
        gaming = false;
        opts.Clear();
        translations.Clear();
        lines = original;
        busy = false;
        demo = true;
        key = "";
        mode = "等待播放器";
        panel.Close();
        strip.Close();
        strip = null;
    }
}
