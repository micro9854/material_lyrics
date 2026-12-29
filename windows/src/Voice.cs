using System;

namespace LyricWallpaper
{
    // Hears when the singer is holding a note. Voices sit in the middle of the stereo mix and have clear harmonics,
    // so it follows the strongest harmonics there: while they stay put, the note is still being sung.
    // A drum hit only adds sound on top of them, so it does not count as a new note.
    public class Voice
    {
        public static readonly Voice Ear = new Voice();
        public double Held { get { return held; } } // seconds the current note has lasted, 0 while it is changing

        const int N = 2048, Hop = 512;
        readonly double[] mid = new double[N], side = new double[N], re = new double[N], im = new double[N], win = new double[N], cos = new double[N / 2], sin = new double[N / 2];
        double[] v, peak, model;
        int at, fresh, lo, hi, miss;
        double rate, usual, held;

        public Voice()
        {
            for (int i = 0; i < N; i++) win[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / N);
            for (int i = 0; i < N / 2; i++) { cos[i] = Math.Cos(2 * Math.PI * i / N); sin[i] = -Math.Sin(2 * Math.PI * i / N); }
        }

        public void Reset(double sampleRate)
        {
            rate = sampleRate;
            lo = (int)(170 * N / rate); hi = (int)(3400 * N / rate);
            v = new double[hi + 12]; peak = new double[hi + 12]; model = new double[hi + 12];
            held = usual = 0; fresh = 0;
        }

        public void Feed(double l, double r)
        {
            mid[at] = (l + r) * 0.5; side[at] = (l - r) * 0.5;
            at = (at + 1) & (N - 1);
            if (++fresh < Hop) return;
            fresh = 0;
            Look();
        }

        void Look()
        {
            for (int i = 0; i < N; i++) { int j = (at + i) & (N - 1); re[i] = mid[j] * win[i]; im[i] = side[j] * win[i]; }
            Fft();
            double sum = 0, tone = 0, power = 0;
            for (int k = lo - 4; k < hi + 8; k++)
            {
                // Two real signals in one transform: middle in the real part, sides in the imaginary part.
                double ar = re[k], ai = im[k], br = re[N - k], bi = -im[N - k];
                double m = Math.Sqrt((ar + br) * (ar + br) + (ai + bi) * (ai + bi)) / 2, s = Math.Sqrt((ar - br) * (ar - br) + (ai - bi) * (ai - bi)) / 2;
                v[k] = Math.Max(0, m - 1.2 * s);
                power += v[k] * v[k];
            }
            for (int k = lo; k < hi; k++)
            {
                double near = 0;
                for (int j = -4; j <= 4; j++) near += v[k + j];
                peak[k] = v[k] >= v[k - 1] && v[k] > v[k + 1] && v[k] > near / 9 * 1.7 ? v[k] : 0;
                sum += v[k]; tone += peak[k];
            }
            double kept = 0, all = 1e-12;
            for (int k = lo; k < hi; k++)
            {
                if (model[k] > 0)
                {
                    double best = 0;
                    for (int j = 1 + k / 45; j >= 0; j--) best = Math.Max(best, Math.Max(v[k - Math.Min(j, k - 1)], v[Math.Min(k + j, hi)])); // room for vibrato
                    all += model[k]; kept += Math.Min(model[k], best);
                }
                model[k] = model[k] * 0.80 + peak[k] * 0.20;
                if (model[k] < 1e-9) model[k] = 0;
            }
            double level = Math.Sqrt(power);
            usual = usual == 0 ? level : usual + (level - usual) * (level > usual ? 0.02 : 0.003);
            Steady = kept / all; Tone = tone / (sum + 1e-12); Loud = level / (usual + 1e-12);
            bool same = Steady > 0.66 && Tone > 0.20 && Loud > 0.28;
            if (same) { miss = 0; held += Hop / rate; }
            else if (++miss >= 3) held = 0;
        }
        public double Steady, Tone, Loud; // for tests

        void Fft()
        {
            for (int i = 1, j = 0; i < N; i++)
            {
                int bit = N >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) { double t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; }
            }
            for (int len = 2; len <= N; len <<= 1)
                for (int i = 0, step = N / len; i < N; i += len)
                    for (int k = 0; k < len / 2; k++)
                    {
                        int a = i + k, b = a + len / 2;
                        double c = cos[k * step], s = sin[k * step], x = re[b] * c - im[b] * s, y = re[b] * s + im[b] * c;
                        re[b] = re[a] - x; im[b] = im[a] - y; re[a] += x; im[a] += y;
                    }
        }
    }

    // Keeps the words with the singer: while a note is held, its word stays and stretches, and the rest wait.
    public static class Follow
    {
        static Line[] lines;
        static double last;
        public static int Holds;

        // t is the time being drawn, which runs "ahead" seconds in front of the song.
        public static void Step(Song song, double t, double ahead, double held)
        {
            var ls = song == null ? null : song.Lines;
            if (ls == null || ls.Length == 0) return;
            if (ls != lines || t < last - 0.5 || t > last + 1.5)
            {
                foreach (var l in ls) l.Reset(); // new song or a jump: back to the plan
                lines = ls; last = t;
                return;
            }
            double dt = Math.Max(0, t - last);
            last = t;
            int li = song.LineAt(t), c = 0;
            if (li < 0) return;
            var ln = ls[li];
            for (int i = 0; i < ln.Words.Length; i++) if (t >= ln.Words[i].Start) c = i;
            var w = ln.Words[c];
            double on = t - w.Start;
            // The note must have started while this word was being sung, or it is an instrument.
            if (held < 0.28 || on > 7 || on - held > w.DueEnd - w.DueStart + 0.35) return;
            if (held > on + 0.35) return; // began well before this word: a chord or strings
            // Little words are rarely held, so they only wait when there is time to spare.
            double squeeze = Scenes.IsSmall(w.Base) ? 1 : 0.85;
            if (Math.Min(held, on) > 0.45) w.Stretch = Math.Max(w.Stretch, Math.Min(held, on));
            double soon = t + dt + 0.04;
            if (c + 1 < ln.Words.Length)
            {
                if (ln.Words[c + 1].Start < soon && ln.Push(c + 1, soon, squeeze)) w.Waited = true;
            }
            // The next line may start early, so it can wait too, but never past its real time.
            else if (li + 1 < ls.Length && ls[li + 1].Start < soon && soon <= ls[li + 1].Stamp + ahead && ls[li + 1].Push(0, soon, 0.7)) { ln.Next = soon; w.Waited = true; }
        }
    }
}