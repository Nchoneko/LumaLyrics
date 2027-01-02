using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

partial class Luma
{
    // The name is shared with earlier releases, regardless of executable name or location.
    static string InstanceName
    {
        get { return @"Local\LumaLyrics.Desktop." + WindowsIdentity.GetCurrent().User.Value + (instanceTest ? ".Test" : ""); }
    }

    static bool TakeInstance(Mutex gate, int timeout)
    {
        try { return gate.WaitOne(timeout); }
        catch (AbandonedMutexException) { return true; }
    }

    static bool IsUpdateChild()
    {
        foreach (var arg in Environment.GetCommandLineArgs())
        {
            Guid token;
            if (!arg.StartsWith("--updated=", StringComparison.Ordinal) ||
                !Guid.TryParseExact(arg.Substring(10), "N", out token)) continue;
            EventWaitHandle signal;
            if (EventWaitHandle.TryOpenExisting(ReadyPrefix + token.ToString("N"), out signal))
            {
                signal.Dispose();
                return true;
            }
        }
        return false;
    }

    static void AlreadyRunning(string message)
    {
        MessageBox.Show(message, "浮光歌词", MessageBoxButton.OK, MessageBoxImage.Information,
            MessageBoxResult.OK, MessageBoxOptions.DefaultDesktopOnly);
    }

    delegate bool EnumCallback(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumCallback callback, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder text, int length);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder text, int length);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint message, IntPtr w, IntPtr l);

    static bool IsOlder(string running)
    {
        Version version;
        return Version.TryParse(running, out version) &&
            version < new Version(ReleaseVersion + ".0") && running != ReleaseVersion;
    }

    Window runningNotice;
    void Reopen()
    {
        if (panel == null)
        {
            Settings();
            return;
        }
        if (panel.WindowState == WindowState.Minimized) panel.WindowState = WindowState.Normal;
        panel.Activate();
        NotifyRunning();
    }

    void NotifyRunning()
    {
        if (runningNotice != null)
        {
            runningNotice.Activate();
            return;
        }
        var body = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
        body.Children.Add(new TextBlock { Text = "浮光歌词已在运行", FontSize = 18,
            FontWeight = FontWeights.SemiBold, Foreground = Ink("#8CE7D3") });
        body.Children.Add(new TextBlock { Text = "设置窗口已经打开，无需重复启动。",
            FontSize = 14, Foreground = Ink("#DFEBF6"), Margin = new Thickness(0, 8, 0, 0) });
        var notice = new Window
        {
            Title = "浮光歌词已在运行", Content = body, Icon = Icon,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, Topmost = true,
            ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight,
            Background = Ink("#141C27"), FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI")
        };
        ThemeCaption(notice);
        var dismiss = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        dismiss.Tick += (s, e) => notice.Close();
        notice.Closed += (s, e) => { dismiss.Stop(); runningNotice = null; };
        runningNotice = notice;
        notice.Show();
        dismiss.Start();
    }

    static bool CheckPrevious(Mutex gate, ref bool owner, EventWaitHandle handoff, EventWaitHandle wake)
    {
        bool child = IsUpdateChild();
        if (!child && handoff.WaitOne(0)) return false;
        var windows = new Dictionary<int, IntPtr>();
        EnumWindows((h, data) =>
        {
            var title = new StringBuilder(32);
            GetWindowText(h, title, title.Capacity);
            if (title.ToString() == "浮光歌词")
            {
                var className = new StringBuilder(256);
                GetClassName(h, className, className.Capacity);
                if (!className.ToString().StartsWith("HwndWrapper[", StringComparison.Ordinal)) return true;
                uint id;
                GetWindowThreadProcessId(h, out id);
                if (id != selfPid) windows[(int)id] = h;
            }
            return true;
        }, IntPtr.Zero);
        foreach (var pair in windows)
        {
            try
            {
                using (var p = Process.GetProcessById(pair.Key))
                {
                    var info = p.MainModule.FileVersionInfo;
                    if (info.ProductName != "浮光歌词") continue;
                    if (!IsOlder(info.FileVersion))
                    {
                        if (child) return false;
                        if (owner) return Duplicate(false);
                        wake.Set();
                        return false;
                    }
                    if (child || MessageBox.Show("浮光歌词 " + info.FileVersion +
                        " 已在运行。\n\n是否保存设置并关闭旧版，改用 v" + ReleaseVersion + "？",
                        "切换到新版浮光歌词", MessageBoxButton.YesNo, MessageBoxImage.Question,
                        MessageBoxResult.No) != MessageBoxResult.Yes) return false;
                    if (p.HasExited) continue;
                    uint id;
                    GetWindowThreadProcessId(pair.Value, out id);
                    if (id != pair.Key || !PostMessage(pair.Value, 0x0010, IntPtr.Zero, IntPtr.Zero) || !p.WaitForExit(8000))
                    {
                        AlreadyRunning("旧版尚未退出。请从托盘退出后再启动新版。");
                        return false;
                    }
                }
            }
            catch (ArgumentException) { continue; }
            catch (InvalidOperationException) { continue; }
            catch (System.ComponentModel.Win32Exception) { return Duplicate(child); }
        }
        if (!owner) owner = TakeInstance(gate, 250);
        if (owner && !child && handoff.WaitOne(0)) return false;
        if (!owner)
        {
            if (!child) wake.Set();
            return false;
        }
        return true;
    }

    static bool Duplicate(bool child)
    {
        if (!child) AlreadyRunning("浮光歌词已在运行。\n单击系统托盘中的浮光图标即可打开设置。");
        return false;
    }
}
