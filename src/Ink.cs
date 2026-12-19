using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Cut
{
    internal enum DrawingTool { Pen, Arrow, Line, Rectangle, Curve, Text, Picker }

    // Keep strokes in capture coordinates. Undo and redo move a cursor through
    // the strokes without storing a screenshot for every edit.
    internal sealed class Ink : IDisposable
    {
        sealed class Stroke
        {
            public readonly GraphicsPath Path = new GraphicsPath();
            public PointF Start, Last;
            public DrawingTool Tool;
            public string Text;
            public Color Color;
            public float Width;

            public void Draw(Graphics g)
            {
                if (Tool == DrawingTool.Text)
                {
                    using (var brush = new SolidBrush(Color))
                    using (var font = new Font(Theme.UiSemibold, Width, GraphicsUnit.Pixel))
                    using (var format = new StringFormat(StringFormatFlags.NoWrap | StringFormatFlags.NoClip))
                    {
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        g.DrawString(Text, font, brush, Start, format);
                    }
                    return;
                }
                if (Path.PointCount == 0)
                {
                    using (var brush = new SolidBrush(Color))
                        g.FillEllipse(brush, Last.X - Width / 2, Last.Y - Width / 2, Width, Width);
                    return;
                }
                using (var pen = new Pen(Color, Width))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    if (Tool == DrawingTool.Arrow)
                    {
                        using (var head = new AdjustableArrowCap(3.6f, 4.5f, true))
                        {
                            pen.CustomEndCap = head;
                            g.DrawPath(pen, Path);
                        }
                        return;
                    }
                    g.DrawPath(pen, Path);
                }
            }
        }

        readonly List<Stroke> strokes = new List<Stroke>();
        int count;
        Stroke active;
        public bool Drawing { get { return active != null; } }
        public bool CanUndo { get { return count > 0; } }
        public bool CanRedo { get { return count < strokes.Count; } }

        public void Begin(PointF p, Color color, float width, DrawingTool tool, string text)
        {
            ForgetRedo();
            active = new Stroke { Start = p, Last = p, Color = color, Width = width, Tool = tool, Text = text };
            strokes.Add(active);
            count++;
        }

        public void Extend(PointF p, bool snap)
        {
            if (active == null || p == active.Last) return;
            if (active.Tool == DrawingTool.Pen)
            {
                active.Path.AddLine(active.Last, p);
                active.Last = p;
                return;
            }
            PointF a = active.Start;
            float dx = p.X - a.X, dy = p.Y - a.Y;
            if (snap)
            {
                if (active.Tool == DrawingTool.Rectangle)
                {
                    float side = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    dx = dx < 0 ? -side : side;
                    dy = dy < 0 ? -side : side;
                }
                else if (Math.Abs(dx) > 2.4142f * Math.Abs(dy)) dy = 0;
                else if (Math.Abs(dy) > 2.4142f * Math.Abs(dx)) dx = 0;
                else dy = Math.Sign(dy) * Math.Abs(dx);
                p = new PointF(a.X + dx, a.Y + dy);
            }
            active.Path.Reset();
            if (active.Tool == DrawingTool.Rectangle && dx != 0 && dy != 0)
                active.Path.AddRectangle(new RectangleF(Math.Min(a.X, p.X), Math.Min(a.Y, p.Y), Math.Abs(dx), Math.Abs(dy)));
            else if (a != p) active.Path.AddLine(a, p);
            active.Last = p;
        }

        // Bend the line through the cursor while keeping both endpoints fixed.
        public void Bend(PointF p)
        {
            if (active == null || active.Tool != DrawingTool.Curve) return;
            PointF a = active.Start, b = active.Last;
            var control = new PointF((8*p.X - a.X - b.X) / 6, (8*p.Y - a.Y - b.Y) / 6);
            active.Path.Reset();
            active.Path.AddBezier(a, control, control, b);
        }

        public void End() { active = null; }

        public void ForgetRedo()
        {
            for (int i = count; i < strokes.Count; i++) strokes[i].Path.Dispose();
            strokes.RemoveRange(count, strokes.Count - count);
        }

        public bool Step(bool redo)
        {
            if (redo ? !CanRedo : !CanUndo) return false;
            End();
            count += redo ? 1 : -1;
            return true;
        }

        public void Draw(Graphics g, Size source, Rectangle target)
        {
            if (count == 0) return;
            var state = g.Save();
            try
            {
                g.SetClip(target, CombineMode.Intersect);
                g.TranslateTransform(target.X, target.Y);
                g.ScaleTransform((float)target.Width / source.Width, (float)target.Height / source.Height);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                for (int i = 0; i < count; i++) strokes[i].Draw(g);
            }
            finally { g.Restore(state); }
        }

        // Only allocate a full-size composite when exporting an edited capture.
        public void Export(Bitmap original, Action<Bitmap> write)
        {
            if (count == 0) { write(original); return; }
            using (var result = (Bitmap)original.Clone())
            {
                using (var g = Graphics.FromImage(result))
                    Draw(g, original.Size, new Rectangle(Point.Empty, original.Size));
                write(result);
            }
        }

        public Color Sample(Bitmap original, int x, int y)
        {
            if (count == 0) return original.GetPixel(x, y);
            using (var pixel = new Bitmap(1, 1))
            {
                pixel.SetPixel(0, 0, original.GetPixel(x, y));
                using (var g = Graphics.FromImage(pixel))
                    Draw(g, original.Size, new Rectangle(-x, -y, original.Width, original.Height));
                return pixel.GetPixel(0, 0);
            }
        }

        public void Clear()
        {
            End();
            foreach (var stroke in strokes) stroke.Path.Dispose();
            strokes.Clear();
            count = 0;
        }

        public void Dispose() { Clear(); }
    }
}
