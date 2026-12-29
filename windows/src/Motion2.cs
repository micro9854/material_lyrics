using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace LyricWallpaper
{
    // Styles 7 and 8.
    public partial class Scenes
    {
        // ---------- 7. Fly-through: words come out of the distance and rush past the camera ----------
        void Flythrough(Line ln, int li, Scheme s)
        {
            double vx = W / 2 + Math.Sin(Wall * 0.5) * W * 0.03, vy = H * 0.36 + Math.Cos(Wall * 0.6) * H * 0.02;
            for (int i = 3; i >= 1; i--) // light at the end
            {
                double z = H * 0.26 * i * (1 + 0.10 * Beat.Pulse);
                Shape(vx, vy, z * 1.5, z, li + i, s.Tile[li % 3], 0.13);
            }
            for (int i = 0; i < 26; i++) // shapes drifting past
            {
                double f = (Wall * 0.10 + Beat.Phase * 0.06 + Rnd(i, li)) % 1, k = 0.12 / (1.08 - f), a = Rnd(i, 7) * 2 * Math.PI;
                double x = vx + Math.Cos(a) * W * 0.62 * k, y = vy + Math.Sin(a) * H * 0.72 * k, z = H * 0.030 * k * (0.6 + Rnd(i, 9));
                Shape(x, y, z, z, i, s.Tile[i % 3], Clamp(f * 2) * 0.65);
            }

            int c = Current(ln), n = ln.Words.Length;
            double age = T - ln.Words[c].Start, dur = Math.Max(0.15, (c + 1 < n ? ln.Words[c + 1].Start : ln.End) - ln.Words[c].Start);
            // The camera hurries to each word as it is sung, then drifts on towards the next.
            double cam = Lerp(c - 0.75, c, Out(age / 0.25)) + 0.25 * Clamp(age / dur);
            for (int i = Math.Min(n - 1, c + 4); i >= Math.Max(0, c - 1); i--)
            {
                double z = i - cam;
                if (z < -0.97) continue;
                var g = Get(ln.Words[i].Text, Black);
                double k = 1 / (1 + 0.95 * z), side = (i + li & 1) == 0 ? -1 : 1;
                double em = Math.Min(H * 0.23, W * 0.50 / g.Adv * 100) * k * (i == c ? 1 + 0.07 * Beat.Pulse : 1);
                double x = vx + side * W * (0.05 + 0.08 * Rnd(li, i)) * k, y = vy + H * 0.19 * k;
                double op = z > 0 ? 0.9 / (1 + 1.5 * z) : 1 - Clamp((-z - 0.30) / 0.55), rot = side * 2.5 + Math.Sin(Wall * 1.4 + i) * 1.5;
                uint col = i == c ? s.Fg : s.Tile[i % 3];
                double speed = i < c ? 1 : i == c ? 0.6 * Math.Pow(1 - Clamp(age / 0.25), 2) : 0;
                if (speed > 0.02) // motion blur
                    for (int q = 6; q >= 1; q--)
                    {
                        double m = 1 + (i < c ? 0.07 : -0.05) * q * speed;
                        Say(g, vx + (x - vx) * m, vy + (y - vy) * m, em * m, col, op * 0.20, rot);
                    }
                Say(g, x, y, em, col, i < c ? op * 0.35 : op, rot);
            }
        }

        // ---------- 8. Poster: quiet words gather in the middle, key words fill the screen ----------
        class Part { public int From, Count, Panel; public bool Big; }
        static readonly HashSet<string> Small = new HashSet<string>(("a an the and or but if of to in on at by for from with is are was were be been am i im ill id ive you your youre my me we us he she him her his it its they them " +
            "this that so as do dont did will would can cant could got get just like what when than then there").Split(' '));

        public static bool IsSmall(string w) { return Small.Contains(new string(w.ToLowerInvariant().Where(char.IsLetter).ToArray())); }

        static List<Part> Parts(Line ln)
        {
            var r = new List<Part>();
            double flipped = -9;
            int panel = 0;
            for (int i = 0; i < ln.Words.Length; i++)
            {
                string w = new string(ln.Words[i].Base.ToLowerInvariant().Where(char.IsLetter).ToArray());
                double len = (i + 1 < ln.Words.Length ? ln.Words[i + 1].DueStart : ln.DueNext) - ln.Words[i].DueStart; // planned times, so a held word does not change the layout
                bool big = i == ln.Words.Length - 1 || !Small.Contains(w) && w.Length > 1 && len >= 0.24;
                var last = r.Count > 0 ? r[r.Count - 1] : null;
                if (!big && last != null && !last.Big) { last.Count++; continue; }
                // The whole screen changes colour here, so never more than twice a second.
                if (ln.Words[i].Start - flipped >= 0.5) { panel++; flipped = ln.Words[i].Start; }
                r.Add(new Part { From = i, Count = 1, Big = big, Panel = panel });
            }
            return r;
        }

        void Poster(Line ln, int li, Scheme s)
        {
            var parts = Parts(ln);
            // Colour changes on top of a flashing reaction would be too much flicker.
            if (hits.Any(h => h.Kind == Fx.Flash && h.Start < ln.Next && h.End > ln.Start)) foreach (var p in parts) p.Panel = 1;
            int c = Current(ln), at = parts.FindLastIndex(p => p.From <= c);
            var part = parts[at];
            double age = T - ln.Words[part.From].Start;
            uint bg, fg, accent;
            Panel(s, part.Panel, out bg, out fg, out accent);
            if (at > 0 && parts[at - 1].Panel != part.Panel && age < 0.16)
            {
                uint b0, f0, a0;
                Panel(s, parts[at - 1].Panel, out b0, out f0, out a0);
                dc.DrawRectangle(B(b0), null, new Rect(0, 0, W, H));
                double w = W * 1.3 * Out(age / 0.16);
                dc.DrawRoundedRectangle(B(bg), null, new Rect((part.Panel & 1) == 0 ? -W * 0.1 : W * 1.1 - w, -H * 0.1, w, H * 1.2), H * 0.2, H * 0.2);
            }
            else dc.DrawRectangle(B(bg), null, new Rect(0, 0, W, H));

            if (part.Big) { Giant(ln.Words[part.From].Text.ToUpper(), age, li, part.From, bg, fg, accent); return; }
            for (int i = 0; i < 3; i++)
            {
                double z = H * (0.30 + 0.13 * i) * (1 + 0.07 * Beat.Pulse);
                Shape(W / 2, H * 0.47, z * 1.5, z, li + i, accent, 0.12);
            }
            double em = H * 0.095, gap = em * 0.30, total = -gap;
            for (int i = 0; i < part.Count; i++) total += Get(ln.Words[part.From + i].Text, Black).Adv * em / 100 + gap;
            if (total > W * 0.8) { em *= W * 0.8 / total; gap = em * 0.30; total = W * 0.8; }
            bool rtl = Rtl(ln.Text);
            double x = W / 2 + (rtl ? total / 2 : -total / 2);
            for (int i = 0; i < part.Count; i++)
            {
                var w = ln.Words[part.From + i];
                var g = Get(w.Text, Black);
                double adv = g.Adv * em / 100, sp = Spring((T - w.Start) * 1.2), cx = rtl ? x - adv / 2 : x + adv / 2;
                if (T >= w.Start) Say(g, cx, H * 0.47 + (1 - sp) * em * 0.7, em * (0.8 + 0.2 * sp), fg, Clamp((T - w.Start) * 10));
                x += (adv + gap) * (rtl ? -1 : 1);
            }
        }

        static void Panel(Scheme s, int i, out uint bg, out uint fg, out uint accent)
        {
            int k = i % 4;
            if (k == 1) { bg = s.Bg; fg = s.Fg; accent = s.Tile[0]; }
            else { k = k == 0 ? 2 : k - 2; bg = s.Tile[k]; fg = s.On[k]; accent = s.On[k]; }
        }

        // One word stretched over the whole screen, in one of four looks.
        void Giant(string text, double age, int li, int wi, uint bg, uint fg, uint accent)
        {
            var g = Get(text, Black);
            bool joined = Joined(text);
            double em = Math.Min(W * 0.88 / g.Box.Width * 100, H * (joined ? 0.75 : 0.95));
            double sy = Math.Max(1, Math.Min(joined ? 1.4 : 3.4, H * 0.66 / (g.Box.Height * em / 100)));
            if (g.Box.Height * em / 100 * sy > H * 0.8) em *= H * 0.8 / (g.Box.Height * em / 100 * sy);
            sy *= 1 + 0.07 * Beat.Pulse;
            double x = W / 2 - (g.Box.X + g.Box.Width / 2) * em / 100, y = H * 0.48 - (g.Box.Y + g.Box.Height / 2) * em / 100 * sy;
            int look = (int)(Rnd(li * 7 + 3, wi) * 4);
            double pop = 0.85 + 0.15 * Spring(age * 1.4);
            dc.PushTransform(new ScaleTransform(pop, pop, W / 2, H * 0.48));
            if (look == 0) // letters shoot up one after another and dance like an equaliser
            {
                var ls = Letters(text);
                double lx = x;
                for (int k = 0; k < ls.Length; k++)
                {
                    var l = Get(ls[k], Black);
                    double a = age + 0.04 - k * Math.Min(0.04, 0.25 / ls.Length);
                    if (a > 0) Put(l, B(fg), null, lx, y, em, 1, 0, sy * Spring(a * 1.2) * (1 + 0.05 * Math.Sin(Wall * 5 + k * 1.1)));
                    lx += l.Adv * em / 100;
                }
            }
            else if (look == 1) // glow
            {
                for (int i = 4; i >= 1; i--)
                {
                    var pen = new Pen(Faded(B(accent).Color, 0.10 + 0.05 * Beat.Pulse), i * 5.0 * (1 + 0.6 * Beat.Pulse)) { LineJoin = PenLineJoin.Round };
                    Put(g, null, pen, x, y, em, 1, 0, sy);
                }
                Put(g, B(fg), null, x, y, em, 1, 0, sy);
            }
            else if (look == 2) // letters filled with glittering shapes
            {
                Put(g, B(fg), null, x, y, em, 1, 0, sy);
                var clip = g.G.Clone();
                clip.Transform = new MatrixTransform(em / 100, 0, 0, em / 100 * sy, x, y);
                clip.Freeze();
                dc.PushClip(clip);
                double wide = g.Box.Width * em / 100;
                for (int i = 0; i < 70; i++)
                {
                    double tw = Math.Sin(Wall * (2 + 3 * Rnd(i, 4)) + i), z = H * (0.012 + 0.030 * Rnd(i, 5)) * (0.6 + 0.4 * tw);
                    Shape(W / 2 + (Rnd(i, 2) - 0.5) * wide, H * (0.48 + (Rnd(i, 3) - 0.5) * 0.68), z, z, i, bg, 0.30 + 0.45 * Math.Max(0, tw));
                }
                dc.Pop();
            }
            else // slices sliding into place, knocked about by the beat
            {
                const int N = 7;
                for (int i = 0; i < N; i++)
                {
                    double off = (Rnd(li + i, wi) - 0.5) * W * (0.9 * Math.Exp(-9 * age) + 0.035 * Beat.Pulse);
                    dc.PushClip(new RectangleGeometry(new Rect(-W, H * i / N, W * 3, H / N + 1.5)));
                    Put(g, B(fg), null, x + off, y, em, 1, 0, sy);
                    dc.Pop();
                }
            }
            dc.Pop();
        }
    }
}
