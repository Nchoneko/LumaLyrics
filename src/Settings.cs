using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Interop;

partial class Luma
{
    Window panel;
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    static void ThemeCaption(Window window)
    {
        // Apply before first paint. Leave system buttons, resizing and snap behavior intact.
        window.SourceInitialized += (s, e) =>
        {
            if (SystemParameters.HighContrast) return;
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            int dark = 1;
            if (DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)) != 0)
                DwmSetWindowAttribute(hwnd, 19, ref dark, sizeof(int));
            // Windows 11 also supports explicit COLORREF values. Older builds ignore these.
            var brush = window.Background as SolidColorBrush;
            if (brush == null) return;
            var c = brush.Color;
            int background = c.R | (c.G << 8) | (c.B << 16);
            int text = 0xFAF7F4;
            if (DwmSetWindowAttribute(hwnd, 35, ref background, sizeof(int)) == 0)
                DwmSetWindowAttribute(hwnd, 36, ref text, sizeof(int));
        };
    }
    string mode = "等待播放器";
    CloudTime clock;
    double retry = -1;
    bool connecting;
    const string Estimated = "估算 · 无进度";
    double missingSince = -1;
    bool askingDirect;
    bool NeedsDirect(bool cloud, bool active)
    {
        return cloud && active && mode == Estimated && B("noDirect") && !B("directChoice");
    }

    void CheckMissingProgress(bool cloud, bool active)
    {
        if (!NeedsDirect(cloud, active))
        {
            missingSince = -1;
            return;
        }
        if (missingSince < 0) missingSince = Now();
        if (Now() - missingSince < 2000 || askingDirect || notesWindow != null ||
            selfTesting || instanceTest || demo) return;
        askingDirect = true;
        // Ask outside Poll so the media clock keeps running while the user decides.
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try
            {
                if (!IsLoaded || demo || !NeedsDirect(PlayerId(source) == "netease", speed > 0)) return;
                var result = MessageBox.Show("网易云没有向 Windows 提供播放进度。当前只能估算时间，拖动进度条后歌词会错位。\n\n是否开启网易云直读？浮光将只读访问本机 cloudmusic 进程的播放进度。可在“播放与歌词源”中随时关闭。",
                    "浮光歌词 · 同步网易云进度", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No,
                    MessageBoxOptions.DefaultDesktopOnly);
                if (IsLoaded && B("noDirect")) Put("noDirect", result == MessageBoxResult.Yes ? "0" : "1");
            }
            finally { askingDirect = false; }
        }));
    }

    async void Connect()
    {
        if (connecting || Now() < retry)
            return;
        connecting = true;
        try
        {
            var c = await System.Threading.Tasks.Task.Run(() => new CloudTime());
            if (B("noDirect") || !IsLoaded)
            {
                c.Dispose();
                return;
            }
            if (clock != null)
                clock.Dispose();
            clock = c;
            if (log.Enabled) log.Record("netease directClock=" + (c.Get() >= 0 ? "ready" : "unavailable"));
            retry = Now() + 5000;
            nextSessionPoll = 0;
        }
        finally
        {
            connecting = false;
        }
    }

    static void ResetThumb(Slider slider, Action reset)
    {
        bool firstOnThumb = false;
        slider.AddHandler(System.Windows.Input.Mouse.PreviewMouseDownEvent, new System.Windows.Input.MouseButtonEventHandler((sender, e) =>
        {
            if (e.ChangedButton != System.Windows.Input.MouseButton.Left) return;
            var track = slider.Template.FindName("PART_Track", slider) as System.Windows.Controls.Primitives.Track;
            var hit = e.OriginalSource as DependencyObject;
            bool onThumb = track != null && track.Thumb != null && hit != null &&
                (hit == track.Thumb || track.Thumb.IsAncestorOf(hit));
            if (e.ClickCount == 2 && firstOnThumb && onThumb)
            {
                e.Handled = true;
                reset();
            }
            firstOnThumb = e.ClickCount == 1 && onThumb;
        }), true);
        slider.ToolTip = "双击圆点恢复默认值";
    }

    void Settings()
    {
        if (panel != null)
        {
            panel.WindowState = WindowState.Normal;
            panel.Activate();
            return;
        }

        using (var stream = typeof(Luma).Assembly.GetManifestResourceStream("Panel.xaml"))
            panel = (Window)System.Windows.Markup.XamlReader.Load(stream);
        panel.Icon = Icon;
        ThemeCaption(panel);
        panel.Height = Math.Min(panel.Height, SystemParameters.WorkArea.Height);
        Func<string, TextBlock> text = n => (TextBlock)panel.FindName(n);
        Func<string, Slider> bar = n => (Slider)panel.FindName(n);
        Action<string, Action> click = (name, act) => ((Button)panel.FindName(name)).Click += (s, e) =>
        {
            act();
            RefreshPreview();
            InvalidateVisual();
            Save();
        };
        Action<string, string, double, string, Action<double>> slide = (name, cap, initial, suffix, set) =>
        {
            var b = bar(name);
            b.Value = initial;
            text(cap).Text = Math.Round(initial) + suffix;
            b.ValueChanged += (s, e) =>
            {
                text(cap).Text = b.Value + suffix;
                set(b.Value);
                SaveSoon();
                RefreshPreview();
                InvalidateVisual();
            };
        };
        Action<string, double> defaultValue = (name, value) =>
        {
            var slider = bar(name);
            ResetThumb(slider, () => { slider.Value = value; Save(); });
        };
        defaultValue("WidthBar", Math.Min(1050, SystemParameters.WorkArea.Width));
        defaultValue("SizeBar", 38);
        defaultValue("OpacityBar", 52);
        defaultValue("Rows", 3);
        defaultValue("Spacing", 9);
        defaultValue("Roll", 310);
        defaultValue("Delay", 0);
        defaultValue("SongDelay", 0);
        bar("WidthBar").Maximum = Math.Max(1050, SystemParameters.WorkArea.Width);
        slide("WidthBar", "WidthValue", Width, " px", x =>
        {
            Left += (Width - x) / 2;
            Width = x;
            ResizeLyrics();
        });
        slide("SizeBar", "SizeValue", size, " px", x =>
        {
            size = (int)x;
            DropTiles();
            if (updateType != null) updateType();
            ResizeLyrics();
        });
        slide("OpacityBar", "OpacityValue", bg == 0 ? 52 : Math.Max(15, Math.Min(88, bg)), " %", x => bg = (int)x);
        slide("Delay", "DelayValue", adjust, " ms", x =>
        {
            adjust = x;
            generation++;
        });
        click("Move", () =>
        {
            Lock(false);
            panel.Close();
            Activate();
        });
        click("TryRows", Preview);
        click("Home", () =>
        {
            Center();
            bar("WidthBar").Value = Width;
        });
        click("Pin", () => Lock(true));
        click("Zero", () => bar("Delay").Value = 0);
        click("ImportFile", Import);
        var fontPick = (Button)panel.FindName("FontPick");
        fontPick.Content = font + "  ▾";
        click("FontPick", () =>
        {
            ChooseFont();
            fontPick.Content = font + "  ▾";
            bar("SizeBar").Value = size;
            if (updateType != null) updateType();
            Apply();
        });
        Action colors = () =>
        {
            ((System.Windows.Shapes.Ellipse)panel.FindName("Dot")).Fill = Ink(color);
            ((System.Windows.Shapes.Ellipse)panel.FindName("DotBg")).Fill = Ink(back);
        };
        colors();
        click("Tint", () =>
        {
            Pick(false);
            colors();
        });
        click("Backdrop", () =>
        {
            Pick(true);
            bar("OpacityBar").Value = bg;
            colors();
        });
        var nav = (ListBox)panel.FindName("Navigation");
        var pages = sections;
        var tabs = (ListBox)panel.FindName("StyleTabs");
        var styleBar = (StackPanel)panel.FindName("StyleHeader");
        tabs.SizeChanged += (s, e) => tabs.FontSize = e.NewSize.Width < 510 ? 12 : 13;
        panel.SizeChanged += (s, e) =>
        {
            if (preview != null) preview.Height = Math.Max(88, Math.Min(132, panel.ActualHeight * .22 - 20));
        };
        var viewer = (ScrollViewer)panel.FindName("Viewer");
        int lastTab = 0;
        Action selectTab = () =>
        {
            int index = tabs.SelectedIndex;
            if (index < 0) return;
            for (int j = 0; j < tabs.Items.Count; j++)
            {
                var page = (StackPanel)panel.FindName("Style" + j);
                page.Visibility = j == index ? Visibility.Visible : Visibility.Collapsed;
                if (j == index && panel.IsLoaded && SystemParameters.ClientAreaAnimation)
                    Appear(page, index < lastTab ? -1 : 1, 0);
            }
            ((Border)panel.FindName("PreviewFrame")).Visibility = index < 5 ? Visibility.Visible : Visibility.Collapsed;
            RefreshPreview();
            viewer.ScrollToTop();
            lastTab = index;
        };
        tabs.SelectionChanged += (s, e) => selectTab();
        nav.SelectionChanged += (s, e) =>
        {
            int n = nav.SelectedIndex;
            if (n < 0)
                return;
            for (int j = 0; j < pages.Length; j++)
                ((StackPanel)panel.FindName("Page" + j)).Visibility = j == n ? Visibility.Visible : Visibility.Collapsed;
            styleBar.Visibility = n == 1 ? Visibility.Visible : Visibility.Collapsed;
            text("PageTitle").Text = pages[n];
            ((ScrollViewer)panel.FindName("Viewer")).ScrollToTop();
        };
        Studio();
        selectTab();
        AddMotion(panel, nav);
        slide("Rows", "RowsValue", rows, " 行", x =>
        {
            rows = (int)x;
            ResizeLyrics();
        });
        slide("Spacing", "SpacingValue", gap, " px", x =>
        {
            gap = (int)x;
            ResizeLyrics();
        });
        slide("Roll", "RollValue", transition, " ms", x => transition = (int)x);
        var net = (CheckBox)panel.FindName("Network");
        net.IsChecked = online;
        net.Click += (s, e) =>
        {
            online = net.IsChecked == true;
            if (key != "")
                LoadTrack(0);
            Save();
        };
        var assist = (CheckBox)panel.FindName("AudioAssist");
        assist.IsChecked = audioAssist;
        assist.Click += (s, e) =>
        {
            audioAssist = assist.IsChecked == true;
            quietSince = -1;
            peak = -1;
            if (!audioAssist)
                meter.Dispose();
            Save();
        };
        var timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(150)
        };
        var playerRefresh = BindPlayers();
        BindVoice();
        var sync = BindCalibration();
        Action refresh = () =>
        {
            RefreshStudio();
            playerRefresh();
            sync();
            ShowVoice();
            text("PeakStatus").Text = !audioAssist ? "关闭" : mode != "网易云直读" ? "等待直读" : peak < 0 ? "无电平数据" : held ? "暂停推算" : peak < .0001 ? "静音" : "检测到声音";
            text("Track").Text = demo ? "逐词预览" : key == "" ? WaitingPlayer : title;
            text("Singer").Text = demo ? "浮光歌词" : key == "" ? "播放音乐后自动识别" : artist;
            text("TryRowsLabel").Text = demo ? "返回播放" : "预览滚动";
            bool missing = !demo && mode == Estimated && PlayerId(source) == "netease";
            text("State").Text = demo ? "预览模式" : missing ?
                (B("noDirect") ? "估算 · 直读关闭" : "直读重试中") : mode;
            text("ClockHelp").Visibility = missing ? Visibility.Visible : Visibility.Collapsed;
            text("ClockHelp").Text = B("noDirect") ?
                "网易云未提供进度，跳转无法同步。请在“播放与歌词源”开启网易云直读。" :
                "暂未读到网易云进度，正在重试。请确认网易云和浮光歌词均以普通权限运行。";
            text("LyricFormat").Text = lines.Count == 0 ? "未加载" : B("plain") ? "逐行歌词" : lines.Any(l => l.words.Count > 0) ? "逐词高亮" : UniformSweep ? "均匀高亮" : "逐行歌词";
            text("LockState").Text = locked ? "已锁定" : "可拖动";
            ((Button)panel.FindName("Move")).Visibility = locked ? Visibility.Visible : Visibility.Collapsed;
            ((Button)panel.FindName("Pin")).Visibility = locked ? Visibility.Collapsed : Visibility.Visible;
            text("Playback").Text = demo ? "预览中" : key == "" ? "待机" : held ? "缓冲中" : speed > 0 ? "播放中" : "已暂停";
            ((System.Windows.Shapes.Ellipse)panel.FindName("PlayDot")).Opacity = demo || speed > 0 ? 1 : .35;
        };
        var whole = text("Time");
        var fraction = text("Fraction");
        long last = -1;
        // Sample the player clock on presentation frames, even when no lyric needs repainting.
        EventHandler tick = (s, e) =>
        {
            if (!whole.IsVisible || panel.WindowState == WindowState.Minimized)
                return;
            double ms = demo ? Now() % (lines.Count == 0 ? 6500 : lines.Last().t + 3400) : key == "" ? 0 : Pos();
            long cs = (long)(Math.Max(0, ms) / 10);
            if (cs == last)
                return;
            long sec = cs / 100;
            if (last < 0 || sec != last / 100)
                whole.Text = (sec / 60).ToString("00") + ":" + (sec % 60).ToString("00");
            fraction.Text = Fractions[cs % 100];
            last = cs;
        };
        timer.Tick += (s, e) => refresh();
        panel.Closed += (s, e) =>
        {
            CompositionTarget.Rendering -= tick;
            timer.Stop();
            mediaState = waveState = gameState = translationHint = null;
            logState = null;
            swatch = null;
            waveView = null;
            preview = null;
            updateType = null;
            group = null;
            repaintDots = null;
            updateLabel = null;
            checkButton = installButton = null;
            panel = null;
            Save();
        };
        refresh();
        timer.Start();
        panel.Show();
        CompositionTarget.Rendering += tick;
        tick(null, null);
    }

    static readonly string[] Fractions = Enumerable.Range(0, 100).Select(i => "." + i.ToString("00")).ToArray();
    void ChooseFont()
    {
        using (var d = new System.Windows.Forms.FontDialog
        {
            Font = new System.Drawing.Font(font, size * .75f),
            MinSize = 12,
            MaxSize = 51
        }

        )
            if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                font = d.Font.Name;
                size = (int)(d.Font.Size / .75);
            }
    }
}
