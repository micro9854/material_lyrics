using System;
using System.Collections.Generic;

namespace LyricWallpaper
{
    // Colours of the song label.
    public class Tones { public uint Shape, OnSurface; }

    // Up to three hues found in the cover. Styles ask for them at a fixed lightness,
    // so text stays readable whatever the cover looks like.
    public class Theme
    {
        readonly double[] h, s;
        public readonly Tones Dark;

        public static readonly Theme Default = new Theme(new[] { 275.0, 330, 172 }, new[] { 0.85, 0.9, 0.7 });

        Theme(double[] hue, double[] sat)
        {
            h = hue;
            s = sat;
            Dark = new Tones { Shape = Tone(0, 0.36, 0.25), OnSurface = Tone(0, 0.3, 0.92) };
        }

        public uint Tone(int i, double sat, double light) { return Hsl(h[i], s[i] * sat, light); }
        // px: blue, green, red, unused.
        public static Theme FromPixels(byte[] px)
        {
            var weight = new double[36];
            var satSum = new double[36];
            double colourful = 0;
            int n = px.Length / 4;
            for (int i = 0; i < px.Length; i += 4)
            {
                double b = px[i] / 255.0, g = px[i + 1] / 255.0, r = px[i + 2] / 255.0;
                double mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)), d = mx - mn;
                if (d < 0.04) continue;
                double h = mx == r ? (g - b) / d : mx == g ? 2 + (b - r) / d : 4 + (r - g) / d;
                int bin = (int)(((h * 60) + 360) % 360 / 10) % 36;
                weight[bin] += d;              // vivid pixels count for more
                satSum[bin] += d * d / mx;
                colourful += d;
            }
            colourful /= n;
            // Black-and-white covers get a black-and-white theme.
            double mute = Math.Min(1, colourful / 0.07);
            var hue = new List<double>();
            var sat = new List<double>();
            double top = 0;
            var left = (double[])weight.Clone();
            for (int k = 0; k < 3; k++)
            {
                int best = 0;
                double bw = -1;
                for (int i = 0; i < 36; i++)
                {
                    double w = left[i] + 0.6 * (left[(i + 1) % 36] + left[(i + 35) % 36]);
                    if (w > bw) { bw = w; best = i; }
                }
                if (k == 0) top = bw;
                if (bw <= 0 || bw < top * 0.05) break;
                hue.Add(best * 10 + 5);
                sat.Add(Math.Min(0.95, 0.35 + 0.8 * satSum[best] / Math.Max(1e-6, weight[best])) * mute);
                for (int i = -3; i <= 3; i++) left[(best + i + 36) % 36] = 0;
            }
            if (hue.Count == 0) { hue.Add(0); sat.Add(0); }
            // Few hues in the cover: use close neighbours instead of inventing unrelated colours.
            while (hue.Count < 3) { hue.Add((hue[0] + (hue.Count == 1 ? 28 : 332)) % 360); sat.Add(sat[0]); }
            return new Theme(hue.ToArray(), sat.ToArray());
        }

        static uint Hsl(double h, double s, double l)
        {
            double a = Math.Min(1, s) * Math.Min(l, 1 - l);
            Func<double, uint> f = n =>
            {
                double k = (n + h / 30) % 12;
                return (uint)Math.Round(255 * (l - a * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1))));
            };
            return f(0) << 16 | f(8) << 8 | f(4);
        }
    }
}
