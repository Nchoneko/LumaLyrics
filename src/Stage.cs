using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using Windows.Media.Control;
using F = System.Windows.Forms;

partial class Luma
{
    bool canSeek, canPrev, canToggle, canNext;
    double trackLength;
    BitmapSource art;
    Color accent;
    int artAttempts;
    double nextArt;
    async void ReadArt(GlobalSystemMediaTransportControlsSessionMediaProperties info, string id)
    {
        artAttempts++;
        nextArt = Now() + 1000;
        try
        {
            if (info.Thumbnail == null)
                return;
            using (var input = await info.Thumbnail.OpenReadAsync())
            using (var stream = input.AsStreamForRead())
            {
                if (input.Size > 15000000 || key != id)
                    return;
                using (var data = new MemoryStream())
                {
                    await stream.CopyToAsync(data);
                    if (key != id)
                        return;
                    data.Position = 0;
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = 96;
                    bmp.StreamSource = data;
                    bmp.EndInit();
                    bmp.Freeze();
                    art = bmp;
                    var pixels = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
                    byte[] a = new byte[pixels.PixelWidth * pixels.PixelHeight * 4];
                    pixels.CopyPixels(a, pixels.PixelWidth * 4, 0);
                    double r = 0, g = 0, b = 0, sum = 0;
                    for (int i = 0; i < a.Length; i += 16)
                    {
                        double w = 1 + Math.Max(a[i], Math.Max(a[i + 1], a[i + 2])) - Math.Min(a[i], Math.Min(a[i + 1], a[i + 2]));
                        r += a[i + 2] * w;
                        g += a[i + 1] * w;
                        b += a[i] * w;
                        sum += w;
                    }

                    accent = Color.FromRgb((byte)(r / sum), (byte)(g / sum), (byte)(b / sum));
                    InvalidateVisual();
                    RefreshPreview();
                }
            }
        }
        catch
        {
        }
    }

    string Tone(int shift)
    {
        Func<byte, byte> mix = c => (byte)Math.Max(0, Math.Min(255, c + (shift < 0 ? c : 255 - c) * shift / 100.0));
        return Color.FromRgb(mix(accent.R), mix(accent.G), mix(accent.B)).ToString();
    }

    string Highlight
    {
        get
        {
            return art != null && B("coverColor") ? Tone(N("tint", 0) + Math.Max(0, (int)((155 - (accent.R * .3 + accent.G * .6 + accent.B * .1)) * .6))) : color;
        }
    }

    double Aligned(double w, double text, double padding)
    {
        return Anchor == 1 ? padding : Anchor == 2 ? w - padding - text : (w - text) / 2;
    }

    double Progress(Line l, string str, double z, FormattedText ft, double t)
    {
        if (B("plain"))
            return 0;
        if (l.words.Count != 0)
            return Sweep(l, str, z, ft, t);
        return UniformSweep ? ft.WidthIncludingTrailingWhitespace * Math.Max(0, Math.Min(1, (t - l.t) / Math.Max(1, lineEnd - l.t))) : 0;
    }

    sealed class GlyphTile
    {
        public Rect area;
        public BitmapSource normal, lit;
    }

    readonly System.Collections.Generic.Dictionary<Tuple<Geometry, string, double>, GlyphTile> tiles = new System.Collections.Generic.Dictionary<Tuple<Geometry, string, double>, GlyphTile>();
    int allocatedPixels;
    void DropTiles()
    {
        tiles.Clear();
        softRows.Clear();
        softPixels = 0;
        allocatedPixels = 0;
    }

    BitmapSource Raster(Geometry g, Rect area, double density, Brush ink, bool baseLayer)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.PushTransform(new TranslateTransform(-area.X, -area.Y));
            if (baseLayer)
                Outline(dc, g);
            dc.DrawGeometry(ink, null, g);
            dc.Pop();
        }

        var bmp = new RenderTargetBitmap((int)Math.Ceiling(area.Width * density), (int)Math.Ceiling(area.Height * density), 96 * density, 96 * density, PixelFormats.Pbgra32);
        bmp.Render(v);
        bmp.Freeze();
        allocatedPixels += bmp.PixelWidth * bmp.PixelHeight;
        return bmp;
    }

    void Outline(DrawingContext d, Geometry g)
    {
        if (N("shadow", 40) > 0)
        {
            var brush = Ink(V("shadowColor", "#000000"));
            brush.Opacity = N("shadow", 40) / 100.0;
            d.PushTransform(new TranslateTransform(1.5, 2.5));
            d.DrawGeometry(brush, null, g);
            d.Pop();
        }

        if (N("stroke", 16) > 0)
            d.DrawGeometry(null, new Pen(Ink(V("outline", "#0C0F19")), N("stroke", 16) * .2) { LineJoin = PenLineJoin.Round }, g);
    }

    void PaintGlyph(DrawingContext d, Geometry g, bool active, double progress, double h)
    {
        if (g.Bounds.IsEmpty)
            return;
        string fg = active ? V("current", "#FFFFFF") : V("other", "#D0DFE6");
        if (active && !B("plain") && !UniformSweep && paintedLine != null && paintedLine.words.Count == 0 && progress == 0)
            fg = Highlight;
        string lit = active ? Highlight : "";
        double density = Math.Max(1, VisualTreeHelper.GetDpi(this).PixelsPerDip) * Math.Max(1, N("scale", 100) / 100.0);
        var id = Tuple.Create(g, fg + lit, density);
        GlyphTile tile;
        if (!tiles.TryGetValue(id, out tile))
        {
            var area = g.Bounds;
            area.Inflate(10, 10);
            if (area.Width * density > 8000 || area.Width * area.Height * density * density > 1500000)
            {
                Outline(d, g);
                d.DrawGeometry(Ink(fg), null, g);
                if (progress > 0)
                {
                    d.PushClip(new RectangleGeometry(new Rect(area.X, area.Y, Math.Max(0, progress - area.X + 1), area.Height)));
                    d.DrawGeometry(Ink(lit), null, g);
                    d.Pop();
                }

                return;
            }

            if (allocatedPixels > 6000000 || tiles.Count >= 72)
                DropTiles();
            tile = new GlyphTile
            {
                area = area,
                normal = Raster(g, area, density, Ink(fg), true)
            };
            if (active && !B("plain"))
                tile.lit = Raster(g, area, density, Ink(lit), false);
            tile.area.Width = tile.normal.Width;
            tile.area.Height = tile.normal.Height;
            tiles[id] = tile;
        }

        d.DrawImage(tile.normal, tile.area);
        if (progress > 0 && tile.lit != null)
        {
            d.PushClip(new RectangleGeometry(new Rect(tile.area.X, tile.area.Y, Math.Max(0, progress - tile.area.X + 1), tile.area.Height)));
            d.DrawImage(tile.lit, tile.area);
            d.Pop();
        }
    }

    double InfoHeight
    {
        get
        {
            return B("info") && !Gaming("hideInfo") ? 64 : 0;
        }
    }

    int InfoPosition
    {
        get
        {
            return lines.Count == 0 ? N("emptyPos", 0) : N("infoPos", 0);
        }
    }

    double InfoTop
    {
        get
        {
            return InfoPosition == 0 ? InfoHeight : 0;
        }
    }

    void PaintInfo(DrawingContext d)
    {
        double y = InfoPosition == 0 ? 10 : InfoPosition == 1 ? Height - 62 : Height / 2 - 26;
        bool right = N("coverSide", 0) == 1;
        bool showArt = art != null && !B("noCover") && !Gaming("hideCover") && !(pausedHidden && B("cutArt"));
        if (showArt)
        {
            var r = new Rect(right ? Width - 78 : 26, y, 50, 50);
            d.PushClip(new RectangleGeometry(r, 9, 9));
            d.DrawImage(art, r);
            d.Pop();
        }

        if (Gaming("hideMeta") || pausedHidden && B("cutInfo"))
            return;
        double pad = showArt ? 90 : 28;
        var brush = Ink(V("metaColor", "#FFFFFF"));
        foreach (int i in new[]
        {
            0,
            1
        }

        )
        {
            if (B(i == 0 ? "noTitle" : "noArtist"))
                continue;
            string s = demo ? (i == 0 ? "浮光歌词" : "滚动预览") : i == 0 ? title : artist;
            if (string.IsNullOrEmpty(s))
                continue;
            var ft = new FormattedText(s, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(font), i == 0 ? 18 : 14, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            ft.MaxTextWidth = Math.Max(1, Width - pad - 28);
            ft.MaxLineCount = 1;
            ft.Trimming = TextTrimming.CharacterEllipsis;
            ft.TextAlignment = N("metaAlign", 0) == 0 ? TextAlignment.Left : N("metaAlign", 0) == 1 ? TextAlignment.Center : TextAlignment.Right;
            d.DrawText(ft, new Point(right ? 28 : pad, y + (i == 0 ? 0 : 26)));
        }
    }

    bool WaveEnabled
    {
        get
        {
            return B("wave") && !Gaming("pauseWave") && !(pausedHidden && B("cutViz"));
        }
    }

    bool outputReady;
    double[] levels = new double[160];
    double waveTime;
    void PaintWave(DrawingContext d)
    {
        int n = N("bands", 96), pos = N("wavePos", 0);
        if ((controls == null || !controls.IsVisible) && N("waveHidden", 0) > 0)
            pos = N("waveHidden", 0) - 1;
        double w = (Width - 36) * N("waveWidth", 100) / 100.0 / n;
        int direction = N("direction", 0);
        double hmax = Math.Min(Height - 8, N("barHeight", 64));
        double y = (pos == 0 ? Height - 4 - (direction == 1 ? hmax : direction == 2 ? hmax * .5 : 0) : pos == 1 ? 4 + (direction == 0 ? hmax : direction == 2 ? hmax * .5 : 0) : Height / 2) + N("waveY", 0);
        var brush = Ink(B("waveArt") && art != null ? Tone(N("waveTint", -35)) : V("waveColor", "#7FD4FF"));
        brush.Opacity = N("waveAlpha", 30) / 100.0;
        for (int i = 0; i < n; i++)
        {
            double h = Math.Min(hmax, N("barMin", 4) + levels[160 - n + i] * hmax);
            double x = (Width - n * w) / 2 + i * w, top = y - (direction == 0 ? h : direction == 2 ? h / 2 : 0), bw = w * N("barWidth", 45) / 100.0;
            d.DrawRoundedRectangle(brush, null, new Rect(x, top, bw, h), bw / 2, bw / 2);
            if (B("peakLine"))
                d.DrawRectangle(brush, null, new Rect(x, direction == 1 ? top + h + 2 : top - 3, bw, 2));
        }
    }

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr h, out Bounds r);
    [StructLayout(LayoutKind.Sequential)]
    struct Bounds
    {
        public int l, t, r, b;
    }

    bool gaming, pausedHidden, stageHidden, overBoard;
    double gameAt, pauseAt = -1, overAt;
    bool Gaming(string k)
    {
        return gaming && B(k);
    }

    bool HideBoard
    {
        get
        {
            return !demo && (B("off") || B("idle") && key == "");
        }
    }

    static readonly int selfPid = System.Diagnostics.Process.GetCurrentProcess().Id;
    bool InGame()
    {
        if (!B("game"))
            return false;
        try
        {
            IntPtr h = GetForegroundWindow();
            uint id;
            GetWindowThreadProcessId(h, out id);
            using (var app = System.Diagnostics.Process.GetProcessById((int)id))
            {
                if (app.Id == selfPid || app.ProcessName == "explorer")
                    return false;
                if (V("games", "").Split(',', '，', ';').Any(n => string.Equals(n.Trim(), app.ProcessName, StringComparison.OrdinalIgnoreCase) || string.Equals(n.Trim(), app.ProcessName + ".exe", StringComparison.OrdinalIgnoreCase)))
                    return true;
                Bounds r;
                var scr = F.Screen.FromHandle(h).Bounds;
                return B("full") && GetWindowRect(h, out r) && r.l <= scr.Left && r.t <= scr.Top && r.r >= scr.Right && r.b >= scr.Bottom;
            }
        }
        catch
        {
            return false;
        }
    }

    void PassThrough(Window w, bool yes)
    {
        var h = new WindowInteropHelper(w).Handle;
        if (h == IntPtr.Zero)
            return;
        int old = GetWindowLong(h, -20), next = yes ? old | 32 : old & ~32;
        if (old != next)
            SetWindowLong(h, -20, next);
    }

    void StageTick()
    {
        double now = pointerClock.ElapsedMilliseconds;
        if (now >= gameAt)
        {
            gameAt = now + 450;
            bool game = InGame();
            if (game != gaming)
            {
                gaming = game;
                ResizeLyrics();
                ChangedLock();
            }

            Opacity = gaming ? N("gameAlpha", 78) / 100.0 : 1;
        }

        bool hide = HideBoard;
        var cursor = F.Cursor.Position;
        var p = PointFromScreen(new Point(cursor.X, cursor.Y));
        bool hover = p.X >= 0 && p.X < Width && p.Y >= 0 && p.Y < Height || controls != null && controls.IsVisible && new Rect(controls.Left - 3, controls.Top - 3, controls.Width + 6, controls.Height + 6).Contains(new Point(Left + p.X, Top + p.Y));
        if (hover != overBoard)
        {
            overAt = now;
            overBoard = hover;
        }

        if (!demo && key != "" && speed == 0)
        {
            if (pauseAt < 0)
                pauseAt = now;
        }
        else
            pauseAt = -1;
        bool cut = B("pause") && pauseAt >= 0 && now - pauseAt >= N("pauseSec", 60) * 1000 && !(B("restore") && hover && now - overAt >= N("restoreMs", 1000));
        if (cut != pausedHidden || hide != stageHidden)
        {
            pausedHidden = cut;
            stageHidden = hide;
            InvalidateVisual();
        }

        PassThrough(this, locked || Gaming("autoLock") || hide || cut);
        if (!hide && WaveEnabled && now - waveTime >= 1000.0 / N("waveSpeed", 24))
        {
            double period = 1000.0 / N("waveSpeed", 24);
            waveTime = now - waveTime > period * 2 ? now : waveTime + period;
            double a = N("smooth", 0) == 0 ? .48 : N("smooth", 0) == 1 ? 1 : .2;
            double sample = meter.Level(Now());
            outputReady = sample >= 0;
            double level = Math.Sqrt(Math.Max(0, sample));
            Array.Copy(levels, 1, levels, 0, 159);
            levels[159] += a * (level - levels[159]);
            InvalidateVisual();
        }

        UpdateControls(now);
    }

    Window controls;
    StackPanel buttons;
    Button[] keys;
    ProgressBar timeline;
    TextBlock elapsedLabel, totalLabel;
    static string StampTime(double ms)
    {
        int t = (int)Math.Max(0, ms / 1000);
        return (t / 60).ToString("00") + ":" + (t % 60).ToString("00");
    }

    TextBlock ClockLabel()
    {
        return new TextBlock
        {
            FontFamily = new FontFamily("Consolas"),
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Ink("#D2E3EF"),
            Margin = new Thickness(5, 0, 5, 0)
        };
    }

    double mediaAt = -1;
    async void Command(int what, double fraction)
    {
        if (demo || manager == null || key == "" || what == 3 && !canSeek)
            return;
        try
        {
            var session = SelectedSession();
            if (session == null || session.SourceAppUserModelId != source)
                return;
            bool done;
            if (what == 0)
                done = await session.TrySkipPreviousAsync();
            else if (what == 1)
            {
                var state = session.GetPlaybackInfo();
                if (state.Controls.IsPlayPauseToggleEnabled)
                    done = await session.TryTogglePlayPauseAsync();
                else if (state.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                    done = await session.TryPauseAsync();
                else
                    done = await session.TryPlayAsync();
            }
            else if (what == 2)
                done = await session.TrySkipNextAsync();
            else
                done = await session.TryChangePlaybackPositionAsync((long)((session.GetTimelineProperties().StartTime.TotalMilliseconds + trackLength * fraction) * 10000));
            if (done)
                lastInfo = -1000;
            else if (log.Enabled) log.Record("media rejected command=" + what);
        }
        catch (Exception ex)
        {
            log.Fault("media", ex);
        }
    }

    string lastButtonColor, lastBarColor;
    void BuildControls()
    {
        lastBarColor = lastButtonColor = null;
        var layout = new DockPanel
        {
            LastChildFill = false,
            Margin = new Thickness(8, 2, 8, 2)
        };
        buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal
        };
        timeline = new ProgressBar
        {
            Height = 6,
            Maximum = 1,
            Background = Ink("#344457"),
            BorderThickness = new Thickness(0),
            Cursor = System.Windows.Input.Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 8, 0)
        };
        timeline.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ProgressBar'><Grid><Border Name='PART_Track' Background='{TemplateBinding Background}' CornerRadius='3'/><Border Name='PART_Indicator' HorizontalAlignment='Left' Background='{TemplateBinding Foreground}' CornerRadius='3'/></Grid></ControlTemplate>");
        timeline.MouseLeftButtonDown += (s, e) =>
        {
            if (trackLength > 0)
                Command(3, e.GetPosition(timeline).X / Math.Max(1, timeline.ActualWidth));
        };
        keys = new Button[3];
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            keys[i] = new Button
            {
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                Content = new[]
                {
                    "\uE892",
                    "\uE768",
                    "\uE893"
                }[i],
                Width = 37,
                Height = 28,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = new[]
                {
                    "上一首",
                    "播放 / 暂停",
                    "下一首"
                }[i]
            };
            keys[i].Click += (s, e) => Command(idx, 0);
            buttons.Children.Add(keys[i]);
        }

        elapsedLabel = ClockLabel();
        totalLabel = ClockLabel();
        DockPanel.SetDock(totalLabel, Dock.Right);
        layout.Children.Add(buttons);
        layout.Children.Add(elapsedLabel);
        layout.Children.Add(totalLabel);
        layout.Children.Add(timeline);
        layout.LastChildFill = true;
        controls = new Window
        {
            ShowActivated = false,
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            ShowInTaskbar = false,
            ResizeMode = ResizeMode.NoResize,
            Background = Brushes.Transparent,
            Height = 40,
            Content = new Border
            {
                BorderThickness = new Thickness(1),
                BorderBrush = Ink("#554E707A"),
                Child = layout,
                CornerRadius = new CornerRadius(12),
                Background = Ink("#E416222F")
            }
        };
    }

    void UpdateControls(double now)
    {
        bool bar = !B("noProgress") && !(pausedHidden && B("cutBar"));
        bool showKeys = (strip == null || !strip.IsVisible || locked) && !(pausedHidden && B("cutMedia")) && !(B("noPrev") && B("noPlay") && B("noNext"));
        if (!B("media") || HideBoard || Gaming("disableMedia") || !bar && !showKeys || ((!overBoard || locked) && !B("alwaysMedia")) || !IsVisible || WindowState == WindowState.Minimized)
        {
            if (controls != null && controls.IsVisible)
                controls.Hide();
            mediaAt = -1;
            return;
        }

        if (controls == null)
            BuildControls();
        if (mediaAt < 0)
            mediaAt = now;
        controls.Topmost = Topmost;
        controls.Width = bar ? Math.Min(Width - 20, 470) : 130;
        int side = N("mediaSide", 0);
        DockPanel.SetDock(buttons, side == 1 ? Dock.Left : Dock.Right);
        double x = side == 0 ? Width - controls.Width - 10 : side == 1 ? 10 : (Width - controls.Width) / 2;
        controls.Left = Left + x;
        bool above = N("mediaPos", 0) == 1 || Top + Height + 42 > SystemParameters.WorkArea.Bottom;
        controls.Top = above ? Math.Max(SystemParameters.WorkArea.Top, Top - controls.Height) : Top + Height;
        buttons.Visibility = showKeys ? Visibility.Visible : Visibility.Collapsed;
        timeline.Visibility = bar ? Visibility.Visible : Visibility.Collapsed;
        keys[1].Content = speed > 0 ? "\uE769" : "\uE768";
        string fgColor = B("buttonArt") && art != null ? Tone(50) : "#DBF9F2";
        var fg = keys[0].Foreground;
        if (fgColor != lastButtonColor)
        {
            fg = Ink(fgColor);
            lastButtonColor = fgColor;
        }

        for (int i = 0; i < 3; i++)
        {
            keys[i].IsEnabled = !demo && (i == 0 ? canPrev : i == 1 ? canToggle : canNext);
            keys[i].Opacity = keys[i].IsEnabled ? 1 : .38;
            keys[i].Foreground = fg;
            keys[i].Visibility = B(i == 0 ? "noPrev" : i == 1 ? "noPlay" : "noNext") ? Visibility.Collapsed : Visibility.Visible;
        }

        elapsedLabel.Visibility = totalLabel.Visibility = bar && controls.Width > 300 ? Visibility.Visible : Visibility.Collapsed;
        elapsedLabel.Text = StampTime(key == "" ? 0 : Pos());
        totalLabel.Text = trackLength > 0 ? StampTime(trackLength) : "--:--";
        timeline.ToolTip = canSeek ? "点击跳转" : "当前播放器未开放跳转，仅显示播放进度";
        timeline.Cursor = canSeek ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow;
        string progressColor = B("progressArt") && art != null ? Tone(40) : color;
        if (progressColor != lastBarColor)
        {
            timeline.Foreground = Ink(progressColor);
            lastBarColor = progressColor;
        }

        timeline.Value = trackLength <= 0 ? 0 : Math.Max(0, Math.Min(1, Pos() / trackLength));
        if (!controls.IsVisible)
            controls.Show();
        PassThrough(controls, Gaming("autoLock") || locked && !B("clickLocked") || now - mediaAt < N("clickWait", 600));
    }
}
