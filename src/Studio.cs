using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Web.Script.Serialization;
using F = System.Windows.Forms;

partial class Luma
{
    Dictionary<string, string> opts = new Dictionary<string, string>();
    string V(string k, string fallback)
    {
        string s;
        return opts.TryGetValue(k, out s) ? s : fallback;
    }

    int N(string k, int fallback)
    {
        int n;
        if (!int.TryParse(V(k, ""), out n)) return fallback;
        // A previous version or a hand-edited config can bypass the slider limits.
        switch (k)
        {
            case "trSize": case "trOtherSize": return Math.Max(9, Math.Min(68, n));
            case "otherSize": return Math.Max(16, Math.Min(68, n));
            case "trOpacity": return Math.Max(5, Math.Min(100, n));
            case "trScale": case "trNeighbor": return Math.Max(45, Math.Min(160, n));
            case "trWeight": case "weight": return Math.Max(100, Math.Min(900, n));
            case "fan": return Math.Max(1, Math.Min(10, n));
            case "tint": return Math.Max(-70, Math.Min(70, n));
            case "stroke": return Math.Max(0, Math.Min(60, n));
            case "shadow": return Math.Max(0, Math.Min(100, n));
            case "pauseSec": return Math.Max(0, Math.Min(180, n));
            case "restoreMs": return Math.Max(0, Math.Min(3000, n));
            case "scale": return Math.Max(75, Math.Min(145, n));
            case "neighbor": return Math.Max(45, Math.Min(100, n));
            case "fade": return Math.Max(0, Math.Min(45, n));
            case "blur": return Math.Max(0, Math.Min(30, n));
            case "maxBlur": return Math.Max(0, Math.Min(60, n));
            case "clickWait": return Math.Max(0, Math.Min(2000, n));
            case "waveTint": return Math.Max(-75, Math.Min(75, n));
            case "waveY": return Math.Max(-150, Math.Min(150, n));
            case "waveWidth": return Math.Max(20, Math.Min(100, n));
            case "bands": return Math.Max(12, Math.Min(160, n));
            case "barWidth": return Math.Max(10, Math.Min(100, n));
            case "barHeight": return Math.Max(8, Math.Min(180, n));
            case "barMin": return Math.Max(0, Math.Min(12, n));
            case "waveAlpha": return Math.Max(5, Math.Min(100, n));
            case "waveGain": return Math.Max(10, Math.Min(400, n));
            case "waveSpeed": return Math.Max(2, Math.Min(120, n));
            case "gameAlpha": return Math.Max(5, Math.Min(100, n));
            case "limit": return Math.Max(20, Math.Min(1000, n));
            default: return n;
        }
    }

    bool B(string k)
    {
        return N(k, 0) != 0;
    }

    static readonly string[] sections =
    {
        "桌面歌词",
        "歌词样式",
        "歌词同步",
        "人声校准",
        "播放与歌词源",
        "游戏模式",
        "通用与关于"
    };
    StackPanel group;
    void Card(int page, string title, string note = "")
    {
        AddCard("Page" + page, title, note);
    }

    void StyleCard(int tab, string title, string note = "")
    {
        AddCard("Style" + tab, title, note);
    }

    void AddCard(string container, string title, string note)
    {
        var body = (StackPanel)panel.FindName(container);
        group = new StackPanel();
        body.Children.Add(new Border { Style = (Style)panel.FindResource("card"), Child = group });
        group.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        if (note != "")
            Note(note);
    }

    void Note(string s)
    {
        group.Children.Add(new TextBlock { Text = s, Foreground = Ink("#ADC1D3"), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 5) });
    }

    WrapPanel Row()
    {
        var p = new WrapPanel
        {
            Margin = new Thickness(0, 9, 0, 3)
        };
        group.Children.Add(p);
        return p;
    }

    Button Btn(Panel p, string title, Action action)
    {
        var b = new Button
        {
            Content = title,
            Padding = new Thickness(11, 7, 11, 7),
            Margin = new Thickness(0, 0, 7, 5)
        };
        b.Click += (s, e) =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                MessageBox.Show(panel, ex.Message, "浮光歌词");
            }
        };
        p.Children.Add(b);
        return b;
    }

    void Apply(bool deferSave = false)
    {
        cache.Clear();
        shapes.Clear();
        DropTiles();
        wraps.Clear();
        measured = null;
        scrollLine = null;
        Topmost = !B("normal");
        if (strip != null)
            strip.Topmost = Topmost;
        ResizeLyrics();
        InvalidateVisual();
        RefreshPreview();
        if (deferSave) SaveSoon();
        else Save();
    }

    void ApplyRange(string key)
    {
        // Frequency and geometry sliders do not change any lyric glyphs.
        if (key.StartsWith("wave", StringComparison.Ordinal) || key.StartsWith("bar", StringComparison.Ordinal) || key == "bands")
        {
            RefreshSpectrum();
            InvalidateVisual();
            SaveSoon();
            return;
        }
        if (updateType != null) updateType();
        Apply(true);
    }

    Action updateType;
    void Put(string k, string value)
    {
        opts[k] = value;
        if (k == "off") tray.Sync();
        if (k == "noLog") ConfigureLog();
        if (k == "cpuBoard") SetBoardRenderer();
        if (k == "fps") dueAt = 0;
        if (k == "noDirect")
        {
            opts["directChoice"] = "1";
            retry = -1;
            nextSessionPoll = 0;
        }
        if (k == "noDirect" && B(k) && clock != null)
        {
            clock.Dispose();
            clock = null;
            retry = -1;
        }
        if (updateType != null)
            updateType();
        Apply();
        if (k == "translate" || k == "noNetease")
            EnsureTranslation();
    }

    WrapPanel Flags(string labels)
    {
        var row = Row();
        foreach (var pair in labels.Split('|'))
        {
            var a = pair.Split(' ');
            string k = a[0].TrimStart('!');
            bool inverse = a[0][0] == '!';
            var c = new CheckBox
            {
                Content = a[1],
                IsChecked = (k == "simulate" ? N(k, 1) != 0 : B(k)) != inverse,
                Margin = new Thickness(0, 3, 22, 6)
            };
            updateType += () => c.IsChecked = (k == "simulate" ? N(k, 1) != 0 : B(k)) != inverse;
            if (k == "simulate")
                updateType += () =>
                {
                    c.IsEnabled = !B("plain");
                    c.Opacity = B("plain") ? .5 : 1;
                };
            c.Click += (s, e) => Put(k, (c.IsChecked == true) != inverse ? "1" : "0");
            row.Children.Add(c);
        }
        return row;
    }

    void Choice(string k, string label, string names)
    {
        var row = Row();
        row.Children.Add(new TextBlock { Text = label, Width = 98, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 5) });
        var buttons = new List<Button>();
        Action sync = () =>
        {
            for (int j = 0; j < buttons.Count; j++)
            {
                bool on = j == (k == "align" ? Anchor : N(k, 0));
                if (k == "align" && j == 0)
                    buttons[j].Visibility = B("rotate") ? Visibility.Collapsed : Visibility.Visible;
                buttons[j].Background = Ink(on ? "#85E7D3" : "#303B4B");
                buttons[j].Foreground = Ink(on ? "#10282E" : "#EEF5FA");
            }
        };
        foreach (string str in names.Split('|'))
        {
            int i = buttons.Count;
            buttons.Add(Btn(row, str, () =>
            {
                Put(k, i.ToString());
                sync();
            }));
        }

        sync();
        if (k == "align")
            updateType += sync;
    }

    DockPanel Range(string k, string label, int initial, int min, int max, string unit = "", int step = 1)
    {
        var p = new DockPanel
        {
            Margin = new Thickness(0, 11, 0, 4)
        };
        group.Children.Add(p);
        if (k == "fan")
            updateType += () => p.Visibility = B("rotate") ? Visibility.Visible : Visibility.Collapsed;
        p.Children.Add(new TextBlock { Text = label, Width = 126 });
        var v = new TextBlock
        {
            Style = (Style)panel.FindResource("value")
        };
        DockPanel.SetDock(v, Dock.Right);
        p.Children.Add(v);
        var bar = new Slider
        {
            Minimum = min,
            Maximum = max,
            TickFrequency = step,
            Value = N(k, initial)
        };
        v.Text = bar.Value + unit;
        bool syncing = false;
        if (k == "trSize" || k == "otherSize" || k == "trOtherSize" || k == "trWeight")
            updateType += () =>
            {
                syncing = true;
                bar.Value = k == "trWeight" ? TrWeight : k == "otherSize" ? OtherSize : k == "trOtherSize" ? TrOtherSize : TrSize;
                syncing = false;
            };
        bar.ValueChanged += (s, e) =>
        {
            v.Text = bar.Value + unit;
            if (syncing) return;
            opts[k] = ((int)bar.Value).ToString();
            ApplyRange(k);
        };
        ResetThumb(bar, () =>
        {
            // Removing the override also restores inherited sizes and weights.
            opts.Remove(k);
            syncing = true;
            bar.Value = initial;
            syncing = false;
            ApplyRange(k);
        });
        p.Children.Add(bar);
        return p;
    }

    Action repaintDots;
    void Palette(string fields)
    {
        var p = Row();
        foreach (var pair in fields.Split('|'))
        {
            var a = pair.Split(' ');
            var dot = new Border
            {
                CornerRadius = new CornerRadius(7),
                Width = 14,
                Height = 14,
                Margin = new Thickness(0, 0, 7, 0),
                BorderThickness = new Thickness(1),
                BorderBrush = Ink("#8895A6")
            };
            Action paint = () =>
            {
                dot.Background = Ink(V(a[0], a[2]));
                dot.ToolTip = V(a[0], a[2]);
            };
            paint();
            repaintDots += paint;
            var b = Btn(p, "", () =>
            {
                using (var picker = new F.ColorDialog
                {
                    FullOpen = true,
                    Color = System.Drawing.ColorTranslator.FromHtml(V(a[0], a[2]))
                }

                )
                    if (picker.ShowDialog() == F.DialogResult.OK)
                    {
                        Put(a[0], "#" + (picker.Color.ToArgb() & 0xffffff).ToString("X6"));
                        paint();
                    }
            });
            var inner = new StackPanel
            {
                Orientation = Orientation.Horizontal
            };
            inner.Children.Add(dot);
            inner.Children.Add(new TextBlock { Text = a[1] });
            b.Content = inner;
        }
    }

    Image preview;
    readonly List<Line> examples = Line.Parse("[00:00.00]浮光 · 桌面歌词\\n[00:03.00]听见风从窗边吹过，光落在琴键上\\n[00:07.00]旋律向远方流淌\\n[00:10.00]下一段旅程".Replace("\\n", "\n"));
    readonly List<Line> layoutExamples = Line.Parse(
        "[00:00.00]清晨的风吹过长街\n[00:01.00]云朵越过窗台\n[00:02.00]听见树叶轻轻摇摆\n" +
        "[00:03.00]一路追着光的方向\n[00:04.00]听见风从窗边吹过，光落在琴键上\n" +
        "[00:05.00]旋律向远方流淌\n[00:06.00]暮色渐渐铺开\n[00:07.00]星光映在水面\n[00:08.00]迎接下一段旅程");
    void RefreshPreview()
    {
        if (preview == null)
            return;
        var v = new DrawingVisual();
        bool layout = ((ListBox)panel.FindName("StyleTabs")).SelectedIndex == 3;
        int count = layout ? rows : 3;
        var sample = layout ? layoutExamples : examples;
        int focus = layout ? (N("vertical", 0) == 1 ? 0 : N("vertical", 0) == 2 ? count - 1 : (count - 1) / 2) : 1;
        int first = Math.Max(0, Math.Min(sample.Count - count, sample.Count / 2 - focus));
        double w = layout ? Width : Math.Max(320, Math.Min(Width, 740));
        double h = LayoutHeight(sample, w, count, B("translate") || PreviewTranslation);
        using (var dc = v.RenderOpen())
        {
            var card = new RectangleGeometry(new Rect(0, 0, w, h), 14, 14);
            dc.PushClip(card);
            dc.DrawGeometry(Brushes.Transparent, null, card);
            ComposeRows(dc, sample, layout ? first + focus : 1, 5100, 0, w, h, count, true);
            dc.Pop();
        }

        preview.Source = new DrawingImage(v.Drawing);
    }

    TextBlock mediaState, waveState, gameState, translationHint;
    Image waveView;
    Border swatch;
    TextBlock StatusLine()
    {
        var label = new TextBlock
        {
            Foreground = Ink("#87E6D2"),
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 5, 0, 5)
        };
        return label;
    }

    void RefreshStudio()
    {
        if (logState != null && logState.IsVisible)
            logState.Text = !log.Enabled ? "已停止记录" : log.Failed ? "写入失败，请检查磁盘空间和目录权限" :
                string.IsNullOrEmpty(lastSummary) ? "记录中 · 等待播放统计" : lastSummary;
        if (translationHint != null)
        {
            translationHint.Visibility = B("translate") ? Visibility.Visible : Visibility.Collapsed;
            if (B("translate") && translationHint.IsVisible)
                translationHint.Text = TranslationStatus();
        }

        if (mediaState != null && mediaState.IsVisible)
        {
            swatch.Background = Ink(art == null ? color : Tone(0));
            string hex = art == null ? "无封面" : Tone(0).Remove(1, 2);
            mediaState.Text = demo ? "滚动预览" : key == "" ? WaitingPlayer : "封面 " + hex + "   ·   " + (trackLength > 0 ? StampTime(trackLength) : "时长未知") + "   ·   " + (canSeek ? "支持跳转" : "进度只读");
        }

        if (gameState != null && gameState.IsVisible)
            gameState.Text = !B("game") ? "游戏模式已关闭" : gaming ? "已应用游戏设置" : "正在等待匹配的前台应用";
        if (spectrum == null || samplePeak <= 0) RefreshSpectrum();
    }

    void RefreshSpectrum()
    {
        if (!SpectrumPreviewVisible) return;
        int n = N("bands", 96);
        bool active = WaveEnabled && samplePeak >= 0;
        string target = SpectrumTarget();
        string label = target == "" ? "系统输出" : target + ".exe";
        waveState.Text = !B("wave") ? "频谱已关闭" : !WaveEnabled ? "已暂停" :
            target == null ? (N("waveSource", 0) == 1 ? "等待识别播放器，也可手动指定程序" : "请选择程序") :
            label + "   ·   " + (!active ? (spectrum == null ? "连接中" : spectrum.Status) :
                samplePeak < .0001 ? "当前静音" : "峰值 " + (20 * Math.Log10(samplePeak)).ToString("F1") + " dBFS");
        var visual = new DrawingVisual();
        bool markers = B("peakLine");
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRoundedRectangle(Ink("#101921"), null, new Rect(0, 0, 520, 70), 10, 10);
            var brush = Ink(B("waveArt") && art != null ? Tone(N("waveTint", -35)) : V("waveColor", "#7FD4FF"));
            double step = 500.0 / n, width = step * N("barWidth", 45) / 100;
            for (int i = 0; i < n; i++)
            {
                double h = active ? Math.Max(2, levels[i] * 54) : 2;
                double x = 10 + (i + .5) * step - width / 2;
                dc.DrawRoundedRectangle(brush, null, new Rect(x, 62 - h, width, h), 2, 2);
                if (active && markers && maxima[i] > .001)
                    dc.DrawRectangle(brush, null, new Rect(x, 58 - maxima[i] * 54, width, 2));
            }
        }

        waveView.Source = new DrawingImage(visual.Drawing);
    }

    void Studio()
    {
        repaintDots = null;
        Card(0, "显示与位置");
        Flags("!off 显示桌面歌词|!normal 总在最前|idle 无曲目时隐藏");
        var p = Row();
        Btn(p, "移动到屏幕中央", () =>
        {
            var r = SystemParameters.WorkArea;
            Left = r.Left + (r.Width - Width) / 2;
            Top = r.Top + (r.Height - Height) / 2;
            Save();
        });
        Btn(p, "多行滚动设置 →", () =>
        {
            ((ListBox)panel.FindName("Navigation")).SelectedIndex = 1;
            ((ListBox)panel.FindName("StyleTabs")).SelectedIndex = 3;
        });
        Btn(p, "锁定 / 解锁", () =>
        {
            Lock(!locked);
            Save();
        });
        preview = (Image)panel.FindName("TypePreview");
        RefreshPreview();
        group = (StackPanel)panel.FindName("FontSettings");
        Range("weight", "原文字重", 700, 100, 900, "", 100);
        AdjacentTypography(false);
        StyleCard(0, "歌词高亮");
        Flags("!plain 逐词高亮");
        Flags("simulate 没有逐词时间时均匀高亮");
        StyleCard(1, "译文显示", "预览使用双语示例。开启后，有译文的歌曲会在原文下方显示译文。");
        Flags("translate 显示译文");
        translationHint = StatusLine();
        group.Children.Add(translationHint);
        var trTools = Row();
        Btn(trTools, "重新获取译文", () =>
        {
            if (key == "" || demo || !online || B("noNetease"))
            {
                MessageBox.Show("请先播放歌曲，并开启联网匹配和网易云来源。");
                return;
            }

            if (File.Exists(Sidecar(PathFor(key), ".translation")))
            {
                MessageBox.Show("已使用手动导入的译文。如需替换，请重新导入。");
                return;
            }

            EnsureTranslation(true);
        });
        Btn(trTools, "导入译文", ImportTranslation);
        updateType += () => trTools.Visibility = B("translate") ? Visibility.Visible : Visibility.Collapsed;
        FrameworkElement trColors, trScaling;
        TranslationStyle(out trColors, out trScaling);
        StyleCard(3, "对齐与长句");
        Choice("align", "水平对齐", "居中|靠左|靠右");
        Choice("vertical", "当前行位置", "居中|顶部|底部");
        Choice("fit", "超长歌词", "横向跟随|自动缩小|自动换行");
        Flags("rotate 相邻行扇形排列");
        Range("fan", "每行旋转角度", 3, 1, 10, "°");
        Note("扇形排列时前后行沿左侧或右侧展开，当前行保持水平。");
        StyleCard(2, "背景与封面取色");
        Flags("glass 常驻背景|glassArt 背景随封面|coverColor 高亮随封面");
        Range("tint", "高亮取色明暗", 0, -70, 70, "%");
        StyleCard(2, "原文与轮廓");
        Btn(Row(), "设置译文颜色 →", () => OpenTranslationStyle(trColors));
        Palette("current 当前行 #FFFFFF|other 其他行 #D0DFE6|outline 描边 #0C0F19|shadowColor 阴影 #000000");
        var presets = Row();
        foreach (var dark in new[]
        {
            false,
            true
        }

        )
            Btn(presets, dark ? "深色文字" : "浅色文字", () =>
            {
                opts["current"] = dark ? "#151823" : "#FFFFFF";
                opts["other"] = dark ? "#354052" : "#D0DFE6";
                opts["outline"] = dark ? "#F4F8FA" : "#0C0F19";
                repaintDots();
                Apply();
            });
        Range("stroke", "描边宽度", 16, 0, 60, " ×0.1");
        Range("shadow", "阴影不透明度", 40, 0, 100, "%");
        StyleCard(4, "刷新率", "仅在歌词变化时重绘。实际帧率受屏幕刷新率和系统负载影响。");
        Choice("fps", "帧率上限", "自动|30|60|90|120");
        Flags("cpuBoard 词板使用软件渲染");
        Note("游戏占用显卡时可尝试软件渲染，建议上限 60 FPS。此选项只影响桌面歌词，可能增加 CPU 占用。");
        StyleCard(4, "暂停与恢复", "可保留封面、进度或控制键。鼠标移入词板后按设定时间恢复。");
        Flags("pause 暂停后隐藏歌词|restore 悬停时显示");
        Range("pauseSec", "隐藏延迟", 60, 0, 180, " 秒");
        Range("restoreMs", "悬停等待", 1000, 0, 3000, " ms", 100);
        Flags("cutArt 隐藏封面|cutInfo 隐藏曲目信息|cutMedia 隐藏播放按钮|cutBar 隐藏进度|cutViz 隐藏频谱");
        StyleCard(4, "缩放与滚动");
        Btn(Row(), "设置译文缩放 →", () => OpenTranslationStyle(trScaling));
        Range("scale", "当前行缩放", 100, 75, 145, "%");
        Flags("matchScale 相邻行同步缩放");
        var neighborScale = Range("neighbor", "相邻行缩放", 72, 45, 100, "%");
        updateType += () => neighborScale.Visibility = B("matchScale") ? Visibility.Collapsed : Visibility.Visible;
        updateType();
        Range("fade", "每行淡化幅度", 11, 0, 45, "%");
        Range("blur", "每行模糊增量", 0, 0, 30, " ×0.1");
        Range("maxBlur", "模糊上限", 22, 0, 60, " ×0.1");
        Choice("ease", "滚动曲线", "柔和|匀速|快速落位");
        Flags("still 停用换行滚动");
        StyleCard(5, "歌曲信息", "封面和媒体操作依赖播放器提供的系统媒体会话。");
        var statePanel = Row();
        swatch = new Border
        {
            Width = 18,
            Height = 18,
            CornerRadius = new CornerRadius(9),
            Margin = new Thickness(0, 0, 9, 0)
        };
        statePanel.Children.Add(swatch);
        mediaState = StatusLine();
        statePanel.Children.Add(mediaState);
        Flags("info 显示歌曲信息|!noCover 封面|!noTitle 歌名|!noArtist 歌手");
        Choice("infoPos", "显示位置", "顶部|底部");
        Choice("emptyPos", "无歌词时位置", "顶部|底部|居中");
        Choice("coverSide", "封面位置", "左侧|右侧");
        Choice("metaAlign", "文字对齐", "靠左|居中|靠右");
        Palette("metaColor 曲目信息 #FFFFFF");
        StyleCard(6, "播放控制", "控制条与悬停工具栏分开显示。开启常驻后，锁定时仍显示控制条。只有播放器支持时，才可点击进度条跳转。");
        Flags("media 启用控制条|alwaysMedia 常驻控制条|clickLocked 锁定时允许点击");
        Flags("!noPrev 上一首|!noPlay 播放或暂停|!noNext 下一首|!noProgress 进度条");
        Choice("mediaPos", "控制条位置", "底部|顶部");
        Choice("mediaSide", "控制条对齐", "右侧|左侧|居中");
        Flags("buttonArt 按钮随封面|progressArt 进度随封面");
        Range("clickWait", "防误触等待", 600, 0, 2000, " ms", 100);
        StyleCard(7, "实时音频频谱", "从左到右显示低频至高频。指定程序时仅分析该进程及其子进程，无法采集时暂停。浏览器无法区分标签页。");
        Choice("waveSource", "采集来源", "系统输出|跟随播放器|网易云|QQ 音乐|指定程序");
        var appRow = Row();
        Btn(appRow, "选择程序…", () =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "应用程序|*.exe", Title = "选择要采集的程序（按安装位置区分同名程序）" };
            if (dialog.ShowDialog(panel) == true)
            {
                opts["wavePathKey"] = SpectrumCapture.ProgramKey(dialog.FileName);
                Put("waveExe", Path.GetFileNameWithoutExtension(dialog.FileName));
            }
        });
        var selected = StatusLine();
        appRow.Children.Add(selected);
        Action showSource = () =>
        {
            appRow.Visibility = N("waveSource", 0) == 4 ? Visibility.Visible : Visibility.Collapsed;
            selected.Text = V("waveExe", "") == "" ? "未选择" : V("waveExe", "") + ".exe";
        };
        updateType += showSource;
        showSource();
        waveView = new Image
        {
            Height = 76,
            Margin = new Thickness(0, 8, 0, 2)
        };
        group.Children.Add(waveView);
        waveState = StatusLine();
        group.Children.Add(waveState);
        Flags("wave 启用频谱|peakLine 峰值标记|waveArt 频谱随封面");
        Choice("wavePos", "频谱位置", "底部|顶部|中间");
        Choice("waveHidden", "无控制条时", "不变|底部|顶部|中间");
        Choice("direction", "频谱方向", "向上|向下|双向");
        Choice("smooth", "电平响应", "柔和|直接|缓慢");
        Palette("waveColor 频谱 #7FD4FF");
        Range("waveTint", "频谱取色明暗", -35, -75, 75, "%");
        Range("waveY", "垂直偏移", 0, -150, 150, " px");
        Range("waveWidth", "频谱宽度", 100, 20, 100, "%");
        Range("bands", "柱数", 96, 12, 160);
        Range("barWidth", "柱宽", 45, 10, 100, "%");
        Range("barHeight", "最大高度", 64, 8, 180, " px");
        Range("barMin", "最小高度", 4, 0, 12, " px");
        Range("waveAlpha", "频谱不透明度", 30, 5, 100, "%");
        Range("waveSpeed", "刷新率", 24, 2, 120, " Hz");
        Note("显示刷新率受屏幕和系统合成速度限制。双击滑块圆点可恢复默认值。");
        Range("waveGain", "灵敏度", 100, 10, 400, "%");
        Card(5, "识别游戏", "填写进程名，用英文逗号分隔。仅在所列应用位于前台时生效，离开时恢复原设置。");
        gameState = StatusLine();
        group.Children.Add(gameState);
        Field("games", "例如 game.exe, demo.exe");
        Flags("game 启用游戏模式|full 全屏应用也启用");
        Card(5, "进入游戏时");
        Flags("autoLock 自动锁定|hideGlass 隐藏背景|disableMedia 禁用控制|pauseWave 暂停频谱|hideInfo 隐藏歌曲信息|hideCover 仅隐藏封面|hideMeta 仅隐藏信息文字");
        Range("gameAlpha", "词板不透明度", 78, 5, 100, "%");
        UpdateCard();
        LogCard();
        Card(6, "启动与维护");
        var auto = new CheckBox
        {
            Content = "登录 Windows 后启动浮光歌词",
            Margin = new Thickness(0, 10, 0, 10)
        };
        group.Children.Add(auto);
        const string run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        try
        {
            using (var x = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(run))
                auto.IsChecked = x != null && x.GetValue("LumaLyrics") != null;
        }
        catch
        {
            auto.IsEnabled = false;
        }

        auto.Click += (s, e) =>
        {
            try
            {
                using (var x = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(run))
                {
                    if (auto.IsChecked == true)
                        x.SetValue("LumaLyrics", "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\"");
                    else
                        x.DeleteValue("LumaLyrics", false);
                }
            }
            catch (Exception ex)
            {
                auto.IsChecked = auto.IsChecked != true;
                MessageBox.Show(ex.Message);
            }
        };
        Btn(Row(), "打开数据目录", () => System.Diagnostics.Process.Start(dir));
        Card(6, "浮光歌词    ·    v" + ReleaseVersion, "Windows x64   ·   单实例运行\n播放进度来自 Windows 媒体会话或网易云直读。人声校准需使用带模型的可选构建。\n\n部分网易云进度读取逻辑参考 AF-Media-Bar。第三方许可见安装目录 Support\\licenses 或便携包 licenses。");
        Card(4, "匹配与缓存", "网易云直读会只读访问 cloudmusic 进程的播放进度。启用 lrc.cx 会向该服务发送歌名和歌手。来源设置用于新匹配。手动导入的原文和译文独立保存。");
        Flags("!noNetease 网易云音乐|!noLrc LRCLIB|cx lrc.cx|clean 简化歌名|!noDirect 网易云直读");
        Choice("order", "优先来源", "网易云|LRCLIB|lrc.cx");
        Choice("filename", "导出文件名", "歌手 - 歌名|歌名 - 歌手|歌名");
        Range("limit", "网络缓存上限", 200, 20, 1000, " 首", 20);
        var tools = Row();
        Btn(tools, "重新匹配", () =>
        {
            if (!demo && key != "" && online)
                LoadTrack(trackLength, true);
            else
                MessageBox.Show("请先播放歌曲并打开联网匹配。");
        });
        Btn(tools, "导入译文", ImportTranslation);
        Btn(tools, "导出歌词", ExportLyrics);
        Card(4, "手动修正匹配", "输入备用歌名或歌手，仅用于当前歌曲的联网查找。留空恢复原信息。");
        var query = new TextBox
        {
            Padding = new Thickness(8),
            Margin = new Thickness(0, 4, 0, 4),
            ToolTip = "歌名"
        };
        var by = new TextBox
        {
            Padding = new Thickness(8),
            ToolTip = "歌手"
        };
        group.Children.Add(new TextBlock { Text = "歌名" });
        group.Children.Add(query);
        group.Children.Add(new TextBlock { Text = "歌手" });
        group.Children.Add(by);
        string captured = key;
        Action loadQuery = () =>
        {
            captured = key;
            query.Text = by.Text = "";
            if (key == "" || demo)
                return;
            try
            {
                var values = File.ReadAllLines(Sidecar(PathFor(key), ".query"));
                if (values.Length > 1)
                {
                    query.Text = values[0];
                    by.Text = values[1];
                }
            }
            catch
            {
            }
        };
        loadQuery();
        query.IsVisibleChanged += (s, e) =>
        {
            if (query.IsVisible && captured != key)
                loadQuery();
        };
        Btn(Row(), "记住并匹配", () =>
        {
            if (demo || key == "" || captured != key || !online)
            {
                MessageBox.Show("请开启联网匹配，并在播放当前歌曲时重新打开设置。");
                return;
            }

            File.WriteAllLines(Sidecar(PathFor(key), ".query"), new[] { query.Text.Trim(), by.Text.Trim() });
            LoadTrack(trackLength, true);
        });
    }

    void Field(string k, string tip)
    {
        Note(tip);
        var box = new TextBox
        {
            Text = V(k, ""),
            Padding = new Thickness(8),
            Background = Ink("#303B4B"),
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0)
        };
        group.Children.Add(box);
        box.TextChanged += (s, e) => Put(k, box.Text);
    }
}
