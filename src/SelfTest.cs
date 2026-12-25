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
                case "workspace":
                    try
                    {
                        MainForm.CheckWorkspace(outPath, Demo(1400, 860));
                        return 0;
                    }
                    catch (Exception ex)
                    {
                        File.WriteAllText(outPath + ".error.txt", ex.ToString());
                        return 1;
                    }
                case "editor":
                    try
                    {
                        using (var form = new MainForm(new Settings { ReadOnly = true, AutoCopy = false }))
                            form.CheckEditor(outPath);
                        MainForm.CheckQuickLaunch();
                        return 0;
                    }
                    catch (Exception ex)
                    {
                        File.WriteAllText(outPath + ".error.txt", ex.ToString());
                        return 1;
                    }
                case "pen":
                    try
                    {
                        using (var form = new MainForm(new Settings { ReadOnly = true, AutoCopy = false, Delay = 10 }))
                            form.CheckPen(Demo(1400, 860), outPath, flags.Contains("--compact"));
                        return 0;
                    }
                    catch (Exception ex)
                    {
                        File.WriteAllText(outPath + ".error.txt", ex.ToString());
                        return 1;
                    }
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

    internal sealed partial class MainForm
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        void ClickTool(Cmd cmd, int index = 0)
        {
            if (cmd == Cmd.Swatch) { ChooseColor(index); return; }
            var b = buttons.Find(x => x.Cmd == cmd);
            Check(b.Enabled && !b.Bounds.IsEmpty, "Unavailable: " + cmd);
            var e = new MouseEventArgs(MouseButtons.Left, 1, b.Bounds.X + b.Bounds.Width / 2,
                                      b.Bounds.Y + b.Bounds.Height / 2, 0);
            OnMouseDown(e);
            OnMouseUp(e);
        }

        void CheckLayout()
        {
            int right = 0;
            foreach (var b in buttons.Where(x => !x.Footer && !x.Bounds.IsEmpty).OrderBy(x => x.Bounds.Left))
            {
                Check(b.Bounds.Left >= right && b.Bounds.Right <= ClientSize.Width,
                    "Overlap: " + b.Cmd + " left=" + b.Bounds.Left + " previous=" + right + " width=" + ClientSize.Width + " scale=" + s);
                right = b.Bounds.Right;
            }
        }

        void SaveTestView(string path)
        {
            using (var view = new Bitmap(ClientSize.Width, ClientSize.Height, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(view)) OnPaint(new PaintEventArgs(g, ClientRectangle));
                view.Save(path, ImageFormat.Png);
            }
        }

        internal void CheckPen(Bitmap demo, string path, bool compact)
        {
            IntPtr handle = Handle;
            SetImage(demo);
            foreach (int dpi in new[] { 96, 120, 144, 192 })
            {
                ApplyScale(dpi);
                Size = MinimumSize;
                CheckLayout();
                foreach (int w in new[] { 560, 575, 602, 640, 665, 710, 746, 800 })
                {
                    ClientSize = new Size(S(w), S(380));
                    CheckLayout();
                    ClickTool(Cmd.Annotate);
                    CheckLayout();
                    ClickTool(Cmd.Done);
                }
                Size = MinimumSize;
                ClickTool(Cmd.Annotate);
                CheckLayout();
                ClickTool(Cmd.Done);
            }
            ApplyScale((int)Native.GetDpiForWindow(handle));
            Size = compact ? MinimumSize : new Size(S(840), S(580));
            ClickTool(Cmd.Annotate);
            Check(annotating && !ink.CanUndo && !ink.CanRedo, "New capture history");
            var r = ImageRect();
            int x = r.X + r.Width / 2, y = r.Y + r.Height / 2;
            var p = InkPoint(new Point(x, y), r);
            int px = (int)p.X, py = (int)p.Y;
            var original = image.GetPixel(px, py);
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, x - 40, y, 0));
            OnMouseMove(new MouseEventArgs(MouseButtons.Left, 0, x, y, 0));
            OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, x + 40, y, 0));
            Check(ink.CanUndo && !ink.Drawing && !dragCandidate, "Draw a line");
            ClickTool(Cmd.Swatch, 3);
            var dot = new MouseEventArgs(MouseButtons.Left, 1, x, y, 0);
            OnMouseDown(dot);
            OnMouseUp(dot);
            Action<Color> checkPixel = expected => ink.Export(image, result =>
            {
                Check(result.Size == demo.Size, "Output dimensions");
                Check(result.GetPixel(px, py).ToArgb() == expected.ToArgb(), "Expected " + expected);
                Check(image.GetPixel(px, py) == original, "Original was modified");
            });
            checkPixel(PenColors[3]);
            ClickTool(Cmd.Undo);
            checkPixel(PenColors[0]);
            ClickTool(Cmd.Redo);
            checkPixel(PenColors[3]);
            Message msg = new Message();
            ProcessCmdKey(ref msg, Keys.Control | Keys.Z);
            ProcessCmdKey(ref msg, Keys.Control | Keys.Z);
            checkPixel(original);
            ProcessCmdKey(ref msg, Keys.Control | Keys.Y);
            checkPixel(PenColors[0]);
            ClickTool(Cmd.Swatch, 0);
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, x + 30, y - 9, 0));
            OnMouseMove(new MouseEventArgs(MouseButtons.Left, 0, x + 40, y, 0));
            OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, x + 30, y + 9, 0));
            Check(!ink.CanRedo, "New stroke must discard redo");
            using (var view = new Bitmap(ClientSize.Width, ClientSize.Height, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(view)) OnPaint(new PaintEventArgs(g, ClientRectangle));
                Check(view.GetPixel(x, y).ToArgb() == PenColors[0].ToArgb(), "Scaled preview");
                view.Save(path, ImageFormat.Png);
            }
            ProcessCmdKey(ref msg, Keys.Enter);
            Check(!annotating && ink.CanUndo, "Done must retain ink");
            SaveTestView(path + ".main.png");
            using (var dialog = new ResizeDialog(image.Size, image, theme, s, uiFont))
            {
                var fields = dialog.Controls.OfType<ResizeDialog.NumberField>().ToArray();
                var sliders = dialog.Controls.OfType<ResizeDialog.Slider>().ToArray();
                Check(sliders.Length == 5 && fields.Length == 5, "Transform controls");
                sliders[0].Slide(0);
                Check(dialog.Plan.Output.Width == 14 && dialog.Plan.Output.Height == 9, "Resize slider minimum");
                sliders[0].Slide(sliders[0].Width / 2);
                Check(dialog.Plan.Unchanged, "Resize slider center");
                fields[4].Value = 90;
                Check(dialog.Plan.Output == new Size(860, 1400), "Quarter turn bounds");
                using (Bitmap turned = dialog.Plan.Render(image))
                    Check(turned.GetPixel(image.Height - 1 - py, px) == original, "Exact right angle");
                fields[4].Value = 0;
                fields[0].Value = 50;
                Check(dialog.Plan.Output == new Size(700, 430), "Linked resize");
                dialog.Controls.OfType<CheckBox>().Single().Checked = false;
                fields[1].Value = 100;
                Check(dialog.Plan.Output == new Size(700, 860), "Stretch");
                fields[2].Value = -10;
                Check(dialog.Plan.Output.Width > 700, "Skew");
                sliders[4].Slide(sliders[4].Width * 3 / 4);
                Check(fields[4].Value > 80 && fields[4].Value < 110, "Rotation slider");
                fields[4].Value = 16;
                using (var tilted = dialog.Plan.Render(image))
                    Check(tilted.Size == dialog.Plan.Output && tilted.GetPixel(0,0).ToArgb() == Color.White.ToArgb(), "Rotation render");
                IntPtr dialogHandle = dialog.Handle;
                foreach (Control control in dialog.Controls)
                {
                    IntPtr child = control.Handle;
                    foreach (Control sub in control.Controls) { IntPtr subHandle = sub.Handle; }
                }
                using (var view = new Bitmap(dialog.Width, dialog.Height))
                {
                    dialog.DrawToBitmap(view, new Rectangle(Point.Empty, view.Size));
                    view.Save(path + ".resize.png", ImageFormat.Png);
                }
                dialog.ResetValues();
                Check(dialog.Plan.Unchanged, "Reset all transforms");
                var canvas = dialog.Controls.OfType<ResizeDialog.Canvas>().Single();
                canvas.Turn(new Point(canvas.Width / 2, canvas.Height - 10), true);
                Check(fields[4].Value == 90 && dialog.Plan.Output == new Size(860, 1400), "Drag rotation snaps to 90");
                fields[4].Text = "22";
                Check(fields[4].Value == 22 && !dialog.Plan.Unchanged, "Typed angle");
                var apply = (Button)dialog.AcceptButton;
                foreach (string invalid in new[] { "", "-", "12x", "45.5", "-181", "200", "99999999999999" })
                {
                    fields[4].Text = invalid;
                    Check(dialog.Plan == null && !apply.Enabled, "Do not use stale angle for " + invalid);
                    fields[4].Text = "22";
                    Check(apply.Enabled && dialog.Plan.Valid, "Restore previous angle after correction");
                }
                fields[0].Text = "0";
                fields[4].Value = -45;
                Check(!apply.Enabled && dialog.Plan == null, "Invalid linked dimension blocks transform");
                dialog.ResetValues();
                Check(apply.Enabled && dialog.Plan.Unchanged, "Reset clears invalid input");
                fields[2].Value = fields[3].Value = 45;
                Check(!dialog.Plan.Valid, "Block singular skew");
            }
            Size = new Size(S(730), S(480));
            checkPixel(PenColors[0]);
            ProcessCmdKey(ref msg, Keys.C);
            Check(cropping && !Gfx.HasArea(crop), "Start crop");
            CheckLayout();
            ProcessCmdKey(ref msg, Keys.Escape);
            Check(!cropping && image == demo, "Cancel crop");
            StartCrop();
            r = ImageRect();
            int left = r.Left + r.Width / 5, top = r.Top + r.Height / 5;
            int right = r.Right - r.Width / 5, bottom = r.Bottom - r.Height / 5;
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, right, bottom, 0));
            OnMouseMove(new MouseEventArgs(MouseButtons.Left, 0, left, top, 0));
            OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, left, top, 0));
            Check(crop.Contains(px, py) && crop.Width < image.Width && crop.Height < image.Height, "Reverse crop");
            int oldWidth = crop.Width;
            BeginCropDrag(new Point(right, bottom));
            OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, right + 7, bottom, 0));
            Check(crop.Width > oldWidth, "Resize selection");
            SaveTestView(path + ".crop.png");
            Rectangle selection = crop;
            ClickTool(Cmd.ApplyCrop);
            Check(!cropping && image.Size == selection.Size, "Apply crop");
            int cx = px - selection.X, cy = py - selection.Y;
            Check(image.GetPixel(cx, cy).ToArgb() == PenColors[0].ToArgb(), "Ink included in crop");
            StepEdit(false);
            Check(image == demo && ink.CanUndo, "Undo crop");
            StepEdit(false);
            Check(ink.CanRedo, "Undo stroke after crop");
            StepEdit(true);
            StepEdit(true);
            Check(image.Size == selection.Size, "Redo crop after ink");
            Rotate(RotateFlipType.Rotate90FlipNone);
            Check(image.Size == new Size(selection.Height, selection.Width) &&
                  image.GetPixel(selection.Height - 1 - cy, cx).ToArgb() == PenColors[0].ToArgb(), "Rotate right");
            Rotate(RotateFlipType.Rotate270FlipNone);
            Rotate(RotateFlipType.RotateNoneFlipX);
            Rotate(RotateFlipType.RotateNoneFlipY);
            Check(image.GetPixel(image.Width - cx - 1, image.Height - cy - 1).ToArgb() == PenColors[0].ToArgb(), "Flip both");
            StepEdit(false);
            StepEdit(false);
            var plan = new ResizePlan(image.Size, 120, 80, 0, 0);
            Transform(plan.Render);
            Check(!edits.CanRedo && image.Size == plan.Output && image.GetPixel((int)(cx * 1.2), (int)(cy * 0.8)).R > 180,
                  "Stretch after undo");
            var skew = new ResizePlan(image.Size, 100, 100, -30, 15);
            Transform(skew.Render);
            Check(image.Size == skew.Output && image.GetPixel(0, 0).ToArgb() == Color.White.ToArgb(), "Skew bounds");
            Check(!new ResizePlan(new Size(3840, 2160), 1000, 1000, 0, 0).Valid, "Reject excessive allocation");
            StepEdit(false);
            ToggleAnnotation();
            r = ImageRect();
            var mark = new MouseEventArgs(MouseButtons.Left, 1, r.Left + 4, r.Top + 4, 0);
            OnMouseDown(mark);
            OnMouseUp(mark);
            Check(!edits.CanRedo, "New stroke must discard redo transforms");
            foreach (string ext in new[] { ".png", ".jpg", ".bmp" })
            {
                string temp = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ext);
                try
                {
                    ink.Export(image, b => ImageIO.Save(b, temp));
                    using (var saved = new Bitmap(temp))
                    {
                        var center = InkPoint(mark.Location, r);
                        var pixel = saved.GetPixel((int)center.X, (int)center.Y);
                        Check(saved.Size == image.Size && pixel.R > pixel.G + 60, "Edited export " + ext);
                    }
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            SetImage(new Bitmap(160, 80));
            Check(!annotating && !edits.CanUndo && !edits.CanRedo, "Reset on new capture");
        }
    }
}
#endif
