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
            case "weight": return Math.Max(100, Math.Min(900, n));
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
            case "waveSpeed": return Math.Max(2, Math.Min(30, n));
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
        "字体与颜色",
        "歌词同步",
        "人声校准",
        "播放与歌词源",
        "显示与动效",
        "歌曲与控制",
        "音乐波形",
        "游戏模式",
        "通用与关于"
    };
    StackPanel group;
    void Card(int page, string title, string note = "")
    {
        var body = (StackPanel)panel.FindName("Page" + page);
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

    void Apply()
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
        Save();
    }

    Action updateType;
    void Put(string k, string value)
    {
        opts[k] = value;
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

    void Flags(string labels)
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
            if (k == "translate")
                updateType += () => c.IsChecked = B("translate");
            if (k == "noDirect")
                updateType += () => c.IsChecked = !B("noDirect");
            if (k == "off")
                updateType += () => c.IsChecked = !B("off");
            if (k == "simulate")
                updateType += () =>
                {
                    c.IsEnabled = !B("plain");
                    c.Opacity = B("plain") ? .5 : 1;
                };
            c.Click += (s, e) => Put(k, (c.IsChecked == true) != inverse ? "1" : "0");
            row.Children.Add(c);
        }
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

    void Range(string k, string label, int initial, int min, int max, string unit = "", int step = 1)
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
        bar.ValueChanged += (s, e) =>
        {
            v.Text = bar.Value + unit;
            Put(k, ((int)bar.Value).ToString());
        };
        p.Children.Add(bar);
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
    void RefreshPreview()
    {
        if (preview == null)
            return;
        var v = new DrawingVisual();
        double w = Math.Max(320, Math.Min(Width, 740)), h = Math.Max(128, LayoutHeight(examples, w, 3, true));
        using (var dc = v.RenderOpen())
        {
            var card = new RectangleGeometry(new Rect(0, 0, w, h), 14, 14);
            dc.PushClip(card);
            dc.DrawGeometry(new LinearGradientBrush(Color.FromRgb(31, 75, 83), Color.FromRgb(40, 35, 66), 25), null, card);
            ComposeRows(dc, examples, 1, 5100, 0, w, h, 3, true);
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
        if (waveState == null || !waveState.IsVisible)
            return;
        bool active = WaveEnabled && !HideBoard;
        waveState.Text = !B("wave") ? "波形已关闭" : !active ? "已暂停" : !outputReady ? "未取得输出电平" : levels[159] < .004 ? "当前静音" : "正在采样   ·   " + Math.Round(levels[159] * levels[159] * 100) + "% 峰值";
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRoundedRectangle(Ink("#101921"), null, new Rect(0, 0, 520, 70), 10, 10);
            var brush = Ink(B("waveArt") && art != null ? Tone(35) : V("waveColor", "#7FD4FF"));
            for (int i = 0; i < 72; i++)
            {
                double h = active ? Math.Max(2, Math.Min(56, levels[88 + i] * 92)) : 2;
                dc.DrawRoundedRectangle(brush, null, new Rect(10 + i * 7, 35 - h / 2, 4, h), 2, 2);
            }
        }

        waveView.Source = new DrawingImage(visual.Drawing);
    }

    void Studio()
    {
        repaintDots = null;
        Card(0, "词板开关");
        Flags("!off 显示桌面歌词|!normal 总在最前|idle 空闲隐藏");
        var p = Row();
        Btn(p, "移动到屏幕中央", () =>
        {
            var r = SystemParameters.WorkArea;
            Left = r.Left + (r.Width - Width) / 2;
            Top = r.Top + (r.Height - Height) / 2;
            Save();
        });
        Btn(p, "切换锁定", () =>
        {
            Lock(!locked);
            Save();
        });
        updateType = null;
        preview = (Image)panel.FindName("TypePreview");
        RefreshPreview();
        Card(1, "歌词排版");
        Flags("rotate 歌词旋转|translate 显示译文|!plain 逐词高亮");
        Flags("simulate 无逐词时间时按句长均匀点亮");
        Choice("align", "水平对齐", "居中|靠左|靠右");
        Choice("vertical", "当前行位置", "居中|顶部|底部");
        Choice("fit", "超长歌词", "横向跟随|自动缩小|自动换行");
        Range("weight", "字重", 700, 100, 900, "", 100);
        Range("fan", "相邻句旋转", 3, 1, 10, "°");
        Note("开启旋转后，前后句沿对齐边展开，当前句保持水平。字重取决于字体支持的字形。");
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

            if (File.Exists(PathFor(key) + ".translation"))
            {
                MessageBox.Show("已使用手动导入的译文。如需替换，请重新导入。");
                return;
            }

            EnsureTranslation(true);
        });
        Btn(trTools, "导入译文", ImportTranslation);
        updateType += () => trTools.Visibility = B("translate") ? Visibility.Visible : Visibility.Collapsed;
        updateType();
        var page = (StackPanel)panel.FindName("Page1");
        var layout = page.Children[page.Children.Count - 1];
        page.Children.Remove(layout);
        page.Children.Insert(0, layout);
        Card(1, "配色与轮廓");
        Flags("coverColor 封面取色|glass 常驻背景|glassArt 背景随封面");
        Range("tint", "封面明暗", 0, -70, 70, "%");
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
        Range("shadow", "阴影浓度", 40, 0, 100, "%");
        Card(5, "刷新率", "仅在歌词变化时重绘。实际帧率受屏幕刷新率和系统负载影响。");
        Choice("fps", "帧率上限", "自动|30|60|90|120");
        Flags("cpuBoard 词板使用软件渲染");
        Note("游戏占用显卡时可尝试软件渲染，建议上限 60 FPS。此选项只影响桌面歌词，可能增加 CPU 占用。");
        Card(5, "暂停与恢复", "可保留封面、进度或控制键。鼠标移入词板后按设定时间恢复。");
        Flags("pause 暂停隐藏歌词|restore 悬停恢复");
        Range("pauseSec", "暂停后隐藏", 60, 0, 180, " 秒");
        Range("restoreMs", "悬停等待", 1000, 0, 3000, " ms", 100);
        Flags("cutArt 隐藏封面|cutInfo 隐藏曲目信息|cutMedia 隐藏控件|cutBar 隐藏进度|cutViz 隐藏波形");
        Card(5, "行间层次");
        Range("scale", "当前行缩放", 100, 75, 145, "%");
        Range("neighbor", "相邻行缩放", 72, 45, 100, "%");
        Range("fade", "逐行变淡", 11, 0, 45, "%");
        Range("blur", "逐行模糊", 0, 0, 30, " ×0.1");
        Range("maxBlur", "模糊上限", 22, 0, 60, " ×0.1");
        Choice("ease", "换行曲线", "柔和|匀速|快速落位");
        Flags("still 关闭滚动动画");
        Card(6, "正在播放", "封面和媒体操作依赖播放器提供的系统媒体会话。");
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
        Choice("emptyPos", "缺少歌词时", "顶部|底部|居中");
        Choice("coverSide", "封面位置", "左侧|右侧");
        Choice("metaAlign", "文字对齐", "靠左|居中|靠右");
        Palette("metaColor 曲目信息 #FFFFFF");
        Card(6, "播放控制", "允许锁定时操作会让控制区接收鼠标点击。播放器开放跳转权限时，可点击进度条切换时间。");
        Flags("media 启用控制条|alwaysMedia 常驻|clickLocked 锁定时允许点击");
        Flags("!noPrev 上一首|!noPlay 播放暂停|!noNext 下一首|!noProgress 进度条");
        Choice("mediaPos", "控制条位置", "底部|顶部");
        Choice("mediaSide", "按钮位置", "右侧|左侧|居中");
        Flags("buttonArt 按钮随封面|progressArt 进度随封面");
        Range("clickWait", "防误触等待", 600, 0, 2000, " ms", 100);
        Card(7, "实时波形", "读取默认输出的电平变化，绘制滚动波形。无需麦克风，不保存音频。");
        waveView = new Image
        {
            Height = 76,
            Margin = new Thickness(0, 8, 0, 2)
        };
        group.Children.Add(waveView);
        waveState = StatusLine();
        group.Children.Add(waveState);
        Flags("wave 启用波形|peakLine 峰值标记|waveArt 封面取色");
        Choice("wavePos", "位置", "底部|顶部|中间");
        Choice("waveHidden", "无控制条时", "不变|底部|顶部|中间");
        Choice("direction", "方向", "向上|向下|双向");
        Choice("smooth", "平滑", "柔和|直接|缓慢");
        Palette("waveColor 波形 #7FD4FF");
        Range("waveTint", "封面明暗", -35, -75, 75, "%");
        Range("waveY", "垂直偏移", 0, -150, 150, " px");
        Range("waveWidth", "波形宽度", 100, 20, 100, "%");
        Range("bands", "柱数", 96, 12, 160);
        Range("barWidth", "柱宽", 45, 10, 100, "%");
        Range("barHeight", "最大高度", 64, 8, 180, " px");
        Range("barMin", "最小高度", 4, 0, 12, " px");
        Range("waveAlpha", "透明度", 30, 5, 100, "%");
        Range("waveSpeed", "每秒采样数", 24, 2, 30);
        Card(8, "识别游戏", "填写进程名，用英文逗号分隔。仅在所列应用位于前台时生效，离开时恢复原设置。");
        gameState = StatusLine();
        group.Children.Add(gameState);
        Field("games", "例如 game.exe, demo.exe");
        Flags("game 启用游戏模式|full 全屏应用也启用");
        Card(8, "进入游戏时");
        Flags("autoLock 自动锁定|hideGlass 隐藏背景|disableMedia 禁用控制|pauseWave 暂停波形|hideInfo 隐藏歌曲信息|hideCover 仅隐藏封面|hideMeta 仅隐藏信息文字");
        Range("gameAlpha", "词板不透明度", 78, 5, 100, "%");
        UpdateCard();
        LogCard();
        Card(9, "启动与维护");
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
        Card(9, "浮光歌词    ·    v" + ReleaseVersion, "Windows x64   ·   单实例运行\n播放进度来自 Windows 媒体会话或网易云直读。人声校准需使用带模型的可选构建。\n\n部分网易云进度读取逻辑参考 AF-Media-Bar。第三方许可见随附的 licenses 目录。");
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
                var values = File.ReadAllLines(PathFor(key) + ".query");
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

            File.WriteAllLines(PathFor(key) + ".query", new[] { query.Text.Trim(), by.Text.Trim() });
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
