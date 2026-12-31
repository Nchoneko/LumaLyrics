using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

partial class Luma
{
    string playerChoice = "";
    int playerEpoch;
    static string PlayerId(string app)
    {
        string name = app.ToLowerInvariant();
        if (name.Contains("cloudmusic") || name.Contains("neteasemusic") || name.Contains("网易云音乐"))
            return "netease";
        if (name.Contains("qqmusic") || name.Contains("qq音乐") || name.Contains("qq music"))
            return "qq";
        return "app:" + app;
    }

    static string PlayerName(string id)
    {
        switch (id)
        {
            case "":
                return "自动跟随";
            case "netease":
                return "网易云音乐";
            case "qq":
                return "QQ 音乐";
            default:
                return id.StartsWith("app:") ? id.Substring(4) : id;
        }
    }

    string WaitingPlayer
    {
        get
        {
            return playerChoice == "" ? "等待播放器" : "等待 " + PlayerName(playerChoice);
        }
    }

    static T ChooseSession<T>(string choice, T current, IEnumerable<T> sessions, Func<T, string> app)
        where T : class
    {
        if (choice == "" || current != null && PlayerId(app(current)) == choice)
            return current;
        return sessions.FirstOrDefault(s => PlayerId(app(s)) == choice);
    }

    Session SelectedSession()
    {
        var current = manager.GetCurrentSession();
        if (playerChoice == "")
            return current;
        return ChooseSession(playerChoice, current, manager.GetSessions(), s => s.SourceAppUserModelId);
    }

    void ClearPlayer()
    {
        playerEpoch++;
        version++;
        SelectTrack("");
        lines.Clear();
        titleRow = false;
        title = artist = source = "";
        nextSessionPoll = 0;
        lastInfo = -1000;
        retry = -1;
        pendingUntil = 0;
        anchor = speed = correction = 0;
        rawPos = -1;
        held = false;
        quietSince = -1;
        peak = -1;
        mode = WaitingPlayer;
        hint = mode + "   ·   右键设置";
        dirty = "";
    }

    Action BindPlayers()
    {
        var list = (ListBox)panel.FindName("Players");
        var status = (TextBlock)panel.FindName("ConnectedPlayer");
        bool updating = false;
        DateTime next = DateTime.MinValue;
        Action show = () =>
        {
            status.Text = demo ? "预览中" : source == "" ? WaitingPlayer : "当前 · " + PlayerName(PlayerId(source));
            status.ToolTip = status.Text;
        };
        list.SelectionChanged += (s, e) =>
        {
            if (updating || list.SelectedItem == null)
                return;
            var id = (string)((ListBoxItem)list.SelectedItem).Tag;
            if (id == playerChoice)
                return;
            playerChoice = id;
            demo = false;
            ClearPlayer();
            Save();
            show();
            Poll();
        };
        Action refresh = () =>
        {
            if (!list.IsVisible)
                return;
            show();
            if (DateTime.UtcNow < next)
                return;
            next = DateTime.UtcNow.AddSeconds(1);
            var ids = new List<string>
            {
                "",
                "netease",
                "qq"
            };
            try
            {
                if (manager != null)
                    foreach (var item in manager.GetSessions())
                    {
                        var id = PlayerId(item.SourceAppUserModelId);
                        if (!ids.Contains(id))
                            ids.Add(id);
                    }
            }
            catch
            {
            }

            if (!ids.Contains(playerChoice))
                ids.Add(playerChoice);
            if (ids.SequenceEqual(list.Items.Cast<ListBoxItem>().Select(x => (string)x.Tag)))
                return;
            updating = true;
            try
            {
                list.Items.Clear();
                foreach (var id in ids)
                    list.Items.Add(new ListBoxItem { Tag = id, ToolTip = PlayerName(id), Content = new TextBlock { Text = PlayerName(id), MaxWidth = 300, TextTrimming = TextTrimming.CharacterEllipsis } });
                list.SelectedIndex = ids.IndexOf(playerChoice);
            }
            finally
            {
                updating = false;
            }
        };
        list.IsVisibleChanged += (s, e) =>
        {
            next = DateTime.MinValue;
            refresh();
        };
        return refresh;
    }
}
