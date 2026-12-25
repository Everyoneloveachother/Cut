using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Cut
{
    // Between bitmap operations, only store lightweight pen strokes. A transform
    // bakes those marks into its result but keeps the editable previous frame.
    internal sealed class Edits : IDisposable
    {
        sealed class Frame : IDisposable
        {
            public Ink Ink = new Ink();
            public readonly Bitmap Image;
            public Frame(Bitmap image) { Image = image; }
            public void Dispose()
            {
                Ink.Dispose();
                if (Image != null) Image.Dispose();
            }
        }

        readonly LinkedList<Frame> past = new LinkedList<Frame>();
        readonly Stack<Frame> future = new Stack<Frame>();
        Frame current = new Frame(null);
        public Bitmap Image { get { return current.Image; } }
        public Ink Ink { get { return current.Ink; } }
        public bool CanUndo { get { return Ink.CanUndo || past.Count > 0; } }
        public bool CanRedo { get { return Ink.CanRedo || future.Count > 0; } }

        public long BitmapBytes
        {
            get
            {
                long bytes = Image == null ? 0 : 4L * Image.Width * Image.Height;
                foreach (var f in past) bytes += 4L * f.Image.Width * f.Image.Height;
                foreach (var f in future) bytes += 4L * f.Image.Width * f.Image.Height;
                return bytes;
            }
        }

        // Checkpoint frame references and copy only the ink histories we touch.
        // This keeps Cancel reversible even after Undo crosses a bitmap edit.
        Frame savedCurrent;
        Frame[] savedPast, savedFuture;
        readonly Dictionary<Frame, Ink> savedInk = new Dictionary<Frame, Ink>();
        readonly List<Frame> discarded = new List<Frame>();

        public void BeginSession()
        {
            if (savedCurrent != null) return;
            savedCurrent = current;
            savedPast = new Frame[past.Count];
            past.CopyTo(savedPast, 0);
            savedFuture = future.ToArray();
        }

        void TouchInk()
        {
            if (savedCurrent == null || savedInk.ContainsKey(current)) return;
            var working = current.Ink.Copy();
            savedInk.Add(current, current.Ink);
            current.Ink = working;
        }

        public void EndSession(bool cancel)
        {
            if (savedCurrent == null) return;
            foreach (var pair in savedInk)
            {
                if (cancel)
                {
                    pair.Key.Ink.Dispose();
                    pair.Key.Ink = pair.Value;
                }
                else pair.Value.Dispose();
            }
            if (cancel)
            {
                current = savedCurrent;
                past.Clear();
                foreach (var f in savedPast) past.AddLast(f);
                future.Clear();
                for (int i = savedFuture.Length - 1; i >= 0; i--) future.Push(savedFuture[i]);
            }
            else foreach (var f in discarded) f.Dispose();
            savedCurrent = null;
            savedPast = savedFuture = null;
            discarded.Clear();
            savedInk.Clear();
        }

        public void Replace(int index, Ink.Stroke stroke)
        {
            TouchInk();
            ClearFuture();
            Ink.Replace(index, stroke);
        }

        public void Reset(Bitmap image)
        {
            ClearHistory();
            current = new Frame(image);
        }

        public void EndStroke()
        {
            var stroke = Ink.FinishStroke();
            if (stroke != null) Replace(Ink.Length, stroke);
        }

        public void Apply(Func<Bitmap, Bitmap> transform)
        {
            EndSession(false);
            Bitmap result = null;
            Ink.Export(Image, b => result = transform(b));
            ClearFuture();
            Ink.ForgetRedo();
            past.AddLast(current);
            current = new Frame(result);

            // Keep one undo even for very large multi-monitor captures.
            long bytes = 0;
            foreach (var f in past) bytes += 4L * f.Image.Width * f.Image.Height;
            while (past.Count > 1 && (past.Count > 12 || bytes > 96L * 1024 * 1024))
            {
                Frame oldest = past.First.Value;
                bytes -= 4L * oldest.Image.Width * oldest.Image.Height;
                past.RemoveFirst();
                oldest.Dispose();
            }
        }

        public bool Step(bool redo)
        {
            if (redo ? Ink.CanRedo : Ink.CanUndo)
            {
                TouchInk();
                return Ink.Step(redo);
            }
            if (redo)
            {
                if (future.Count == 0) return false;
                past.AddLast(current);
                current = future.Pop();
            }
            else
            {
                if (past.Count == 0) return false;
                future.Push(current);
                current = past.Last.Value;
                past.RemoveLast();
            }
            return true;
        }

        void ClearFuture()
        {
            while (future.Count > 0)
            {
                Frame removed = future.Pop();
                if (savedCurrent == null) removed.Dispose();
                else discarded.Add(removed);
            }
        }

        void ClearHistory()
        {
            EndSession(false);
            ClearFuture();
            foreach (var f in past) f.Dispose();
            past.Clear();
            current.Dispose();
        }

        public void Dispose() { ClearHistory(); }
    }

    internal sealed class ResizePlan
    {
        readonly PointF[] corners;
        public readonly Size Output;
        public readonly bool Valid, Unchanged;
        readonly int quarterTurns = -1;

        public ResizePlan(Size source, int widthPercent, int heightPercent, int horizontal, int vertical, double angle = 0)
        {
            int w = Math.Max(1, (int)Math.Round(source.Width * (widthPercent / 100.0)));
            int h = Math.Max(1, (int)Math.Round(source.Height * (heightPercent / 100.0)));
            double dx = h * Math.Tan(horizontal * Math.PI / 180);
            double dy = w * Math.Tan(vertical * Math.PI / 180);
            double cos = Math.Cos(angle * Math.PI / 180), sin = Math.Sin(angle * Math.PI / 180);
            double ux = w * cos - dy * sin, uy = w * sin + dy * cos;
            double vx = dx * cos - h * sin, vy = dx * sin + h * cos;
            double x = Math.Max(0, -ux) + Math.Max(0, -vx);
            double y = Math.Max(0, -uy) + Math.Max(0, -vy);
            corners = new[] { new PointF((float)x, (float)y), new PointF((float)(x+ux), (float)(y+uy)),
                              new PointF((float)(x+vx), (float)(y+vy)) };
            Output = new Size((int)Math.Ceiling(Math.Abs(ux) + Math.Abs(vx) - 1e-7),
                              (int)Math.Ceiling(Math.Abs(uy) + Math.Abs(vy) - 1e-7));
            Valid = Math.Abs(horizontal + vertical) < 90 && Output.Width <= 32767 &&
                    Output.Height <= 32767 && (long)Output.Width * Output.Height <= 32000000;
            if (w == source.Width && h == source.Height && horizontal == 0 && vertical == 0 && angle % 90 == 0)
                quarterTurns = ((int)(angle / 90) + 4) % 4;
            Unchanged = quarterTurns == 0;
        }

        public void Preview(Graphics g, Bitmap sample, RectangleF area)
        {
            var points = new PointF[3];
            for (int i = 0; i < points.Length; i++)
                points[i] = new PointF(area.Left + corners[i].X * area.Width / Output.Width,
                                       area.Top + corners[i].Y * area.Height / Output.Height);
            g.FillRectangle(Brushes.White, area);
            if (Math.Abs(points[1].X - points[0].X) + Math.Abs(points[1].Y - points[0].Y) < 0.01f) return;
            var state = g.Save();
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.DrawImage(sample, points, new RectangleF(0, 0, sample.Width, sample.Height), GraphicsUnit.Pixel);
            g.Restore(state);
        }

        public Bitmap Render(Bitmap source)
        {
            if (!Valid) throw new ArgumentException("Choose a smaller size or skew.");
            if (quarterTurns >= 0)
            {
                var exact = (Bitmap)source.Clone();
                try { exact.RotateFlip((RotateFlipType)quarterTurns); return exact; }
                catch { exact.Dispose(); throw; }
            }
            bool alpha = Image.IsAlphaPixelFormat(source.PixelFormat);
            var result = new Bitmap(Output.Width, Output.Height, alpha ? PixelFormat.Format32bppArgb : PixelFormat.Format24bppRgb);
            try
            {
                using (var g = Graphics.FromImage(result))
                using (var attrs = new ImageAttributes())
                {
                    g.Clear(alpha ? Color.Transparent : Color.White);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    attrs.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(source, corners, new RectangleF(0, 0, source.Width, source.Height),
                                GraphicsUnit.Pixel, attrs);
                }
                return result;
            }
            catch { result.Dispose(); throw; }
        }
    }
}
