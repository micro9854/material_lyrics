using System;

namespace LyricWallpaper
{
    // Hears when the singer is holding a note. Voices sit in the middle of the stereo mix and have clear harmonics,
    // so it follows the strongest harmonics there: while they stay put, the note is still being sung.
    // A drum hit only adds sound on top of them, so it does not count as a new note.
    public class Voice
    {
        public static readonly Voice Ear = new Voice();
        public double Held { get { return sungNote && usualHeld < 0.5 ? held : 0; } } // seconds the current note has lasted, 0 while it is changing
        bool sungNote;      // the voice came in with this note, so it is not just the backing
        double usualHeld;   // share of the last 15 s or so with a held note: near always means a synth, not a singer

        const int N = 2048, Hop = 512;
        readonly double[] mid = new double[N], side = new double[N], re = new double[N], im = new double[N], win = new double[N], cos = new double[N / 2], sin = new double[N / 2];
        double[] v, peak, model;
        readonly double[][] past = new double[5][];
        int turn;
        double floor, fast, dip;
        // Singing, as opposed to a held note: tones in the middle that rise above the backing.
        public bool Singing;
        public double Sung;     // seconds of singing so far, only ever grows
        public int Onsets;      // how many times the voice has come in or stepped up
        public double Level { get { return fast / (floor + 1e-12); } }
        int since;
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
            for (int i = 0; i < past.Length; i++) past[i] = new double[hi + 12];
            held = usual = floor = fast = dip = 0; fresh = 0;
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
            // Only tones that were already there 50 ms ago: a drum hit is noise and does not last.
            var before = past[turn];
            double clear = 0;
            for (int k = lo; k < hi; k++)
                if (peak[k] > 0) { double b = Math.Min(peak[k], Math.Max(before[k], Math.Max(before[k - 1], before[k + 1]))); clear += b * b; }
            Array.Copy(v, before, v.Length);
            turn = (turn + 1) % past.Length;
            clear = Math.Sqrt(clear);
            fast += (clear - fast) * 0.25;
            if (floor == 0) floor = dip = fast;
            // The backing: a slow running middle value, which catches up fast when it is far off.
            if (fast > 1e-6) floor *= Math.Exp((fast < floor ? -0.003 : 0.003) * (fast > floor * 8 || fast < floor / 8 ? 12 : 1));
            bool was = Singing;
            Singing = fast > floor * (Singing ? 1.5 : 2.0);
            if (Singing) Sung += Hop / rate;
            dip = Math.Min(dip * 1.01, fast);
            since++;
            if (Singing && since > 11 && (!was || fast > dip * 1.5)) { Onsets++; since = 0; dip = fast; }
            else if (since < 11) dip = Math.Max(dip, fast * 0.8);
            double level = Math.Sqrt(power);
            usual = usual == 0 ? level : usual + (level - usual) * (level > usual ? 0.02 : 0.003);
            Steady = kept / all; Tone = tone / (sum + 1e-12); Loud = level / (usual + 1e-12);
            bool same = Steady > 0.66 && Tone > 0.20 && Loud > 0.28;
            if (same) { miss = 0; held += Hop / rate; if (Singing && held < 0.5) sungNote = true; }
            else if (++miss >= 3) { held = 0; sungNote = false; }
            usualHeld += ((held > 0.28 ? 1 : 0) - usualHeld) * 0.0007;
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

    // Keeps the words with the singer. A held word stays and stretches while the rest wait, and in slow lines
    // every word waits until the one before it has really been sung and the voice comes in again.
    public static class Follow
    {
        static Line[] lines;
        static double last, sungAt, freeAt, newAt, heardAt;
        static int onsetsAt;
        static Word on;

        // There is much more time than the words need.
        static bool Slow(Line ln) { return ln.DueNext - ln.Stamp > 1.35 * (ln.Words[ln.Words.Length - 1].DueEnd - ln.Words[0].DueStart) + 0.4; }

        // t is the time being drawn, which runs "ahead" seconds in front of the song.
        public static void Step(Song song, double t, double ahead, double held, double sung, int onsets, bool singing, bool hearing)
        {
            var ls = song == null ? null : song.Lines;
            if (ls == null || ls.Length == 0) return;
            if (ls != lines || t < last - 0.5 || t > last + 1.5)
            {
                foreach (var l in ls) l.Reset(); // new song or a jump: back to the plan
                lines = ls; last = t; on = null;
                return;
            }
            double dt = Math.Max(0, t - last);
            last = t;
            int li = song.LineAt(t), c = 0;
            if (li < 0 || !hearing) return;
            var ln = ls[li];
            for (int i = 0; i < ln.Words.Length; i++) if (t >= ln.Words[i].Start) c = i;
            var w = ln.Words[c];
            if (w != on)
            {
                // Singing beyond what the last word needed belongs to this one.
                double extra = on == null ? 0 : Math.Max(0, Math.Min(0.3, sung - sungAt - (on.DueEnd - on.DueStart)));
                on = w; sungAt = sung - extra; newAt = sung; heardAt = -1; freeAt = -1; onsetsAt = onsets;
            }
            double age = t - w.Start, plan = w.DueEnd - w.DueStart, soon = t + dt + 0.04;
            bool more = c + 1 < ln.Words.Length;

            // The first word of a slow line may come up early, so it waits for the voice, but never past its real time.
            if (!more && li + 1 < ls.Length && !singing && Slow(ls[li + 1]) && ls[li + 1].Start < soon && soon <= ls[li + 1].Stamp + ahead && ls[li + 1].Push(0, soon, 0.8)) ln.Next = soon;
            if (more && Slow(ln))
            {
                if (heardAt < 0 && sung - newAt >= 0.08) heardAt = t;
                // Sung, or sung softly and long enough ago.
                if (freeAt < 0 && (sung - sungAt >= 0.75 * plan || heardAt >= 0 && t - heardAt >= 0.75 * plan + 0.2)) { freeAt = sung; onsetsAt = onsets; }
                bool go = freeAt >= 0 && (onsets > onsetsAt || sung - sungAt > 1.2 * plan);
                // Never wait much longer than if the words were spread evenly, in case the voice can't be made out.
                double even = ln.Words[0].DueStart + (ln.DueNext - ln.Words[0].DueStart) * 0.8 * (ln.Words[c + 1].DueStart - ln.Words[0].DueStart) / (ln.Words[ln.Words.Length - 1].DueEnd - ln.Words[0].DueStart);
                if (!go && ln.Words[c + 1].Start < soon && t < even + 1.3) ln.Push(c + 1, soon, 0.8);
            }

            // The note must have started while this word was being sung, or it is an instrument.
            if (held < 0.28 || age > 7 || age - held > plan + 0.35) return;
            if (held > age + 0.35) return; // began well before this word: a chord or strings
            // Little words are rarely held, so they only wait when there is time to spare.
            double squeeze = Scenes.IsSmall(w.Base) ? 1 : 0.85;
            // A line with no time to spare may only fall a little behind.
            if (more && !Slow(ln) && soon - ln.Words[c + 1].DueStart > 0.4) return;
            if (Math.Min(held, age) > 0.45) w.Stretch = Math.Max(w.Stretch, Math.Min(held, age));
            if (more) { if (ln.Words[c + 1].Start < soon) ln.Push(c + 1, soon, squeeze); }
            // The next line may start early, so it can wait too, but never past its real time.
            else if (li + 1 < ls.Length && ls[li + 1].Start < soon && soon <= ls[li + 1].Stamp + ahead && ls[li + 1].Push(0, soon, 0.7)) ln.Next = soon;
        }
    }
}