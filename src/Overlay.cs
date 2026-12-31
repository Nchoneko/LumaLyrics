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
        Height = Math.Ceiling(Math.Min(SystemParameters.WorkArea.Height, LayoutHeight(lines, Width, rows, translations.Count > 0) + InfoHeight));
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

    void MakeStrip()
    {
        var group = new StackPanel
        {
            Orientation = Orientation.Horizontal
        };
        var border = new Border
        {
            Background = Ink("#F019222F"),
            CornerRadius = new CornerRadius(12),
            Child = group,
            Padding = new Thickness(5)
        };
        strip = new Window
        {
            Title = "浮光歌词 · 操作",
            Owner = this,
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            ShowActivated = false,
            ShowInTaskbar = false,
            Topmost = true,
            ResizeMode = ResizeMode.NoResize,
            Background = Brushes.Transparent,
            Content = border,
            SizeToContent = SizeToContent.WidthAndHeight
        };
        Func<string, Button> add = s =>
        {
            var btn = new Button
            {
                Content = s,
                Cursor = System.Windows.Input.Cursors.Hand,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 13,
                Padding = new Thickness(12, 5, 12, 5),
                Margin = new Thickness(2),
                BorderThickness = new Thickness(0),
                Foreground = Ink("#10232B"),
                Background = Ink("#81E6D4")
            };
            group.Children.Add(btn);
            return btn;
        };
        toggle = add("解锁移动");
        toggle.Click += (s, e) =>
        {
            Lock(!locked);
            Save();
        };
        var configButton = add("设置");
        configButton.Click += (s, e) =>
        {
            strip.Hide();
            entered = -1;
            Settings();
        };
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
        if (visible || now - entered < (locked ? 1000 : 160))
            return;
        if (strip == null)
            MakeStrip();
        strip.Topmost = Topmost;
        toggle.Content = locked ? "解锁移动" : "锁定穿透";
        var screen = F.Screen.FromPoint(F.Cursor.Position).WorkingArea;
        var mat = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
        var origin = mat.Transform(new Point(screen.Left, screen.Top));
        var edge = mat.Transform(new Point(screen.Right, screen.Bottom));
        strip.Left = Math.Max(origin.X, Math.Min(edge.X - 182, Left + Width / 2 - 82));
        strip.Top = Math.Max(origin.Y, Math.Min(edge.Y - 48, Top - 48));
        strip.Show();
        strip.UpdateLayout();
        strip.Left = Math.Max(origin.X, Math.Min(edge.X - strip.ActualWidth, Left + (Width - strip.ActualWidth) / 2));
        strip.Top = Math.Max(origin.Y, Top - strip.ActualHeight - 3 - (controls != null && controls.IsVisible && controls.Top < Top ? 36 : 0));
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
