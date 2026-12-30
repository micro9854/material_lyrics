using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace LyricWallpaper
{
    // The song label and text wrapping.
    public partial class Scenes
    {
        static readonly Typeface Black = Face("Segoe UI Black, Arial Black", false, FontWeights.Black);
        Tones M { get { return th.Dark; } }

        // ---------- text layout ----------
        class Placed { public Word W; public Glyph G; public double X, Y, Width; }
        class Block { public List<Placed> Words = new List<Placed>(); public double Em, Height; }

        // Wraps a line into at most three rows, shrinking the text when it has to.
        Block Layout(Line ln, double width, double em)
        {
            bool rtl = Rtl(ln.Text);
            while (true)
            {
                var b = new Block { Em = em };
                double x = 0, k = em / 100, space = 27 * k, widest = 0;
                int row = 0, first = 0;
                Action<int> finish = end =>
                {
                    double used = x - space, shift = (width - used) / 2;
                    for (int i = first; i < end; i++)
                    {
                        var p = b.Words[i];
                        p.X = shift + (rtl ? used - p.X - p.Width : p.X);
                    }
                    widest = Math.Max(widest, used);
                };
                foreach (var w in ln.Words)
                {
                    var g = Get(w.Text, Black);
                    double gw = g.Adv * k;
                    if (x > 0 && x + gw > width) { finish(b.Words.Count); first = b.Words.Count; x = 0; row++; }
                    b.Words.Add(new Placed { W = w, G = g, X = x, Y = row * em * 1.28 + em, Width = gw });
                    x += gw + space;
                }
                finish(b.Words.Count);
                b.Height = (row + 1) * em * 1.28;
                if (row < 3 && widest <= width + 1 || em < H * 0.02) return b;
                em *= 0.92;
            }
        }

        public double PillLeft; // moved over when desktop icons are in its place

        void Pill()
        {
            var g = Get(song.Title + "  ·  " + song.Artist, Ui);
            double em = H * 0.0165, w = g.Adv * em / 100, h = em * 2.3, x = Math.Max(PillLeft, H * 0.03), y = H * 0.915 - h;
            dc.DrawRoundedRectangle(B(M.Shape), null, new Rect(x, y, w + em * 2, h), h / 2, h / 2);
            Put(g, B(M.OnSurface), null, x + em, y + h * 0.655, em, 1);
        }
    }
}
