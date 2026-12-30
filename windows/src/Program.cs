using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace LyricWallpaper
{
    // Draws one screen.
    class Stage : FrameworkElement
    {
        readonly Scenes scenes = new Scenes();
        public Func<Song> Song;
        public Func<double> Time;
        public Func<int> StyleId;
        public int Screen;
        public int Frames;
        public Func<double> Alpha;
        public Func<ImageSource> Paper;
        public IconLayer Icons;
        static readonly Stopwatch wall = Stopwatch.StartNew();

        protected override void OnRender(DrawingContext dc)
        {
            Content(dc);
            if (Icons == null || Icons.Picture == null) return;
            double k = ActualWidth / Icons.Width; // 1 unless Windows scales the screen
            var r = Icons.Place;
            dc.DrawImage(Icons.Picture, new Rect(r.X * k, r.Y * k, r.Width * k, r.Height * k));
        }

        void Content(DrawingContext dc)
        {
            if (ActualWidth < 10) return;
            Frames++;
            scenes.PillLeft = Icons == null || Icons.Picture == null ? 0 : Icons.Free * ActualWidth / Icons.Width;
            scenes.Draw(dc, ActualWidth, ActualHeight, Song(), Time(), wall.Elapsed.TotalSeconds, StyleId(), Screen);
            double hide = 1 - Alpha();
            if (hide <= 0) return;
            dc.PushOpacity(hide);
            var p = Paper();
            if (p == null) dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, ActualWidth, ActualHeight));
            else
            {
                double k = Math.Max(ActualWidth / p.Width, ActualHeight / p.Height), w = p.Width * k, h = p.Height * k;
                dc.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)));
                dc.DrawImage(p, new Rect((ActualWidth - w) / 2, (ActualHeight - h) / 2, w, h));
                dc.Pop();
            }
            dc.Pop();
        }
    }

    static class Desktop
    {
        public delegate bool EnumProc(IntPtr h, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string c, string n);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc c, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr r);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ScreenToClient(IntPtr h, ref POINT p);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint k, byte a, uint f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);

        // The window that wallpaper lives in, and the icon layer that must stay above us (if any).
        public static IntPtr Parent(out IntPtr above)
        {
            above = IntPtr.Zero;
            IntPtr progman = FindWindow("Progman", null), res;
            if (progman == IntPtr.Zero) return IntPtr.Zero;
            // Asks the shell to split the wallpaper from the icons; harmless if already done.
            SendMessageTimeout(progman, 0x052C, new IntPtr(0xD), new IntPtr(1), 0, 1000, out res);

            // Windows 11 24H2+ and replacement shells: icons and wallpaper are both children of Progman.
            IntPtr view = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (view != IntPtr.Zero) { above = view; return progman; }

            // Older layout: the wallpaper is the WorkerW right after the one holding the icons.
            IntPtr worker = IntPtr.Zero;
            EnumWindows((h, l) =>
            {
                if (FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                    worker = FindWindowEx(IntPtr.Zero, h, "WorkerW", null);
                return worker == IntPtr.Zero;
            }, IntPtr.Zero);
            return worker != IntPtr.Zero ? worker : progman;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string c, string n, int st, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
        [DllImport("user32.dll")] public static extern bool DestroyWindow(IntPtr h);

        // The window each screen's drawing sits in. WPF does not allow these settings on its own windows.
        // Layered: it gets its own surface, so the shell cannot paint its wallpaper over us (and on Windows 11 24H2+,
        // where the desktop has no surface to share, we show at all).
        // Transparent: clicks go straight to the desktop. Otherwise a right-click reaches us first, Windows hands it
        // on to the shell, and we stand still until its menu closes.
        public static IntPtr Host(IntPtr parent, int x, int y, int w, int h)
        {
            IntPtr host = CreateWindowEx(0x80000 | 0x20 | 0x08000000, "Static", "MaterialLyrics", 0x40000000 | 0x04000000 | 0x02000000, x, y, w, h, parent, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (host != IntPtr.Zero) SetLayeredWindowAttributes(host, 0, 255, 2);
            return host;
        }

        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(uint a, uint n, StringBuilder s, uint f);
        public static void Show(IntPtr h, bool on) { ShowWindow(h, on ? 8 : 0); }

        // The user's own wallpaper picture, so the lyrics can dissolve into it.
        public static ImageSource Wallpaper()
        {
            try
            {
                var sb = new StringBuilder(1024);
                SystemParametersInfo(0x73, 1024, sb, 0);
                if (sb.Length == 0) return null;
                string file = sb.ToString();
                // Windows keeps its own copy, in case the original was moved or deleted.
                if (!File.Exists(file)) file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
                var b = new BitmapImage();
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.DecodePixelWidth = WF.Screen.PrimaryScreen.Bounds.Width;
                b.UriSource = new Uri(file);
                b.EndInit();
                b.Freeze();
                return b;
            }
            catch (Exception e) { Log.Write("wallpaper: " + e.Message); return null; }
        }

        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint f);

        // True when no part of the desktop is visible on this screen (sampled on a grid).
        public static bool Covered(WF.Screen s)
        {
            var b = s.Bounds;
            var cn = new StringBuilder(64);
            for (int y = 0; y < 9; y++)
                for (int x = 0; x < 16; x++)
                {
                    var p = new POINT { X = b.X + b.Width * (2 * x + 1) / 32, Y = b.Y + b.Height * (2 * y + 1) / 18 };
                    IntPtr root = GetAncestor(WindowFromPoint(p), 2);
                    if (root == IntPtr.Zero) return false;
                    cn.Clear();
                    GetClassName(root, cn, 64);
                    string c = cn.ToString();
                    if (c == "Progman" || c == "WorkerW") return false;
                }
            return true;
        }
    }
    class ScreenHost
    {
        public WF.Screen Screen;
        public Stage Stage;
        public HwndSource Source;
        public IntPtr Host;
        public IconLayer Icons;
        public bool Covered;
        public void Close()
        {
            if (Source == null) return;
            try { Source.Dispose(); } catch { }
            Desktop.DestroyWindow(Host);
        }
    }

    static class Program
    {
        static readonly string Dir = Log.Folder;
        static readonly MediaWatcher media = new MediaWatcher();
        static readonly List<ScreenHost> hosts = new List<ScreenHost>();
        static int style = -1;
        static double offset;
        // Words take about this long to spring into view, so they start this much early and land on time.
        const double Lead = 0.12;
        static ImageSource paper;
        static double alpha; // 0 = normal wallpaper, 1 = lyrics

        static void Fade(double a)
        {
            a = Math.Max(0, Math.Min(1, a));
            if (a == alpha) return;
            if (alpha == 1) paper = Desktop.Wallpaper(); // it may have changed since last time
            alpha = a;
            foreach (var h in hosts) if (h.Source != null) { h.Stage.InvalidateVisual(); Desktop.Show(h.Host, alpha > 0); }
        }

        [STAThread]
        static int Main(string[] args)
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
            if (args.Length > 1 && args[0] == "--shot") { Shot(args[1]); return 0; }
            if (args.Length > 0 && args[0] == "--probe") { Probe(args); return 0; }

            bool first;
            using (var mutex = new Mutex(true, "MaterialLyrics.single", out first))
            {
                if (!first) return 0;
                Load();
                paper = Desktop.Wallpaper();
                Beat.Start();
                media.Start();
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.DispatcherUnhandledException += (s, e) => { Log.Write("error: " + e.Exception); e.Handled = true; };
                if (args.Contains("--window")) Windowed(); else Attach();
                var tray = Tray(app);

                bool debug = args.Contains("--debug"); // never pause, cycle the styles and log their cost
                var fps = Stopwatch.StartNew();
                double cpu = 0;
                TimeSpan last = TimeSpan.Zero;
                bool running = false, windowed = args.Contains("--window"), testStop = args.Contains("--test-stop");
                var life = Stopwatch.StartNew();
                var silent = Stopwatch.StartNew();
                // Lyrics show while music plays. The delay bridges the short gap between two songs.
                Func<bool> wanted = () =>
                {
                    bool playing = media.Playing && !(testStop && life.Elapsed.TotalSeconds > 7 && life.Elapsed.TotalSeconds < 13);
                    if (playing) silent.Restart();
                    return debug || windowed || playing || alpha > 0 && silent.Elapsed.TotalSeconds < 1.5;
                };
                EventHandler frame = (s, e) =>
                {
                    var now = ((RenderingEventArgs)e).RenderingTime;
                    double dt = (now - last).TotalSeconds;
                    if (dt < 0.0125) return; // about 60-75 fps on any monitor
                    last = now;
                    double goal = wanted() ? 1 : 0;
                    if (alpha != goal) Fade(alpha + (goal > alpha ? 1 : -1) * Math.Min(dt, 0.05) / 0.7);
                    Follow.Step(media.Current, media.Position + offset + Lead, offset + Lead, Voice.Ear.Held, Voice.Ear.Sung, Voice.Ear.Onsets, Voice.Ear.Singing, Beat.Hearing);
                    foreach (var h in hosts) if (!h.Covered) h.Stage.InvalidateVisual();
                };
                var check = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                check.Tick += (s, e) =>
                {
                    foreach (var h in hosts) h.Covered = !debug && h.Source != null && Desktop.Covered(h.Screen);
                    // Unhooking the handler stops WPF's frame loop completely.
                    bool want = wanted(), open = hosts.Any(h => !h.Covered);
                    if (!open) Fade(want ? 1 : 0); // nobody can see a fade
                    bool run = open && (want || alpha > 0);
                    Beat.Active = run;
                    if (run) foreach (var h in hosts) if (h.Icons != null) h.Icons.Update(app.Dispatcher);
                    if (run != running)
                    {
                        running = run;
                        if (run) CompositionTarget.Rendering += frame; else CompositionTarget.Rendering -= frame;
                        Log.Write(run ? "drawing" : open ? "music stopped, normal wallpaper" : "paused, desktop is covered");
                    }
                    if (debug && fps.Elapsed.TotalSeconds > 4)
                    {
                        double c = Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds;
                        Log.Write("style " + (style + 1) + " cpu " + ((c - cpu) / fps.Elapsed.TotalSeconds * 100).ToString("0") + "% of one core, fps " + string.Join(" ", hosts.Select(h => (h.Stage.Frames / fps.Elapsed.TotalSeconds).ToString("0.0"))) + " | beats " + Beat.Count + " intensity " + Beat.Intensity.ToString("0.00") + " hearing " + Beat.Hearing);
                        foreach (var h in hosts) h.Stage.Frames = 0;
                        cpu = c;
                        style = style >= Scenes.Names.Length - 1 ? 0 : style + 1; // measure each style in turn
                        fps.Restart();
                    }
                    // Shell restarted, or screens changed: build everything again.
                    var now = WF.Screen.AllScreens;
                    bool moved = now.Length != hosts.Count || hosts.Any(h => !now.Any(n => n.DeviceName == h.Screen.DeviceName && n.Bounds == h.Screen.Bounds));
                    if (hosts.Count == 0 && !args.Contains("--window") || hosts.Any(h => h.Source != null) && (moved || hosts.Any(h => !Desktop.IsWindow(h.Host) || !Desktop.IsWindow(h.Source.Handle)))) Attach();
                };
                check.Start();
                app.Run();
                tray.Visible = false;
                foreach (var h in hosts) h.Close();
            }
            return 0;
        }

        static Stage NewStage(int index)
        {
            return new Stage { Song = () => media.Current, Time = () => media.Position + offset + Lead, StyleId = () => style, Alpha = () => hosts.Any(h => h.Source == null) ? 1 : alpha, Paper = () => paper, Screen = index };
        }

        static void Attach()
        {
            foreach (var h in hosts) h.Close();
            hosts.Clear();
            IntPtr above, parent = Desktop.Parent(out above);
            if (parent == IntPtr.Zero) { Log.Write("no desktop window yet"); return; }
            var screens = WF.Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                var b = screens[i].Bounds;
                var pt = new Desktop.POINT { X = b.X, Y = b.Y };
                Desktop.ScreenToClient(parent, ref pt);
                IntPtr host = Desktop.Host(parent, pt.X, pt.Y, b.Width, b.Height);
                if (host == IntPtr.Zero) { Log.Write("could not make a desktop window"); continue; }
                var p = new HwndSourceParameters("MaterialLyrics", b.Width, b.Height)
                {
                    ParentWindow = host,
                    WindowStyle = 0x40000000 | 0x10000000 | 0x04000000, // child, visible, clip siblings
                    ExtendedWindowStyle = 0x08000000 | 0x20,            // never focus, clicks pass through
                    PositionX = 0, PositionY = 0,
                };
                var src = new HwndSource(p);
                src.SizeToContent = SizeToContent.Manual;
                var stage = NewStage(i);
                src.RootVisual = stage;
                Desktop.SetWindowPos(host, above, pt.X, pt.Y, b.Width, b.Height, 0x10);
                Desktop.Show(host, alpha > 0);
                hosts.Add(new ScreenHost { Screen = screens[i], Stage = stage, Source = src, Host = host, Icons = stage.Icons = new IconLayer(parent, host, above, b) });
                Log.Write("attached to screen " + (i + 1) + " " + b.Width + "x" + b.Height + " hwnd " + src.Handle + " parent " + parent);
            }
        }

        static void Windowed()
        {
            var stage = NewStage(0);
            new Window { Title = "Material Lyrics preview", Width = 1280, Height = 760, Content = stage }.Show();
            hosts.Add(new ScreenHost { Screen = WF.Screen.PrimaryScreen, Stage = stage });
        }

        // ---------- tray icon ----------
        static WF.NotifyIcon Tray(Application app)
        {
            var bmp = new System.Drawing.Bitmap(32, 32);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            using (var f = new System.Drawing.Font("Arial Black", 15))
            {
                g.Clear(System.Drawing.Color.FromArgb(176, 22, 151));
                g.DrawString("L", f, System.Drawing.Brushes.White, 4, 1);
            }
            var menu = new WF.ContextMenuStrip();
            var items = new List<WF.ToolStripMenuItem>();
            for (int i = -1; i < Scenes.Names.Length; i++)
            {
                int id = i;
                var it = new WF.ToolStripMenuItem(i < 0 ? "Auto (follows the beat)" : Scenes.Names[i]) { Checked = style == i };
                it.Click += (s, e) => { style = id; foreach (var o in items) o.Checked = o == it; Save(); };
                items.Add(it);
                menu.Items.Add(it);
            }
            menu.Items.Add(new WF.ToolStripSeparator());
            var react = new WF.ToolStripMenuItem("React to the words (includes flashes)") { Checked = Scenes.Reacts, CheckOnClick = true };
            react.Click += (s, e) => { Scenes.Reacts = react.Checked; Save(); };
            menu.Items.Add(react);
            menu.Items.Add(new WF.ToolStripSeparator());
            var label = new WF.ToolStripMenuItem { Enabled = false };
            Action show = () => label.Text = "Lyric timing: " + offset.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) + " s";
            show();
            menu.Items.Add(label);
            menu.Items.Add("Lyrics earlier", null, (s, e) => { offset += 0.25; show(); Save(); });
            menu.Items.Add("Lyrics later", null, (s, e) => { offset -= 0.25; show(); Save(); });
            menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add("Exit", null, (s, e) => app.Shutdown());
            return new WF.NotifyIcon { Icon = System.Drawing.Icon.FromHandle(bmp.GetHicon()), Text = "Material Lyrics", ContextMenuStrip = menu, Visible = true };
        }

        static void Load()
        {
            try
            {
                var p = File.ReadAllText(Path.Combine(Dir, "look.txt")).Split(' ');
                style = Math.Max(-1, Math.Min(Scenes.Names.Length - 1, int.Parse(p[0])));
                offset = double.Parse(p[1], CultureInfo.InvariantCulture);
                Scenes.Reacts = p.Length < 3 || p[2] != "0";
            }
            catch { }
        }
        static void Save()
        {
            try { File.WriteAllText(Path.Combine(Dir, "look.txt"), style + " " + offset.ToString(CultureInfo.InvariantCulture) + (Scenes.Reacts ? " 1" : " 0")); } catch { }
        }

        // ---------- checks ----------
        // --probe [title artist seconds]: what is playing, and can its lyrics be found?
        static void Probe(string[] a)
        {
            var o = new StringBuilder();
            try
            {
                Song s;
                if (a.Length >= 4) { s = new Song { Title = a[1], Artist = a[2], Duration = double.Parse(a[3]) }; LyricsClient.Fill(s); }
                else
                {
                    media.Start();
                    for (int i = 0; i < 200 && (media.Current == null || media.Current.Lines.Length < 2 || media.Current.Art == null); i++) Thread.Sleep(100);
                    s = media.Current;
                }
                if (s == null) o.AppendLine("Spotify is not reporting a song");
                else o.AppendLine(s.Title + " | " + s.Artist + " | " + s.Duration + "s | pos " + media.Position.ToString("0.0") + " playing=" + media.Playing + " art=" + (s.Art != null) + " lines=" + (s.Lines == null ? -1 : s.Lines.Length));
            }
            catch (Exception e) { o.AppendLine(e.ToString()); }
            File.WriteAllText(Path.Combine(Dir, "probe.txt"), o.ToString());
        }

        // --shot <folder>: renders sample frames of every style with made-up lyrics.
        static void Shot(string dir)
        {
            Directory.CreateDirectory(dir);
            const string lrc = "[00:01.00]We paint the midnight sky\n[00:04.00]Running home under golden stars tonight\n[00:08.00]And every little window keeps a secret of its own for you\n[00:13.00]Extraordinary\n[00:16.00]نجوم الليل تغني معنا";
            var v = new DrawingVisual();
            using (var c = v.RenderOpen())
            {
                c.DrawRectangle(new LinearGradientBrush(Colors.Indigo, Colors.OrangeRed, 60), null, new Rect(0, 0, 300, 300));
                c.DrawEllipse(Brushes.Gold, null, new Point(210, 110), 50, 50);
                c.DrawEllipse(Brushes.DeepSkyBlue, null, new Point(90, 210), 60, 40);
            }
            var bmp = new RenderTargetBitmap(300, 300, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(v);
            bmp.Freeze();
            var song = new Song { Title = "Sample Song", Artist = "Nobody", Duration = 20, Lines = LyricsClient.Parse(lrc, 20), Art = ArtMaker.FromBitmap(bmp) };
            var sc = new Scenes();
            double[] times = { 2.0, 4.25, 6.6, 8.2, 11.6, 17.6 };
            var sw = Stopwatch.StartNew();
            for (int st = 0; st < Scenes.Names.Length; st++)
            {
                var sheet = new DrawingVisual();
                using (var c = sheet.RenderOpen())
                    for (int i = 0; i < times.Length; i++)
                    {
                        c.PushTransform(new MatrixTransform(1 / 3.0, 0, 0, 1 / 3.0, i % 2 * 650, i / 2 * 370));
                        sc.Draw(c, 1920, 1080, song, times[i], times[i], st, 0);
                        c.Pop();
                    }
                Png(sheet, 1290, 1100, Path.Combine(dir, "style" + (st + 1) + ".png"));
            }
            // Same moment in every style, with four very different covers.
            var covers = new[] { new[] { Colors.Navy, Colors.Orange, Colors.SkyBlue }, new[] { Colors.Black, Colors.Red, Colors.DarkRed }, new[] { Colors.Black, Colors.LightGray, Colors.Gray }, new[] { Colors.ForestGreen, Colors.Khaki, Colors.HotPink } };
            var themes = new DrawingVisual();
            using (var c = themes.RenderOpen())
                for (int k = 0; k < covers.Length; k++)
                {
                    var cv = new DrawingVisual();
                    using (var q = cv.RenderOpen())
                    {
                        q.DrawRectangle(new SolidColorBrush(covers[k][0]), null, new Rect(0, 0, 300, 300));
                        q.DrawEllipse(new SolidColorBrush(covers[k][1]), null, new Point(190, 120), 80, 80);
                        q.DrawEllipse(new SolidColorBrush(covers[k][2]), null, new Point(80, 230), 50, 50);
                    }
                    var cb = new RenderTargetBitmap(300, 300, 96, 96, PixelFormats.Pbgra32);
                    cb.Render(cv);
                    cb.Freeze();
                    song.Art = ArtMaker.FromBitmap(cb);
                    for (int st = 0; st < Scenes.Names.Length; st++)
                    {
                        c.PushTransform(new MatrixTransform(1 / 6.0, 0, 0, 1 / 6.0, st * 325, k * 185));
                        sc.Draw(c, 1920, 1080, song, 6.6, 6.6, st, 0);
                        c.Pop();
                    }
                }
            var intro = new Song { Title = "Sample Song", Artist = "Nobody", Duration = 60 };
            intro.Lines = LyricsClient.WithTitle(intro, new Line[0]);
            Png(themes, 2600, 735, Path.Combine(dir, "themes.png"));
            var idle = new DrawingVisual();
            using (var c = idle.RenderOpen())
                for (int i = 0; i < 2; i++)
                {
                    c.PushTransform(new MatrixTransform(1 / 3.0, 0, 0, 1 / 3.0, i * 650, 0));
                    sc.Draw(c, 1920, 1080, i == 0 ? intro : song, i == 0 ? 3 : 40, 3, 0, 0); // title in an intro, then a long outro
                    c.Pop();
                }
            Png(idle, 1290, 360, Path.Combine(dir, "idle.png"));
            // One word per reaction, half a second and a second and a half after it is sung.
            var words = "painting darkness flashing fire raining ocean snow love stars money flying falling shaking dancing spinning sunshine والقمر حبيبي time up down left right run stop big little sad crazy eyes music baby king phone world kitten lights out".Split(' ').ToList();
            words[words.Count - 2] += " out";
            words.RemoveAt(words.Count - 1);
            song.Lines = LyricsClient.Parse(string.Join("\n", words.Select((w, i) => "[" + i / 6 + ":" + (i % 6 * 10).ToString("00") + ".00]We feel the " + w)), words.Count * 10);
            var react = new DrawingVisual();
            using (var c = react.RenderOpen())
                for (int i = 0; i < words.Count; i++)
                    for (int j = 0; j < 2; j++)
                    {
                        double t = song.Lines[i].Words[3].Start + (j == 0 ? 0.55 : 1.5);
                        c.PushTransform(new MatrixTransform(1 / 5.0, 0, 0, 1 / 5.0, (i % 3 * 2 + j) * 388, i / 3 * 220));
                        sc.Draw(c, 1920, 1080, song, t, t, new[] { 0, 1, 3, 6, 7 }[i % 5], 0);
                        c.Pop();
                    }
            Png(react, 2328, (words.Count + 2) / 3 * 220, Path.Combine(dir, "react.png"));
        }

        static void Png(Visual v, int w, int h, string file)
        {
            var r = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            r.Render(v);
            var e = new PngBitmapEncoder();
            e.Frames.Add(BitmapFrame.Create(r));
            using (var f = File.Create(file)) e.Save(f);
        }
    }
}
