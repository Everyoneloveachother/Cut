using System;
using System.Drawing;
using System.Windows.Forms;

namespace Cut
{
    internal sealed partial class MainForm
    {
        void Transform(Func<Bitmap, Bitmap> operation)
        {
            try { edits.Apply(operation); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Couldn't edit the image.\n\n" + ex.Message, "Cut",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DropPreview();
            ResetZoom();
            EditChanged();
            if (settings.AutoCopy) CopyImage();
        }

        void Rotate(RotateFlipType operation)
        {
            Transform(b =>
            {
                Bitmap result = (Bitmap)b.Clone();
                try { result.RotateFlip(operation); return result; }
                catch { result.Dispose(); throw; }
            });
        }

        void ResizePicture()
        {
            double k = Math.Min(1, Math.Min(1300.0 / image.Width, 950.0 / image.Height));
            var size = new Size(Math.Max(1, (int)Math.Round(image.Width * k)), Math.Max(1, (int)Math.Round(image.Height * k)));
            using (var sample = new Bitmap(size.Width, size.Height))
            {
                using (var g = Graphics.FromImage(sample))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(image, new Rectangle(Point.Empty, size), new Rectangle(Point.Empty, image.Size), GraphicsUnit.Pixel);
                    ink.Draw(g, image.Size, new Rectangle(Point.Empty, size));
                }
                using (var dialog = new ResizeDialog(image.Size, sample, theme, s, uiFont))
                    if (dialog.ShowDialog(this) == DialogResult.OK) Transform(dialog.Plan.Render);
            }
        }

        // Selection edges stay in full-resolution image coordinates, including during resize.
        bool cropping, cropDragging;
        Rectangle crop, cropStart;
        Point cropAnchor;
        [Flags] enum Grip { New = 0, Left = 1, Top = 2, Right = 4, Bottom = 8, Move = 16 }
        Grip grip;

        void StartCrop()
        {
            if (capturing || image == null || annotating || cropping) return;
            dragCandidate = false;
            ResetZoom();
            DismissToast();
            SetHot(null);
            crop = Rectangle.Empty;
            cropping = true;
            LayoutButtons();
            Invalidate();
        }

        void FinishCrop(bool apply)
        {
            if (apply && !Gfx.HasArea(crop)) return;
            cropDragging = cropping = false;
            Capture = false;
            SetHot(null);
            Cursor = Cursors.Default;
            LayoutButtons();
            Invalidate();
            if (apply && crop.Size != image.Size) Transform(b => b.Clone(crop, b.PixelFormat));
        }

        static int Limit(int n, int min, int max) { return Math.Max(min, Math.Min(n, max)); }

        Point CropPoint(Point p, Rectangle r)
        {
            int x = (int)Math.Round((p.X - r.X) * (double)image.Width / r.Width);
            int y = (int)Math.Round((p.Y - r.Y) * (double)image.Height / r.Height);
            return new Point(Limit(x, 0, image.Width), Limit(y, 0, image.Height));
        }

        Rectangle CropPreview(Rectangle r)
        {
            double sx = (double)r.Width / image.Width, sy = (double)r.Height / image.Height;
            return Rectangle.FromLTRB(r.X + (int)Math.Round(crop.Left * sx), r.Y + (int)Math.Round(crop.Top * sy),
                                      r.X + (int)Math.Round(crop.Right * sx), r.Y + (int)Math.Round(crop.Bottom * sy));
        }

        Grip HitGrip(Point p, Rectangle r)
        {
            if (!Gfx.HasArea(crop)) return Grip.New;
            Rectangle box = CropPreview(r);
            int d = S(6);
            if (!Rectangle.Inflate(box, d + 1, d + 1).Contains(p)) return Grip.New;
            Grip h = Math.Abs(p.X - box.Left) <= d ? Grip.Left :
                     Math.Abs(p.X - box.Right) <= d ? Grip.Right : Grip.New;
            Grip v = Math.Abs(p.Y - box.Top) <= d ? Grip.Top :
                     Math.Abs(p.Y - box.Bottom) <= d ? Grip.Bottom : Grip.New;
            return (h | v) == Grip.New ? Grip.Move : h | v;
        }

        void BeginCropDrag(Point p)
        {
            Rectangle r = ImageRect();
            if (!Gfx.HasArea(r)) return;
            grip = HitGrip(p, r);
            if (grip == Grip.New && !r.Contains(p)) return;
            cropStart = crop;
            cropAnchor = CropPoint(p, r);
            cropDragging = Capture = true;
            MoveCrop(p);
        }

        bool MoveCrop(Point p)
        {
            Rectangle r = ImageRect();
            if (!Gfx.HasArea(r)) return false;
            if (!cropDragging)
            {
                switch (HitGrip(p, r))
                {
                    case Grip.Left: case Grip.Right: Cursor = Cursors.SizeWE; break;
                    case Grip.Top: case Grip.Bottom: Cursor = Cursors.SizeNS; break;
                    case Grip.Left | Grip.Top: case Grip.Right | Grip.Bottom: Cursor = Cursors.SizeNWSE; break;
                    case Grip.Right | Grip.Top: case Grip.Left | Grip.Bottom: Cursor = Cursors.SizeNESW; break;
                    case Grip.Move: Cursor = Cursors.SizeAll; break;
                    default: Cursor = r.Contains(p) ? Cursors.Cross : Cursors.Default; break;
                }
                return false;
            }
            Point q = CropPoint(p, r);
            bool hadCrop = Gfx.HasArea(crop);
            if (grip == Grip.New)
                crop = Rectangle.FromLTRB(Math.Min(cropAnchor.X, q.X), Math.Min(cropAnchor.Y, q.Y),
                                          Math.Max(cropAnchor.X, q.X), Math.Max(cropAnchor.Y, q.Y));
            else if (grip == Grip.Move)
                crop.Location = new Point(Limit(cropStart.X + q.X - cropAnchor.X, 0, image.Width - crop.Width),
                                          Limit(cropStart.Y + q.Y - cropAnchor.Y, 0, image.Height - crop.Height));
            else
            {
                int l = cropStart.Left, t = cropStart.Top, right = cropStart.Right, bottom = cropStart.Bottom;
                if ((grip & Grip.Left) != 0) l = Math.Min(q.X, right - 1);
                if ((grip & Grip.Top) != 0) t = Math.Min(q.Y, bottom - 1);
                if ((grip & Grip.Right) != 0) right = Math.Max(q.X, l + 1);
                if ((grip & Grip.Bottom) != 0) bottom = Math.Max(q.Y, t + 1);
                crop = Rectangle.FromLTRB(l, t, right, bottom);
            }
            if (hadCrop != Gfx.HasArea(crop)) LayoutButtons();
            Invalidate();
            return true;
        }

        void DrawCrop(Graphics g, Rectangle r)
        {
            if (!Gfx.HasArea(crop)) return;
            Rectangle box = CropPreview(r);
            using (var mask = new Region(r))
            using (var shade = new SolidBrush(Color.FromArgb(150, Color.Black)))
            {
                mask.Exclude(box);
                g.FillRegion(shade, mask);
            }
            using (var edge = new Pen(Color.White, Math.Max(1f, s)))
                g.DrawRectangle(edge, box);
            int d = S(4);
            foreach (int x in new[] { box.Left, box.Right })
                foreach (int y in new[] { box.Top, box.Bottom })
                {
                    var dot = new Rectangle(x - d, y - d, 2 * d, 2 * d);
                    Gfx.FillRound(g, dot, d, Color.White);
                    Gfx.StrokeRound(g, dot, d, theme.Accent);
                }
        }
    }
}
