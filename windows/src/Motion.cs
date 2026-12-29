using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace LyricWallpaper
{
    // The first six animated styles, plus the logic that picks one for every line.
    public partial class Scenes
    {
        public static readonly string[] Names = { "Orbit (calm)", "Bubbles (calm)", "Bounce (medium)", "Tiles (medium)", "Banners (wild)", "Tunnel (wild)", "Fly-through (medium)", "Poster (wild)" };
        static readonly int[][] Tiers = { new[] { 0, 1 }, new[] { 2, 3, 6 }, new[] { 4, 5, 7 } }; // calm, medium, wild

        // ---------- choosing a style ----------
        readonly Dictionary<int, int> chosen = new Dictionary<int, int>();
        Song chosenFor;

        // Decided once per line, from how energetic the music is when the line begins.
        int StyleFor(int li, int fixedStyle, int screen)
        {
            if (fixedStyle >= 0) return fixedStyle;
            if (chosenFor != song) { chosen.Clear(); chosenFor = song; }
            int st;
            if (chosen.TryGetValue(li, out st)) return st;
            double x = Beat.Level;
            if (!Beat.Hearing)
            {
                // No sound to analyse: judge by how fast the words come.
                var ln = song.Lines[li];
                x = Clamp(ln.Words.Length / Math.Max(0.5, ln.Next - ln.Start) / 4.5);
            }
            int tier = x < 0.42 ? 0 : x < 0.60 ? 1 : 2, before;
            var pick = Tiers[tier];
            st = pick[(li + screen) % pick.Length];
            // Always a different scene from the line before.
            if (chosen.TryGetValue(li - 1, out before) && before == st) st = pick[(li + screen + 1) % pick.Length];
            Log.Write("line " + li + " energy " + x.ToString("0.00") + " -> " + Names[st]);
            return chosen[li] = st;
        }

        // ---------- colours: a new scheme on every line ----------
        class Scheme { public uint Bg, Fg; public uint[] Tile, On; }

        Scheme Colours(int li)
        {
            Func<int, double, double, uint> c = th.Tone;
            switch ((li % 4 + 4) % 4)
            {
                case 0: return Make(c(0, 0.6, 0.14), c(0, 0.6, 0.93), c(0, 0.9, 0.78), c(1, 0.9, 0.72), c(2, 0.9, 0.75));
                case 1: return Make(c(1, 0.9, 0.74), c(1, 0.8, 0.11), c(0, 0.7, 0.20), c(2, 0.7, 0.27), c(1, 0.7, 0.93));
                case 2: return Make(c(2, 0.65, 0.17), c(2, 0.6, 0.93), c(2, 0.9, 0.78), c(0, 0.9, 0.76), c(1, 0.9, 0.82));
                default: return Make(c(0, 0.9, 0.77), c(0, 0.8, 0.11), c(1, 0.7, 0.21), c(0, 0.7, 0.27), c(2, 0.7, 0.92));
            }
        }
        Scheme Make(uint bg, uint fg, params uint[] t)
        {
            return new Scheme { Bg = bg, Fg = fg, Tile = t, On = t.Select((x, i) => ((x >> 16 & 255) * 3 + (x >> 8 & 255) * 6 + (x & 255)) / 10 > 118 ? th.Tone(i, 0.8, 0.10) : th.Tone(i, 0.5, 0.95)).ToArray() };
        }

        // ---------- morphing shapes ----------
        static double Rad(int type, double a)
        {
            switch (type & 7)
            {
                case 0: return 0.97;                                                                            // circle
                case 1: return 0.95 + 0.055 * Math.Cos(9 * a);                                                    // cookie
                case 2: return 0.94 + 0.12 * Math.Cos(4 * a);                                                     // clover
                case 3: return 0.90 * Math.Pow(Math.Pow(Math.Abs(Math.Cos(a)), 4) + Math.Pow(Math.Abs(Math.Sin(a)), 4), -0.25); // soft square
                case 4: return 0.94 + 0.085 * Math.Cos(12 * a);                                                   // burst
                case 5: return 0.94 + 0.10 * Math.Cos(6 * a);                                                     // flower
                case 6: return 0.93 + 0.09 * Math.Cos(3 * a);                                                     // pebble
                default: return 0.95 + 0.07 * Math.Cos(8 * a);
            }
        }

        static StreamGeometry Blob(double cx, double cy, double rx, double ry, int from, int to, double mix, double rot)
        {
            const int N = 72;
            var p = new Point[N];
            for (int i = 0; i < N; i++)
            {
                double a = i * 2 * Math.PI / N, r = Rad(from, a + rot);
                if (mix > 0) r += (Rad(to, a + rot) - r) * mix;
                p[i] = new Point(cx + Math.Cos(a) * r * rx, cy + Math.Sin(a) * r * ry);
            }
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point((p[N - 1].X + p[0].X) / 2, (p[N - 1].Y + p[0].Y) / 2), true, true);
                for (int i = 0; i < N; i++) { var q = p[(i + 1) % N]; c.QuadraticBezierTo(p[i], new Point((p[i].X + q.X) / 2, (p[i].Y + q.Y) / 2), true, true); }
            }
            g.Freeze();
            return g;
        }

        // A shape that keeps changing into the next one and steps round with the beat.
        void Shape(double cx, double cy, double rx, double ry, int seed, uint col, double op = 1)
        {
            if (rx < 1 || ry < 1 || op <= 0) return;
            double u = Wall * 0.55 + seed * 0.37, f = u - Math.Floor(u);
            int k = (int)Math.Floor(u) + seed * 3;
            double rot = (Wall * 0.35 + Beat.Phase * 0.35) * ((seed & 1) == 0 ? 1 : -1);
            dc.DrawGeometry(op < 1 ? Faded(B(col).Color, op) : B(col), null, Blob(cx, cy, rx, ry, k, k + 1, InOut((f - 0.55) / 0.45), rot));
        }

        static double Spring(double t) { return t <= 0 ? 0 : 1 - Math.Exp(-7 * t) * Math.Cos(14 * t); }

        // Text centred on a point.
        void Say(Glyph g, double cx, double cy, double em, uint col, double op = 1, double rot = 0, double sy = 1)
        {
            if (em <= 0) return;
            dc.PushTransform(new RotateTransform(rot, cx, cy));
            Put(g, B(col), null, cx - g.Adv * em / 200, cy + em * 0.35 * sy, em, op, 0, sy);
            dc.Pop();
        }

        void Floaters(Scheme s, int n, int seed)
        {
            for (int i = 0; i < n; i++)
            {
                double a = Wall * (0.16 + 0.05 * i) + i * 2.4 + seed, z = H * (0.10 + 0.13 * Rnd(seed, i)) * (1 + 0.28 * Beat.Pulse);
                Shape(W * (0.5 + 0.52 * Math.Cos(a)), H * (0.5 + 0.50 * Math.Sin(a * 1.3 + i)), z, z, seed + i, s.Tile[i % 3], 0.22);
            }
        }

        void Confetti(double cx, double cy, double age, int seed, Scheme s, double size)
        {
            if (age <= 0 || age > 0.8) return;
            for (int i = 0; i < 12; i++)
            {
                double a = i * Math.PI / 6 + Rnd(seed, i), d = size * (0.9 + 1.5 * Rnd(seed, i + 30)) * Out(age / 0.7), z = size * 0.10 * (1 - age / 0.8) * (0.6 + Rnd(seed, i + 60));
                Shape(cx + Math.Cos(a) * d * 1.3, cy + Math.Sin(a) * d + age * age * H * 0.25, z, z, seed + i, s.Tile[i % 3]);
            }
        }

        // ---------- line to line ----------
        void Motion(int li, int fixedStyle, int screen)
        {
            var ln = song.Lines[li];
            int st = StyleFor(li, fixedStyle, screen);
            double a = (T - ln.Start) / Math.Min(0.30, (ln.Next - ln.Start) * 0.35);
            if (a >= 1) { Scene(ln, li, st); return; }
            // The new scene grows out of a shape, with a coloured ring running ahead of it.
            if (li > 0) Scene(song.Lines[li - 1], li - 1, StyleFor(li - 1, fixedStyle, screen)); else dc.DrawRectangle(B(Colours(-1).Bg), null, new Rect(0, 0, W, H));
            double cx = W * (0.35 + 0.3 * Rnd(li, 1)), cy = H * (0.35 + 0.25 * Rnd(li, 2)), R = Math.Sqrt(W * W + H * H) * 1.1, rot = a * 1.6;
            var s = Colours(li);
            double lead = R * Out(a * 1.3 + 0.08), main = R * Out(a);
            dc.DrawGeometry(B(s.Tile[0]), null, Blob(cx, cy, lead, lead, li, li, 0, rot));
            if (main < 1) return;
            dc.PushClip(Blob(cx, cy, main, main, li, li, 0, rot));
            Scene(ln, li, st);
            dc.Pop();
        }

        void Scene(Line ln, int li, int st)
        {
            var s = Colours(li);
            dc.DrawRectangle(B(s.Bg), null, new Rect(0, 0, W, H));
            switch (st)
            {
                case 0: Orbit(ln, li, s); break;
                case 1: Bubbles(ln, li, s); break;
                case 2: Bounce(ln, li, s); break;
                case 3: Tiles(ln, li, s); break;
                case 4: Banners(ln, li, s); break;
                case 5: Tunnel(ln, li, s); break;
                case 6: Flythrough(ln, li, s); break;
                default: Poster(ln, li, s); break;
            }
        }

        int Current(Line ln)
        {
            int c = 0;
            for (int i = 0; i < ln.Words.Length; i++) if (T >= ln.Words[i].Start) c = i;
            return c;
        }

        // ---------- 1. Orbit: sung words fly out and circle the current one ----------
        void Orbit(Line ln, int li, Scheme s)
        {
            Floaters(s, 5, li);
            double cx = W / 2, cy = H * 0.47;
            int c = Current(ln);
            for (int i = 0; i < 3; i++) // ripples
            {
                double f = (Beat.Phase * 0.5 + Wall * 0.12 + i / 3.0) % 1, z = H * (0.25 + 0.55 * f);
                dc.DrawGeometry(null, new Pen(Faded(B(s.Tile[1]).Color, (1 - f) * 0.4), H * 0.006), Blob(cx, cy, z, z, 1 + i * 2, 1, 0, Wall * 0.3));
            }
            for (int i = Math.Max(0, c - 7); i < c; i++)
            {
                var g = Get(ln.Words[i].Text, Black);
                double fly = Spring((T - ln.Words[i + 1].Start) * 0.75), a = Wall * 0.42 - (c - i) * 0.82 + Beat.Phase * 0.05;
                double em = H * 0.058, x = cx + Math.Cos(a) * W * 0.37 * fly, y = cy + Math.Sin(a) * H * 0.34 * fly;
                int k = i % 3;
                Shape(x, y, g.Adv * em / 100 * 0.56 + em * 0.75, em * 1.05, li + i, s.Tile[k]);
                Say(g, x, y, em, s.On[k]);
            }
            var w = Get(ln.Words[c].Text, Black);
            double age = T - ln.Words[c].Start, sp = Spring(age), big = H * 0.29 * (0.55 + 0.45 * sp) * (1 + 0.10 * Beat.Pulse);
            double fit = Math.Min(H * 0.17, W * 0.42 / w.Adv * 100);
            Confetti(cx, cy, age, li * 40 + c, s, H * 0.26);
            Shape(cx, cy, Math.Max(big, w.Adv * fit / 100 * 0.62 * (0.7 + 0.3 * sp)), big, li + c, s.Tile[c % 3]);
            Say(w, cx, cy, fit * sp, s.On[c % 3], 1, (1 - sp) * -25);
        }

        // ---------- 2. Bubbles: each word pops up in its own wobbling shape ----------
        void Bubbles(Line ln, int li, Scheme s)
        {
            Floaters(s, 4, li + 9);
            double em = H * 0.135;
            var gs = ln.Words.Select(w => Get(w.Text, Black)).ToArray();
            List<List<int>> rows;
            while (true)
            {
                rows = new List<List<int>> { new List<int>() };
                double x0 = 0, widest = 0;
                for (int i = 0; i < gs.Length; i++)
                {
                    double w = Wide(gs[i], em) * 2;
                    if (x0 > 0 && x0 + w > W * 0.88) { rows.Add(new List<int>()); x0 = 0; }
                    rows[rows.Count - 1].Add(i);
                    x0 += w;
                    widest = Math.Max(widest, x0);
                }
                if (rows.Count * em * 2.05 < H * 0.80 && widest < W * 0.92 || em < H * 0.03) break;
                em *= 0.93;
            }
            int c = Current(ln);
            bool rtl = Rtl(ln.Text);
            double y = H * 0.47 - (rows.Count - 1) * em * 1.02;
            foreach (var row in rows)
            {
                double used = row.Sum(i => Wide(gs[i], em) * 2), x = W / 2 - used / 2;
                foreach (int i in rtl ? Enumerable.Reverse(row) : row)
                {
                    double rx = Wide(gs[i], em), cx = x + rx, age = T - ln.Words[i].Start, sp = Spring(age);
                    double yy = y + Math.Sin(Wall * 2.2 + i * 1.3) * em * 0.07;
                    x += rx * 2;
                    if (age <= 0)
                    {
                        double dot = em * (0.13 + 0.05 * Math.Sin(Wall * 5 + i) + 0.10 * Beat.Pulse);
                        Shape(cx, yy, dot, dot, i, s.Tile[i % 3], 0.8); // waiting for its turn
                        continue;
                    }
                    double k = sp * (1 + (i == c ? 0.15 : 0.05) * Beat.Pulse);
                    Confetti(cx, yy, age, li * 40 + i, s, em * 1.5);
                    Shape(cx, yy, rx * k * 0.97, em * 1.0 * k, li + i, s.Tile[i % 3]);
                    Say(gs[i], cx, yy, em * k, s.On[i % 3], 1, Math.Sin(Wall * 2 + i) * 3.5 + (1 - sp) * 40);
                }
                y += em * 2.05;
            }
        }
        static double Wide(Glyph g, double em) { return g.Adv * em / 100 * 0.56 + em * 0.7; }

        // ---------- 3. Bounce: letters fall in, squash and keep dancing ----------
        void Bounce(Line ln, int li, Scheme s)
        {
            Floaters(s, 7, li + 20);
            var b = Layout(ln, W * 0.84, H * 0.175);
            double x0 = W * 0.08, y0 = H * 0.46 - b.Height / 2;
            int c = Current(ln);
            var cur = b.Words[c];
            double slide = InOut((T - cur.W.Start) / 0.18), px = x0 + cur.X, py = y0 + cur.Y + b.Em * 0.17;
            var wave = new StreamGeometry(); // wavy underline
            using (var q = wave.Open())
                for (int i = 0; i <= 40; i++)
                {
                    var p = new Point(px + cur.Width * slide * i / 40, py + Math.Sin(i * 0.8 - Wall * 9) * b.Em * 0.035 * (1 + Beat.Pulse));
                    if (i == 0) q.BeginFigure(p, false, false); else q.LineTo(p, true, true);
                }
            dc.DrawGeometry(null, P(s.Tile[c % 3], b.Em * 0.06), wave);
            for (int i = 0; i < b.Words.Count; i++)
            {
                var p = b.Words[i];
                if (T < p.W.Start) break;
                var letters = Letters(p.W.Text);
                double lx = x0 + p.X;
                for (int k = 0; k < letters.Length; k++)
                {
                    var g = Get(letters[k], Black);
                    double age = T - p.W.Start - k * 0.028, adv = g.Adv * b.Em / 100;
                    if (age > 0)
                    {
                        double sp = Spring(age), sy = 1 + 0.35 * Math.Exp(-6 * age) * Math.Sin(20 * age) + (i == c ? 0.14 : 0.05) * Beat.Pulse;
                        double hop = Math.Abs(Math.Sin(Wall * 3.2 - k * 0.45 - i)) * b.Em * (i == c ? 0.09 : 0.035);
                        double yy = y0 + p.Y - (1 - sp) * H * 0.42 - hop;
                        Put(g, B(i == c ? s.Tile[i % 3] : s.Fg), null, lx, yy, b.Em, Clamp(age * 12), (1 - sp) * (Rnd(li + i, k) - 0.5) * 120, sy);
                    }
                    lx += adv;
                }
            }
        }

        // ---------- 4. Tiles: a wall of panels that make room for the word being sung ----------
        void Tiles(Line ln, int li, Scheme s)
        {
            int n = ln.Words.Length, rows = n <= 2 ? 1 : n <= 7 ? 2 : n <= 14 ? 3 : 4, per = (n + rows - 1) / rows;
            var act = new double[n];
            for (int i = 0; i < n; i++)
            {
                double on = Spring((T - ln.Words[i].Start + 0.05) * 0.9), off = i + 1 < n ? InOut((T - ln.Words[i + 1].Start) / 0.35) : 0;
                act[i] = T < ln.Words[i].Start - 0.05 ? 0 : 0.35 * on + 0.65 * on * (1 - off);
            }
            bool rtl = Rtl(ln.Text);
            double gap = H * 0.014, sumR = 0, y = gap, full = H - gap;
            var rw = new double[rows];
            for (int r = 0; r < rows; r++)
            {
                double m = 0;
                for (int i = r * per; i < Math.Min(n, (r + 1) * per); i++) m = Math.Max(m, act[i]);
                if (r * per >= n) { rw[r] = 0; continue; }
                sumR += rw[r] = 0.55 + 1.1 * m;
            }
            for (int r = 0; r < rows; r++)
            {
                if (rw[r] <= 0) continue;
                double h = full * rw[r] / sumR - gap, x = gap, sum = 0;
                int a = r * per, z = Math.Min(n, a + per);
                for (int i = a; i < z; i++) sum += Weight(ln, i, act[i]);
                for (int j = 0; j < z - a; j++)
                {
                    int i = rtl ? z - 1 - j : a + j, k = (i + r) % 3;
                    double w = (W - gap) * Weight(ln, i, act[i]) / sum - gap, bump = act[i] > 0.6 ? Beat.Pulse * H * 0.008 : 0;
                    double rad = Math.Min(Math.Min(w, h) / 2, H * (0.05 + 0.10 * (1 - act[i])));
                    if (w > 2 && h > 2)
                    {
                        var rect = new Rect(x - bump, y - bump, w + 2 * bump, h + 2 * bump);
                        double lit = Clamp(act[i] * 2.5);
                        dc.DrawRoundedRectangle(lit >= 1 ? B(s.Tile[k]) : Faded(B(s.Tile[k]).Color, 0.25 + 0.75 * lit), null, rect, rad, rad);
                        double mx = x + w / 2, my = y + h / 2;
                        if (act[i] > 0.02)
                        {
                            dc.PushClip(new RectangleGeometry(rect, rad, rad));
                            double q = Math.Min(w, h) * 0.55;
                            Shape(x + w * (0.5 + 0.4 * Math.Cos(Wall * 0.8 + i)), y + h * (0.5 + 0.4 * Math.Sin(Wall * 1.1 + i)), q, q, i + li, s.On[k], 0.10);
                            var g = Get(ln.Words[i].Text, Black);
                            Say(g, mx, my, Math.Min(w * 0.80 / g.Adv * 100, h * 0.55), s.On[k], lit, Math.Sin(Wall * 2.3 + i) * 1.8);
                            dc.Pop();
                        }
                        else { double d = Math.Min(w, h) * (0.10 + 0.05 * Beat.Pulse); Shape(mx, my, d, d, i, s.Tile[k]); }
                    }
                    x += w + gap;
                }
                y += h + gap;
            }
        }
        static double Weight(Line ln, int i, double act) { return 0.4 + act * (1.3 + 0.12 * Math.Min(10, ln.Words[i].Text.Length)); }

        // ---------- 5. Banners: tilted strips race both ways, kicked along by the beat ----------
        void Banners(Line ln, int li, Scheme s)
        {
            int c = Current(ln);
            double bh = H * 0.235, tilt = (li & 1) == 0 ? -9 : 9;
            var g = Get(ln.Text.ToUpper() + "  ✱  ", Black);
            dc.PushTransform(new RotateTransform(tilt + 1.5 * Math.Sin(Wall * 0.9), W / 2, H / 2));
            for (int r = 0; r < 7; r++)
            {
                double enter = Out((T - ln.Start - r * 0.05) / 0.45), dir = (r & 1) == 0 ? 1 : -1;
                double y = H / 2 + (r - 3) * bh, em = bh * 0.70, len = g.Adv * em / 100;
                int k = (r + li) % 3;
                dc.PushTransform(new TranslateTransform(dir * (1 - enter) * W * 1.4, 0));
                dc.DrawRectangle(B(s.Tile[k]), null, new Rect(-W * 0.3, y - bh * 0.5, W * 1.6, bh * 1.01));
                double run = (Wall * W * 0.10 + Beat.Phase * W * 0.07) % len, x = -W * 0.2 - (dir > 0 ? len - run : run);
                double sy = 1 + 0.16 * Beat.Pulse;
                for (; x < W * 1.2; x += len) if (x + len > -W * 0.2) Put(g, B(s.On[k]), null, x, y + em * 0.36 * sy, em, 0.30, 0, sy);
                dc.Pop();
            }
            dc.Pop();
            Hero(ln, li, c, s, 0.30);
        }

        // ---------- 6. Tunnel: shapes rush outwards, one step per beat ----------
        void Tunnel(Line ln, int li, Scheme s)
        {
            const int N = 9;
            double f = Beat.Phase * 0.8 + Wall * 0.55, fl = Math.Floor(f), frac = f - fl, max = Math.Sqrt(W * W + H * H) * 0.62;
            double cx = W / 2 + Math.Sin(Wall * 0.9) * W * 0.03, cy = H * 0.48 + Math.Cos(Wall * 1.1) * H * 0.03;
            for (int i = N; i >= 0; i--)
            {
                double z = Math.Pow((i + frac) / N, 1.7) * max * (1 + 0.05 * Beat.Pulse);
                int id = i - (int)(fl % 5040) + 5040, k = id % 3;
                if (z < 2) continue;
                dc.DrawGeometry(B(s.Tile[k]), null, Blob(cx, cy, z * 1.12, z, li + 1, li + 2, 0.5 + 0.5 * Math.Sin(Wall * 1.3), Wall * 0.5 + id * 0.22));
            }
            Hero(ln, li, Current(ln), s, 0.34);
        }

        // The current word, huge, slamming into a shape in the middle.
        void Hero(Line ln, int li, int c, Scheme s, double size)
        {
            var g = Get(ln.Words[c].Text.ToUpper(), Black);
            double age = T - ln.Words[c].Start, sp = Spring(age * 1.25), slam = 1 + (1 - sp) * 1.1;
            double em = Math.Min(H * size, W * 0.66 / g.Adv * 100), cx = W / 2, cy = H * 0.48, k = 1 + 0.13 * Beat.Pulse;
            double rx = g.Adv * em / 100 * 0.60 + em * 0.55, ry = em * 0.95 + H * 0.04;
            Confetti(cx, cy, age, li * 40 + c, s, H * 0.38);
            Shape(cx + H * 0.012, cy + H * 0.02, rx * k * (0.7 + 0.3 * sp), ry * k * (0.7 + 0.3 * sp), li + c, 0x000000, 0.25);
            Shape(cx, cy, rx * k * (0.7 + 0.3 * sp), ry * k * (0.7 + 0.3 * sp), li + c, s.Bg);
            Say(g, cx, cy, em * slam * (1 + 0.05 * Beat.Pulse), s.Fg, Clamp(age * 12), ((c & 1) == 0 ? -1 : 1) * (3 + (1 - sp) * 14));
        }
    }
}
