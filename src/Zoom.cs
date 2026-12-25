using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Cut
{
    internal sealed partial class MainForm
    {
        // Zero means fit. At high zoom render just the visible source pixels.
        double zoom;
        int panX, panY;
        Point panStart;
        bool panning, shiftDown;
        bool PanModifier { get { return zoom > 0 && (shiftDown || (ModifierKeys & Keys.Shift) != 0); } }

        void DrawZoomButton(Graphics g, ToolButton b)
        {
            Rectangle r = b.Bounds;
            if (b.Cmd == Cmd.Fit)
            {
                double scale = Math.Max(zoom, FitScale(PreviewArea()));
                PaintText(g, Math.Max(1, Math.Round(scale * 100)) + "%", smallFont, r, theme.SubText);
                return;
            }
            int x = r.X + r.Width / 2, y = r.Y + r.Height / 2, d = S(5);
            using (var pen = new Pen(theme.SubText, Math.Max(1, S(1))))
            {
                g.DrawLine(pen, x - d, y, x + d, y);
                if (b.Cmd == Cmd.Plus) g.DrawLine(pen, x, y - d, x, y + d);
            }
        }

        void ResetZoom()
        {
            zoom = 0;
            panX = panY = 0;
            panning = shiftDown = false;
            Invalidate();
        }

        double FitScale(Rectangle area)
        {
            return Math.Min(1, Math.Min((double)area.Width / image.Width, (double)area.Height / image.Height));
        }

        Rectangle ViewBounds()
        {
            Rectangle a = PreviewArea();
            if (image == null || a.Width < 8 || a.Height < 8) return Rectangle.Empty;
            double k = Math.Max(zoom, FitScale(a));
            int w = Math.Max(1, (int)Math.Round(image.Width * k));
            int h = Math.Max(1, (int)Math.Round(image.Height * k));
            int dx = Math.Max(0, w - a.Width), dy = Math.Max(0, h - a.Height);
            panX = Limit(panX, -(dx + 1) / 2, dx / 2);
            panY = Limit(panY, -(dy + 1) / 2, dy / 2);
            return new Rectangle(a.X + (a.Width - w) / 2 + panX, a.Y + (a.Height - h) / 2 + panY, w, h);
        }

        bool OnImage(Point p) { return PreviewArea().Contains(p) && ImageRect().Contains(p); }

        void ZoomAt(Point anchor, int direction)
        {
            if (image == null || ink.Drawing || markHeld || labelBox != null || cropDragging || regionDragging || panning) return;
            Rectangle area = PreviewArea(), old = ImageRect();
            if (!Gfx.HasArea(old)) return;
            if (!OnImage(anchor)) anchor = new Point(area.X + area.Width / 2, area.Y + area.Height / 2);
            double rx = (anchor.X - old.X) / (double)old.Width;
            double ry = (anchor.Y - old.Y) / (double)old.Height;
            double fit = FitScale(area), current = Math.Max(fit, zoom);
            double next = direction > 0 ? Math.Min(32, current * 1.4) : current / 1.4;
            if ((current < 1 && next > 1) || (current > 1 && next < 1)) next = 1;
            if (direction == 0 || next <= fit + 0.00001) { ResetZoom(); return; }
            zoom = next;
            panX = panY = 0;
            Rectangle r = ImageRect();
            panX = anchor.X - r.X - (int)Math.Round(r.Width * rx);
            panY = anchor.Y - r.Y - (int)Math.Round(r.Height * ry);
            DropPreview();
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (e.Delta == 0 || capturing) return;
            if (InStrip(e.Location)) { ScrollTabs(-Math.Sign(e.Delta)); return; }
            if (e.Y >= ToolbarHeight + TabsHeight) ZoomAt(e.Location, Math.Sign(e.Delta));
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (labelBox == null && zoom > 0 && e.KeyCode == Keys.ShiftKey && !ink.Drawing && !markHeld && !regionDragging)
            {
                shiftDown = true;
                Cursor = Cursors.Hand;
            }
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (e.KeyCode == Keys.ShiftKey) { shiftDown = false; if (!panning) Cursor = Cursors.Default; }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            shiftDown = false;
            base.OnDeactivate(e);
        }

        void DrawMagnified(Graphics g, Rectangle r)
        {
            var visible = Rectangle.Intersect(r, PreviewArea());
            float sx = (float)image.Width / r.Width, sy = (float)image.Height / r.Height;
            var src = new RectangleF((visible.X - r.X) * sx, (visible.Y - r.Y) * sy,
                                     visible.Width * sx, visible.Height * sy);
            g.InterpolationMode = sx <= 1 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear;
            g.DrawImage(image, visible, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel);
        }
    }
}
