using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Foundation;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using Windows.Storage.Streams;
using Rect = System.Windows.Rect;
using Point = System.Windows.Point;

namespace LyricWallpaper
{
    // Renders docs/demo.mp4 and docs/demo.gif with the app's own drawing code,
    // made-up lyrics and a small synthesised beat.
    static class MakeVideo
    {
        const int W = 1920, H = 1080, Fps = 30, Rate = 48000;
        const double Length = 19, Beat120 = 0.5;
        const string Lrc = "[00:00.60]Paint the quiet sky with colour\n[00:03.60]Every word becomes a bubble\n[00:06.60]Bounce along the avenue tonight\n[00:09.60]Tiles are turning one by one\n[00:12.60]Louder now the banners run\n[00:15.60]Falling through the tunnel";

        [STAThread]
        static int Main(string[] args)
        {
            try { Run(args[0]); return 0; }
            catch (Exception e) { Console.WriteLine(e); return 1; }
        }

        static void Run(string dir)
        {
            var song = new Song { Title = "Material Lyrics", Artist = "Demo", Duration = Length, Lines = LyricsClient.Parse(Lrc, Length), Art = ArtMaker.FromBitmap(Cover()) };
            var scenes = new Scenes();
            // Show each style once, in order.
            var flags = BindingFlags.NonPublic | BindingFlags.Instance;
            typeof(Scenes).GetField("chosenFor", flags).SetValue(scenes, song);
            var chosen = (Dictionary<int, int>)typeof(Scenes).GetField("chosen", flags).GetValue(scenes);
            for (int i = 0; i < song.Lines.Length; i++) chosen[i] = i % 6;

            var frames = new BlockingCollection<byte[]>(6);
            var gif = new GifBitmapEncoder();
            Exception failed = null;
            var encode = new Thread(() => { try { Encode(Path.GetFullPath(dir), frames); } catch (Exception e) { failed = e; } });
            encode.SetApartmentState(ApartmentState.MTA);
            encode.Start();

            int total = (int)(Length * Fps);
            for (int f = 0; f < total; f++)
            {
                double t = f / (double)Fps;
                int n = (int)(t / Beat120 + 1e-6);
                Beat.Fake(t, n * Beat120, n);
                var v = new DrawingVisual();
                using (var c = v.RenderOpen()) scenes.Draw(c, W, H, song, t + 0.12, t, -1, 0);
                var bmp = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
                bmp.Render(v);
                var px = new byte[W * H * 4];
                // The encoder expects the bottom row first.
                for (int y = 0; y < H; y++) bmp.CopyPixels(new Int32Rect(0, y, W, 1), px, W * 4, (H - 1 - y) * W * 4);
                while (!frames.TryAdd(px, 500)) if (!encode.IsAlive) throw failed ?? new Exception("encoder stopped early");
                if (f % 3 == 0) gif.Frames.Add(GifFrame(bmp));
            }
            frames.CompleteAdding();
            encode.Join();
            if (failed != null) throw failed;
            SaveGif(gif, Path.Combine(dir, "demo.gif"));
        }

        static BitmapSource Cover()
        {
            var v = new DrawingVisual();
            using (var c = v.RenderOpen())
            {
                c.DrawRectangle(new LinearGradientBrush(Colors.Indigo, Colors.OrangeRed, 60), null, new Rect(0, 0, 300, 300));
                c.DrawEllipse(Brushes.Gold, null, new Point(210, 110), 50, 50);
                c.DrawEllipse(Brushes.DeepSkyBlue, null, new Point(90, 210), 60, 40);
            }
            var b = new RenderTargetBitmap(300, 300, 96, 96, PixelFormats.Pbgra32);
            b.Render(v);
            b.Freeze();
            return b;
        }

        // ---------- mp4 ----------
        static void Encode(string dir, BlockingCollection<byte[]> frames)
        {
            var video = new VideoStreamDescriptor(VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8, W, H));
            video.EncodingProperties.FrameRate.Numerator = Fps;
            video.EncodingProperties.FrameRate.Denominator = 1;
            var audio = new AudioStreamDescriptor(AudioEncodingProperties.CreatePcm(Rate, 1, 16));
            var source = new MediaStreamSource(video, audio) { BufferTime = TimeSpan.Zero, Duration = TimeSpan.FromSeconds(Length) };
            var sound = Sound();
            int frame = 0, at = 0;
            source.Starting += (s, e) => e.Request.SetActualStartPosition(TimeSpan.Zero);
            source.SampleRequested += (s, e) =>
            {
                if (e.Request.StreamDescriptor is AudioStreamDescriptor)
                {
                    if (at >= sound.Length) return;
                    int n = Math.Min(Rate / 10 * 2, sound.Length - at);
                    var a = MediaStreamSample.CreateFromBuffer(Buffer(sound, at, n), TimeSpan.FromSeconds(at / 2.0 / Rate));
                    a.Duration = TimeSpan.FromSeconds(n / 2.0 / Rate);
                    at += n;
                    e.Request.Sample = a;
                    return;
                }
                byte[] px;
                if (!frames.TryTake(out px, Timeout.Infinite)) return;
                var q = MediaStreamSample.CreateFromBuffer(Buffer(px, 0, px.Length), TimeSpan.FromSeconds(frame++ / (double)Fps));
                q.Duration = TimeSpan.FromSeconds(1.0 / Fps);
                e.Request.Sample = q;
            };

            var folder = Wait(StorageFolder.GetFolderFromPathAsync(dir));
            var file = Wait(folder.CreateFileAsync("demo.mp4", CreationCollisionOption.ReplaceExisting));
            var profile = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p);
            profile.Video.FrameRate.Numerator = Fps;
            profile.Video.FrameRate.Denominator = 1;
            profile.Video.Bitrate = 5000000;
            using (var output = Wait(file.OpenAsync(FileAccessMode.ReadWrite)))
            {
                var ready = Wait(new MediaTranscoder().PrepareMediaStreamSourceTranscodeAsync(source, output, profile));
                if (!ready.CanTranscode) throw new Exception("cannot encode: " + ready.FailureReason);
                var job = ready.TranscodeAsync();
                while (job.Status == AsyncStatus.Started) Thread.Sleep(20);
                if (job.Status != AsyncStatus.Completed) throw job.ErrorCode ?? new Exception("encoding " + job.Status);
            }
        }

        static IBuffer Buffer(byte[] data, int from, int count)
        {
            if (from != 0 || count != data.Length) { var part = new byte[count]; Array.Copy(data, from, part, 0, count); data = part; }
            var w = new DataWriter();
            w.WriteBytes(data);
            return w.DetachBuffer();
        }

        static T Wait<T>(IAsyncOperation<T> op)
        {
            while (op.Status == AsyncStatus.Started) Thread.Sleep(5);
            if (op.Status != AsyncStatus.Completed) throw op.ErrorCode ?? new Exception("" + op.Status);
            return op.GetResults();
        }

        // Kick, hat, bass and soft chords at 120 beats a minute.
        static byte[] Sound()
        {
            int n = (int)(Length * Rate);
            var o = new byte[n * 2];
            var rnd = new Random(1);
            double[] roots = { 110, 87.31, 130.81, 98 };
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)Rate, b = t % Beat120, h = (t + 0.25) % 0.5, root = roots[(int)(t / 2) % 4], bar = t % 2;
                double x = 0.55 * Math.Sin(2 * Math.PI * (48 * b + 9 * (1 - Math.Exp(-22 * b)))) * Math.Exp(-9 * b);
                x += 0.05 * (rnd.NextDouble() * 2 - 1) * Math.Exp(-60 * h);
                x += 0.13 * Math.Sin(2 * Math.PI * root / 2 * t) * (1 - Math.Exp(-12 * b));
                foreach (double k in new[] { 2, 2.5, 3, 4 }) x += 0.035 * Math.Sin(2 * Math.PI * root * k * t) * Math.Min(1, bar * 12) * Math.Exp(-0.9 * bar);
                x *= Math.Min(1, t * 8) * Math.Min(1, (Length - t) * 1.2);
                short s = (short)(Math.Max(-1, Math.Min(1, x)) * 30000);
                o[2 * i] = (byte)s;
                o[2 * i + 1] = (byte)(s >> 8);
            }
            return o;
        }

        // ---------- gif ----------
        static BitmapFrame GifFrame(BitmapSource big)
        {
            var v = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
            using (var c = v.RenderOpen()) c.DrawImage(big, new Rect(0, 0, 560, 315));
            var small = new RenderTargetBitmap(560, 315, 96, 96, PixelFormats.Pbgra32);
            small.Render(v);
            var solid = new FormatConvertedBitmap(small, PixelFormats.Bgr32, null, 0);
            var indexed = new FormatConvertedBitmap(solid, PixelFormats.Indexed8, new BitmapPalette(solid, 48), 0);
            var f = BitmapFrame.Create(new CachedBitmap(indexed, BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
            f.Freeze();
            return f;
        }

        static void SaveGif(GifBitmapEncoder gif, string file)
        {
            var ms = new MemoryStream();
            gif.Save(ms);
            var b = ms.ToArray();
            int head = 13 + ((b[10] & 0x80) != 0 ? 3 << ((b[10] & 7) + 1) : 0);
            var loop = new byte[] { 0x21, 0xFF, 11, 78, 69, 84, 83, 67, 65, 80, 69, 50, 46, 48, 3, 1, 0, 0, 0 }; // repeat forever
            var delay = new byte[] { 0x21, 0xF9, 4, 4, 10, 0, 0, 0 }; // a tenth of a second
            // WPF writes neither, so copy the file block by block and add them.
            using (var f = File.Create(file))
            {
                f.Write(b, 0, head);
                f.Write(loop, 0, loop.Length);
                int p = head;
                while (b[p] != 0x3B)
                {
                    int from = p;
                    bool image = b[p] == 0x2C;
                    p += image ? 11 + ((b[p + 9] & 0x80) != 0 ? 3 << ((b[p + 9] & 7) + 1) : 0) : 2;
                    while (b[p] != 0) p += b[p] + 1;
                    p++;
                    if (!image) continue; // drop WPF's own extension blocks
                    f.Write(delay, 0, delay.Length);
                    f.Write(b, from, p - from);
                }
                f.WriteByte(0x3B);
            }
        }
    }
}