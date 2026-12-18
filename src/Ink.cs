using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Cut
{
    // Keep strokes in capture coordinates. Undo and redo move a cursor through
    // the strokes without storing a screenshot for every edit.
    internal sealed class Ink : IDisposable
    {
        sealed class Stroke
        {
            public readonly GraphicsPath Path = new GraphicsPath();
            public PointF Last;
            public Color Color;
            public float Width;

            public void Draw(Graphics g)
            {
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

        public void Begin(PointF p, Color color, float width)
        {
            ForgetRedo();
            active = new Stroke { Last = p, Color = color, Width = width };
            strokes.Add(active);
            count++;
        }

        public void Extend(PointF p)
        {
            if (active == null || p == active.Last) return;
            active.Path.AddLine(active.Last, p);
            active.Last = p;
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
