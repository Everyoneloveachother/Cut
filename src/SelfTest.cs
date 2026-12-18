#if SELFTEST
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Cut
{
    /// <summary>Test-only entry points (compiled only into Cut.SelfTest.exe).</summary>
    internal static class SelfTest
    {
        static readonly Stopwatch Clock = Stopwatch.StartNew();
        public static long Now { get { return Clock.ElapsedMilliseconds; } }

        static string ClipSize()
        {
            try
            {
                if (!Clipboard.ContainsImage()) return "none";
                using (var i = Clipboard.GetImage()) return i.Width + "x" + i.Height;
            }
            catch (Exception ex) { return "error " + ex.Message; }
        }

        static string State(MainForm form)
        {
            Size sz = form.TestImageSize;
            return "image=" + sz.Width + "x" + sz.Height + " visible=" + form.Visible +
                   " foreground=" + (Native.GetForegroundWindow() == form.Handle) + " clipboard=" + ClipSize();
        }

        static int Launch(string outPath)
        {
            // "Start capturing when Cut opens": the window must not flash first, and must appear after the pick.
            CaptureOverlay.TestAutoFinish = new Rectangle(10, 20, 300, 150);
            var form = new MainForm(new Settings { ReadOnly = true, AutoCopy = false, CaptureOnLaunch = true });
            bool visibleBeforeOverlay = false;
            var poll = new Timer { Interval = 5 };
            long started = Now;
            poll.Tick += (s, e) =>
            {
                if (CaptureOverlay.TestShownAt < 0 && (form.Visible || Native.IsWindowVisible(form.Handle))) visibleBeforeOverlay = true;
                if (form.Visible && !form.TestCapturing && CaptureOverlay.TestShownAt >= 0)
                {
                    poll.Stop();
                    File.WriteAllText(outPath, "launch: " + State(form) + " overlayShownAfterLaunch=" + (CaptureOverlay.TestShownAt - started) +
                                      "ms windowFlashedBeforeOverlay=" + visibleBeforeOverlay);
                    form.Close();
                }
                if (Now - started > 8000) { poll.Stop(); File.WriteAllText(outPath, "launch: TIMEOUT " + State(form)); form.Close(); }
            };
            poll.Start();
            Application.Run(form);
            return 0;
        }

        static int Flow(string outPath)
        {
            var form = new MainForm(new Settings { ReadOnly = true, AutoCopy = true });
            var log = new System.Text.StringBuilder();
            form.Shown += async (s, e) =>
            {
                try
                {
                    await Task.Delay(400);
                    log.AppendLine("start:  " + State(form));

                    CaptureOverlay.TestAutoFinish = new Rectangle(100, 100, 400, 250);
                    long t0 = Now;
                    form.TestStartCapture();
                    while (form.TestCapturing) await Task.Delay(10);
                    long t1 = Now;
                    await Task.Delay(250);
                    log.AppendLine("region: " + State(form) + " overlayShownAfter=" + (CaptureOverlay.TestShownAt - t0) +
                                   "ms overlayForeground=" + CaptureOverlay.TestWasForeground +
                                   " backAfterPick=" + (t1 - CaptureOverlay.TestShownAt - 300) + "ms");

                    CaptureOverlay.TestAutoFinish = null;
                    CaptureOverlay.TestAutoCancel = true;
                    form.TestStartCapture();
                    while (form.TestCapturing) await Task.Delay(10);
                    await Task.Delay(250);
                    log.AppendLine("cancel: " + State(form));

                    CaptureOverlay.TestAutoCancel = false;
                    form.TestSetMode(CaptureMode.FullScreen);
                    t0 = Now;
                    form.TestStartCapture();
                    while (form.TestCapturing) await Task.Delay(10);
                    long tFull = Now - t0;
                    await Task.Delay(250);
                    log.AppendLine("full:   " + State(form) + " took=" + tFull + "ms");

                    form.TestSetMode(CaptureMode.Region);
                    form.TestSetDelay(3);
                    CaptureOverlay.TestAutoFinish = new Rectangle(50, 60, 222, 111);
                    t0 = Now;
                    form.TestStartCapture();
                    while (form.TestCapturing) await Task.Delay(10);
                    await Task.Delay(250);
                    log.AppendLine("delay3: " + State(form) + " overlayShownAfter=" + (CaptureOverlay.TestShownAt - t0) + "ms");
                }
                catch (Exception ex) { log.AppendLine("ERROR " + ex); }
                File.WriteAllText(outPath, log.ToString());
                form.Close();
            };
            Application.Run(form);
            return 0;
        }

        public static int Run(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var flags = new HashSet<string>(args.Where(a => a.StartsWith("--")));
            var pos = args.Where(a => !a.StartsWith("--")).ToList();
            if (flags.Contains("--dark")) Theme.ForceDark = true;
            if (flags.Contains("--light")) Theme.ForceDark = false;
            string cmd = pos[0];
            string outPath = pos.Count > 1 ? pos[1] : null;
            string extra = pos.Count > 2 ? pos[2] : null;
            switch (cmd)
            {
                case "clip":
                    using (var b = Demo(321, 123))
                    {
                        bool ok = ImageIO.CopyToClipboard(b);
                        File.WriteAllText(outPath, ok ? "ok" : "fail");
                        return ok ? 0 : 1;
                    }
                case "grab": return Grab(outPath);
                case "ui": return Ui(outPath, flags, null);
                case "menu": return Ui(outPath, flags, extra);
                case "overlay": return Overlay(outPath, flags.Contains("--drag"));
                case "pill": return Pill(outPath);
                case "startup": return Startup(outPath);
                case "flow": return Flow(outPath);
                case "launch": return Launch(outPath);
            }
            return 2;
        }

        static int Grab(string outPath)
        {
            var sw = Stopwatch.StartNew();
            Rectangle vs = SystemInformation.VirtualScreen;
            var windows = ScreenGrabber.VisibleWindows();
            long tWin = sw.ElapsedMilliseconds;
            using (var shot = ScreenGrabber.Grab(vs))
            {
                long tGrab = sw.ElapsedMilliseconds - tWin;
                Color c1 = shot.GetPixel(shot.Width / 2, shot.Height / 2);
                Color c2 = shot.GetPixel(0, 0);
                Color c3 = shot.GetPixel(shot.Width - 1, shot.Height - 1);
                long t0 = sw.ElapsedMilliseconds;
                using (var ov = new CaptureOverlay(shot, vs, windows, Color.DodgerBlue))
                {
                    IntPtr h = ov.Handle;
                    long tOv = sw.ElapsedMilliseconds - t0;
                    using (var crop = ScreenGrabber.Crop(shot, new Rectangle(10, 10, 300, 200)))
                    {
                        File.WriteAllText(outPath, string.Format(
                            "virtual={0} shot={1} alpha={2},{3},{4} windows={5} cropFormat={6} cropSize={7} tWindows={8}ms tGrab={9}ms tOverlaySetup={10}ms dpi={11}",
                            vs, shot.Size, c1.A, c2.A, c3.A, windows.Count, crop.PixelFormat, crop.Size, tWin, tGrab, tOv,
                            Native.DpiForPoint(Point.Empty)));
                    }
                }
            }
            return 0;
        }

        static Rectangle WindowRect(IntPtr hwnd)
        {
            Native.RECT r;
            if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf(typeof(Native.RECT))) == 0)
                return r.ToRectangle();
            Native.GetWindowRect(hwnd, out r);
            return r.ToRectangle();
        }

        static int Ui(string outPath, HashSet<string> flags, string menu)
        {
            var settings = new Settings { ReadOnly = true };
            if (flags.Contains("--delay")) settings.Delay = 3;
            var form = new MainForm(settings);
            form.TopMost = true;
            bool demo = flags.Contains("--demo") || menu != null;
            form.Shown += async (s, e) =>
            {
                if (demo) form.TestSetImage(Demo(1400, 860));
                if (flags.Contains("--toast")) form.TestToast("Copied to clipboard");
                if (flags.Contains("--hover")) form.TestHover("new");
                ContextMenuStrip m = null;
                await Task.Delay(400);
                if (menu != null) m = form.TestOpenMenu(menu);
                await Task.Delay(700);
                Rectangle r = WindowRect(form.Handle);
                if (m != null) r = Rectangle.Union(r, m.Bounds);
                using (var bmp = new Bitmap(r.Width, r.Height))
                {
                    using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                    bmp.Save(outPath, ImageFormat.Png);
                }
                if (m != null) m.Close();
                form.Close();
            };
            Application.Run(form);
            return 0;
        }

        static int Overlay(string outPath, bool drag)
        {
            var size = new Size(1600, 900);
            List<Rectangle> wins;
            using (var shot = FakeDesktop(size, out wins))
            using (var ov = new CaptureOverlay(shot, new Rectangle(Point.Empty, size), wins, Theme.Load().OverlayAccent))
            {
                IntPtr h = ov.Handle;
                ov.TestSetState(new Point(700, 420), drag ? new Rectangle(380, 260, 640, 360) : Rectangle.Empty);
                using (var bmp = new Bitmap(size.Width, size.Height))
                {
                    ov.DrawToBitmap(bmp, new Rectangle(Point.Empty, size));
                    bmp.Save(outPath, ImageFormat.Png);
                }
            }
            return 0;
        }

        static int Pill(string outPath)
        {
            using (var p = new CountdownPill(Theme.Load(), 3))
            {
                IntPtr h = p.Handle;
                using (var bmp = new Bitmap(p.Width, p.Height))
                {
                    p.DrawToBitmap(bmp, new Rectangle(Point.Empty, p.Size));
                    bmp.Save(outPath, ImageFormat.Png);
                }
            }
            return 0;
        }

        static int Startup(string outPath)
        {
            var form = new MainForm(new Settings { ReadOnly = true });
            form.Shown += (s, e) => form.BeginInvoke(new Action(() =>
            {
                double sinceStart = (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds;
                File.WriteAllText(outPath, "shown_after_main_ms=" + Clock.ElapsedMilliseconds + " shown_after_process_start_ms=" + sinceStart.ToString("0"));
                form.Close();
            }));
            Application.Run(form);
            return 0;
        }

        static Bitmap Demo(int w, int h)
        {
            var b = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var bg = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(250, 251, 253), Color.FromArgb(232, 238, 248), 90f))
                    g.FillRectangle(bg, 0, 0, w, h);
                using (var head = new SolidBrush(Color.FromArgb(37, 99, 235))) g.FillRectangle(head, 0, 0, w, h / 9);
                using (var f = new Font("Segoe UI Semibold", h / 26f, GraphicsUnit.Pixel))
                    g.DrawString("Quarterly overview", f, Brushes.White, w / 40f, h / 32f);
                Color[] colors = { Color.FromArgb(16, 185, 129), Color.FromArgb(245, 158, 11), Color.FromArgb(239, 68, 68), Color.FromArgb(139, 92, 246) };
                for (int i = 0; i < 4; i++)
                {
                    var card = new RectangleF(w / 40f + i * (w / 4.1f), h / 6f, w / 4.6f, h / 4f);
                    using (var p = Gfx.RoundRect(card, 10)) g.FillPath(Brushes.White, p);
                    using (var br = new SolidBrush(colors[i])) g.FillRectangle(br, card.X + 16, card.Bottom - 30, card.Width * (0.4f + i * 0.15f) - 32, 10);
                }
                var chart = new RectangleF(w / 40f, h / 2.3f, w - w / 20f, h / 2f);
                using (var p = Gfx.RoundRect(chart, 10)) g.FillPath(Brushes.White, p);
                var rnd = new Random(4);
                var pts = Enumerable.Range(0, 24).Select(i => new PointF(chart.X + 30 + i * (chart.Width - 60) / 23f, chart.Bottom - 30 - (float)rnd.NextDouble() * (chart.Height - 80))).ToArray();
                using (var pen = new Pen(Color.FromArgb(37, 99, 235), 3f)) g.DrawLines(pen, pts);
            }
            return b;
        }

        static Bitmap FakeDesktop(Size size, out List<Rectangle> windows)
        {
            var b = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            windows = new List<Rectangle> { new Rectangle(560, 300, 560, 360), new Rectangle(160, 120, 760, 480) };
            using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var bg = new LinearGradientBrush(new Rectangle(Point.Empty, size), Color.FromArgb(14, 116, 144), Color.FromArgb(76, 29, 149), 35f))
                    g.FillRectangle(bg, 0, 0, size.Width, size.Height);
                for (int i = windows.Count - 1; i >= 0; i--)
                {
                    Rectangle w = windows[i];
                    g.FillRectangle(Brushes.White, w);
                    using (var t = new SolidBrush(Color.FromArgb(243, 243, 243))) g.FillRectangle(t, w.X, w.Y, w.Width, 34);
                    using (var f = new Font("Segoe UI", 13, GraphicsUnit.Pixel)) g.DrawString(i == 0 ? "Notes" : "Browser", f, Brushes.Black, w.X + 12, w.Y + 8);
                    using (var line = new SolidBrush(Color.FromArgb(220, 224, 230)))
                        for (int y = w.Y + 60; y < w.Bottom - 20; y += 26) g.FillRectangle(line, w.X + 20, y, w.Width - 40 - (y * 7 % 120), 10);
                }
            }
            return b;
        }
    }
}
#endif
