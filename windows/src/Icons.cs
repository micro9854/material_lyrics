using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LyricWallpaper
{
    // Some desktop shells keep the icons in one solid sheet with the wallpaper painted on it, which hides anything
    // behind it. There the lyrics go in front of that sheet, and a live copy of just the icons is drawn on top.
    // Clicks pass through us, so they still reach the real icons.
    class IconLayer
    {
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFO { public int Size, W, H; public short Planes, Bits; public int Compression, Image, X, Y, Used, Important, Color; }
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr r, IntPtr rgn, uint f);
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("msvcrt.dll", CallingConvention = CallingConvention.Cdecl)] static extern int memcmp(IntPtr a, int[] b, UIntPtr n);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO i, uint u, out IntPtr bits, IntPtr s, uint o);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int a, int b, uint r);

        public ImageSource Picture; // the icons, or null
        public Rect Place;          // where they go, in pixels of this screen

        public double Free;         // where the song tag fits without covering an icon

        readonly IntPtr parent, host, above;
        readonly int left, top, width, height; // this screen
        public double Width { get { return width; } }
        bool front, busy, told;
        int[] wall, seen; // seen: the sheet as it was last time, with what was found in it
        Cutout found;

        class Cutout { public int Count; public double Free; public Rect Place; public BitmapSource Picture; }
        IntPtr wallOf;
        int icons, asked; // icon pixels last accepted, and when the sheet was last asked to redraw

        public IconLayer(IntPtr parent, IntPtr host, IntPtr above, System.Drawing.Rectangle screen)
        {
            this.parent = parent; this.host = host; this.above = above;
            left = screen.X; top = screen.Y; width = screen.Width; height = screen.Height;
        }

        // The solid icon sheet, if this shell has one and it is showing.
        static IntPtr Sheet(IntPtr parent)
        {
            IntPtr v = Desktop.FindWindowEx(parent, IntPtr.Zero, "SysListView32", null);
            return v != IntPtr.Zero && IsWindowVisible(v) && (GetWindowLong(v, -20) & 0x80000) == 0 ? v : IntPtr.Zero;
        }

        // Called a few times a second. Reading the picture happens in the background.
        public void Update(Dispatcher ui)
        {
            IntPtr sheet = Sheet(parent), back = sheet == IntPtr.Zero ? IntPtr.Zero : Desktop.FindWindowEx(parent, IntPtr.Zero, "WorkerW", null);
            if (sheet == IntPtr.Zero || back == IntPtr.Zero)
            {
                if (sheet != IntPtr.Zero && !told) { told = true; Log.Write("the desktop icons hide the lyrics on this shell"); }
                if (front) Back();
                return;
            }
            if (busy) return;
            busy = true;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                Cutout cut = null;
                try { cut = Find(sheet, back); } catch (Exception e) { Log.Write("icons: " + e.Message); }
                ui.BeginInvoke((Action)(() =>
                {
                    busy = false;
                    if (cut == null || Sheet(parent) != sheet) return;
                    // The shell's wallpaper sometimes repaints over its own icons. Have them drawn again, once per loss;
                    // if they stay away (deleted icons), that is how it is. An empty desktop is asked now and then.
                    int since = Environment.TickCount - asked;
                    bool lost = cut.Count < icons * 0.95;
                    if (lost || cut.Count == 0 && since > 3000)
                    {
                        asked = Environment.TickCount;
                        icons = 0;
                        RedrawWindow(sheet, IntPtr.Zero, IntPtr.Zero, 0x85);
                        if (lost) return; // keep the old picture until they are back
                    }
                    if (cut.Count > 0) icons = cut.Count;
                    Show(cut);
                }));
            });
        }

        // The pixels where the sheet differs from the plain wallpaper. Null = could not tell.
        Cutout Find(IntPtr sheet, IntPtr back)
        {
            int[] now = Grab(sheet, false);
            if (now == null) return null;
            if (now == seen && found != null && wall != null && wallOf == back) return found;
            seen = now;
            found = null;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (wall == null || wallOf != back || attempt == 1) { wall = Grab(back, true); wallOf = back; }
                if (wall == null) return null;
                int count = 0, l = width, t = height, r = -1, b = -1;
                for (int y = 0, i = 0; y < height; y++)
                    for (int x = 0; x < width; x++, i++)
                        if (((now[i] ^ wall[i]) & 0xFFFFFF) != 0 && Differs(now[i], wall[i]))
                        {
                            count++;
                            if (x < l) l = x; if (x > r) r = x;
                            if (y < t) t = y; if (y > b) b = y;
                        }
                if (count > width * height * 0.6) continue; // the wallpaper itself was changed, so read it again
                var cut = new Cutout { Count = count };
                if (count > 0)
                {
                    int w = r - l + 1, h = b - t + 1;
                    var p = new int[w * h];
                    for (int y = 0; y < h; y++)
                        for (int x = 0, i = (y + t) * width + l; x < w; x++, i++)
                            if (Differs(now[i], wall[i])) p[y * w + x] = now[i] | -16777216;
                    cut.Free = FreeSpot(p, l, t, w, h);
                    cut.Place = new Rect(l, t, w, h);
                    cut.Picture = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, p, w * 4);
                    cut.Picture.Freeze();
                }
                return found = cut;
            }
            return null;
        }

        // The first gap wide enough for the song tag, at its height near the bottom left.
        double FreeSpot(int[] p, int l, int t, int w, int h)
        {
            int start = (int)(height * 0.03), gap = (int)(height * 0.4), from = start;
            for (int x = start; x < Math.Min(width, start + width / 2); x++)
            {
                bool used = false;
                for (int y = Math.Max(t, (int)(height * 0.87)); !used && y < Math.Min(t + h, height * 0.925); y++)
                    used = x >= l && x < l + w && p[(y - t) * w + x - l] != 0;
                if (used) from = x + (int)(height * 0.015);
                else if (x - from >= gap) return from;
            }
            return start;
        }

        static bool Differs(int a, int b)
        {
            return Math.Abs((a >> 16 & 255) - (b >> 16 & 255)) > 8 || Math.Abs((a >> 8 & 255) - (b >> 8 & 255)) > 8 || Math.Abs((a & 255) - (b & 255)) > 8;
        }

        int[] Grab(IntPtr h, bool print)
        {
            RECT r;
            if (!GetWindowRect(h, out r)) return null;
            int w = r.R - r.L, t = r.B - r.T, dx = left - r.L, dy = top - r.T;
            if (dx < 0 || dy < 0 || dx + width > w || dy + height > t) return null; // does not cover this screen
            if (!print) { w = width; t = height; }
            var info = new BITMAPINFO { Size = 40, W = w, H = -t, Planes = 1, Bits = 32 };
            IntPtr bits, dc = CreateCompatibleDC(IntPtr.Zero), bmp = CreateDIBSection(dc, ref info, 0, out bits, IntPtr.Zero, 0);
            if (bmp == IntPtr.Zero) { DeleteDC(dc); return null; }
            IntPtr old = SelectObject(dc, bmp);
            try
            {
                bool ok;
                if (print) ok = PrintWindow(h, dc, 0);
                else
                {
                    IntPtr src = GetDC(h);
                    ok = BitBlt(dc, 0, 0, w, t, src, dx, dy, 0xCC0020);
                    ReleaseDC(h, src);
                }
                if (!ok) return null;
                // Same picture as last time (nearly always): nothing to work out.
                if (!print && seen != null && memcmp(bits, seen, new UIntPtr((uint)seen.Length * 4)) == 0) return seen;
                var p = new int[width * height];
                for (int y = 0; y < height; y++)
                    Marshal.Copy(print ? IntPtr.Add(bits, ((y + dy) * w + dx) * 4) : IntPtr.Add(bits, y * w * 4), p, y * width, width);
                return p;
            }
            finally { SelectObject(dc, old); DeleteObject(bmp); DeleteDC(dc); }
        }

        void Show(Cutout cut)
        {
            Picture = cut.Picture;
            Place = cut.Place;
            Free = cut.Free;
            if (front) return;
            front = true;
            Desktop.SetWindowPos(host, IntPtr.Zero, 0, 0, 0, 0, 0x1B); // no redraw: it would wipe the icons
            Log.Write("desktop icons shown, lyrics drawn around them");
        }

        void Back()
        {
            front = false;
            icons = 0;
            Picture = null;
            wall = null; // it may be another picture next time
            Desktop.SetWindowPos(host, above, 0, 0, 0, 0, 0x1B);
            Log.Write("desktop icons hidden");
        }
    }
}
