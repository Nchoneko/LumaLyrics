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
    static byte[] pendingUpdate;

    void UpdateCard()
    {
        Card(9, "版本更新    ·    v" + ReleaseVersion, Project);
        var links = Row();
        Btn(links, "项目主页 ↗", () => Process.Start(Project));
        Btn(links, "版本记录 ↗", () => Process.Start(Project + "/releases"));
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
        catch (InvalidDataException) { updateState = "发布信息或校验值不完整，请查看版本记录。"; }
        catch (Exception) { updateState = "无法检查更新，请检查网络或稍后重试。"; }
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
            if (MessageBox.Show(panel, "下载 " + release.tag_name + " 并重启浮光歌词？设置将保留，原程序会备份在同一目录。",
                "更新浮光歌词", MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK) return;
            updateState = "正在下载并验证 " + release.tag_name + "…";
            ShowUpdate();
            var bytes = await DownloadUpdate(release);
            if (!IsLoaded) return;
            pendingUpdate = bytes;
            Close();
        }
        catch (InvalidDataException) { updateState = "更新校验失败，已取消安装。"; }
        catch (Exception) { updateState = "更新失败，请重试或从版本记录下载。"; }
        finally { updating = false; ShowUpdate(); }
    }

    // Called only after the UI exits and the single-instance mutex has been released.
    static void RestartUpdated()
    {
        if (pendingUpdate == null) return;
        string path = typeof(Luma).Assembly.Location;
        string backup = path + "." + Guid.NewGuid().ToString("N") + ".bak";
        string temp = backup + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                stream.Write(pendingUpdate, 0, pendingUpdate.Length);
            File.Move(path, backup);
            try
            {
                File.Move(temp, path);
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = false });
            }
            catch
            {
                if (File.Exists(path)) File.Move(path, temp);
                File.Move(backup, path);
                throw;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("无法安装更新，请从版本记录手动下载。\n" + ex.Message +
                (File.Exists(backup) ? "\n备份：" + backup : ""), "浮光歌词");
        }
        finally
        {
            try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
