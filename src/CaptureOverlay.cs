using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Cut
{
    /// <summary>
    /// Full-screen layer over a frozen screenshot. Drag to select an area, or click to take the
    /// window (or monitor) under the cursor. Esc or right-click cancels.
    /// </summary>
    internal sealed class CaptureOverlay : Form
    {
        public bool Quick;
        string HintText { get { return Quick ? "Drag to copy   ·   Click to copy a window   ·   Esc for editor" :
            "Drag to select an area   ·   Click to capture a window   ·   Esc to cancel"; } }

        readonly Bitmap shot;
        readonly List<Rectangle> windows = new List<Rectangle>();
        readonly List<Rectangle> monitors = new List<Rectangle>();
        readonly Color accent;

        IntPtr shotDC, shotBmp, shotOld, dimDC, dimBmp, dimOld;
        float s = 1f;
        Font labelFont, hintFont;
        Rectangle hint;
        bool hintVisible = true;
        bool mouseDown, dragging, done;
        Point anchor;
        Rectangle selection, hover;

        /// <summary>The chosen area, in screenshot pixel coordinates.</summary>
        public Rectangle Result { get; private set; }

        public CaptureOverlay(Bitmap shot, Rectangle bounds, IEnumerable<Rectangle> windowRects, Color accent)
        {
            this.shot = shot;
            this.accent = accent;
            var client = new Rectangle(Point.Empty, bounds.Size);
            foreach (var w in windowRects)
            {
                var r = w;
                r.Offset(-bounds.X, -bounds.Y);
                r.Intersect(client);
                if (r.Width > 1 && r.Height > 1) windows.Add(r);
            }
            foreach (var sc in Screen.AllScreens)
            {
                var r = sc.Bounds;
                r.Offset(-bounds.X, -bounds.Y);
                monitors.Add(r);
            }

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            TopMost = true;
            Text = "Cut";
            Cursor = Cursors.Cross;
            Bounds = bounds;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);

            // Keep one reusable back buffer instead of allocating a full-screen one on every paint.
            var mgr = BufferedGraphicsManager.Current;
            mgr.MaximumBuffer = new Size(Math.Max(mgr.MaximumBuffer.Width, bounds.Width + 1),
                                         Math.Max(mgr.MaximumBuffer.Height, bounds.Height + 1));
            CreateSurfaces();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        int S(float v) { return (int)Math.Round(v * s); }

        void CreateSurfaces()
        {
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            try
            {
                shotDC = Native.CreateCompatibleDC(screen);
                dimDC = Native.CreateCompatibleDC(screen);
            }
            finally { Native.ReleaseDC(IntPtr.Zero, screen); }

            shotBmp = shot.GetHbitmap();
            shotOld = Native.SelectObject(shotDC, shotBmp);

            var full = new Rectangle(Point.Empty, shot.Size);
            using (var dim = new Bitmap(shot.Width, shot.Height, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(dim))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.DrawImage(shot, full, full, GraphicsUnit.Pixel);
                    g.CompositingMode = CompositingMode.SourceOver;
                    using (var b = new SolidBrush(Color.FromArgb(115, 0, 0, 0)))
                        g.FillRectangle(b, full);
                }
                dimBmp = dim.GetHbitmap();
            }
            dimOld = Native.SelectObject(dimDC, dimBmp);
        }

        protected override void Dispose(bool disposing)
        {
            if (shotDC != IntPtr.Zero) { Native.SelectObject(shotDC, shotOld); Native.DeleteDC(shotDC); shotDC = IntPtr.Zero; }
            if (shotBmp != IntPtr.Zero) { Native.DeleteObject(shotBmp); shotBmp = IntPtr.Zero; }
            if (dimDC != IntPtr.Zero) { Native.SelectObject(dimDC, dimOld); Native.DeleteDC(dimDC); dimDC = IntPtr.Zero; }
            if (dimBmp != IntPtr.Zero) { Native.DeleteObject(dimBmp); dimBmp = IntPtr.Zero; }
            if (disposing)
            {
                if (labelFont != null) labelFont.Dispose();
                if (hintFont != null) hintFont.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetDwmInt(Handle, Native.DWMWA_TRANSITIONS_FORCEDISABLED, 1);

            Point cursor = Cursor.Position;
            s = Native.DpiForPoint(cursor) / 96f;
            labelFont = new Font(Theme.UiFamily, 12f * s, GraphicsUnit.Pixel);
            hintFont = new Font(Theme.UiFamily, 13f * s, GraphicsUnit.Pixel);

            cursor.Offset(-Left, -Top);
            Rectangle mon = MonitorAt(cursor);
            Size ts = TextRenderer.MeasureText(HintText, hintFont, Size.Empty, Gfx.Center);
            int w = ts.Width + S(40), h = ts.Height + S(20);
            hint = new Rectangle(mon.X + (mon.Width - w) / 2, mon.Y + S(28), w, h);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            Native.ForceForeground(Handle);
            UpdateHover(Clamp(PointToClient(Cursor.Position)));
#if SELFTEST
            TestShownAt = SelfTest.Now;
            TestWasForeground = Native.GetForegroundWindow() == Handle;
            if (TestAutoFinish.HasValue || TestAutoCancel)
            {
                var t = new Timer { Interval = 300 };
                t.Tick += (o, a) =>
                {
                    t.Stop();
                    t.Dispose();
                    if (TestAutoCancel) Cancel();
                    else Finish(TestAutoFinish.Value);
                };
                t.Start();
            }
#endif
        }

#if SELFTEST
        internal static Rectangle? TestAutoFinish;
        internal static bool TestAutoCancel;
        internal static long TestShownAt = -1;
        internal static bool TestWasForeground;
#endif

        // ---------- painting ----------

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle clip = e.ClipRectangle;
            Rectangle lit = dragging ? selection : hover;

            IntPtr hdc = g.GetHdc();
            try
            {
                Native.BitBlt(hdc, clip.X, clip.Y, clip.Width, clip.Height, dimDC, clip.X, clip.Y, Native.SRCCOPY);
                Rectangle r = Rectangle.Intersect(lit, clip);
                if (Gfx.HasArea(r))
                    Native.BitBlt(hdc, r.X, r.Y, r.Width, r.Height, shotDC, r.X, r.Y, Native.SRCCOPY);
            }
            finally { g.ReleaseHdc(hdc); }

            if (Gfx.HasArea(lit))
                using (var b = new SolidBrush(accent))
                    Gfx.FillFrameInside(g, b, lit, Math.Max(2, S(2)));

            if (dragging && Gfx.HasArea(selection)) DrawLabel(g, selection);
            if (hintVisible && !dragging) DrawHint(g);
        }

        static string LabelText(Rectangle r) { return r.Width + " × " + r.Height; }

        Rectangle LabelRect(Rectangle sel)
        {
            Size ts = TextRenderer.MeasureText(LabelText(sel), labelFont, Size.Empty, Gfx.Center);
            int w = ts.Width + S(16), h = ts.Height + S(8), gap = S(8);
            Rectangle mon = MonitorAt(new Point(sel.X, Math.Max(sel.Y, sel.Bottom - 1)));
            int x = sel.X, y = sel.Bottom + gap;
            if (y + h > mon.Bottom)
            {
                y = sel.Y - gap - h;
                if (y < mon.Top) { y = sel.Y + gap; x = sel.X + gap; }
            }
            x = Math.Max(0, Math.Min(x, ClientSize.Width - w));
            return new Rectangle(x, y, w, h);
        }

        void DrawLabel(Graphics g, Rectangle sel)
        {
            Rectangle r = LabelRect(sel);
            Gfx.FillRound(g, r, S(4), Color.FromArgb(235, 28, 28, 28));
            TextRenderer.DrawText(g, LabelText(sel), labelFont, r, Color.White, Gfx.Center);
        }

        void DrawHint(Graphics g)
        {
            Gfx.FillRound(g, hint, hint.Height / 2f, Color.FromArgb(232, 32, 32, 32));
            Gfx.StrokeRound(g, hint, hint.Height / 2f, Color.FromArgb(50, 255, 255, 255));
            TextRenderer.DrawText(g, HintText, hintFont, hint, Color.White, Gfx.Center);
        }

        void InvalidateDecor(Rectangle r, bool withLabel)
        {
            if (!Gfx.HasArea(r)) return;
            Rectangle a = Rectangle.Inflate(r, S(2), S(2));
            if (withLabel) a = Rectangle.Union(a, Rectangle.Inflate(LabelRect(r), 2, 2));
            Invalidate(a);
        }

        // ---------- input ----------

        Point Clamp(Point p)
        {
            return new Point(Math.Max(0, Math.Min(p.X, ClientSize.Width)), Math.Max(0, Math.Min(p.Y, ClientSize.Height)));
        }

        Rectangle MonitorAt(Point p)
        {
            foreach (var m in monitors) if (m.Contains(p)) return m;
            return new Rectangle(Point.Empty, ClientSize);
        }

        Rectangle HitTest(Point p)
        {
            foreach (var w in windows) if (w.Contains(p)) return w;
            foreach (var m in monitors) if (m.Contains(p)) return m;
            return new Rectangle(Point.Empty, ClientSize);
        }

        void UpdateHover(Point p)
        {
            Rectangle r = HitTest(p);
            if (r == hover) return;
            InvalidateDecor(hover, false);
            hover = r;
            InvalidateDecor(hover, false);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right) { Cancel(); return; }
            if (e.Button != MouseButtons.Left) return;
            mouseDown = true;
            anchor = Clamp(e.Location);
            Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point p = Clamp(e.Location);
            if (!mouseDown) { UpdateHover(p); return; }

            if (!dragging)
            {
                int t = Math.Max(3, S(4));
                if (Math.Abs(p.X - anchor.X) < t && Math.Abs(p.Y - anchor.Y) < t) return;
                dragging = true;
                InvalidateDecor(hover, false);
                hover = Rectangle.Empty;
                if (hintVisible) { hintVisible = false; Invalidate(Rectangle.Inflate(hint, 2, 2)); }
            }

            Rectangle old = selection;
            selection = Rectangle.FromLTRB(Math.Min(anchor.X, p.X), Math.Min(anchor.Y, p.Y),
                                           Math.Max(anchor.X, p.X), Math.Max(anchor.Y, p.Y));
            if (selection == old) return;
            InvalidateDecor(old, true);
            InvalidateDecor(selection, true);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || !mouseDown) return;
            mouseDown = false;
            Capture = false;
            Point p = Clamp(e.Location);
            if (!dragging) { Finish(HitTest(p)); return; }

            if (selection.Width >= 2 && selection.Height >= 2) { Finish(selection); return; }

            // Too thin to be useful: go back to hovering.
            InvalidateDecor(selection, true);
            selection = Rectangle.Empty;
            dragging = false;
            UpdateHover(p);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { e.Handled = true; Cancel(); }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            Cancel();   // Alt+Tab etc. – don't leave a frozen screen behind
        }

        void Finish(Rectangle r)
        {
            if (done) return;
            done = true;
            Result = r;
            DialogResult = DialogResult.OK;
        }

        void Cancel()
        {
            if (done) return;
            done = true;
            DialogResult = DialogResult.Cancel;
        }

#if SELFTEST
        internal void TestSetState(Point cursor, Rectangle drag)
        {
            if (Gfx.HasArea(drag)) { dragging = true; selection = drag; hintVisible = false; }
            else hover = HitTest(cursor);
        }
#endif
    }
}
