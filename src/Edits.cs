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
            public readonly Ink Ink = new Ink();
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

        public void Reset(Bitmap image)
        {
            ClearHistory();
            current = new Frame(image);
        }

        public void BeginStroke(PointF point, Color color, float width, DrawingTool tool, string text = null)
        {
            ClearFuture();
            Ink.Begin(point, color, width, tool, text);
        }

        public void Apply(Func<Bitmap, Bitmap> transform)
        {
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
            if (Ink.Step(redo)) return true;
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
            while (future.Count > 0) future.Pop().Dispose();
        }

        void ClearHistory()
        {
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
        public readonly bool Valid;

        public ResizePlan(Size source, int widthPercent, int heightPercent, int horizontal, int vertical)
        {
            int w = Math.Max(1, (int)Math.Round(source.Width * (widthPercent / 100.0)));
            int h = Math.Max(1, (int)Math.Round(source.Height * (heightPercent / 100.0)));
            float dx = (float)(h * Math.Tan(horizontal * Math.PI / 180));
            float dy = (float)(w * Math.Tan(vertical * Math.PI / 180));
            float x = Math.Max(0, -dx), y = Math.Max(0, -dy);
            corners = new[] { new PointF(x, y), new PointF(x + w, y + dy), new PointF(x + dx, y + h) };
            Output = new Size(w + (int)Math.Ceiling(Math.Abs(dx)), h + (int)Math.Ceiling(Math.Abs(dy)));
            Valid = Math.Abs(horizontal + vertical) < 90 && Output.Width <= 32767 &&
                    Output.Height <= 32767 && (long)Output.Width * Output.Height <= 32000000;
        }

        public Bitmap Render(Bitmap source)
        {
            if (!Valid) throw new ArgumentException("Choose a smaller size or skew.");
            var result = new Bitmap(Output.Width, Output.Height, PixelFormat.Format24bppRgb);
            try
            {
                using (var g = Graphics.FromImage(result))
                using (var attrs = new ImageAttributes())
                {
                    g.Clear(Color.White);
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
