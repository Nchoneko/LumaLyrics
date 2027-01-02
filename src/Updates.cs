using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

partial class Luma
{
    const string Project = "https://github.com/Nchoneko/LumaLyrics";
    const string Latest = "https://api.github.com/repos/Nchoneko/LumaLyrics/releases/latest";
    static readonly HttpClient updates = new HttpClient
    {
        Timeout = TimeSpan.FromSeconds(60),
        MaxResponseContentBufferSize = 16777216
    };

    [DataContract]
    class Asset
    {
        [DataMember] public string name;
        [DataMember] public string digest;
        [DataMember] public long size;
    }

    [DataContract]
    class Release
    {
        [DataMember(IsRequired = true)] public string tag_name;
        [DataMember(IsRequired = true)] public bool prerelease { get; set; }
        [DataMember(IsRequired = true)] public bool draft { get; set; }
        [DataMember] public Asset[] assets;

        public bool NewerThan(string current)
        {
            Version version;
            if (draft || prerelease || !Regex.IsMatch(tag_name ?? "", @"\Av[0-9]+\.[0-9]+\.[0-9]+\z")
                || !Version.TryParse(tag_name.Substring(1), out version))
                throw new InvalidDataException();
            return version > new Version(current);
        }

        public Asset Standard()
        {
            string file = "Luma-" + tag_name.Substring(1) + ".exe";
            var asset = (assets ?? new Asset[0]).SingleOrDefault(a => a.name == file);
            if (asset == null || asset.size <= 0 || asset.size > updates.MaxResponseContentBufferSize ||
                !Regex.IsMatch(asset.digest ?? "", @"\Asha256:[0-9a-f]{64}\z"))
                throw new InvalidDataException();
            return asset;
        }
    }

    static async Task<byte[]> FetchUpdate(string url)
    {
        using (var request = new HttpRequestMessage(HttpMethod.Get, url))
        {
            request.Headers.UserAgent.ParseAdd("LumaLyrics/" + ReleaseVersion);
            using (var response = await updates.SendAsync(request).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                if (response.RequestMessage.RequestUri.Scheme != Uri.UriSchemeHttps)
                    throw new InvalidDataException();
                return await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            }
        }
    }

    static async Task<Release> LatestRelease()
    {
        var bytes = await FetchUpdate(Latest).ConfigureAwait(false);
        using (var input = new MemoryStream(bytes))
            return (Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(input);
    }

    static void VerifyUpdate(Asset asset, byte[] bytes)
    {
        using (var sha = SHA256.Create())
        {
            string hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            if (bytes.Length != asset.size || asset.digest != "sha256:" + hash)
                throw new InvalidDataException();
        }
    }

    static async Task<byte[]> DownloadUpdate(Release release)
    {
        var asset = release.Standard();
        // Construct the URL locally. Release notes and external links are never executed.
        var bytes = await FetchUpdate(Project + "/releases/download/" + release.tag_name + "/" + asset.name).ConfigureAwait(false);
        VerifyUpdate(asset, bytes);
        return bytes;
    }

    Release available;
    bool updating;
    string updateState = "尚未检查";
    TextBlock updateLabel;
    Button checkButton, installButton;
    static FileStream pendingUpdate;
    const string ReadyPrefix = @"Local\LumaLyrics.Ready.";
    Window notesWindow;
    bool welcomed;

    static string Notes()
    {
        using (var input = typeof(Luma).Assembly.GetManifestResourceStream("CHANGELOG.md"))
        using (var reader = new StreamReader(input))
            return reader.ReadToEnd().Replace("\r", "");
    }

    async void WelcomeWhenReady(bool existing)
    {
        // Do not tell the updater that an inaccessible, tray-less process is ready.
        for (int i = 0; IsLoaded && !tray.Ready && i < 100; i++) await Task.Delay(50);
        if (!IsLoaded) return;
        if (!tray.Ready)
        {
            if (IsUpdateChild()) { Close(); return; }
            Settings();
            MessageBox.Show(panel, "托盘图标未能启动。请重新启动浮光歌词。", "浮光歌词");
            return;
        }
        Welcome(existing);
    }

    void Welcome(bool existing)
    {
        if (welcomed) return;
        welcomed = true;
        string flag = Environment.GetCommandLineArgs().FirstOrDefault(x => x.StartsWith("--updated="));
        Guid token;
        bool upgraded = flag != null && Guid.TryParseExact(flag.Substring(10), "N", out token);
        if (V("seenRelease", "") != ReleaseVersion)
        {
            if (existing || upgraded) ShowNotes();
            opts["seenRelease"] = ReleaseVersion;
            Save();
        }
        if (upgraded)
        {
            try
            {
                using (var ready = System.Threading.EventWaitHandle.OpenExisting(ReadyPrefix + flag.Substring(10)))
                    ready.Set();
            }
            catch (System.Threading.WaitHandleCannotBeOpenedException) { }
        }
    }

    void ShowNotes()
    {
        if (notesWindow != null)
        {
            notesWindow.WindowState = WindowState.Normal;
            notesWindow.Activate();
            return;
        }
        var content = new StackPanel { Margin = new Thickness(26, 0, 26, 14) };
        var view = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var layout = new DockPanel();
        var heading = new TextBlock { Text = "浮光歌词   /   更新日志", Foreground = Ink("#8CE7D3"),
            FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(26, 20, 0, 14) };
        var ok = new Button { Content = "知道了", Width = 106, Padding = new Thickness(8, 6, 8, 6),
            HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(24, 14, 24, 18),
            Background = Ink("#8CE7D3"), Foreground = Ink("#132D31"), BorderThickness = new Thickness(0), IsDefault = true };
        DockPanel.SetDock(heading, Dock.Top);
        DockPanel.SetDock(ok, Dock.Bottom);
        layout.Children.Add(heading);
        layout.Children.Add(ok);
        layout.Children.Add(view);
        foreach (string line in Notes().Split('\n'))
        {
            bool version = line.StartsWith("## ");
            if (!version && !line.StartsWith("- ")) continue;
            content.Children.Add(new TextBlock {
                Text = version ? "v" + line.Substring(3) : "•  " + line.Substring(2),
                FontSize = version ? 21 : 14, TextWrapping = TextWrapping.Wrap,
                FontWeight = version ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = Ink(version ? "#F5FAFF" : "#CCDBEB"),
                Margin = new Thickness(0, version ? 12 : 5, 0, 6)
            });
        }
        var window = new Window { Title = "浮光歌词 · 更新日志", Icon = Icon, Content = layout,
            Width = Math.Min(540, SystemParameters.WorkArea.Width), Height = Math.Min(530, SystemParameters.WorkArea.Height),
            WindowStartupLocation = WindowStartupLocation.CenterScreen, Background = Ink("#141C27"),
            FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI") };
        ThemeCaption(window);
        ok.Click += (s, e) => window.Close();
        window.Closed += (s, e) => notesWindow = null;
        notesWindow = window;
        window.Show();
    }

    void UpdateCard()
    {
        Card(6, "版本更新    ·    v" + ReleaseVersion, Project);
        var links = Row();
        Btn(links, "项目主页 ↗", () => Process.Start(Project));
        Btn(links, "更新日志", ShowNotes);
        Btn(links, "发布页面 ↗", () => Process.Start(Project + "/releases"));
        if (VoiceFiles.Enabled)
        {
            Note("本地人声版请从源码升级，以保留模型支持。");
            return;
        }
        Flags("updateCheck 启动时及每隔 24 小时检查稳定版");
        Note("仅向 GitHub 查询版本。确认后下载并校验，自动替换当前程序并重启。");
        var buttons = Row();
        checkButton = Btn(buttons, "检查更新", () => CheckUpdates(false));
        installButton = Btn(buttons, "更新并重启", InstallUpdate);
        updateLabel = StatusLine();
        group.Children.Add(updateLabel);
        ShowUpdate();
    }

    void ShowUpdate()
    {
        if (updateLabel == null) return;
        updateLabel.Text = offline ? "离线模式，已暂停检查更新" : updateState;
        checkButton.IsEnabled = !offline && !updating;
        installButton.Visibility = available == null ? Visibility.Collapsed : Visibility.Visible;
        installButton.IsEnabled = !offline && !updating;
    }

    void ScheduleUpdates()
    {
        if (offline || instanceTest || VoiceFiles.Enabled) return;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromDays(1) };
        timer.Tick += (s, e) => CheckUpdates(true);
        Closed += (s, e) => timer.Stop();
        timer.Start();
        CheckUpdates(true);
    }

    async void CheckUpdates(bool automatic)
    {
        if (offline || updating || VoiceFiles.Enabled || (automatic && !B("updateCheck"))) return;
        updating = true;
        updateState = "正在查询 GitHub Releases…";
        ShowUpdate();
        try
        {
            var release = await LatestRelease();
            if (!IsLoaded) return;
            available = null;
            if (release.NewerThan(ReleaseVersion))
            {
                release.Standard();
                available = release;
                updateState = "发现稳定版 " + release.tag_name;
                if (automatic && B("updateCheck"))
                    tray.ShowBalloonTip(5000, updateState, "打开设置 → 通用与关于，确认更新。", System.Windows.Forms.ToolTipIcon.Info);
            }
            else updateState = "当前已是最新稳定版  ·  " + DateTime.Now.ToString("HH:mm");
        }
        catch (InvalidDataException ex) { log.Fault("update", ex); updateState = "发布信息或校验值不完整，请查看发布页面。"; }
        catch (Exception ex) { log.Fault("update", ex); updateState = "无法检查更新，请检查网络或稍后重试。"; }
        finally { updating = false; ShowUpdate(); }
    }

    async void InstallUpdate()
    {
        if (updating || available == null || offline || VoiceFiles.Enabled) return;
        var release = available;
        updating = true;
        ShowUpdate();
        try
        {
            if (MessageBox.Show(panel, "是否下载 " + release.tag_name + "，校验成功后自动关闭当前浮光歌词并启动新版？\n\n设置将保留，旧程序会备份在程序目录下的 Support\\Backups。选择“否”将继续使用当前版本。",
                "更新浮光歌词", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            updateState = "正在下载并验证 " + release.tag_name + "…";
            ShowUpdate();
            var bytes = await DownloadUpdate(release);
            if (!IsLoaded) return;
            pendingUpdate = await Task.Run(() => StageUpdate(typeof(Luma).Assembly.Location, release.Standard(), bytes));
            if (!IsLoaded)
            {
                string temp = pendingUpdate.Name;
                pendingUpdate.Dispose();
                pendingUpdate = null;
                File.Delete(temp);
                return;
            }
            Close();
        }
        catch (InvalidDataException ex) { log.Fault("update", ex); updateState = "更新校验失败，已取消安装。"; }
        catch (UnauthorizedAccessException ex) { log.Fault("update", ex); updateState = "程序目录不可写。请从发布页面下载到可写目录。"; }
        catch (IOException ex) { log.Fault("update", ex); updateState = "无法写入更新，请检查磁盘空间和文件权限。"; }
        catch (Exception ex) { log.Fault("update", ex); updateState = "更新失败，请重试或从发布页面下载。"; }
        finally { updating = false; ShowUpdate(); }
    }

    // Keep a read handle open through the rename, so the staged bytes cannot be rewritten.
    static FileStream StageUpdate(string path, Asset asset, byte[] bytes)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        FileStream input = null;
        var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (output)
            {
                output.Write(bytes, 0, bytes.Length);
                output.Flush(true);
            }
            input = new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            using (var sha = SHA256.Create())
            {
                var digest = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
                if (input.Length != asset.size || asset.digest != "sha256:" + digest)
                    throw new InvalidDataException();
            }
            return input;
        }
        catch
        {
            if (input != null) input.Dispose();
            File.Delete(temp);
            throw;
        }
    }

    // Keep the final path read-locked until Windows has opened the verified image.
    static Process StartVerified(string path, string token, FileStream staged)
    {
        using (var installed = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var sha = SHA256.Create())
        {
            staged.Position = 0;
            if (installed.Length != staged.Length || !sha.ComputeHash(installed).SequenceEqual(sha.ComputeHash(staged)))
                throw new InvalidDataException("更新文件与已校验的内容不一致。");
            return Process.Start(new ProcessStartInfo(path, "--updated=" + token) { UseShellExecute = false });
        }
    }

    static void ReplaceAndStart(string path, FileStream staged)
    {
        string token = Guid.NewGuid().ToString("N");
        string folder = Path.Combine(Path.GetDirectoryName(path), "Support", "Backups");
        Directory.CreateDirectory(folder);
        string backup = Path.Combine(folder, Path.GetFileName(path) + "." + token + ".bak");
        string temp = staged.Name;
        using (var ready = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.ManualReset, ReadyPrefix + token))
        {
            File.Move(path, backup);
            bool moved = false;
            try
            {
                File.Move(temp, path);
                moved = true;
                using (var child = StartVerified(path, token, staged))
                {
                    for (int i = 0; i < 100; i++)
                    {
                        if (ready.WaitOne(200)) return;
                        if (child.HasExited) throw new IOException("新版在启动完成前退出。");
                    }
                }
            }
            catch
            {
                if (moved) File.Move(path, temp);
                File.Move(backup, path);
                throw;
            }
            // A slow or unresponsive process may still own the executable. Never overwrite it.
            MessageBox.Show("新版尚未确认启动，请检查托盘。旧版备份位于\n" + backup, "浮光歌词");
        }
    }

    static void RestartUpdated()
    {
        if (pendingUpdate == null) return;
        string temp = pendingUpdate.Name;
        try
        {
            using (pendingUpdate) ReplaceAndStart(typeof(Luma).Assembly.Location, pendingUpdate);
        }
        catch (Exception ex)
        {
            MessageBox.Show("更新未完成，请重新打开程序或从发布页面手动下载。\n" + ex.Message, "浮光歌词");
        }
        finally
        {
            try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
