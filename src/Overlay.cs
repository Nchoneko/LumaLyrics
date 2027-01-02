using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Diagnostics;
using F = System.Windows.Forms;

partial class Luma
{
    int rows = 3, gap = 9, transition = 310;
    double Step
    {
        get
        {
            return size * 1.48 * Math.Max(1, N("scale", 100) / 100.0) + gap;
        }
    }

    Window strip;
    Button toggle;
    readonly Stopwatch pointerClock = Stopwatch.StartNew();
    long entered = -1, leaveAt, shadeUntil;
    bool moving;
    double Shade(long now)
    {
        if (locked || now >= shadeUntil)
            return 0;
        return Math.Max(.15, Math.Min(.88, (bg == 0 ? 52 : bg) / 100.0)) * Math.Min(1, (shadeUntil - now) / 260.0);
    }

    void ResizeLyrics()
    {
        Height = Math.Ceiling(Math.Min(SystemParameters.WorkArea.Height, LayoutHeight(lines, Width, rows, B("translate") && translations.Count > 0) + InfoHeight));
        if (IsLoaded && Top + Height > SystemParameters.WorkArea.Bottom && Top >= SystemParameters.WorkArea.Top && Top < SystemParameters.WorkArea.Bottom)
            Top = Math.Max(SystemParameters.WorkArea.Top, SystemParameters.WorkArea.Bottom - Height - 12);
        InvalidateVisual();
    }

    void ChangedLock()
    {
        entered = -1;
        leaveAt = 0;
        shadeUntil = locked ? 0 : pointerClock.ElapsedMilliseconds + 5000;
        if (strip != null)
            strip.Hide();
        InvalidateVisual();
    }

    StackPanel stripGroup;
    Border stripShell;
    Button plusHalf, minusHalf, stripPrev, stripPlay, stripNext;
    bool? shownPlaying;

    void ShowBoard(bool show)
    {
        if (demo && !show) Preview();
        if (strip != null) strip.Hide();
        entered = -1;
        Put("off", show ? "0" : "1");
        if (!show) tray.ShowBalloonTip(1800, "桌面歌词已隐藏", "右键托盘图标，选择“显示桌面歌词”可恢复。", F.ToolTipIcon.Info);
    }

    void OpenPage(int index)
    {
        strip.Hide();
        entered = -1;
        Settings();
        if (index >= 0) ((ListBox)panel.FindName("Navigation")).SelectedIndex = index;
    }

    static void Describe(Button button, string tip)
    {
        button.ToolTip = tip;
        System.Windows.Automation.AutomationProperties.SetName(button, tip);
    }

    Button StripButton(string icon, string tip, Action action, bool text = false)
    {
        var face = new FrameworkElementFactory(typeof(Border));
        face.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
        face.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background")
        { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        face.AppendChild(presenter);
        var button = new Button
        {
            Template = new ControlTemplate(typeof(Button)) { VisualTree = face },
            Width = text ? 48 : 34, Height = 34, Margin = new Thickness(1, 0, 1, 0),
            FontFamily = new FontFamily(text ? "Segoe UI" : "Segoe MDL2 Assets"),
            FontSize = text ? 13 : 17, FontWeight = text ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = Brushes.White, Background = Brushes.Transparent, Content = icon,
            Cursor = System.Windows.Input.Cursors.Hand, Focusable = false
        };
        Describe(button, tip);
        ToolTipService.SetInitialShowDelay(button, 280);
        ToolTipService.SetShowOnDisabled(button, true);
        button.MouseEnter += (s, e) =>
        {
            button.Background = Ink(locked ? "#60202A35" : "#28FFFFFF");
            button.Foreground = locked ? Brushes.White : Ink("#92F6DD");
        };
        button.MouseLeave += (s, e) => { button.Background = Brushes.Transparent; button.Foreground = Brushes.White; };
        button.Click += (s, e) => action();
        stripGroup.Children.Add(button);
        return button;
    }

    void StripDivider()
    {
        stripGroup.Children.Add(new Border { Width = 1, Height = 16, Margin = new Thickness(4, 0, 4, 0),
            Background = Ink("#38FFFFFF") });
    }

    void MakeStrip()
    {
        stripGroup = new StackPanel { Orientation = Orientation.Horizontal };
        stripShell = new Border { CornerRadius = new CornerRadius(13), Child = stripGroup,
            BorderThickness = new Thickness(1) };
        strip = new Window
        {
            Title = "浮光歌词 · 操作", Owner = this, WindowStyle = WindowStyle.None,
            AllowsTransparency = true, ShowActivated = false, ShowInTaskbar = false,
            Topmost = Topmost, ResizeMode = ResizeMode.NoResize, Background = Brushes.Transparent,
            Content = stripShell, SizeToContent = SizeToContent.Manual
        };
        StripButton("\uE8D6", "播放与歌词源", () => OpenPage(4));
        plusHalf = StripButton("+0.5s", "本曲歌词提前 0.5 秒", () => SetSongDelay(songDelay + 500), true);
        minusHalf = StripButton("−0.5s", "本曲歌词延后 0.5 秒", () => SetSongDelay(songDelay - 500), true);
        StripDivider();
        stripPrev = StripButton("\uE892", "上一首", () => Command(0, 0));
        stripPlay = StripButton("\uE768", "播放", () => Command(1, 0));
        stripNext = StripButton("\uE893", "下一首", () => Command(2, 0));
        StripDivider();
        StripButton("\uE713", "打开设置", () => OpenPage(-1));
        toggle = StripButton("\uE72E", "锁定桌面歌词并穿透鼠标", () => { Lock(!locked); Save(); });
        StripButton("\uE711", "隐藏桌面歌词", () => ShowBoard(false));
    }

    void SyncStrip()
    {
        if (locked) return;
        bool playable = !demo && key != "";
        plusHalf.IsEnabled = playable && songDelay < 5000;
        minusHalf.IsEnabled = playable && songDelay > -5000;
        stripPrev.IsEnabled = playable && canPrev;
        stripPlay.IsEnabled = playable && canToggle;
        stripNext.IsEnabled = playable && canNext;
        bool playing = speed > 0;
        if (shownPlaying != playing)
        {
            shownPlaying = playing;
            stripPlay.Content = playing ? "\uE769" : "\uE768";
            Describe(stripPlay, playing ? "暂停" : "播放");
        }
        foreach (UIElement item in stripGroup.Children)
            item.Opacity = item.IsEnabled ? 1 : .36;
    }

    void PrepareStrip()
    {
        foreach (UIElement item in stripGroup.Children)
            item.Visibility = !locked || item == toggle ? Visibility.Visible : Visibility.Collapsed;
        bool media = !Gaming("disableMedia") && !(pausedHidden && B("cutMedia"));
        if (!locked)
        {
            stripPrev.Visibility = media && !B("noPrev") ? Visibility.Visible : Visibility.Collapsed;
            stripPlay.Visibility = media && !B("noPlay") ? Visibility.Visible : Visibility.Collapsed;
            stripNext.Visibility = media && !B("noNext") ? Visibility.Visible : Visibility.Collapsed;
            stripGroup.Children[3].Visibility = stripPrev.Visibility == Visibility.Collapsed &&
                stripPlay.Visibility == Visibility.Collapsed && stripNext.Visibility == Visibility.Collapsed ?
                Visibility.Collapsed : Visibility.Visible;
        }
        stripShell.Background = locked ? Brushes.Transparent : Ink("#E51B242C");
        stripShell.BorderBrush = locked ? Brushes.Transparent : Ink("#32FFFFFF");
        stripShell.Padding = locked ? new Thickness(1) : new Thickness(6, 4, 6, 4);
        toggle.Background = Brushes.Transparent;
        toggle.Foreground = Brushes.White;
        toggle.Content = locked ? "\uE785" : "\uE72E";
        toggle.FontSize = locked ? 22 : 17;
        toggle.Effect = locked ? new System.Windows.Media.Effects.DropShadowEffect
            { BlurRadius = 4, ShadowDepth = 1, Opacity = .95, Color = Colors.Black } : null;
        Describe(toggle, locked ? "解锁桌面歌词" : "锁定桌面歌词并穿透鼠标");
        SyncStrip();
    }

    void Hover()
    {
        if (HideBoard || Gaming("autoLock") || !IsVisible || moving || WindowState == WindowState.Minimized)
        {
            if (strip != null)
                strip.Hide();
            return;
        }

        var pos = F.Cursor.Position;
        Point cursor = PointFromScreen(new Point(pos.X, pos.Y));
        UpdateHover(cursor, pointerClock.ElapsedMilliseconds);
    }

    void UpdateHover(Point cursor, long now)
    {
        if (shadeUntil > 0 && now >= shadeUntil - 270)
        {
            InvalidateVisual();
            if (now >= shadeUntil)
                shadeUntil = 0;
        }

        bool inside = cursor.X >= 0 && cursor.X <= ActualWidth && cursor.Y >= 0 && cursor.Y <= ActualHeight;
        bool visible = strip != null && strip.IsVisible;
        bool onStrip = visible && (strip.IsMouseOver || new Rect(strip.Left - 5, strip.Top - 5, strip.ActualWidth + 10, strip.ActualHeight + 15).Contains(new Point(cursor.X + Left, cursor.Y + Top)));
        if (!inside && !onStrip)
        {
            entered = -1;
            if (visible && now >= leaveAt)
                strip.Hide();
            return;
        }

        leaveAt = now + 420;
        if (entered < 0)
            entered = now;
        if (visible)
        {
            SyncStrip();
            return;
        }
        if (now - entered < (locked ? 1000 : 160))
            return;
        if (strip == null)
            MakeStrip();
        strip.Topmost = Topmost;
        PrepareStrip();
        var screen = F.Screen.FromPoint(F.Cursor.Position).WorkingArea;
        var mat = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
        var origin = mat.Transform(new Point(screen.Left, screen.Top));
        var edge = mat.Transform(new Point(screen.Right, screen.Bottom));
        stripShell.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var sz = stripShell.DesiredSize;
        strip.Width = Math.Ceiling(sz.Width);
        strip.Height = Math.Ceiling(sz.Height);
        double center = locked ? Left + Math.Max(18, Math.Min(Width - 18, cursor.X)) : Left + Width / 2;
        strip.Left = Math.Max(origin.X, Math.Min(edge.X - sz.Width, center - sz.Width / 2));
        double above = Top - sz.Height - 2, below = Top + Height + 2;
        if (controls != null && controls.IsVisible)
        {
            if (controls.Top < Top) above -= controls.Height;
            else below += controls.Height;
        }
        strip.Top = above >= origin.Y ? above : below + sz.Height <= edge.Y ? below : origin.Y;
        strip.Show();
        strip.UpdateLayout();
        if (SystemParameters.ClientAreaAnimation) strip.BeginAnimation(OpacityProperty, Tween(.15, 1, 125));
    }

    void PaintRows(DrawingContext d, int i, double t)
    {
        if (lines.Count == 0)
        {
            Draw(d, hint, 25, InfoTop + (Height - InfoHeight) / 2, null, t);
            return;
        }

        bool hasTitle = ShowTitleRow;
        if (hasTitle && i < 0)
            i = 0;
        double offset = 0;
        if (!B("still") && i >= 0 && !(hasTitle && i == 0) && rows > 1 && transition > 0 && Now() - seekAt >= transition)
        {
            double duration = transition;
            if (i + 1 < lines.Count)
                duration = Math.Min(duration, Math.Max(1, (lines[i + 1].t - lines[i].t) * .7));
            double k = Math.Max(0, Math.Min(1, (t - lines[i].t) / duration));
            offset = N("ease", 0) == 1 ? 1 - k : N("ease", 0) == 2 ? Math.Pow(1 - k, 3) : 1 - k * k * (3 - 2 * k);
        }

        d.PushTransform(new TranslateTransform(0, InfoTop));
        ComposeRows(d, lines, i, t, offset, Width, Height - InfoHeight, rows, false);
        d.Pop();
    }
}
