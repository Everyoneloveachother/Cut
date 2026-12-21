using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Cut
{
    internal sealed partial class MainForm
    {
        int selectedMark = -1, labelIndex = -1, movingNode = -1;
        Point markAnchor;
        bool markHeld;
        Ink.Stroke pendingMark;

        PointF ToView(PointF p, Rectangle r)
        {
            return new PointF(r.X + p.X * r.Width / image.Width, r.Y + p.Y * r.Height / image.Height);
        }

        RectangleF LabelBounds(Ink.Stroke label, Rectangle r)
        {
            var bounds = label.TextBounds;
            var p = ToView(bounds.Location, r);
            return new RectangleF(p.X, p.Y, bounds.Width * r.Width / image.Width, bounds.Height * r.Height / image.Height);
        }

        int HitLabel(Point p, Rectangle r)
        {
            for (int i = ink.Length - 1; i >= 0; i--)
            {
                var m = ink[i];
                if (m.Tool != DrawingTool.Text || string.IsNullOrEmpty(m.Text)) continue;
                var box = LabelBounds(m, r);
                box.Inflate(S(3), S(3));
                if (box.Contains(p)) return i;
            }
            return -1;
        }

        int HitNode(Point p, Rectangle r)
        {
            if (selectedMark < 0 || selectedMark >= ink.Length || ink[selectedMark].Nodes == null) return -1;
            var nodes = ink[selectedMark].Nodes;
            float best = S(10) * S(10);
            int index = -1;
            for (int i = 1; i <= 3; i++)
            {
                PointF a = ToView(nodes[i], r);
                float dx = a.X - p.X, dy = a.Y - p.Y;
                float distance = dx * dx + dy * dy;
                if (distance < best) { best = distance; index = i; }
            }
            return index;
        }

        int HitCurve(Point p, Rectangle r)
        {
            PointF q = InkPoint(p, r);
            for (int i = ink.Length - 1; i >= 0; i--)
            {
                var m = ink[i];
                if (m.Nodes == null || m.Path.PointCount == 0) continue;
                using (var pen = new Pen(Color.Black, m.Width + S(9) * image.Width / (float)r.Width))
                    if (m.Path.IsOutlineVisible(q, pen)) return i;
            }
            return -1;
        }

        void ClearSelection()
        {
            selectedMark = -1;
            if (markHeld) FinishMove(false, markAnchor);
            Invalidate();
        }

        bool GrabMark(Point p, Rectangle r)
        {
            int node = -1, index = -1;
            if (tool == DrawingTool.Text) index = HitLabel(p, r);
            else if (tool == DrawingTool.Curve)
            {
                node = HitNode(p, r);
                index = node >= 0 ? selectedMark : HitCurve(p, r);
            }
            selectedMark = index;
            if (index < 0) return false;
            if (node >= 0 || tool == DrawingTool.Text)
            {
                markAnchor = p;
                movingNode = node;
                markHeld = true;
                Capture = true;
            }
            Invalidate();
            return true;
        }

        void MoveMark(Point p)
        {
            if (!markHeld || selectedMark < 0) return;
            if (pendingMark == null && Math.Abs(p.X - markAnchor.X) + Math.Abs(p.Y - markAnchor.Y) < S(3)) return;
            var original = ink[selectedMark];
            if (pendingMark == null) pendingMark = original.Copy();
            Rectangle r = ImageRect();
            if (!Gfx.HasArea(r)) return;
            float dx = (p.X - markAnchor.X) * (float)image.Width / r.Width;
            float dy = (p.Y - markAnchor.Y) * (float)image.Height / r.Height;
            if (movingNode >= 0)
            {
                var n = original.Nodes[movingNode];
                pendingMark.MoveNode(movingNode, new PointF(
                    Math.Max(0, Math.Min(image.Width, n.X + dx)),
                    Math.Max(0, Math.Min(image.Height, n.Y + dy))));
            }
            else
            {
                pendingMark.PlaceLabel(new PointF(original.Start.X + dx, original.Start.Y + dy), image.Size);
            }
            Invalidate(PreviewArea());
        }

        void FinishMove(bool keep, Point p)
        {
            if (!markHeld) return;
            if (keep) MoveMark(p);
            markHeld = false;
            Capture = false;
            var moved = pendingMark;
            pendingMark = null;
            if (moved != null)
            {
                if (keep && selectedMark >= 0)
                {
                    edits.Replace(selectedMark, moved);
                    EditChanged();
                }
                else moved.Path.Dispose();
            }
            else if (keep && movingNode < 0 && selectedMark >= 0)
                EditLabel(selectedMark);
            movingNode = -1;
            Invalidate();
        }

        void EditLabel(int index)
        {
            var mark = ink[index];
            Rectangle r = ImageRect();
            StartLabel(Point.Round(ToView(mark.Start, r)), mark.Start, r.Width / (float)image.Width, index);
        }

        void DrawSelection(Graphics g, Rectangle r)
        {
            if (!annotating || selectedMark < 0 || selectedMark >= ink.Length || labelBox != null) return;
            var mark = pendingMark ?? ink[selectedMark];
            var state = g.Save();
            g.SetClip(Rectangle.Inflate(PreviewArea(), S(8), S(8)), CombineMode.Intersect);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (mark.Nodes != null)
            {
                int d = S(5);
                for (int i = 1; i <= 3; i++)
                {
                    var p = ToView(mark.Nodes[i], r);
                    var rect = new RectangleF(p.X - d, p.Y - d, 2 * d, 2 * d);
                    using (var fill = new SolidBrush(i == movingNode ? theme.Accent : Color.White))
                    using (var edge = new Pen(theme.Accent, Math.Max(1, 1.6f * s)))
                    {
                        g.FillEllipse(fill, rect);
                        g.DrawEllipse(edge, rect);
                    }
                }
            }
            else if (mark.Tool == DrawingTool.Text && !string.IsNullOrEmpty(mark.Text))
            {
                var bounds = LabelBounds(mark, r);
                bounds.Inflate(S(3), S(2));
                using (var border = new Pen(theme.Accent, s) { DashStyle = DashStyle.Dash })
                    g.DrawRectangle(border, bounds.X, bounds.Y, bounds.Width, bounds.Height);
            }
            g.Restore(state);
        }
    }
}
