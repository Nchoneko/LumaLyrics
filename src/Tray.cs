using System;
using System.Threading;
using F = System.Windows.Forms;

partial class Luma
{
    // Explorer notifications, menu layout and painting must never wait for the lyric dispatcher.
    sealed class TrayHost : IDisposable
    {
        readonly Luma owner;
        readonly Thread thread;
        volatile F.ContextMenuStrip menu;
        F.NotifyIcon icon;
        volatile bool stopping;
        int state;
        public bool Ready { get { return menu != null && !stopping; } }

        public TrayHost(Luma window)
        {
            owner = window;
            Sync();
            thread = new Thread(Run) { Name = "LumaLyrics.Tray", IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        // Only called on the WPF thread. Publish both labels as one snapshot.
        public void Sync()
        {
            Volatile.Write(ref state, (owner.B("off") ? 1 : 0) | (owner.locked ? 2 : 0));
        }

        void Dispatch(Action action)
        {
            if (stopping) return;
            owner.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!stopping && owner.IsLoaded) action();
            }));
        }

        void Run()
        {
            try
            {
                using (var stream = typeof(Luma).Assembly.GetManifestResourceStream("Luma.ico"))
                using (var image = new System.Drawing.Icon(stream, F.SystemInformation.SmallIconSize))
                using (var popup = new F.ContextMenuStrip { ShowImageMargin = false })
                using (var notify = new F.NotifyIcon { Text = "浮光歌词 · 左键设置，右键菜单", Icon = image })
                {
                    icon = notify;
                    popup.Items.Add("打开设置", null, (s, e) => Dispatch(owner.Settings));
                    bool hidden = false, locked = false;
                    var board = popup.Items.Add("隐藏桌面歌词", null, (s, e) =>
                    {
                        bool show = hidden;
                        Dispatch(() => owner.ShowBoard(show));
                    });
                    var pin = popup.Items.Add("锁定桌面歌词", null, (s, e) =>
                    {
                        bool next = !locked;
                        Dispatch(() => { owner.Lock(next); owner.Save(); });
                    });
                    popup.Items.Add("-");
                    popup.Items.Add("退出", null, (s, e) => Dispatch(owner.Close));
                    popup.Opening += (s, e) =>
                    {
                        int current = Volatile.Read(ref state);
                        hidden = (current & 1) != 0;
                        locked = (current & 2) != 0;
                        board.Text = hidden ? "显示桌面歌词" : "隐藏桌面歌词";
                        pin.Text = locked ? "解锁桌面歌词" : "锁定桌面歌词";
                    };
                    // Create the native window and measure text before the first right-click.
                    var handle = popup.Handle;
                    popup.PerformLayout();
                    popup.GetPreferredSize(System.Drawing.Size.Empty);
                    notify.ContextMenuStrip = popup;
                    notify.MouseClick += (s, e) =>
                    {
                        if (e.Button == F.MouseButtons.Left) Dispatch(owner.Settings);
                    };
                    notify.Visible = !selfTesting;
                    menu = popup;
                    if (!stopping) F.Application.Run();
                    menu = null;
                    notify.Visible = false;
                }
            }
            catch (Exception ex) { owner.log.Fault("tray", ex); }
            finally { menu = null; }
        }

        public void Post(Action<F.ContextMenuStrip> action)
        {
            var popup = menu;
            if (popup == null) return;
            try { popup.BeginInvoke(new Action(() => action(popup))); }
            catch (InvalidOperationException) { } // Window is being destroyed.
        }

        public void ShowMenu()
        {
            var position = F.Cursor.Position;
            Post(popup => popup.Show(position));
        }

        public void ShowBalloonTip(int duration, string title, string body, F.ToolTipIcon kind)
        {
            Post(popup => icon.ShowBalloonTip(duration, title, body, kind));
        }

        public void Dispose()
        {
            if (stopping) return;
            stopping = true;
            Post(popup => { popup.Close(); F.Application.ExitThread(); });
            thread.Join(1000);
        }
    }
    TrayHost tray;
}
