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
        internal sealed class Stroke
        {
            public GraphicsPath Path = new GraphicsPath();
            public PointF[] Nodes;
            SizeF measured;

            public Stroke Copy()
            {
                var copy = (Stroke)MemberwiseClone();
                copy.Path = (GraphicsPath)Path.Clone();
                if (Nodes != null) copy.Nodes = (PointF[])Nodes.Clone();
                return copy;
            }

            public void SetText(string value, Size image)
            {
                Text = value;
                measured = SizeF.Empty;
                if (string.IsNullOrEmpty(value)) return;
                // Shift labels inward first. Only shrink a label wider or taller than the capture.
                var box = TextBounds;
                float fit = Math.Min(image.Width / box.Width, image.Height / box.Height);
                if (fit < 1f)
                {
                    Width *= fit * 0.98f;
                    measured = SizeF.Empty;
                }
                PlaceLabel(Start, image);
            }

            public void PlaceLabel(PointF origin, Size image)
            {
                var bounds = TextBounds;
                Start = new PointF(Math.Max(0, Math.Min(image.Width - bounds.Width, origin.X)),
                                   Math.Max(0, Math.Min(image.Height - bounds.Height, origin.Y)));
            }

            public RectangleF TextBounds
            {
                get
                {
                    if (measured.IsEmpty && !string.IsNullOrEmpty(Text))
                    {
                        using (var pixel = new Bitmap(1, 1))
                        using (var g = Graphics.FromImage(pixel))
                        using (var font = new Font(Theme.UiSemibold, Width, GraphicsUnit.Pixel))
                        using (var format = new StringFormat(StringFormatFlags.NoWrap | StringFormatFlags.NoClip))
                            measured = g.MeasureString(Text, font, PointF.Empty, format);
                    }
                    return new RectangleF(Start, measured);
                }
            }

            public void MakeCurve()
            {
                Nodes = new PointF[5];
                for (int i = 0; i < 5; i++)
                    Nodes[i] = new PointF(Start.X + (Last.X - Start.X) * i / 4f,
                                          Start.Y + (Last.Y - Start.Y) * i / 4f);
            }

            public void MoveNode(int i, PointF p)
            {
                Nodes[i] = p;
                Path.Reset();
                Path.AddCurve(Nodes, 0.45f);
            }
            public PointF Start, Last;
            public DrawingTool Tool;
            public string Text;
            public Color Color;
            public float Width;

            public void Draw(Graphics g)
            {
                if (Tool == DrawingTool.Text)
                {
                    if (string.IsNullOrEmpty(Text)) return;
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

        // A replacement keeps the same z-order. Each edit owns exactly one new
        // path, however many undo/redo operations are performed.
        sealed class Change
        {
            public int Index;
            public Stroke Before, After;
        }
        readonly List<Change> history = new List<Change>();
        readonly List<Stroke> strokes = new List<Stroke>();
        int count;
        Stroke active;
        public bool Drawing { get { return active != null; } }
        public bool CanUndo { get { return count > 0; } }
        public bool CanRedo { get { return count < history.Count; } }
        public int Length { get { return strokes.Count; } }
        public Stroke this[int i] { get { return strokes[i]; } }

        public void Replace(int index, Stroke next)
        {
            ForgetRedo();
            Stroke old = index < strokes.Count ? strokes[index] : null;
            history.Add(new Change { Index = index, Before = old, After = next });
            if (old == null) strokes.Add(next);
            else strokes[index] = next;
            count++;
        }

        public Ink Copy()
        {
            var copy = new Ink();
            foreach (var change in history) copy.Replace(change.Index, change.After.Copy());
            while (copy.count > count) copy.Step(false);
            return copy;
        }

        // Keep a drag out of both histories until mouse-up. Esc preserves redo, too.
        public void Begin(PointF p, Color color, float width, DrawingTool tool)
        {
            CancelStroke();
            active = new Stroke { Start = p, Last = p, Color = color, Width = width, Tool = tool };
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

        public Stroke FinishStroke()
        {
            var stroke = active;
            active = null;
            if (stroke != null && stroke.Tool == DrawingTool.Curve) stroke.MakeCurve();
            return stroke;
        }

        public void CancelStroke()
        {
            if (active != null) active.Path.Dispose();
            active = null;
        }

        public void ForgetRedo()
        {
            for (int i = count; i < history.Count; i++) history[i].After.Path.Dispose();
            history.RemoveRange(count, history.Count - count);
        }

        public bool Step(bool redo)
        {
            if (redo ? !CanRedo : !CanUndo) return false;
            CancelStroke();
            var change = history[redo ? count++ : --count];
            if (change.Before != null) strokes[change.Index] = redo ? change.After : change.Before;
            else if (redo) strokes.Add(change.After);
            else strokes.RemoveAt(change.Index);
            return true;
        }

        public void Draw(Graphics g, Size source, Rectangle target, int replace = -1, Stroke temporary = null)
        {
            if (strokes.Count == 0 && active == null) return;
            var state = g.Save();
            try
            {
                g.SetClip(target, CombineMode.Intersect);
                g.TranslateTransform(target.X, target.Y);
                g.ScaleTransform((float)target.Width / source.Width, (float)target.Height / source.Height);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                for (int i = 0; i < strokes.Count; i++)
                {
                    var stroke = i == replace ? temporary : strokes[i];
                    if (stroke != null) stroke.Draw(g);
                }
                if (active != null) active.Draw(g);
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
            CancelStroke();
            foreach (var change in history) change.After.Path.Dispose();
            history.Clear();
            strokes.Clear();
            count = 0;
        }

        public void Dispose() { Clear(); }
    }
}
