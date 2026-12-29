using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace LyricWallpaper
{
    // Drawing helpers and the entry point. The styles are in Motion.cs and Motion2.cs, reactions to the words in React.cs.
    public partial class Scenes
    {
        DrawingContext dc;
        double W, H, T, Wall;
        Song song;
        Theme th;

        // ---------- helpers ----------
        class Glyph { public Geometry G; public double Adv; public Rect Box; }

        static Typeface Face(string family, bool italic, FontWeight w)
        {
            return new Typeface(new FontFamily(family), italic ? FontStyles.Italic : FontStyles.Normal, w, FontStretches.Normal);
        }
        static readonly Typeface Ui = Face("Segoe UI", false, FontWeights.SemiBold);

        static readonly Dictionary<string, Glyph> cache = new Dictionary<string, Glyph>();

        // Outline of a string at em = 100, baseline at y = 0.
        static Glyph Get(string s, Typeface f)
        {
            string key = f.GetHashCode() + "|" + s;
            Glyph g;
            if (cache.TryGetValue(key, out g)) return g;
            if (cache.Count > 3000) cache.Clear();
#pragma warning disable 618
            var ft = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, f, 100, Brushes.Black);
#pragma warning restore 618
            // Flattened once here, so curves are not recomputed on every frame.
            Geometry geo = ft.BuildGeometry(new Point(0, -ft.Baseline)).GetFlattenedPathGeometry(0.12, ToleranceType.Absolute);
            geo.Freeze();
            g = new Glyph { G = geo, Adv = ft.WidthIncludingTrailingWhitespace, Box = geo.IsEmpty() ? new Rect(0, -70, 1, 70) : geo.Bounds };
            cache[key] = g;
            return g;
        }

        static bool Joined(string s) { return s.Any(c => c >= 0x0590 && c < 0x1100 || c >= 0xD800 && c < 0xE000 || c >= 0x0300 && c < 0x0370); }
        static bool Rtl(string s) { return s.Any(c => c >= 0x0590 && c < 0x0900); }

        // Letters that may be animated separately. Joined scripts (Arabic, Hindi...) stay whole.
        static string[] Letters(string s) { return Joined(s) ? new[] { s } : s.Select(c => c.ToString()).ToArray(); }

        static double Clamp(double x) { return x < 0 ? 0 : x > 1 ? 1 : x; }
        static double Out(double x) { x = 1 - Clamp(x); return 1 - x * x * x; }
        static double InOut(double x) { x = Clamp(x); return x * x * (3 - 2 * x); }
        static double Lerp(double a, double b, double x) { return a + (b - a) * x; }
        static double Rnd(int a, int b)
        {
            unchecked
            {
                uint h = (uint)(a * 374761393 + b * 668265263);
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777216.0;
            }
        }

        static readonly Dictionary<uint, SolidColorBrush> brushes = new Dictionary<uint, SolidColorBrush>();
        static SolidColorBrush B(uint rgb)
        {
            SolidColorBrush b;
            if (!brushes.TryGetValue(rgb, out b))
            {
                b = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
                b.Freeze();
                brushes[rgb] = b;
            }
            return b;
        }
        static readonly Dictionary<Color, SolidColorBrush> faded = new Dictionary<Color, SolidColorBrush>();
        static SolidColorBrush Faded(Color c, double op)
        {
            c.A = (byte)(Math.Round(Clamp(op) * 85) * 3);
            SolidColorBrush b;
            if (faded.TryGetValue(c, out b)) return b;
            if (faded.Count > 4000) faded.Clear();
            b = new SolidColorBrush(c);
            b.Freeze();
            return faded[c] = b;
        }
        static Pen P(uint c, double w)
        {
            var p = new Pen(B(c), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            p.Freeze();
            return p;
        }
        // Draw an outline: em size, position, optional vertical stretch, rotation (deg) and skew.
        void Put(Glyph g, Brush b, Pen pen, double x, double y, double em, double op, double rot = 0, double sy = 1, double skewY = 0)
        {
            if (op <= 0.004 || em <= 0.2) return;
            // A see-through colour is far cheaper than an opacity layer.
            var solid = b as SolidColorBrush;
            if (op < 1 && pen == null && solid != null) { b = Faded(solid.Color, op); op = 1; }
            double s = em / 100;
            var m = new Matrix(s, skewY * s, 0, s * sy, 0, 0);
            if (rot != 0) m.Rotate(rot);
            m.Translate(x, y);
            if (op < 1) dc.PushOpacity(op);
            dc.PushTransform(new MatrixTransform(m));
            dc.DrawGeometry(b, pen, g.G);
            dc.Pop();
            if (op < 1) dc.Pop();
        }

        // ---------- entry point ----------
        public void Draw(DrawingContext ctx, double w, double h, Song s, double t, double wall, int style, int screen)
        {
            dc = ctx; W = w; H = h; song = s; th = s != null && s.Art != null ? s.Art.Theme : Theme.Default; T = t; Wall = wall;
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, W, H)));
            // The last line stays up through instrumental parts, still moving to the beat.
            if (s != null && s.Lines != null && s.Lines.Length > 0) 
            {
                int li = Math.Max(0, s.LineAt(t));
                if (Reacts) Listen(); else { hits.Clear(); hitsFor = null; }
                Hold();
                bool moved = PushMove(li);
                Motion(li, style, screen);
                if (moved) { dc.Pop(); dc.Pop(); }
                Overlay(li);
                Pill();
            }
            else dc.DrawRectangle(B(Colours(0).Bg), null, new Rect(0, 0, W, H));
            dc.Pop();
        }
    }
}
