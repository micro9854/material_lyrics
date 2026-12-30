using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace LyricWallpaper
{
    public class Word
    {
        public string Base;                  // as written
        public double Start, End;            // may move while the singer holds a note
        public double DueStart, DueEnd;      // as planned
        public double Stretch;               // seconds this word has been held
        public bool Waited;
        string shown;
        int extra;

        // The word as drawn: letters are added the longer it is held.
        public string Text
        {
            get
            {
                double usual = Math.Max(0.5, 1.3 * (DueEnd - DueStart)); // only when it is longer than expected
                int n = Stretch < usual ? 0 : Math.Min(9, 1 + (int)((Stretch - usual) / 0.15));
                if (shown == null || n != extra) { shown = Longer(Base, n); extra = n; }
                return shown;
            }
        }

        public static string Longer(string s, int n)
        {
            if (n <= 0) return s;
            string low = s.ToLowerInvariant();
            int end = s.Length;
            while (end > 0 && !char.IsLetter(s[end - 1])) end--;
            if (end == 0) return s;
            if (low[end - 1] >= 0x0600 && low[end - 1] <= 0x06FF)
            {
                int a = s.LastIndexOfAny(new[] { 'ا', 'و', 'ي', 'ى', 'آ' }, end - 1);
                if (a > 0) return s.Insert(a, new string(s[a] == 'آ' || s[a] == 'ى' ? 'ا' : s[a], n));
                for (int i = end - 2; i >= 0; i--) if (char.IsLetter(s[i]) && "ادذرزوأإآةى".IndexOf(s[i]) < 0) return s.Insert(i + 1, new string('ـ', n)); // joins the letters with a longer line
                return s;
            }
            Func<int, bool> vowel = i => "aeiouàâäáéèêëíîïóôöúùûüœ".IndexOf(low[i]) >= 0 || low[i] == 'y' && i > 0;
            int from = end - 1;
            // A silent e: "time" becomes "tiiime", not "timeee".
            if (low[from] == 'e' && from > 1 && !vowel(from - 1) && Enumerable.Range(0, from - 1).Any(vowel)) from--;
            while (from >= 0 && !vowel(from)) from--;
            if (from < 0) from = end - 1;
            return s.Insert(from + 1, new string(low[from], n));
        }
    }

    public class Line
    {
        public string Text;
        public double Start, End, Next; // End = singing finished, Next = following line starts
        public double Stamp;           // when the lyrics say it starts
        public Word[] Words;

        public void Reset()
        {
            foreach (var w in Words) { w.Start = w.DueStart; w.End = w.DueEnd; w.Stretch = 0; w.Waited = false; }
            Start = Words[0].DueStart; End = Words[Words.Length - 1].DueEnd; Next = DueNext;
        }
        public double DueNext;

        // Moves word i to a later time and fits the rest in behind it. False when there is no room left to wait.
        public bool Push(int i, double t, double squeeze)
        {
            double need = Words[Words.Length - 1].DueEnd - Words[i].DueStart, room = Next - 0.08 - t;
            if (room < need * squeeze) return false;
            double k = Math.Min(1, room / need), from = Words[i].DueStart;
            for (int j = i; j < Words.Length; j++) { Words[j].Start = t + (Words[j].DueStart - from) * k; Words[j].End = t + (Words[j].DueEnd - from) * k; }
            if (i == 0) Start = t;
            End = Words[Words.Length - 1].End;
            return true;
        }
    }

    public class Art { public Theme Theme; }

    // One song. Lyrics and Art are filled in later by background threads.
    public class Song
    {
        public string Title = "", Artist = "", Album = "";
        public double Duration;
        public volatile Line[] Lines;
        public volatile Art Art;
        public string Key { get { return Title + "\n" + Artist; } }

        public int LineAt(double t)
        {
            var l = Lines;
            if (l == null) return -1;
            int r = -1;
            for (int i = 0; i < l.Length && l[i].Start <= t; i++) r = i;
            return r;
        }
    }

    // Follows Spotify through the Windows media controls (no login or API key): the desktop app, or the web player in a browser.
    public class MediaWatcher
    {
        public volatile Song Current;
        public volatile bool Playing;
        readonly object gate = new object();
        readonly Stopwatch clock = Stopwatch.StartNew();
        double anchorPos, anchorClock;
        GlobalSystemMediaTransportControlsSessionManager manager;

        public double Position
        {
            get { lock (gate) return Playing ? anchorPos + clock.Elapsed.TotalSeconds - anchorClock : anchorPos; }
        }

        public void Start()
        {
            var th = new Thread(Loop);
            th.IsBackground = true;
            th.Start();
        }

        void Loop()
        {
            while (true)
            {
                try { Poll(); }
                catch (Exception e) { Log.Write("media: " + e.Message); manager = null; }
                Thread.Sleep(120);
            }
        }

        static T Wait<T>(IAsyncOperation<T> op)
        {
            var sw = Stopwatch.StartNew();
            while (op.Status == AsyncStatus.Started)
            {
                if (sw.ElapsedMilliseconds > 5000) throw new TimeoutException("Windows media call timed out");
                Thread.Sleep(4);
            }
            return op.GetResults();
        }

        GlobalSystemMediaTransportControlsSession session;
        int tick;
        double lastDur = -1;

        public void Poll()
        {
            if (manager == null) { session = null; manager = Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync()); }
            if (session == null || tick % 8 == 0) Choose();
            tick++;
            if (session == null) { Playing = false; Current = null; return; }

            var tl = session.GetTimelineProperties();
            bool playing = session.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            double pos = tl.Position.TotalSeconds, dur = tl.EndTime.TotalSeconds;
            if (playing && tl.LastUpdatedTime.Year > 2000)
                pos += Math.Max(0, (DateTimeOffset.Now - tl.LastUpdatedTime).TotalSeconds);
            if (dur > 0 && pos > dur) pos = dur;

            // Jump on a seek, pause or new song; otherwise glide onto Spotify's clock so nothing jitters.
            double err = pos - Position;
            lock (gate)
            {
                if (playing != Playing || Math.Abs(err) > 0.35) { anchorPos = pos; anchorClock = clock.Elapsed.TotalSeconds; Playing = playing; }
                else if (playing) anchorPos += err * 0.25;
            }

            var cur = Current;
            // The title costs more to ask for, so it is checked less often unless something moved.
            if (!moved && cur != null && cur.Art != null && tick % 3 != 0 && dur == lastDur && Math.Abs(err) < 0.35) return;
            lastDur = dur;
            moved = false;
            var p = Wait(session.TryGetMediaPropertiesAsync());
            if (string.IsNullOrEmpty(p.Title)) return;
            if (web && !IsSpotify(session.SourceAppUserModelId, p)) { session = null; Playing = false; return; } // an advert, or another site took over
            bool next = cur == null || cur.Title != p.Title || cur.Artist != p.Artist;
            // A browser can name the next song a moment before it gives its length. The length picks the right lyrics, so wait for it.
            if (web && next && cur != null && dur == cur.Duration && waited++ < 6) { lastDur = -1; return; }
            if (next || web && dur > 0 && Math.Abs(dur - cur.Duration) > 2)
            {
                waited = 0;
                var song = new Song { Title = p.Title, Artist = p.Artist, Album = p.AlbumTitle, Duration = dur };
                song.Lines = LyricsClient.WithTitle(song, new Line[0]);
                Current = cur = song;
                ThreadPool.QueueUserWorkItem(delegate { LyricsClient.Fill(song); });
            }
            // Spotify often publishes the cover a moment after the title.
            if (cur.Art == null && p.Thumbnail != null) cur.Art = LoadArt(p.Thumbnail);
        }

        // Browsers whose sound may be Spotify's web player. The two numbers are Firefox.
        static readonly string[] browsers = { "chrome", "msedge", "firefox", "308046B0AF4A39CB", "F0DC299D809B9700", "brave", "opera", "vivaldi", "arc", "zen" };
        bool web, moved;
        int waited;

        string known = "", accepted = ""; // the browser found to be playing Spotify, and the last song checked in it

        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc c, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);

        // Browsers do not say which site is playing, but Spotify names its tab "Song • Artist". Once that has been seen,
        // the browser is trusted when Spotify's tab is in the background too. The cover must be square: a video's is wide.
        bool IsSpotify(string id, GlobalSystemMediaTransportControlsSessionMediaProperties p)
        {
            if (string.IsNullOrEmpty(p.Title) || string.IsNullOrEmpty(p.Artist)) return false;
            string song = id + "\n" + p.Title + "\n" + p.Artist, name = p.Title + " \u2022 " + p.Artist;
            if (song == accepted) return true;
            bool found = false;
            var text = new StringBuilder(1024);
            EnumWindows((h, l) =>
            {
                text.Clear();
                if (IsWindowVisible(h) && GetWindowText(h, text, 1024) > 0) found = text.ToString().StartsWith(name, StringComparison.Ordinal);
                return !found;
            }, IntPtr.Zero);
            if (!found && id != known || !Square(p.Thumbnail)) return false;
            known = id;
            accepted = song;
            return true;
        }

        static bool Square(IRandomAccessStreamReference r)
        {
            if (r == null) return false;
            try
            {
                var f = BitmapFrame.Create(new MemoryStream(Read(r)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                return Math.Abs(f.PixelWidth - f.PixelHeight) <= f.PixelWidth * 0.03;
            }
            catch (Exception) { return false; }
        }

        // Whatever is playing wins, and the desktop app wins over a browser. When both are paused, stay with the last one.
        void Choose()
        {
            GlobalSystemMediaTransportControlsSession best = null;
            int top = 0;
            bool fromWeb = false;
            foreach (var x in manager.GetSessions())
            {
                string id = x.SourceAppUserModelId ?? "";
                bool app = id.IndexOf("spotify", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!app && !browsers.Any(b => id.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                bool playing = x.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                int score = (playing ? 4 : app != web ? 2 : 0) + (app ? 2 : 1);
                if (score <= top) continue;
                if (!app) { try { if (!IsSpotify(id, Wait(x.TryGetMediaPropertiesAsync()))) continue; } catch (Exception) { continue; } } // it may just have closed
                best = x; top = score; fromWeb = !app;
            }
            if (best != null && (session == null || web != fromWeb)) Log.Write(fromWeb ? "following Spotify in a browser" : "following the Spotify app");
            session = best;
            moved = web != fromWeb;
            web = fromWeb;
        }

        static Art LoadArt(IRandomAccessStreamReference r)
        {
            try { return ArtMaker.FromBytes(Read(r)); }
            catch (Exception e) { Log.Write("art: " + e.Message); return null; }
        }

        static byte[] Read(IRandomAccessStreamReference r)
        {
            using (var st = Wait(r.OpenReadAsync()))
            {
                var reader = new DataReader(st);
                var op = reader.LoadAsync((uint)st.Size);
                var sw = Stopwatch.StartNew();
                while (op.Status == AsyncStatus.Started && sw.ElapsedMilliseconds < 5000) Thread.Sleep(4);
                var bytes = new byte[op.GetResults()];
                reader.ReadBytes(bytes);
                return bytes;
            }
        }
    }

    // The cover is only used for its colours.
    public static class ArtMaker
    {
        public static Art FromBytes(byte[] bytes)
        {
            var b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.StreamSource = new MemoryStream(bytes);
            b.EndInit();
            b.Freeze();
            return FromBitmap(b);
        }

        public static Art FromBitmap(BitmapSource b)
        {
            var small = new FormatConvertedBitmap(
                new TransformedBitmap(b, new ScaleTransform(96.0 / b.PixelWidth, 96.0 / b.PixelHeight)), PixelFormats.Bgr32, null, 0);
            var px = new byte[small.PixelWidth * small.PixelHeight * 4];
            small.CopyPixels(px, small.PixelWidth * 4, 0);
            return new Art { Theme = Theme.FromPixels(px) };
        }
    }
    // Time-synced lyrics from lrclib.net. Only title, artist, album and length are sent.
    public static class LyricsClient
    {
        static readonly string CacheDir = Path.Combine(Log.Folder, "cache");

        public static void Fill(Song s)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    string lrc = Fetch(s);
                    var lines = Parse(lrc, s.Duration);
                    s.Lines = WithTitle(s, lines);
                    Log.Write("lyrics: " + lines.Length + " timed lines for " + (int)s.Duration + " s song");
                    return;
                }
                catch (Exception e) { Log.Write("lyrics: " + e.Message); Thread.Sleep(2000 * (attempt + 1)); }
            }
        }

        // Intros, and songs without timed lyrics, show the title as if it were a line.
        public static Line[] WithTitle(Song s, Line[] lines)
        {
            double first = lines.Length > 0 ? lines[0].Start : Math.Max(s.Duration, 10);
            if (first < 2.5) return lines;
            var title = MakeLine(CleanTitle(s.Title), 0, first);
            return title == null ? lines : new[] { title }.Concat(lines).ToArray();
        }

        // Rough number of syllables, which is what decides how long a word takes to sing.
        static double Syllables(string w)
        {
            if (w.Any(c => c >= 0x0590)) return Math.Max(1, w.Count(char.IsLetter) / 2.2);
            string s = new string(w.ToLowerInvariant().Where(char.IsLetter).ToArray());
            int n = Regex.Matches(s, "[aeiouy\u00e0-\u00f6\u00f8-\u00ff]+").Count;
            if (n > 1 && s.EndsWith("e") && !s.EndsWith("le")) n--;
            return Math.Max(1, n);
        }

        static Line MakeLine(string text, double start, double next)
        {
            var words = text.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0 || !words.Any(w => w.Any(char.IsLetterOrDigit))) return null;
            // Only lines are timed, so words are spread across the line by syllables.
            double[] weight = words.Select(w => 0.10 + 0.21 * Syllables(w)).ToArray();
            double total = weight.Sum(), sing = Math.Max(0.2, Math.Min((next - start) * 0.80, total * 1.10)), t = start;
            var ln = new Line { Text = string.Join(" ", words), Start = start, Stamp = start, End = start + sing, Next = next, DueNext = next, Words = new Word[words.Length] };
            for (int k = 0; k < words.Length; k++)
            {
                double d = sing * weight[k] / total;
                ln.Words[k] = new Word { Base = words[k], Start = t, End = t + d, DueStart = t, DueEnd = t + d };
                t += d;
            }
            return ln;
        }

        static string Fetch(Song s)
        {
            string file = CacheFile(s.Key, ".lrc");
            if (File.Exists(file)) return File.ReadAllText(file);

            string title = CleanTitle(s.Title), artist = MainArtist(s);
            string lrc = null;
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            if (s.Duration > 0 && !string.IsNullOrEmpty(s.Album)) // browsers leave the album out; the search below copes
            {
                string exact = Get("https://lrclib.net/api/get?track_name=" + Uri.EscapeDataString(s.Title) + "&artist_name=" + Uri.EscapeDataString(artist)
                    + "&album_name=" + Uri.EscapeDataString(s.Album ?? "") + "&duration=" + (int)Math.Round(s.Duration));
                if (exact != null) lrc = Synced(js.DeserializeObject(exact) as Dictionary<string, object>);
            }
            if (string.IsNullOrEmpty(lrc))
            {
                string found = Get("https://lrclib.net/api/search?track_name=" + Uri.EscapeDataString(title) + "&artist_name=" + Uri.EscapeDataString(artist));
                var list = found == null ? null : js.DeserializeObject(found) as object[];
                if (list != null)
                {
                    // A version with another length would drift, so take the closest and refuse far ones.
                    var best = list.OfType<Dictionary<string, object>>().Where(d => !string.IsNullOrEmpty(Synced(d)))
                        .Select(d => new { d, off = s.Duration > 0 ? Math.Abs(Convert.ToDouble(d["duration"]) - s.Duration) : 0 })
                        .OrderBy(x => x.off).FirstOrDefault();
                    if (best != null && best.off <= 6) lrc = Synced(best.d);
                }
            }
            if (string.IsNullOrEmpty(lrc)) return "";
            File.WriteAllText(file, lrc, Encoding.UTF8);
            return lrc;
        }

        static string Synced(Dictionary<string, object> d)
        {
            object v;
            return d != null && d.TryGetValue("syncedLyrics", out v) ? v as string : null;
        }

        public static string MainArtist(Song s) { return s.Artist.Split(new[] { ", ", ";" }, StringSplitOptions.None)[0]; }

        public static string CacheFile(string key, string ext)
        {
            Directory.CreateDirectory(CacheDir);
            using (var sha = SHA1.Create())
                return Path.Combine(CacheDir, BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(key))).Replace("-", "") + ext);
        }

        public static string CleanTitle(string t)
        {
            t = Regex.Replace(t, @"\s*[\(\[](feat|ft|with)\b[^\)\]]*[\)\]]", "", RegexOptions.IgnoreCase);
            return Regex.Replace(t, @"\s+-\s+.*(remaster|version|edit|mix|live).*$", "", RegexOptions.IgnoreCase).Trim();
        }

        public static string Get(string url) { var b = Download(url); return b == null ? null : Encoding.UTF8.GetString(b); }

        public static byte[] Download(string url)
        {
            var q = (HttpWebRequest)WebRequest.Create(url);
            q.UserAgent = "MaterialLyrics/1.0";
            q.Timeout = 15000;
            q.ReadWriteTimeout = 15000;
            q.AutomaticDecompression = DecompressionMethods.GZip;
            try
            {
                using (var r = q.GetResponse())
                using (var ms = new MemoryStream()) { r.GetResponseStream().CopyTo(ms); return ms.ToArray(); }
            }
            catch (WebException e)
            {
                var r = e.Response as HttpWebResponse;
                if (r != null && r.StatusCode == HttpStatusCode.NotFound) return null;
                throw;
            }
        }

        public static Line[] Parse(string lrc, double duration)
        {
            var raw = new List<KeyValuePair<double, string>>();
            foreach (string row in (lrc ?? "").Split('\n'))
            {
                var stamps = Regex.Matches(row, @"\[(\d+):(\d+(?:\.\d+)?)\]");
                string text = Regex.Replace(row, @"\[[^\]]*\]|<[^>]*>", "").Trim();
                foreach (Match m in stamps)
                    raw.Add(new KeyValuePair<double, string>(int.Parse(m.Groups[1].Value) * 60
                        + double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture), text));
            }
            raw = raw.OrderBy(x => x.Key).ToList();
            // The slower the song, the more a late word shows, so slow songs get a head start (up to 0.28 s).
            var pace = Enumerable.Range(0, Math.Max(0, raw.Count - 1)).Where(i => raw[i].Value != "")
                .Select(i => (raw[i + 1].Key - raw[i].Key) / raw[i].Value.Split(' ').Length).OrderBy(x => x).ToList();
            double early = pace.Count == 0 ? 0 : Math.Max(0, Math.Min(0.28, (pace[pace.Count / 2] - 0.30) * 0.6));
            raw = raw.Select(x => new KeyValuePair<double, string>(Math.Max(0, x.Key - early), x.Value)).ToList();
            var res = new List<Line>();
            for (int i = 0; i < raw.Count; i++)
            {
                double next = i + 1 < raw.Count ? raw[i + 1].Key : (duration > raw[i].Key ? duration : raw[i].Key + 6);
                var ln = MakeLine(raw[i].Value, raw[i].Key, next);
                if (ln == null) continue;
                ln.Stamp += early;
                res.Add(ln);
            }
            return res.ToArray();
        }
    }

    public static class Log
    {
        // Settings, log and found lyrics live here, not next to the exe.
        public static readonly string Folder = Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MaterialLyrics")).FullName;
        static readonly object gate = new object();
        static string last;
        public static void Write(string s)
        {
            lock (gate)
            {
                if (s == last) return;
                last = s;
                try { File.AppendAllText(Path.Combine(Folder, "log.txt"), DateTime.Now.ToString("HH:mm:ss ") + s + "\r\n"); } catch { }
            }
        }
    }
}
