using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace LyricWallpaper
{
    // Finds beats and energy in the sound the PC is playing (Windows "loopback", not the microphone).
    // Samples are analysed in memory and thrown away.
    public static class Beat
    {
        public static volatile bool Active;    // only listens while the wallpaper is being drawn
        public static volatile bool Hearing;   // sound has been analysed recently
        public static volatile int Count;
        static double lastBeat = -9, intensity = 0.55, normal = 0.62, spread = 0.006;
        static readonly Stopwatch clock = Stopwatch.StartNew();
        static double fake = -1; // set only when rendering a video
        static double Now { get { return fake >= 0 ? fake : clock.Elapsed.TotalSeconds; } }
        public static void Fake(double time, double lastBeatAt, int count) { fake = time; lastBeat = lastBeatAt; Count = count; }

        public static double Intensity { get { return intensity; } }                                  // 0 calm .. 1 wild
        // Energy compared with what is normal for this song: 0.5 is typical, higher is a build or a drop.
        public static double Level { get { return 0.5 + 0.22 * (intensity - normal) / Math.Sqrt(spread + 0.001) + 0.25 * (intensity - 0.62); } }
        public static double Pulse { get { return Math.Exp(-6 * (Now - lastBeat)); } } // 1 on the beat, then fades
        // Counts beats, moving smoothly from one to the next. Drives things that step with the music.
        public static double Phase
        {
            get
            {
                double x = 1 - Math.Min(1, (Now - lastBeat) / 0.32);
                return Count - x * x * x;
            }
        }

        public static void Start()
        {
            var t = new Thread(Loop) { IsBackground = true };
            t.Start();
        }

        static void Loop()
        {
            while (true)
            {
                if (Active)
                {
                    try { Listen(); }
                    catch (Exception e) { Log.Write("sound: " + e.Message); Thread.Sleep(3000); }
                    Hearing = false;
                }
                Thread.Sleep(200);
            }
        }

        static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

        static void Listen()
        {
            var en = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDevice dev;
            string id, nowId;
            Check(en.GetDefaultAudioEndpoint(0, 1, out dev));
            Check(dev.GetId(out id));
            var iid = typeof(IAudioClient).GUID;
            object o;
            Check(dev.Activate(ref iid, 23, IntPtr.Zero, out o));
            var client = (IAudioClient)o;
            IntPtr fmt;
            Check(client.GetMixFormat(out fmt));
            int ch = Marshal.ReadInt16(fmt, 2), rate = Marshal.ReadInt32(fmt, 4), bits = Marshal.ReadInt16(fmt, 14);
            if (bits != 32) throw new NotSupportedException("unexpected sound format, " + bits + " bit");
            Check(client.Initialize(0, 0x00020000, 2000000, 0, fmt, IntPtr.Zero));
            Marshal.FreeCoTaskMem(fmt);
            iid = typeof(IAudioCaptureClient).GUID;
            Check(client.GetService(ref iid, out o));
            var cap = (IAudioCaptureClient)o;
            Check(client.Start());
            Voice.Ear.Reset(rate);
            Log.Write("listening to the beat, " + rate + " Hz");
            try
            {
                int hop = rate / 100, n = 0;
                double k = 1 - Math.Exp(-2 * Math.PI * 140 / rate), l1 = 0, l2 = 0, eb = 0, ea = 0;
                double meanB = 0, varB = 0, prevB = 0, loud = 0, usual = 0, rateB = 1.8;
                var buf = new float[0];
                var alive = Stopwatch.StartNew();
                double heard = -9;
                while (Active)
                {
                    uint size;
                    Check(cap.GetNextPacketSize(out size));
                    if (size == 0)
                    {
                        if (clock.Elapsed.TotalSeconds - heard > 1) Hearing = false;
                        if (alive.ElapsedMilliseconds > 3000)
                        {
                            alive.Restart();
                            Check(en.GetDefaultAudioEndpoint(0, 1, out dev));
                            Check(dev.GetId(out nowId));
                            if (nowId != id) return; // headphones plugged in, etc.: start again on the new device
                        }
                        Thread.Sleep(8);
                        continue;
                    }
                    IntPtr data;
                    uint frames, flags;
                    ulong p1, p2;
                    Check(cap.GetBuffer(out data, out frames, out flags, out p1, out p2));
                    int len = (int)frames * ch;
                    if (buf.Length < len) buf = new float[len];
                    if ((flags & 2) == 0) Marshal.Copy(data, buf, 0, len); else Array.Clear(buf, 0, len);
                    Check(cap.ReleaseBuffer(frames));

                    for (int i = 0; i < len; i += ch)
                    {
                        double s = ch > 1 ? (buf[i] + buf[i + 1]) * 0.5 : buf[i];
                        Voice.Ear.Feed(buf[i], ch > 1 ? buf[i + 1] : buf[i]);
                        l1 += k * (s - l1);
                        l2 += k * (l1 - l2);
                        eb += l2 * l2;
                        ea += s * s;
                        if (++n < hop) continue;

                        // Every 10 ms: a beat is a sudden rise of bass above its recent average.
                        double b = Math.Sqrt(eb / hop), a = Math.Sqrt(ea / hop), now = clock.Elapsed.TotalSeconds;
                        n = 0; eb = 0; ea = 0;
                        if (a < 1e-5) { prevB = b; continue; }
                        heard = now;
                        Hearing = true;
                        double dev1 = Math.Sqrt(varB);
                        bool hit = b > meanB * 1.18 + dev1 * 0.7 && b > prevB * 1.04 && now - lastBeat > 0.26;
                        meanB += (b - meanB) * 0.012;
                        varB += ((b - meanB) * (b - meanB) - varB) * 0.012;
                        prevB = prevB * 0.6 + b * 0.4;
                        if (hit) { lastBeat = now; Count++; rateB += 0.25; }
                        rateB -= rateB * 0.0025;           // beats per second over about 4 s
                        if (usual == 0) loud = a; // start from the current level, not from silence
                        loud += (a - loud) * 0.006;        // loudness over about 1.5 s
                        usual = usual == 0 ? a : usual + (a - usual) * 0.0005; // over about 20 s
                        // Compared with the last while of the song, so builds, drops and breaks stand out
                        // and the volume setting does not matter.
                        double lift = Math.Max(0, Math.Min(1, 0.5 + 1.6 * (loud / usual - 1)));
                        double punch = Math.Min(1, dev1 / (meanB + 1e-6) / 0.8);
                        double x = 0.5 * lift + 0.3 * Math.Min(1, rateB / 2.6) + 0.2 * punch;
                        intensity += (x - intensity) * 0.008;
                        normal += (intensity - normal) * 0.0005;
                        spread += ((intensity - normal) * (intensity - normal) - spread) * 0.0005;
                    }
                }
            }
            finally { client.Stop(); }
        }

        // ---------- Windows audio interfaces ----------
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr list);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice dev);
        }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
            [PreserveSig] int OpenPropertyStore(int access, out IntPtr store);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }
        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioClient
        {
            [PreserveSig] int Initialize(int share, uint flags, long duration, long period, IntPtr fmt, IntPtr session);
            [PreserveSig] int GetBufferSize(out uint n);
            [PreserveSig] int GetStreamLatency(out long l);
            [PreserveSig] int GetCurrentPadding(out uint n);
            [PreserveSig] int IsFormatSupported(int share, IntPtr fmt, out IntPtr closest);
            [PreserveSig] int GetMixFormat(out IntPtr fmt);
            [PreserveSig] int GetDevicePeriod(out long def, out long min);
            [PreserveSig] int Start();
            [PreserveSig] int Stop();
            [PreserveSig] int Reset();
            [PreserveSig] int SetEventHandle(IntPtr h);
            [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        }
        [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioCaptureClient
        {
            [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong pos, out ulong qpc);
            [PreserveSig] int ReleaseBuffer(uint frames);
            [PreserveSig] int GetNextPacketSize(out uint frames);
        }
    }
}
