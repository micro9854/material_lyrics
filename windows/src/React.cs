using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace LyricWallpaper
{
    // Reactions: what the words say happens on screen, over whichever style is showing.
    public partial class Scenes
    {
        static double Fr(double x) { return x - Math.Floor(x); }

        void Effect(Hit hit, double e, double a, Scheme s)
        {
            switch (hit.Kind)
            {
                case Fx.Flash:
                    Beams(e, a, new uint[] { 0xFFFFFF, 0xFFF3C4, 0xFFFFFF, 0xFFF3C4 }, 0.26);
                    for (int i = 0; i < 9; i++) // camera flashes
                    {
                        double f = Fr(a * 1.1 + Rnd(i, 1)), z = H * 0.09 * Math.Exp(-5 * f) * e;
                        int n = (int)Math.Floor(a * 1.1 + Rnd(i, 1));
                        Glint(W * Rnd(i, n + 50), H * Rnd(i, n + 90), z, 0xFFFFFF, 1);
                    }
                    // Two soft flashes a second: strong, but under the three a second that can trigger seizures.
                    dc.DrawRectangle(Faded(Colors.White, 0.82 * e * Math.Exp(-6.5 * (a % 0.5))), null, new Rect(0, 0, W, H));
                    break;
                case Fx.Fire:
                    Hills(0.27 * e, 0xF4511E, 0.90, (x, i) => 0.55 + 0.25 * Math.Sin(x * 23 + Wall * 5) + 0.30 * Math.Abs(Math.Sin(x * 41 - Wall * 7)));
                    Hills(0.19 * e, 0xFF9800, 0.92, (x, i) => 0.55 + 0.25 * Math.Sin(x * 29 - Wall * 6) + 0.30 * Math.Abs(Math.Sin(x * 47 + Wall * 8)));
                    Hills(0.10 * e, 0xFFE082, 0.95, (x, i) => 0.55 + 0.25 * Math.Sin(x * 31 + Wall * 7) + 0.30 * Math.Abs(Math.Sin(x * 53 - Wall * 9)));
                    for (int i = 0; i < 26; i++)
                    {
                        double f = Fr(Wall * (0.35 + 0.3 * Rnd(i, 1)) + Rnd(i, 2)), z = H * 0.014 * (1 - f) * (0.6 + Rnd(i, 3));
                        Shape(W * (Rnd(i, 4) + 0.02 * Math.Sin(Wall * 3 + i)), H * (1 - 0.85 * f), z, z, i, i % 2 == 0 ? 0xFFB74Du : 0xFFE082u, e);
                    }
                    break;
                case Fx.Rain:
                    dc.DrawRectangle(Faded(B(0x1B3A5C).Color, 0.30 * e), null, new Rect(0, 0, W, H)); // overcast
                    var drops = new StreamGeometry();
                    using (var q = drops.Open())
                        for (int i = 0; i < 90; i++)
                        {
                            double f = Fr(Wall * (0.9 + 0.7 * Rnd(i, 1)) + Rnd(i, 2)), len = H * (0.03 + 0.04 * Rnd(i, 3)), x = W * (Rnd(i, 4) * 1.1 - 0.12 * f), y = H * (1.15 * f - 0.08);
                            q.BeginFigure(new Point(x, y), false, false);
                            q.LineTo(new Point(x - len * 0.12, y + len), true, false);
                        }
                    drops.Freeze();
                    dc.DrawGeometry(null, new Pen(Faded(B(0xB3D7FF).Color, 0.95 * e), H * 0.0055) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, drops);
                    for (int i = 0; i < 12; i++) // splashes
                    {
                        double f = Fr(Wall * 1.6 + Rnd(i, 5)), w = H * 0.05 * f;
                        dc.DrawEllipse(null, new Pen(Faded(B(0xB3D7FF).Color, (1 - f) * e), H * 0.003), new Point(W * Rnd(i, 6), H * (0.95 + 0.04 * Rnd(i, 7))), w, w * 0.25);
                    }
                    break;
                case Fx.Water:
                    for (int l = 0; l < 3; l++)
                    {
                        int k = l;
                        Hills((0.33 - 0.08 * l) * e, new uint[] { 0x4FC3F7, 0x0288D1, 0x01579B }[l], 0.55 + 0.12 * l, (x, i) => 0.80 + 0.13 * Math.Sin(x * (7 + 2 * k) + Wall * (2 + k * 0.6) * (k == 1 ? -1 : 1)) + 0.05 * Math.Sin(x * 17 + Wall * 3));
                    }
                    for (int i = 0; i < 14; i++)
                    {
                        double f = Fr(Wall * 0.3 + Rnd(i, 1)), z = H * 0.012 * (0.5 + Rnd(i, 2));
                        dc.DrawEllipse(Faded(Colors.White, 0.6 * e * (1 - f)), null, new Point(W * Rnd(i, 3), H * (1 - 0.32 * f * e)), z, z);
                    }
                    break;
                case Fx.Snow:
                    for (int i = 0; i < 60; i++)
                    {
                        double f = Fr(Wall * (0.10 + 0.12 * Rnd(i, 1)) + Rnd(i, 2)), z = H * (0.004 + 0.012 * Rnd(i, 3));
                        double x = W * (Rnd(i, 4) + 0.03 * Math.Sin(Wall + i)), y = H * (1.1 * f - 0.05);
                        if (i % 4 == 0) dc.DrawGeometry(Faded(Colors.White, 0.95 * e), null, Blob(x, y, z * 1.8, z * 1.8, 5, 5, 0, Wall * 0.5 + i));
                        else dc.DrawEllipse(Faded(Colors.White, 0.9 * e), null, new Point(x, y), z, z);
                    }
                    Hills(0.09 * e, 0xF5FAFF, 0.95, (x, i) => 0.7 + 0.2 * Math.Sin(x * 6 + 1) + 0.1 * Math.Sin(x * 13));
                    break;
                case Fx.Heart:
                    for (int i = 0; i < 22; i++)
                    {
                        double f = a * (0.28 + 0.22 * Rnd(i, 1)) - 0.35 * Rnd(i, 2), z = H * (0.025 + 0.045 * Rnd(i, 3)) * (1 + 0.25 * Beat.Pulse);
                        if (f <= 0 || f >= 1) continue;
                        Stamp(HeartShape, W * (Rnd(i, 4) + 0.025 * Math.Sin(Wall * 2 + i)), H * (1.08 - 1.15 * f), z, 14 * Math.Sin(Wall * 2.4 + i), new uint[] { 0xFF5C8A, 0xFF8FB1, 0xE91E63 }[i % 3], e * Clamp((1 - f) * 4));
                    }
                    break;
                case Fx.Stars:
                    dc.DrawRectangle(Faded(B(0x0B1038).Color, 0.30 * e), null, new Rect(0, 0, W, H)); // night falls
                    for (int i = 0; i < 46; i++)
                    {
                        double tw = 0.5 + 0.5 * Math.Sin(Wall * (2 + 3 * Rnd(i, 1)) + i * 2.1);
                        Glint(W * Rnd(i, 2), H * 0.96 * Rnd(i, 3), H * (0.012 + 0.035 * Rnd(i, 4)) * tw * e, i % 3 == 0 ? 0xFFE9A8u : 0xFFFFFFu, 0.95);
                    }
                    for (int i = 0; i < 2; i++) // shooting stars
                    {
                        double f = Fr(a * 0.8 + i * 0.5), x = W * (0.15 + 0.4 * i + 0.5 * f), y = H * (0.05 + 0.1 * i + 0.35 * f), k = Math.Sin(f * Math.PI) * e;
                        dc.DrawLine(new Pen(Faded(Colors.White, 0.8 * k), H * 0.005) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new Point(x - W * 0.09 * k, y - H * 0.07 * k), new Point(x, y));
                        Glint(x, y, H * 0.03 * k, 0xFFFFFF, 1);
                    }
                    break;
                case Fx.Money:
                    for (int i = 0; i < 34; i++)
                    {
                        double f = Fr(Wall * (0.35 + 0.25 * Rnd(i, 1)) + Rnd(i, 2)), z = H * (0.020 + 0.022 * Rnd(i, 3)), turn = Math.Cos(Wall * (3 + 3 * Rnd(i, 5)) + i);
                        var p = new Point(W * Rnd(i, 4), H * (1.2 * f - 0.1));
                        dc.DrawEllipse(Faded(B(0xE6A100).Color, e), null, p, z * Math.Max(0.12, Math.Abs(turn)), z);
                        dc.DrawEllipse(Faded(B(0xFFD54F).Color, e), null, p, z * 0.78 * Math.Max(0.08, Math.Abs(turn)), z * 0.78);
                    }
                    break;
                case Fx.Fly: // clouds rush down as we rise
                    for (int i = 0; i < 12; i++)
                    {
                        double f = Fr(Wall * (0.30 + 0.25 * Rnd(i, 1)) + Rnd(i, 2)), w = H * (0.18 + 0.22 * Rnd(i, 3)), x = W * Rnd(i, 4) - w / 2, y = H * (1.4 * f - 0.2);
                        var c = Faded(Colors.White, 0.42 * e);
                        dc.DrawRoundedRectangle(c, null, new Rect(x, y, w, w * 0.22), w * 0.11, w * 0.11);
                        dc.DrawRoundedRectangle(c, null, new Rect(x + w * 0.22, y - w * 0.14, w * 0.5, w * 0.2), w * 0.1, w * 0.1);
                    }
                    break;
                case Fx.Fall:
                    for (int i = 0; i < 24; i++)
                    {
                        double f = a * (0.55 + 0.5 * Rnd(i, 1)) - 0.5 * Rnd(i, 2), z = H * (0.02 + 0.04 * Rnd(i, 3));
                        if (f > 0) Shape(W * Rnd(i, 4), H * (1.25 * f * f - 0.1), z, z, i, s.Tile[i % 3], e);
                    }
                    break;
                case Fx.Shake:
                    for (int i = 0; i < 2; i++) // shock waves
                    {
                        double f = Fr(a * 1.0 + i * 0.5), z = H * 1.1 * Out(f);
                        if (a > i * 0.5) dc.DrawGeometry(null, new Pen(Faded(B(s.Fg).Color, (1 - f) * 0.7 * e), H * 0.05 * (1 - f) + 1), Blob(W / 2, H / 2, z, z, 4, 4, 0, a));
                    }
                    break;
                case Fx.Dance:
                    Beams(e, a, new uint[] { 0xFF4F9A, 0x4FC3F7, 0xFFD54F, 0x9C6BFF }, 0.34);
                    for (int i = 0; i < 40; i++)
                    {
                        double f = Fr(Wall * (0.22 + 0.2 * Rnd(i, 1)) + Rnd(i, 2)), z = H * (0.008 + 0.010 * Rnd(i, 3));
                        Shape(W * (Rnd(i, 4) + 0.02 * Math.Sin(Wall * 3 + i)), H * (1.1 * f - 0.05), z * Math.Max(0.2, Math.Abs(Math.Cos(Wall * 4 + i))), z, i, new uint[] { 0xFF4F9A, 0x4FC3F7, 0xFFD54F, 0x9C6BFF }[i % 4], e);
                    }
                    break;
                case Fx.Spin:
                    for (int i = 0; i < 16; i++)
                    {
                        double g = i * Math.PI / 8 + a * 2.6, z = H * 0.035 * e * (1 + 0.4 * Beat.Pulse);
                        Shape(W / 2 + Math.Cos(g) * W * 0.44, H * 0.5 + Math.Sin(g) * H * 0.43, z, z, i, s.Tile[i % 3], e);
                    }
                    break;
                case Fx.Dark: // the light closes in around the words
                    double r = H * Lerp(1.3, 0.52, Out(a / 0.5) * e) * (1 + 0.04 * Beat.Pulse);
                    for (int i = 0; i < 3; i++)
                    {
                        var hole = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, W, H)), new EllipseGeometry(new Point(W / 2, H * 0.48), r * (1.45 + 0.16 * i), r * (0.92 + 0.12 * i)));
                        dc.DrawGeometry(Faded(Colors.Black, 0.55 * e), null, hole);
                    }
                    break;
                case Fx.Sun:
                    double up = Spring(a * 0.8) * e, sx = W * 0.86, syy = H * (0.18 + 0.5 * (1 - up)), size = H * 0.15 * (1 + 0.08 * Beat.Pulse);
                    for (int i = 0; i < 12; i++)
                    {
                        double g = i * Math.PI / 6 + Wall * 0.35, l = size * (1.9 + 0.25 * Math.Sin(Wall * 4 + i * 2));
                        dc.DrawLine(new Pen(Faded(B(0xFFC93C).Color, e), H * 0.016) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new Point(sx + Math.Cos(g) * size * 1.35, syy + Math.Sin(g) * size * 1.35), new Point(sx + Math.Cos(g) * l, syy + Math.Sin(g) * l));
                    }
                    dc.DrawRectangle(Faded(B(0xFFB300).Color, 0.16 * e), null, new Rect(0, 0, W, H));
                    dc.DrawGeometry(Faded(B(0xFFC93C).Color, e), null, Blob(sx, syy, size * 1.1, size * 1.1, 4, 4, 0, Wall * 0.4));
                    break;
                case Fx.Time: // a big clock racing round, with every tick visible
                    double cr = H * 0.45 * Spring(a * 1.3), hand = Math.Floor(a * 8) / 8 + Out(Fr(a * 8) * 2) / 8;
                    for (int pass = 0; pass < 2; pass++)
                    {
                        uint ink = pass == 0 ? 0x000000u : 0xFFFFFFu;
                        double wide = pass == 0 ? H * 0.010 : 0, op = pass == 0 ? 0.30 * e : 0.92 * e;
                        dc.DrawEllipse(null, new Pen(Faded(B(ink).Color, op), H * 0.010 + wide), new Point(W / 2, H * 0.48), cr, cr);
                        for (int i = 0; i < 12; i++) Spoke(W / 2, H * 0.48, i / 12.0, cr * (i % 3 == 0 ? 0.86 : 0.92), cr * 0.96, H * (i % 3 == 0 ? 0.014 : 0.008) + wide, ink, op);
                        Spoke(W / 2, H * 0.48, hand * 0.9, cr * 0.66, cr * 0.84, H * 0.012 + wide, ink, op);
                        Spoke(W / 2, H * 0.48, hand * 0.9 / 12 + 0.8, cr * 0.66, cr * 0.76, H * 0.018 + wide, ink, op);
                    }
                    Stickers("⏰", e, a, s, 4);
                    break;
                case Fx.Up: Chevrons(e, a, 0, s); break;
                case Fx.Right: Chevrons(e, a, 90, s); break;
                case Fx.Down: Chevrons(e, a, 180, s); break;
                case Fx.Left: Chevrons(e, a, 270, s); break;
                case Fx.Go: // speed lines
                    for (int i = 0; i < 44; i++)
                    {
                        double f = Fr(a * (1.3 + Rnd(i, 1)) + Rnd(i, 2)), g = Rnd(i, 3) * 2 * Math.PI, r0 = 0.42 + 0.6 * f, r1 = r0 + 0.16 * f + 0.02;
                        dc.DrawLine(new Pen(Faded(B(i % 3 == 0 ? s.Tile[0] : 0xFFFFFF).Color, 0.8 * e * Math.Sin(f * Math.PI)), H * 0.007 * (0.5 + f)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },
                            new Point(W / 2 + Math.Cos(g) * W * 0.62 * r0, H / 2 + Math.Sin(g) * H * 0.62 * r0), new Point(W / 2 + Math.Cos(g) * W * 0.62 * r1, H / 2 + Math.Sin(g) * H * 0.62 * r1));
                    }
                    break;
                case Fx.Stop:
                    dc.DrawRectangle(Faded(Colors.Black, 0.22 * e), null, new Rect(0, 0, W, H));
                    dc.DrawRoundedRectangle(null, new Pen(Faded(Colors.White, 0.9 * e), H * 0.022), new Rect(H * 0.03, H * 0.03, W - H * 0.06, H - H * 0.06), H * 0.08, H * 0.08);
                    Stickers("✋", e, a, s, 5);
                    break;
                case Fx.Big:
                    for (int i = 0; i < 3; i++) { double f = Clamp((a - i * 0.12) / 0.8), z = H * 1.2 * Out(f); if (f > 0 && f < 1) dc.DrawGeometry(null, new Pen(Faded(B(s.Tile[i]).Color, (1 - f) * e), H * 0.07 * (1 - f) + 1), Blob(W / 2, H * 0.48, z * 1.3, z, 5, 1, f, a)); }
                    break;
                case Fx.Sad:
                    dc.DrawRectangle(Faded(B(0x17305E).Color, 0.42 * e), null, new Rect(0, 0, W, H));
                    for (int i = 0; i < 16; i++)
                    {
                        double f = Fr(Wall * (0.16 + 0.14 * Rnd(i, 1)) + Rnd(i, 2)), z = H * (0.010 + 0.012 * Rnd(i, 3));
                        Stamp(DropShape, W * Rnd(i, 4), H * (1.1 * f * f - 0.05), z, 0, 0x9CC4FF, 0.9 * e);
                    }
                    break;
                case Fx.Angry:
                    dc.DrawRectangle(Faded(B(0xB3121D).Color, 0.30 * e), null, new Rect(0, 0, W, H));
                    for (int i = 0; i < 12; i++) // spikes closing in from the edges
                    {
                        double g = i * Math.PI / 6 + 0.2, z = H * (0.20 + 0.04 * Math.Sin(a * 19 + i * 2)) * e;
                        dc.DrawGeometry(Faded(B(0xE5232F).Color, 0.92 * e), null, Blob(W / 2 + Math.Cos(g) * W * 0.62, H / 2 + Math.Sin(g) * H * 0.66, z, z, 4, 4, 0, a * 4 + i));
                    }
                    break;
                case Fx.Eyes:
                    for (int i = 0; i < 4; i++)
                    {
                        double pop = Spring(a * 1.3 - i * 0.12) * e, z = H * (0.075 + 0.03 * Rnd(i, 8)) * pop, ex = W * (i % 2 == 0 ? 0.12 : 0.88) + W * 0.03 * Math.Sin(i * 2.0), ey = H * (i < 2 ? 0.16 : 0.80);
                        double blink = Fr(a * 0.9 + i * 0.21) > 0.90 ? 0.08 : 1, lx = Math.Sin(a * 3 + i) * 0.38, ly = Math.Cos(a * 2.3 + i) * 0.25;
                        for (int k = -1; k <= 1; k += 2)
                        {
                            double px = ex + k * z * 1.08;
                            dc.DrawEllipse(Faded(Colors.White, e), new Pen(Faded(Colors.Black, 0.8 * e), H * 0.005), new Point(px, ey), z, z * 1.15 * blink);
                            if (blink == 1) dc.DrawEllipse(Faded(B(0x16121A).Color, e), null, new Point(px + lx * z, ey + ly * z), z * 0.48, z * 0.52);
                        }
                    }
                    break;
                case Fx.Icon: Stickers(hit.Icon, e, a, s, 8); break;
                case Fx.Colour:
                    var hue = new uint[] { 0xFF5A5F, 0xFF9F45, 0xFFD93D, 0x4CD97B, 0x3FA9F5, 0x9C6BFF };
                    for (int i = 0; i < 6; i++)
                    {
                        double z = H * (1.05 - 0.075 * i) * Out((a - i * 0.05) / 0.7);
                        if (z > 1) dc.DrawEllipse(null, new Pen(Faded(B(hue[i]).Color, 0.45 * e), H * 0.072), new Point(W / 2, H * 1.12), z * 1.05, z);
                    }
                    break;
            }
        }

        static readonly Geometry DropShape = Unit("M0,-1.4 C0.35,-0.7 0.8,-0.2 0.8,0.35 A0.8,0.8 0 1 1 -0.8,0.35 C-0.8,-0.2 -0.35,-0.7 0,-1.4 Z");
        static readonly Typeface Emoji = Face("Segoe UI Emoji", false, FontWeights.Normal);

        // Little badges with a symbol, popping up around the words one after another.
        void Stickers(string icon, double e, double a, Scheme s, int n)
        {
            var g = Get(icon, Emoji);
            for (int i = 0; i < n; i++)
            {
                double sp = Spring((a - i * 0.055) * 1.3) * e;
                if (sp <= 0.01) continue;
                double turn = (i + 0.35 * Rnd(i, icon[icon.Length - 1])) / n * 2 * Math.PI + 0.12 * Math.Sin(Wall + i), z = H * (0.048 + 0.022 * Rnd(i, 61)) * sp * (1 + 0.16 * Beat.Pulse);
                double x = W * (0.5 + 0.465 * Math.Cos(turn)), y = H * (0.50 + 0.435 * Math.Sin(turn)) - H * 0.03 * Math.Abs(Math.Sin(a * 4 + i));
                Shape(x, y, z, z, i, s.Tile[i % 3], e);
                double em = z * 1.05 * 100 / Math.Max(g.Box.Width, g.Box.Height), rot = 12 * Math.Sin(a * 5 + i);
                dc.PushTransform(new RotateTransform(rot, x, y));
                Put(g, B(s.On[i % 3]), null, x - (g.Box.X + g.Box.Width / 2) * em / 100, y - (g.Box.Y + g.Box.Height / 2) * em / 100, em, e);
                dc.Pop();
            }
        }

        void Spoke(double x, double y, double turn, double from, double to, double w, uint col, double op)
        {
            double g = (turn - 0.25) * 2 * Math.PI;
            dc.DrawLine(new Pen(Faded(B(col).Color, op), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new Point(x + Math.Cos(g) * from, y + Math.Sin(g) * from), new Point(x + Math.Cos(g) * to, y + Math.Sin(g) * to));
        }

        // Arrows streaming across the screen. 0 is up, 90 right.
        void Chevrons(double e, double a, double dir, Scheme s)
        {
            double g = (dir - 90) * Math.PI / 180, dx = Math.Cos(g), dy = Math.Sin(g);
            for (int i = 0; i < 16; i++)
            {
                double f = Fr(a * (0.75 + 0.4 * Rnd(i, 1)) + Rnd(i, 2)), side = Rnd(i, 3), z = H * (0.030 + 0.030 * Rnd(i, 4)), along = f * 1.3 - 0.65;
                double x = dx == 0 || Math.Abs(dx) < 0.1 ? W * side : W * (0.5 + along * dx), y = Math.Abs(dy) < 0.1 ? H * side : H * (0.5 + along * dy);
                Stamp(ArrowShape, x, y, z, dir, s.Tile[i % 3], 0.95 * e * Math.Sin(f * Math.PI));
            }
        }
        static readonly Geometry ArrowShape = Unit("M0,-0.9 L1,0.15 L0.62,0.55 L0,-0.1 L-0.62,0.55 L-1,0.15 Z");

        // Light beams sweeping from the top edge.
        void Beams(double e, double a, uint[] cols, double op)
        {
            for (int i = 0; i < 6; i++)
            {
                double x = W * (0.08 + 0.168 * i), g = 0.55 * Math.Sin(a * 2.4 + i * 1.7), w = 0.10, l = H * 1.5;
                var t = new StreamGeometry();
                using (var q = t.Open())
                {
                    q.BeginFigure(new Point(x, -H * 0.05), true, true);
                    q.LineTo(new Point(x + Math.Sin(g - w) * l, Math.Cos(g - w) * l), true, false);
                    q.LineTo(new Point(x + Math.Sin(g + w) * l, Math.Cos(g + w) * l), true, false);
                }
                t.Freeze();
                dc.DrawGeometry(Faded(B(cols[i % cols.Length]).Color, op * e), null, t);
            }
        }

        // A filled, moving skyline along the bottom edge: flames, waves, snow.
        void Hills(double height, uint col, double op, Func<double, int, double> top)
        {
            const int N = 64;
            var g = new StreamGeometry();
            using (var q = g.Open())
            {
                q.BeginFigure(new Point(0, H), true, true);
                for (int i = 0; i <= N; i++) { double x = i / (double)N; q.LineTo(new Point(W * x, H * (1 - height * top(x, i))), true, true); }
                q.LineTo(new Point(W, H), true, false);
            }
            g.Freeze();
            dc.DrawGeometry(Faded(B(col).Color, op), null, g);
        }

        static readonly Geometry HeartShape = Unit("M0,0.9 C-1.5,-0.1 -0.9,-1.05 -0.35,-0.85 C-0.15,-0.78 0,-0.6 0,-0.45 C0,-0.6 0.15,-0.78 0.35,-0.85 C0.9,-1.05 1.5,-0.1 0,0.9 Z");
        static readonly Geometry GlintShape = Unit("M0,-1 Q0.10,-0.10 1,0 Q0.10,0.10 0,1 Q-0.10,0.10 -1,0 Q-0.10,-0.10 0,-1 Z");
        static Geometry Unit(string path) { var g = Geometry.Parse(path); g.Freeze(); return g; }

        void Glint(double x, double y, double size, uint col, double op) { Stamp(GlintShape, x, y, size, 0, col, op); }
        void Stamp(Geometry g, double x, double y, double size, double rot, uint col, double op)
        {
            if (size < 0.5 || op <= 0) return;
            var m = new Matrix(size, 0, 0, size, 0, 0);
            m.Rotate(rot);
            m.Translate(x, y);
            dc.PushTransform(new MatrixTransform(m));
            dc.DrawGeometry(Faded(B(col).Color, op), null, g);
            dc.Pop();
        }
    }
}
