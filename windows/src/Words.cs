using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace LyricWallpaper
{
    // Reads words.txt and decides what each sung word sets off. The drawing is in React.cs.
    public partial class Scenes
    {
        public static bool Reacts = true;
        public enum Fx { Colour, Dark, Flash, Fire, Rain, Water, Snow, Heart, Stars, Money, Fly, Fall, Shake, Dance, Spin, Sun, Time, Up, Down, Left, Right, Go, Stop, Big, Small, Sad, Angry, Eyes, Icon }
        class Hit
        {
            public Fx Kind;
            public string Icon;
            public Word First, Last, Over; // Over: a later word whose reaction takes this one's place
            public double Len;
            // Tied to the words, so a reaction waits and lasts along with a held word.
            public double Start { get { return First.Start; } }
            public double End { get { double t = Last.Start + Len + Last.Stretch; return Over == null ? t : Math.Min(t, Over.Start + 0.4); } }
        }
        class Sense { public Fx Kind; public string Icon; }

        static readonly Dictionary<string, Sense> exact = new Dictionary<string, Sense>();
        static readonly List<KeyValuePair<string, Sense>> starts = new List<KeyValuePair<string, Sense>>();

        static Scenes()
        {
            using (var r = new StreamReader(typeof(Scenes).Assembly.GetManifestResourceStream("words.txt")))
                for (string row; (row = r.ReadLine()) != null; )
                {
                    int colon = row.IndexOf(':');
                    if (row.StartsWith("#") || colon < 0) continue;
                    string head = row.Substring(0, colon).Trim();
                    var s = head.StartsWith("icon ") ? new Sense { Kind = Fx.Icon, Icon = head.Substring(5).Trim() } : new Sense { Kind = (Fx)Enum.Parse(typeof(Fx), head, true) };
                    foreach (string w in row.Substring(colon + 1).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                        if (w.EndsWith("*")) starts.Add(new KeyValuePair<string, Sense>(w.TrimEnd('*'), s));
                        else if (!exact.ContainsKey(w)) exact[w] = s;
                }
            starts = starts.OrderByDescending(x => x.Key.Length).ToList(); // the closest match first
        }

        static Sense Lookup(string w)
        {
            Sense s;
            if (exact.TryGetValue(w, out s)) return s;
            foreach (var p in starts) if (w.StartsWith(p.Key, StringComparison.Ordinal)) return p.Value;
            return null;
        }

        static Sense Meaning(string word)
        {
            string w = Regex.Replace(word.ToLowerInvariant(), @"['’].*$|[^\p{L}]", "");
            if (w.Length == 0) return null;
            var found = Lookup(w);
            if (found != null || w[0] < 0x0600 || w[0] > 0x06FF) return found;
            w = w.Replace('أ', 'ا').Replace('إ', 'ا').Replace('آ', 'ا').Replace('ى', 'ي').Replace('ة', 'ه').Replace("ـ", "");
            string bare = Regex.Replace(w, "^(وال|بال|فال|كال|لل|ال|و|ب)(?=..)", ""), cut = "(?<=..)(ي|ك|ه|نا|كم|هم|ها)$";
            return Lookup(w) ?? Lookup(bare) ?? Lookup(Regex.Replace(w, cut, "")) ?? Lookup(Regex.Replace(bare, cut, ""));
        }

        Line[] hitsFor;
        List<Hit> hits = new List<Hit>();

        // Every reaction in the song, worked out once.
        void Listen()
        {
            if (hitsFor == song.Lines) return;
            hitsFor = song.Lines;
            var all = new List<Hit>();
            foreach (var ln in hitsFor)
            {
                bool off = Regex.IsMatch(ln.Text, @"\blights?\b.*\b(out|off|down|low)\b|\b(no|off) (the )?lights?\b", RegexOptions.IgnoreCase);
                foreach (var w in ln.Words)
                {
                    var m = Meaning(w.Base);
                    if (m == null) continue;
                    var kind = m.Kind == Fx.Flash && off ? Fx.Dark : m.Kind;
                    double len = kind <= Fx.Sun ? 2.6 : 1.9;
                    var live = all.Where(h => h.End > w.Start).ToList();
                    var same = live.FindLast(h => h.Kind == kind && h.Icon == m.Icon);
                    if (same != null) { same.Last = w; same.Over = null; continue; } // keeps going instead of restarting
                    // Two at a time is lively, more is a mess: the oldest makes room.
                    if (live.Count >= 2) { var old = live.OrderBy(h => h.End).First(); if (old.Over == null) old.Over = w; }
                    all.Add(new Hit { Kind = kind, Icon = m.Icon, First = w, Last = w, Len = len });
                }
            }
            hits = all;
        }

        static double Power(Hit h, double t) { return Math.Min(Clamp((t - h.Start) / 0.12), Clamp((h.End - t) / 0.4)); }

        // "Stop" holds the animation still for a moment, then lets it catch up.
        void Hold()
        {
            foreach (var h in hits)
                if (h.Kind == Fx.Stop && T > h.Start && T < h.Start + 1.6) { double a = T - h.Start; Wall -= a < 0.9 ? a : 0.9 * (1 - InOut((a - 0.9) / 0.7)); return; }
        }

        // ---------- moving the whole scene ----------
        bool PushMove(int li)
        {
            double x = 0, y = 0, rot = 0, zoom = 0, shrink = 0;
            if (Reacts)
            {
                // Every single word gives the scene a kick, each in its own direction.
                var ln = song.Lines[li];
                int c = Current(ln);
                double a = T - ln.Words[c].Start, g = Rnd(li, c + 200) * 2 * Math.PI, k = a < 0 ? 0 : Math.Sin(Math.Min(1, a / 0.07) * Math.PI / 2) * Math.Exp(-7 * a);
                x += Math.Cos(g) * W * 0.003 * k;
                y += Math.Sin(g) * H * 0.004 * k;
                rot += (Rnd(li, c + 300) - 0.5) * 0.4 * k;
                // While a word is held the camera slowly closes in on it.
                double held = ln.Words[c].Stretch;
                zoom = 0.020 + 0.018 * k + 0.12 * Out(held / 3) * (1 - Clamp((T - ln.Words[c].Start - held) / 0.5));
            }
            foreach (var h in hits)
            {
                double e = Power(h, T), a = T - h.Start;
                if (e <= 0) continue;
                double kick = e * Math.Exp(-3.5 * (a % 0.5)), push = e * Math.Sin(Math.Min(1, a / 0.35) * Math.PI / 2) * Math.Exp(-1.1 * a);
                switch (h.Kind)
                {
                    case Fx.Shake: x += Math.Sin(a * 38) * W * 0.004 * kick; y += Math.Cos(a * 33) * H * 0.005 * kick; zoom = Math.Max(zoom, e * 0.06 + 0.05 * kick); break;
                    case Fx.Angry: x += Math.Sin(a * 30) * W * 0.0018 * e; y += Math.Cos(a * 26) * H * 0.002 * e; zoom = Math.Max(zoom, 0.05 * e); break;
                    case Fx.Spin: rot += e * 7 * Math.Sin(a * 3.2); zoom = Math.Max(zoom, 0.28 * e); break;
                    case Fx.Fly: y += e * H * 0.035 * Math.Sin(a * 2.6); rot += e * 2 * Math.Sin(a * 1.7); zoom = Math.Max(zoom, 0.16 * e); break;
                    case Fx.Fall: { double k = e * Math.Exp(-2.2 * a); y += H * 0.04 * k * Math.Cos(a * 8); rot += 2 * k * Math.Sin(a * 8); zoom = Math.Max(zoom, 0.24 * e); break; }
                    case Fx.Up: y -= H * 0.07 * push; zoom = Math.Max(zoom, 0.16 * e); break;
                    case Fx.Down: y += H * 0.07 * push; zoom = Math.Max(zoom, 0.16 * e); break;
                    case Fx.Left: x -= W * 0.06 * push; rot -= 2.5 * push; zoom = Math.Max(zoom, 0.20 * e); break;
                    case Fx.Right: x += W * 0.06 * push; rot += 2.5 * push; zoom = Math.Max(zoom, 0.20 * e); break;
                    case Fx.Go: zoom = Math.Max(zoom, 0.04 + 0.20 * push); break;
                    case Fx.Big: zoom = Math.Max(zoom, 0.04 + 0.32 * e * (0.35 + 0.65 * Math.Exp(-1.8 * a)) * Spring(a)); break;
                    case Fx.Small: shrink = Math.Max(shrink, 0.42 * e * Out(a / 0.3)); break;
                    case Fx.Sad: y += H * 0.02 * e * Out(a); rot += 1.6 * e * Out(a); zoom = Math.Max(zoom, 0.10 * e); break;
                }
            }
            if (zoom <= 0 && shrink <= 0) return false;
            if (shrink > 0) dc.DrawRectangle(B(Colours(li).Tile[1]), null, new System.Windows.Rect(0, 0, W, H));
            double s = (1 + zoom) * (1 - shrink);
            var m = Matrix.Identity;
            m.ScaleAt(s, s, W / 2, H / 2);
            m.RotateAt(rot, W / 2, H / 2);
            m.Translate(x, y);
            dc.PushTransform(new MatrixTransform(m));
            // While shrunk, the scene is a rounded card.
            double r = H * 0.12 * Clamp(shrink * 4);
            dc.PushClip(new RectangleGeometry(new System.Windows.Rect(0, 0, W, H), r, r));
            return true;
        }

        // ---------- drawing over it ----------
        void Overlay(int li)
        {
            var s = Colours(li);
            if (Reacts)
            {
                // A ripple for every word, wherever it is.
                var ln = song.Lines[li];
                int c = Current(ln);
                double a = T - ln.Words[c].Start, f = a / 0.55, z = H * (0.20 + 0.75 * Out(f));
                if (f > 0 && f < 1) dc.DrawGeometry(null, new Pen(Faded(B(s.Tile[c % 3]).Color, 0.55 * (1 - f)), H * 0.022 * (1 - f) + 1), Blob(W / 2, H * 0.47, z * 1.3, z, li + c, li + c, 0, a));
            }
            foreach (var h in hits)
            {
                double e = Power(h, T);
                if (e > 0) Effect(h, e, T - h.Start, s);
            }
        }
    }
}
