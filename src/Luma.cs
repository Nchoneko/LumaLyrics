using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Net.Http;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
using Windows.Media.Control;
using F = System.Windows.Forms;
using G = System.Globalization.CultureInfo;

[assembly: System.Reflection.AssemblyProduct("浮光歌词")]
[assembly: System.Reflection.AssemblyTitle("浮光歌词")]
[assembly: System.Reflection.AssemblyVersion(Luma.ReleaseVersion + ".0")]
[assembly: System.Reflection.AssemblyFileVersion(Luma.ReleaseVersion + ".0")]
[assembly: System.Reflection.AssemblyInformationalVersion(Luma.ReleaseVersion)]
class Line
{
    public double t;
    public string s = "";
    public List<Tuple<double, double, int, int>> words = new List<Tuple<double, double, int, int>>();
    int tail = -1;
    double tailTime;
    static double Stamp(Match m)
    {
        return int.Parse(m.Groups[1].Value) * 60000 + double.Parse(m.Groups[2].Value, G.InvariantCulture) * 1000;
    }

    public static List<Line> Parse(string raw)
    {
        var all = new List<Line>();
        var offset = Regex.Match(raw, @"(?i)\[offset:([+-]?\d+)\]");
        foreach (string a in raw.Split('\n'))
        {
            string b = a.Trim();
            var y = Regex.Match(b, @"^\[(\d+),\d+\]");
            if (y.Success)
            {
                var l = new Line
                {
                    t = double.Parse(y.Groups[1].Value)
                };
                foreach (Match m in Regex.Matches(b, @"\((\d+),(\d+)(?:,\d+)?\)(.*?)(?=\(\d+,\d+(?:,\d+)?\)|$)"))
                {
                    var v = m.Groups[3].Value;
                    l.words.Add(Tuple.Create(double.Parse(m.Groups[1].Value), double.Parse(m.Groups[2].Value), l.s.Length, v.Length));
                    l.s += v;
                }

                if (l.s.Length > 0)
                    all.Add(l);
                continue;
            }

            var tags = Regex.Matches(b, @"\[(\d+):(\d+(?:\.\d+)?)\]");
            if (tags.Count == 0)
                continue;
            var last = tags[tags.Count - 1];
            var body = b.Substring(last.Index + last.Length);
            foreach (Match tag in tags)
            {
                var l = new Line
                {
                    t = Stamp(tag)
                };
                var marks = Regex.Matches(body, @"<(\d+):(\d+(?:\.\d+)?)>");
                int i = 0;
                double start = l.t;
                foreach (Match m in marks)
                {
                    string v = body.Substring(i, m.Index - i);
                    if (v.Length > 0)
                        l.words.Add(Tuple.Create(start, Stamp(m) - start, l.s.Length, v.Length));
                    l.s += v;
                    start = Stamp(m);
                    i = m.Index + m.Length;
                }

                if (marks.Count > 0 && i < body.Length && !string.IsNullOrWhiteSpace(body.Substring(i)))
                {
                    l.tail = l.s.Length;
                    l.tailTime = start;
                }
                l.s += body.Substring(i);
                all.Add(l);
            }
        }

        double shift = offset.Success ? double.Parse(offset.Groups[1].Value) : 0;
        all = all.OrderBy(x => x.t).ToList();
        for (int index = 0; index < all.Count; ++index)
        {
            var l = all[index];
            if (l.tail >= 0)
            {
                double until = index + 1 < all.Count ? all[index + 1].t : l.tailTime + 900;
                double duration = Math.Max(1, Math.Min(2200, until - l.tailTime));
                l.words.Add(Tuple.Create(l.tailTime, duration, l.tail, l.s.Length - l.tail));
            }
            l.t -= shift;
            for (int j = 0; j < l.words.Count; j++)
            {
                var w = l.words[j];
                l.words[j] = Tuple.Create(w.Item1 - shift, w.Item2, w.Item3, w.Item4);
            }
        }

        return all;
    }
}

partial class Luma : Window
{
    internal const string ReleaseVersion = "0.0.13";
    [STAThread]
    static void Main()
    {
        System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;
        var app = new Application();
        if (Environment.GetCommandLineArgs().Contains("--test"))
        {
            var run = Path.Combine(Path.GetTempPath(), "LumaTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(run);
            Environment.CurrentDirectory = run;
            SelfTest();
            return;
        }

        using (var handoff = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.ManualReset, InstanceName + ".Updating"))
        {
            if (handoff.WaitOne(0) && !IsUpdateChild())
            {
                AlreadyRunning("浮光歌词正在更新，请稍后再试。");
                return;
            }
            RunSingle(app, handoff);
            if (pendingUpdate != null)
            {
                try { RestartUpdated(); }
                finally { handoff.Reset(); }
            }
        }
    }

    static readonly bool instanceTest = Environment.GetCommandLineArgs().Contains("--test-instance");
    static void RunSingle(Application app, System.Threading.EventWaitHandle handoff)
    {
        string name = InstanceName;
        using (var wake = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, name + ".Show"))
        using (var gate = new System.Threading.Mutex(false, name))
        {
            bool owner = TakeInstance(gate, 0);
            try
            {
                if (!instanceTest && !CheckPrevious(gate, ref owner, handoff, wake)) return;
                if (!owner)
                {
                    wake.Set();
                    return;
                }
                var main = new Luma();
                if (!instanceTest && !IsUpdateChild() && main.opts.Remove("off")) main.tray.Sync();
                // An explicit launch option can set the normal refresh cap after migrating a portable install.
                if (!instanceTest)
                {
                    foreach (var arg in Environment.GetCommandLineArgs().Skip(1))
                    {
                        int fps;
                        if (!arg.StartsWith("--fps=", StringComparison.Ordinal) || !int.TryParse(arg.Substring(6), out fps)) continue;
                        int index = Array.IndexOf(rates, fps);
                        if (index >= 0) main.opts["fps"] = index.ToString();
                    }
                }
                if (instanceTest)
                {
                    Directory.CreateDirectory("test-work");
                    main.demo = true;
                    main.Left = -20000;
                    var stop = new DispatcherTimer
                    {
                        Interval = TimeSpan.FromSeconds(6)
                    };
                    stop.Tick += (s, e) =>
                    {
                        stop.Stop();
                        File.WriteAllText("test-work/instance-" + Process.GetCurrentProcess().Id + ".txt", "windows=" + app.Windows.OfType<Window>().Count(w => w.Title.Contains("设置") && w.IsVisible) + " icon=" + (main.panel != null && main.panel.Icon != null && main.tray.Ready));
                        main.Close();
                    };
                    stop.Start();
                }

                System.Threading.RegisteredWaitHandle listener = null;
                main.Loaded += (sender, args) =>
                {
                    listener = System.Threading.ThreadPool.RegisterWaitForSingleObject(wake, (state, timeout) =>
                    {
                        main.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (main.IsLoaded)
                            {
                                main.Reopen();
                            }
                        }));
                    }, null, System.Threading.Timeout.Infinite, false);
                };
                try
                {
                    main.ConfigureLog();
                    AppDomain.CurrentDomain.UnhandledException += main.FatalLog;
                    app.Run(main);
                    main.log.Record("exit");
                }
                catch (Exception ex)
                {
                    main.log.Fault("run", ex);
                    throw;
                }
                finally
                {
                    AppDomain.CurrentDomain.UnhandledException -= main.FatalLog;
                    main.log.Dispose();
                    if (listener != null)
                        listener.Unregister(null);
                }
            }
            finally
            {
                if (pendingUpdate != null) handoff.Set();
                if (owner) gate.ReleaseMutex();
            }
        }
    }

    void LoadIcon()
    {
        using (var stream = typeof(Luma).Assembly.GetManifestResourceStream("Luma.ico"))
        {
            var decoder = new System.Windows.Media.Imaging.IconBitmapDecoder(stream, System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            Icon = decoder.Frames.OrderByDescending(f => f.PixelWidth).First();
        }
    }

    GlobalSystemMediaTransportControlsSessionManager manager;
    async Task Init()
    {
        manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
    }

    static readonly bool selfTesting = Environment.GetCommandLineArgs().Contains("--test");
    static bool offline = Environment.GetCommandLineArgs().Contains("--offline") || Environment.GetCommandLineArgs().Contains("--test");
    static HttpClient web = new HttpClient
    {
        Timeout = TimeSpan.FromSeconds(6),
        MaxResponseContentBufferSize = 4194304
    };
    static async Task<dynamic> Json(string url)
    {
        if (offline)
            throw new InvalidOperationException();
        var json = new JavaScriptSerializer();
        return json.DeserializeObject(await web.GetStringAsync(url));
    }

    static string Clean(string s)
    {
        return Regex.Replace(s.ToLowerInvariant(), @"[\s\p{P}]", "");
    }

    async Task<string> Lookup(string title, string artist, double duration)
    {
        if (B("noNetease") || !online || offline)
            return "";
        string fallback = "";
        if (PlayerId(source) == "netease")
        {
            fallback = await FromQueue(title, artist);
            if (fallback.Length > 0)
                return fallback;
            if (!online || B("noNetease"))
                return "";
        }

        try
        {
            dynamic data = await Json("https://music.163.com/api/search/get/web?type=1&limit=10&s=" + Uri.EscapeDataString(title + " " + artist));
            foreach (dynamic song in data["result"]["songs"])
            {
                if (Clean(song["name"]) != Clean(title))
                    continue;
                if (duration > 0 && Math.Abs((double)song["duration"] - duration) > 5000)
                    continue;
                bool ok = artist.Length == 0;
                foreach (dynamic a in song["artists"])
                    if (Clean(artist).Contains(Clean(a["name"])))
                        ok = true;
                if (!ok)
                    continue;
                if (!online || B("noNetease"))
                    return "";
                dynamic lyrics = await Json(LyricEndpoint + song["id"]);
                if (lyrics.ContainsKey("yrc") && lyrics["yrc"] != null)
                {
                    string y = lyrics["yrc"]["lyric"];
                    if (y != null && Line.Parse(y).Any(l => l.words.Count > 0))
                        return WithTranslation(y, lyrics);
                }

                fallback = WithTranslation(lyrics["lrc"]["lyric"], lyrics);
                break;
            }
        }
        catch
        {
        }

        if (!string.IsNullOrWhiteSpace(fallback))
            return fallback;
        return "";
    }

    static bool ArtistMatches(string expected, string actual)
    {
        if (string.IsNullOrWhiteSpace(expected)) return true;
        if (string.IsNullOrWhiteSpace(actual)) return false;
        if (Clean(expected) == Clean(actual)) return true;
        const string split = @"(?i)\s*(?:[,，、;/&＆]|\s+(?:feat\.?|ft\.?|featuring)\s+)\s*";
        var names = Regex.Split(expected, split).Select(Clean).Where(x => x.Length != 0);
        return names.Intersect(Regex.Split(actual, split).Select(Clean)).Any();
    }

    async Task<string> LrcLookup(string title, string artist, double duration)
    {
        if (B("noLrc") || !online || offline)
            return "";
        try
        {
            dynamic results = await Json("https://lrclib.net/api/search?track_name=" + Uri.EscapeDataString(title) + "&artist_name=" + Uri.EscapeDataString(artist));
            foreach (dynamic item in results)
            {
                var row = item as IDictionary<string, object>;
                if (row == null || !row.ContainsKey("syncedLyrics") || !row.ContainsKey("trackName") ||
                    Clean(Convert.ToString(row["trackName"])) != Clean(title) ||
                    !ArtistMatches(artist, row.ContainsKey("artistName") ? row["artistName"] as string : null)) continue;
                if (duration > 0 && (!row.ContainsKey("duration") ||
                    Math.Abs(Convert.ToDouble(row["duration"]) * 1000 - duration) >= 5000)) continue;
                string raw = row["syncedLyrics"] as string;
                if (Usable(raw)) return raw;
            }
        }
        catch
        {
        }

        return "";
    }

    List<Line> lines = new List<Line>();
    string key = "", hint = "等待播放   ·   右键设置", title = "", artist = "";
    int version;
    static string BareTitle(string value)
    {
        return Regex.Replace(value.Trim(), @"^(?:(?:曲名|歌名|歌曲名)\s*[:：]\s*)+", "");
    }

    string Caption
    {
        get
        {
            var name = BareTitle(title);
            return name.Length == 0 ? "" : "曲名：" + name;
        }
    }

    bool titleRow;
    void DetectTitle()
    {
        titleRow = false;
        if (lines.Count == 0 || string.IsNullOrWhiteSpace(title))
            return;
        string first = BareTitle(lines[0].s), name = Clean(BareTitle(title));
        if (name.Length == 0)
            return;
        if (Clean(first) == name)
        {
            titleRow = true;
            return;
        }

        string[] parts = Regex.Split(first, @"\s+[-–—|]\s+");
        if (parts.Length == 2 && artist.Length > 0)
            titleRow = (Clean(parts[0]) == name && Clean(parts[1]) == Clean(artist)) || (Clean(parts[1]) == name && Clean(parts[0]) == Clean(artist));
    }

    string PathFor(string id)
    {
        using (var hash = System.Security.Cryptography.SHA256.Create())
            return TrackPath(BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(id))) + ".lrc");
    }

    static readonly Regex trackName = new Regex(
        @"\A[0-9A-F]{2}(?:-[0-9A-F]{2}){31}\.(?:lrc(?:\.manual(?:\.[0-9]{18})?|\.query|\.translation)?|offset|voice1)\z");
    static readonly HashSet<string> legacyTracks = new HashSet<string>();
    static string tracksRoot;

    static void OrganizeTracks()
    {
        legacyTracks.Clear();
        tracksRoot = dir;
        try
        {
            string folder = Path.Combine(dir, "Tracks");
            Directory.CreateDirectory(folder);
            if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) return;
            var files = Directory.GetFiles(dir, "??-*");
            tracksRoot = folder;
            foreach (string file in files)
            {
                string name = Path.GetFileName(file);
                if (!trackName.IsMatch(name)) continue;
                string target = Path.Combine(folder, name);
                // Never reactivate an older offset or manual import after a user resets it.
                if (File.Exists(target))
                {
                    try { File.Move(file, target + "." + Guid.NewGuid().ToString("N") + ".previous"); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    continue;
                }
                try { File.Move(file, target); }
                catch (IOException) { legacyTracks.Add(name); }
                catch (UnauthorizedAccessException) { legacyTracks.Add(name); }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static string TrackPath(string name)
    {
        return Path.Combine(legacyTracks.Contains(name) ? dir : tracksRoot, name);
    }

    static string Sidecar(string path, string suffix)
    {
        return TrackPath(Path.GetFileName(path) + suffix);
    }

    async void LoadTrack(double duration, bool refresh = false)
    {
        int n = ++version;
        translationStatus = "";
        var previous = lines;
        var priorTranslations = translations;
        if (!refresh)
        {
            lines = new List<Line>();
            translations = new List<Line>();
        }
        hint = Caption + "   ·   匹配歌词中";
        try
        {
            var path = PathFor(key);
            var parsed = await ReadLyrics(path, duration, refresh, n);
            if (n != version)
                return;
            if (refresh && parsed.Count == 0) throw new InvalidDataException();
            translations = new List<Line>();
            lines = parsed;
            if (log.Enabled) log.Record("lyrics count=" + lines.Count + " timed=" + lines.Count(l => l.words.Count > 0));
            SplitBilingual();
            DetectTitle();
            if (lines.Count > 0) ReadTranslations(path);
            else ResizeLyrics();
            EnsureTranslation();
            InvalidateVisual();
        }
        catch (Exception ex)
        {
            if (n != version) return;
            log.Fault("lyrics", ex);
            if (!refresh)
            {
                hint = Caption + "   ·   右键导入歌词";
                ResizeLyrics();
                return;
            }
            lines = previous;
            translations = priorTranslations;
            DetectTitle();
            ResizeLyrics();
            if (panel != null)
                MessageBox.Show(panel, "没有找到新的匹配，已保留原歌词。");
        }

        if (n == version)
            hint = Caption + "   ·   右键导入歌词";
    }

    Stopwatch watch = Stopwatch.StartNew();
    double anchor, at, speed, rawPos = -1, lastInfo = -1000, adjust;
    double Now()
    {
        return watch.Elapsed.TotalMilliseconds;
    }

    double correction, seekAt = -500, lastSample;
    readonly OutputPeak meter = new OutputPeak();
    bool audioAssist, held;
    float peak = -1;
    double quietSince = -1;
    void MonitorOutput()
    {
        double now = Now();
        peak = meter.Level(now);
        if (peak < 0 || peak >= .0001)
            quietSince = -1;
        else if (quietSince < 0)
            quietSince = now;
    }

    int generation;
    double Pos()
    {
        double dt = Now() - at;
        return anchor + dt * speed + correction * (1 - Math.Exp(-dt / 180));
    }

    double timelineStamp, lagDelta;
    int lagSamples;
    void Sync(double p, double updated, double rate, bool reset)
    {
        double now = Now(), old = Pos();
        // Only SMTC provides a sample timestamp. The direct clock is polled locally.
        if (reset) timelineStamp = 0;
        if (mode == "系统时间轴" && updated > 0)
        {
            if (updated < timelineStamp && rate == speed) return;
            if (updated > timelineStamp && p == rawPos && rate == speed && rate > 0)
                reset = true;
            timelineStamp = Math.Max(timelineStamp, updated);
        }
        if (!reset && p == rawPos && rate > 0 && held)
            return;
        if (!reset && p == rawPos && rate == speed)
        {
            bool quiet = audioAssist && quietSince >= 0 && now - quietSince >= 180;
            if (speed > 0 && mode == "网易云直读" && now - lastSample > (quiet ? 260 : 720))
            {
                anchor = old;
                at = now;
                correction = 0;
                speed = 0;
                dirty = "";
                held = true;
            }

            return;
        }

        if (held && p != rawPos)
            reset = true;
        held = false;
        double age = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - updated;
        double target = p + (age >= 0 && age < (reset ? 3600000 : 1500) ? age * rate : 0);
        if (!reset && p == rawPos && rate != speed && mode != "网易云直读")
            target = old;
        if (mode == "网易云直读" && rate != speed) reset = true;
        double delta = target - old;
        // A single delayed sample is common. A consistent new clock after a seek must win.
        if (!reset && rate > 0 && speed > 0 && mode == "网易云直读" && p > rawPos &&
            delta < -130 && delta > -650 && now - seekAt > 380)
        {
            lagSamples = Math.Abs(delta - lagDelta) < 85 ? lagSamples + 1 : 1;
            lagDelta = delta;
            if (lagSamples < 3)
            {
                rawPos = p;
                lastSample = now;
                return;
            }
            reset = true;
        }
        lagSamples = 0;
        if (mode == "网易云直读" && now - seekAt < 380 && Math.Abs(delta) > 115 && now - lastSample < 200)
            reset = true;

        bool jump = reset || Math.Abs(delta) > 450 || p < rawPos - 100;
        if (jump)
        {
            if (log.Enabled) log.Record("sync mode=" + mode + " fromMs=" + Math.Round(old) +
                " toMs=" + Math.Round(target) + " deltaMs=" + Math.Round(delta) + " reset=" + reset);
            generation++;
            seekAt = now;
        }

        anchor = jump || rate == 0 ? target : old;
        correction = jump || rate == 0 ? 0 : Math.Max(-95, Math.Min(95, delta));
        at = now;
        rawPos = p;
        speed = rate;
        lastSample = now;
        if (jump || rate == 0)
        {
            dirty = "";
            InvalidateVisual();
        }
    }

    bool busy, demo;
    double nextSessionPoll, directRate;
    void SamplePlayback()
    {
        if (selfTesting || demo) return;
        double now = Now();
        bool direct = mode == "网易云直读" && clock != null && !B("noDirect");
        if (direct && (busy || now < nextSessionPoll))
        {
            double p = clock.Get();
            if (p >= 0)
            {
                if (Math.Abs(p - Pos()) > 1000)
                {
                    lastInfo = -1000;
                    nextSessionPoll = 0;
                }
                Sync(p, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), directRate, false);
            }
            else nextSessionPoll = 0;
        }
        if (busy || now < nextSessionPoll) return;
        nextSessionPoll = now + (direct ? 90 : key == "" ? 180 : 0);
        Poll();
    }
    string source = "";
    double pendingUntil, previousPosition;
    async void Poll()
    {
        if (selfTesting || busy || demo)
            return;
        busy = true;
        try
        {
            if (manager == null)
                await Init();
            if (demo)
                return;
            var session = SelectedSession();
            if (session == null)
            {
                if (source != "" || key != "" || mode != WaitingPlayer)
                    ClearPlayer();
                return;
            }

            if (source != "" && source != session.SourceAppUserModelId)
                ClearPlayer();
            bool change = false;
            if (Now() - lastInfo > 180 || source != session.SourceAppUserModelId)
            {
                int epoch = playerEpoch;
                var info = await session.TryGetMediaPropertiesAsync();
                if (demo || epoch != playerEpoch)
                    return;
                if (info == null || string.IsNullOrWhiteSpace(info.Title))
                {
                    if (key != "")
                        ClearPlayer();
                    return;
                }

                lastInfo = Now();
                source = session.SourceAppUserModelId;
                title = (info.Title ?? "").Trim();
                artist = (info.Artist ?? "").Trim();
                string id = artist + "\n" + title;
                if (id != key)
                {
                    if (log.Enabled) log.Record("track player=" + (PlayerId(source) == "netease" ? "netease" :
                        PlayerId(source) == "qq" ? "qq" : "other"));
                    previousPosition = rawPos;
                    pendingUntil = key != "" && previousPosition > 1300 ? Now() + 1050 : 0;
                    SelectTrack(id);
                    change = true;
                }

                if (art == null && artAttempts < 4 && Now() >= nextArt)
                    ReadArt(info, id);
            }

            var time = session.GetTimelineProperties();
            var play = session.GetPlaybackInfo();
            bool cloud = PlayerId(source) == "netease";
            trackLength = (time.EndTime - time.StartTime).TotalMilliseconds;
            if (change)
            {
                localLength = 0;
                if (cloud && trackLength <= 0)
                    ReadDuration(key, title, artist);
            }

            if (trackLength <= 0 && cloud)
                trackLength = localLength;
            var actions = play.Controls;
            canSeek = trackLength > 0 && actions.IsPlaybackPositionEnabled;
            canPrev = actions.IsPreviousEnabled;
            canNext = actions.IsNextEnabled;
            canToggle = actions.IsPlayPauseToggleEnabled || actions.IsPlayEnabled || actions.IsPauseEnabled;
            double p = cloud && !B("noDirect") && clock != null ? clock.Get() : -1;
            if (cloud && !B("noDirect") && p < 0)
                Connect();
            if (cloud && audioAssist && p >= 0)
                MonitorOutput();
            else
                quietSince = -1;
            bool active = play.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            double rate = active ? (play.PlaybackRate ?? 1) : 0;
            directRate = rate;
            string nextMode = p >= 0 ? "网易云直读" : time.EndTime > time.StartTime || time.Position.TotalSeconds > 0 ? "系统时间轴" : Estimated;
            if (change)
                LoadTrack((time.EndTime - time.StartTime).TotalMilliseconds);
            if (cloud && pendingUntil > Now() && (p < 0 || Math.Abs(previousPosition - p) < 1350))
            {
                mode = "切换曲目";
                anchor = 0;
                speed = 0;
                correction = 0;
                dirty = "";
                return;
            }

            pendingUntil = 0;
            if (p >= 0 && !change && Math.Abs(p - Pos()) > 1000)
                lastInfo = -1000;
            bool resetClock = change || mode != nextMode;
            mode = nextMode;
            CheckMissingProgress(cloud, active);
            if (p >= 0)
                Sync(p, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), rate, resetClock);
            else
                Sync((time.Position - time.StartTime).TotalMilliseconds, time.LastUpdatedTime.ToUnixTimeMilliseconds(), rate, resetClock);
        }
        catch (Exception ex)
        {
            if (log.Enabled && Now() - lastPollFault > 5000)
            {
                log.Fault("poll", ex);
                lastPollFault = Now();
            }
            manager = null;
            if (playerChoice != "" && key != "")
                ClearPlayer();
            if (key == "")
                hint = "等待系统媒体信息   ·   右键设置";
        }
        finally
        {
            busy = false;
        }
    }

    static string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LumaLyrics");
    bool online = false, locked;
    int size = 38, bg = 0;
    string color = "#62F5D1", back = "#151922", font = "Microsoft YaHei UI";
    [DllImport("user32.dll")]
    static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")]
    static extern int SetWindowLong(IntPtr h, int i, int v);
    // Configure only the overlays before their first Show. Settings and dialogs
    // remain ordinary switchable windows. Preserve layered and click-through flags.
    static void ConfigureOverlay(Window window)
    {
        window.ShowInTaskbar = false;
        window.ShowActivated = false;
        window.SourceInitialized += (sender, args) =>
        {
            const int GwlExStyle = -20, WsExToolWindow = 0x80, WsExAppWindow = 0x40000;
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            int style = GetWindowLong(hwnd, GwlExStyle);
            SetWindowLong(hwnd, GwlExStyle, (style | WsExToolWindow) & ~WsExAppWindow);
        };
    }

    void Lock(bool value)
    {
        locked = value;
        tray.Sync();
        ChangedLock();
        InvalidateVisual();
        var h = new WindowInteropHelper(this).Handle;
        int s = GetWindowLong(h, -20);
        SetWindowLong(h, -20, value ? s | 32 : s & ~32);
    }

    static bool OnDesktop(Rect desktop, double x, double y, double width, double height)
    {
        return x + width >= desktop.Left + 40 && y + height >= desktop.Top + 30 &&
            x <= desktop.Right - 40 && y <= desktop.Bottom - 30;
    }

    void Center()
    {
        var a = SystemParameters.WorkArea;
        Width = Math.Min(1050, a.Width);
        Left = a.Left + (a.Width - Width) / 2;
        Top = a.Bottom - Height - 36;
    }

    void Pick(bool background)
    {
        using (var d = new F.ColorDialog
        {
            FullOpen = true
        }

        )
            if (d.ShowDialog() == F.DialogResult.OK)
            {
                string c = "#" + (d.Color.ToArgb() & 0xffffff).ToString("X6");
                if (background)
                {
                    back = c;
                    if (bg == 0)
                        bg = 65;
                }
                else
                    color = c;
            }
    }

    void Import()
    {
        var d = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "同步歌词|*.lrc;*.yrc;*.txt|全部文件|*.*"
        };
        string id = key;
        if (d.ShowDialog() != true || id != key)
            return;
        try
        {
            var raw = File.ReadAllText(d.FileName);
            var list = Line.Parse(raw);
            if (list.Count == 0)
                throw new Exception();
            version++;
            lines = list;
            translations.Clear();
            SplitBilingual();
            DetectTitle();
            ResizeLyrics();
            if (id != "" && !demo)
            {
                StoreText(Sidecar(PathFor(id), ".manual"), raw);
                ReadTranslations(PathFor(id));
                EnsureTranslation();
                ResetVoice(true);
            }
            else
            {
                demo = true;
                watch.Restart();
            }
        }
        catch
        {
            MessageBox.Show("请检查文件是否为 UTF-8 编码的带时间戳歌词。");
        }
    }

    void Preview()
    {
        playerEpoch++;
        version++;
        SelectTrack("");
        retry = -1;
        demo = !demo;
        watch.Restart();
        nextSessionPoll = 0;
        lastInfo = -1000;
        lines = Line.Parse(demo ? "[0,3200](0,600,0)浮(600,500,0)光(1100,600,0)  ·  (1700,700,0)桌面(2400,800,0)歌词\n[3200,3000](3200,800,0)逐词(4000,800,0)点亮(4800,700,0)每一(5500,700,0)刻\n[6400,2400](6400,1200,0)前后歌词(7600,1200,0)平滑滚动\n[8800,2400](8800,1200,0)悬停一秒(10000,1200,0)显示操作\n[11200,2400](11200,1200,0)自由移动(12400,1200,0)锁定穿透" : "");
        ResizeLyrics();
        hint = "等待播放   ·   右键设置";
    }

    string config = Path.Combine(dir, "settings");
    bool savedVoicePreference;
    DispatcherTimer saveTimer;
    void SaveSoon()
    {
        if (selfTesting || instanceTest) return;
        if (saveTimer == null)
        {
            saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            saveTimer.Tick += (s, e) => Save();
        }
        saveTimer.Stop();
        saveTimer.Start();
    }

    void Save()
    {
        if (saveTimer != null) saveTimer.Stop();
        if (instanceTest || Environment.GetCommandLineArgs().Contains("--test"))
            return;
        string tmp = config + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllLines(tmp, new[] { font, size.ToString(), color, back, bg.ToString(), Left.ToString(G.InvariantCulture), Top.ToString(G.InvariantCulture), online.ToString(), adjust.ToString(G.InvariantCulture), Width.ToString(G.InvariantCulture), (rows > 1).ToString(), locked.ToString(), audioAssist.ToString(), (VoiceFiles.Enabled ? autoVoice : savedVoicePreference).ToString(), rows.ToString(), gap.ToString(), transition.ToString(), playerChoice, new JavaScriptSerializer().Serialize(opts) });
            if (File.Exists(config))
                File.Replace(tmp, config, null);
            else
                File.Move(tmp, config);
        }
        catch (Exception e)
        {
            log.Fault("settings-save", e);
        }
        finally
        {
            try
            {
                File.Delete(tmp);
            }
            catch (Exception error)
            {
                Debug.WriteLine(error.Message);
            }
        }
    }

    // Old configurations used the Windows decimal separator, which can change
    // when the user switches region. Never interpret a decimal as thousands.
    static double ReadSetting(string text, double fallback)
    {
        double value;
        return double.TryParse(text.Replace(',', '.'), System.Globalization.NumberStyles.Float,
            G.InvariantCulture, out value) && !double.IsNaN(value) && !double.IsInfinity(value) ? value : fallback;
    }

    void RestoreOptions(string json)
    {
        var saved = new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(json);
        if (saved == null) return;
        foreach (var pair in saved)
            if (pair.Value != null) opts[pair.Key] = pair.Value;
        opts["noDirect"] = V("noDirect", "1") == "0" ? "0" : "1";
    }

    public Luma()
    {
        opts["noDirect"] = "1";
        bool existingInstall = File.Exists(config);
        Directory.CreateDirectory(dir);
        if (instanceTest) tracksRoot = dir;
        else OrganizeTracks();
        Title = "浮光歌词";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ConfigureOverlay(this);
        ResizeMode = ResizeMode.NoResize;
        Height = 184;
        Center();
        try
        {
            var v = File.ReadAllLines(config);
            if (v.Length > 17)
                playerChoice = v[17];
            if (v.Length > 18)
            {
                try { RestoreOptions(v[18]); }
                catch (Exception ex) { log.Fault("settings-options", ex); }
            }
            font = v[0];
            size = int.Parse(v[1]);
            color = v[2];
            back = v[3];
            bg = int.Parse(v[4]);
            Left = ReadSetting(v[5], Left);
            Top = ReadSetting(v[6], Top);
            online = bool.Parse(v[7]);
            adjust = Math.Max(-3000, Math.Min(3000, ReadSetting(v[8], 0)));
            if (v.Length >= 12)
            {
                Width = Math.Max(320, Math.Min(SystemParameters.VirtualScreenWidth, ReadSetting(v[9], Width)));
                rows = bool.Parse(v[10]) ? 3 : 1;
                locked = bool.Parse(v[11]);
                if (v.Length > 12)
                    audioAssist = bool.Parse(v[12]);
                if (v.Length > 13)
                    savedVoicePreference = autoVoice = bool.Parse(v[13]);
                if (v.Length >= 17)
                {
                    rows = Math.Max(1, Math.Min(9, int.Parse(v[14])));
                    gap = Math.Max(0, Math.Min(32, int.Parse(v[15])));
                    transition = Math.Max(0, Math.Min(600, int.Parse(v[16])));
                }
            }

            var desktop = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            if (!OnDesktop(desktop, Left, Top, Width, Height)) Center();
        }
        catch
        {
        }

        bg = Math.Max(0, Math.Min(100, bg));
        if (!Regex.IsMatch(color ?? "", "^#[0-9a-fA-F]{6}$")) color = "#62F5D1";
        if (!Regex.IsMatch(back ?? "", "^#[0-9a-fA-F]{6}$")) back = "#151922";
        if (!VoiceFiles.Enabled) autoVoice = false;
        size = Math.Max(16, Math.Min(68, size));
        if (!double.IsNaN(Width))
            Width = Math.Max(320, Math.Min(SystemParameters.VirtualScreenWidth, Width));
        else
            Width = 900;
        Topmost = !B("normal");
        ResizeLyrics();
        if (Top + Height > SystemParameters.WorkArea.Bottom && Top >= 0 && Top < SystemParameters.WorkArea.Bottom)
            Top = Math.Max(0, SystemParameters.WorkArea.Bottom - Height - 12);
        web.DefaultRequestHeaders.UserAgent.ParseAdd("LumaLyrics/" + ReleaseVersion);
        LoadIcon();
        tray = new TrayHost(this);
        MouseRightButtonUp += (s, e) => tray.ShowMenu();
        MouseLeftButtonDown += (s, e) =>
        {
            if (locked)
                return;
            if (e.ClickCount == 2)
            {
                Settings();
                return;
            }

            moving = true;
            if (strip != null)
                strip.Hide();
            try
            {
                DragMove();
            }
            finally
            {
                moving = false;
                entered = -1;
            }

            Save();
        };
        Closed += (s, e) =>
        {
            if (controls != null)
                controls.Close();
            CancelVoice();
            if (runningNotice != null) runningNotice.Close();
            if (notesWindow != null) notesWindow.Close();
            if (panel != null)
                panel.Close();
            if (clock != null)
                clock.Dispose();
            Save();
            tray.Dispose();
            meter.Dispose();
            if (spectrum != null) spectrum.Dispose();
        };
        // Background ticks can starve for seconds under continuous WPF composition.
        var timer = new DispatcherTimer(DispatcherPriority.Normal)
        {
            Interval = TimeSpan.FromMilliseconds(32)
        };
        timer.Tick += (s, e) =>
        {
            // Composition callbacks can stall when a foreground game saturates the GPU.
            if (Now() - lastComposition > 30 && Now() - lastPaint > 28) Frame();
            LogTick();
            StageTick();
            Hover();
            SamplePlayback();
            TickVoice();
        };
        Loaded += (s, e) =>
        {
            Lock(locked);
            SetBoardRenderer();
            timer.Start();
            ScheduleUpdates();
            if (!selfTesting)
                Poll();
            if (!selfTesting && !instanceTest)
                Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
                {
                    if (IsLoaded) WelcomeWhenReady(existingInstall);
                    if (IsLoaded && Environment.GetCommandLineArgs().Contains("--spectrum"))
                    {
                        Settings();
                        ((System.Windows.Controls.ListBox)panel.FindName("Navigation")).SelectedIndex = 1;
                        ((System.Windows.Controls.ListBox)panel.FindName("StyleTabs")).SelectedIndex = 7;
                    }
                }));
        };
        EventHandler render = (s, e) =>
        {
            double now = Now();
            LogFrame(now);
            lastComposition = now;
            if (spectrum != null) SpectrumTick(pointerClock.Elapsed.TotalMilliseconds);
            Frame();
        };
        Closed += (s, e) => { timer.Stop(); CompositionTarget.Rendering -= render; };
        CompositionTarget.Rendering += render;
    }

    double lastComposition;
    void SetBoardRenderer()
    {
        var sourceWindow = PresentationSource.FromVisual(this) as HwndSource;
        if (sourceWindow != null && sourceWindow.CompositionTarget != null)
            sourceWindow.CompositionTarget.RenderMode = B("cpuBoard") ?
                RenderMode.SoftwareOnly : RenderMode.Default;
    }

    string dirty = "";
    Brush Ink(string hex)
    {
        try { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }
        catch (FormatException) { return new SolidColorBrush(Colors.White); }
    }

    Dictionary<Tuple<string, double, string, int>, FormattedText> cache = new Dictionary<Tuple<string, double, string, int>, FormattedText>();
    FormattedText Label(string s, double z, string family = null, int weight = 0)
    {
        family = family ?? font;
        if (weight == 0) weight = N("weight", 700);
        var id = Tuple.Create(s, z, family, weight);
        FormattedText result;
        if (cache.TryGetValue(id, out result))
            return result;
        if (cache.Count > 400)
            cache.Clear();
        return cache[id] = new FormattedText(s, G.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily(family), FontStyles.Normal, FontWeight.FromOpenTypeWeight(weight), FontStretches.Normal), z, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }

    Dictionary<FormattedText, Geometry> shapes = new Dictionary<FormattedText, Geometry>();
    void Draw(DrawingContext d, string s, double z, double y, Line l, double t, double viewport = 0, bool sample = false, FormattedText face = null, string ink = null)
    {
        if (viewport <= 0)
            viewport = Width;
        if (s == "")
            return;
        var ft = face ?? Label(s, z);
        double width = ft.WidthIncludingTrailingWhitespace;
        double x = Aligned(viewport, width, 30), progress = 0;
        if (l != null)
        {
            progress = sample ? (B("plain") ? 0 : width * .54) : Progress(l, s, z, ft, t);
            if (width > viewport - 60 && N("fit", 0) == 0)
            {
                double focus = sample ? width * .54 : l.words.Count > 0 ? (Sweep(l, s, z, ft, t - 95) + 2 * progress + 3 * Sweep(l, s, z, ft, t + 80) + 2 * Sweep(l, s, z, ft, t + 160) + Sweep(l, s, z, ft, t + 255)) / 9 : width * Math.Max(0, Math.Min(1, (t - l.t) / Math.Max(1, lineEnd - l.t)));
                x = Math.Max(viewport - 30 - width, Math.Min(30, viewport / 2 - focus));
                if (!sample)
                {
                    double now = Now();
                    if (scrollLine == l && scrollGen == generation && speed > 0 && now - scrollAt < 180 && now - seekAt > 50)
                        x = Math.Min(scrollX, scrollX + (x - scrollX) * (1 - Math.Exp(-(now - scrollAt) / 90)));
                    scrollLine = l;
                    scrollAt = now;
                    scrollGen = generation;
                    scrollX = x = Math.Max(viewport - 30 - width, Math.Min(x, Math.Min(30, viewport - 38 - progress)));
                }
            }
        }

        var point = new Point(x, y - ft.Height / 2);
        Geometry shape;
        if (!shapes.TryGetValue(ft, out shape))
        {
            if (shapes.Count > 128)
                shapes.Clear();
            shape = ft.BuildGeometry(new Point());
            shape.Freeze();
            shapes[ft] = shape;
        }

        d.PushTransform(new TranslateTransform(point.X, point.Y));
        PaintGlyph(d, shape, l != null, progress, Height, ink);
        d.Pop();
    }

    double lineEnd, scrollX, scrollAt;
    Line scrollLine, measured;
    int scrollGen;
    FormattedText measuredFont;
    double[] edges;
    double Sweep(Line line, string text, double z, FormattedText ft, double time)
    {
        if (measured != line || measuredFont != ft)
        {
            measured = line;
            measuredFont = ft;
            edges = new double[line.words.Count * 2];
            for (int k = 0; k < line.words.Count; k++)
            {
                var word = line.words[k];
                edges[k * 2] = Label(text.Substring(0, word.Item3), z).WidthIncludingTrailingWhitespace;
                edges[k * 2 + 1] = Label(text.Substring(0, word.Item3 + word.Item4), z).WidthIncludingTrailingWhitespace;
            }
        }

        double end = 0;
        for (int k = 0; k < line.words.Count; k++)
        {
            var w = line.words[k];
            if (w.Item2 <= 0 || w.Item4 == 0)
                continue;
            if (time <= w.Item1)
                return end;
            if (time < w.Item1 + w.Item2)
                return edges[k * 2] + (edges[k * 2 + 1] - edges[k * 2]) * (time - w.Item1) / w.Item2;
            end = edges[k * 2 + 1];
        }

        return end;
    }

    protected override void OnRender(DrawingContext d)
    {
        base.OnRender(d);
        lastPaint = Now();
        if (log.Enabled) paints++;
        dirty = hint + color + font + size + bg + back + adjust + version + lines.Count;
        if (HideBoard)
            return;
        var b = Ink(B("glassArt") && art != null ? Tone(-65) : back);
        b.Opacity = Gaming("hideGlass") ? 0 : B("glass") ? (bg == 0 ? 52 : bg) / 100.0 : Shade(pointerClock.ElapsedMilliseconds);
        d.DrawRoundedRectangle(b, null, new Rect(0, 0, Width, Height), 22, 22);
        d.PushClip(new RectangleGeometry(new Rect(14, 0, Width - 28, Height)));
        double t = (demo ? Now() % (lines.Count == 0 ? 6500 : lines.Last().t + 3400) : Pos()) + Effective;
        if (mode == "切换曲目" && !demo && !pausedHidden)
        {
            Draw(d, Caption, 25, Height / 2, null, 0);
            d.Pop();
            return;
        }

        int low = 0, high = lines.Count;
        while (low < high)
        {
            int mid = low + (high - low) / 2;
            if (lines[mid].t <= t) low = mid + 1;
            else high = mid;
        }
        int i = low - 1;
        var current = i < 0 ? null : lines[i];
        var next = i + 1 < lines.Count ? lines[i + 1] : null;
        paintedLine = current;
        previousT = t;
        lineEnd = next == null ? (current == null ? 0 : current.t + 5000) : next.t;
        if (WaveEnabled)
            PaintWave(d);
        if (B("info") && !Gaming("hideInfo"))
            PaintInfo(d);
        if (!pausedHidden && !(lines.Count == 0 && B("info") && InfoPosition == 2 && !Gaming("hideInfo")))
        {
            d.PushClip(new RectangleGeometry(new Rect(0, InfoTop, Width, Math.Max(1, Height - InfoHeight))));
            PaintRows(d, i, t);
            d.Pop();
        }

        d.Pop();
    }
}
