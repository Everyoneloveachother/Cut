using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Cut
{
    internal sealed partial class MainForm
    {
        bool selecting, regionDragging;
        Rectangle region, originalArea, beforeDrag;
        Point regionAnchor;
        Grip regionGrip;
        Bitmap floating;

        void SelectIcon(Graphics g, Rectangle r, Color color)
        {
            using (var edge = new Pen(color, Math.Max(1, s)) { DashStyle = DashStyle.Dash })
                g.DrawRectangle(edge, r.Left, r.Top + S(2), r.Width - 1, r.Height - S(4));
        }

        void StartRegion(bool all)
        {
            if (image == null || capturing) return;
            FinishWork();
            region = all ? new Rectangle(Point.Empty, image.Size) : Rectangle.Empty;
            originalArea = Rectangle.Empty;
            dragCandidate = false;
            selecting = true;
            DismissToast();
            SetHot(null);
            Cursor = Cursors.Cross;
            LayoutButtons();
            Invalidate();
        }

        string RegionHint()
        {
            if (floating != null) return "Drag to position   ·   Enter to place";
            if (Gfx.HasArea(region)) return "Drag to move   ·   Ctrl+C to copy";
            return "Drag to select an area";
        }

        void DisposeFloat()
        {
            if (floating != null) floating.Dispose();
            floating = null;
        }

        Color ClearColor { get { return Image.IsAlphaPixelFormat(image.PixelFormat) ? Color.Transparent : Color.White; } }

        void FinishRegion(bool apply)
        {
            if (!selecting) return;
            if (apply && floating != null && originalArea != region)
            {
                edits.Apply(b =>
                {
                    Bitmap result = (Bitmap)b.Clone();
                    try
                    {
                        using (Graphics g = Graphics.FromImage(result))
                        {
                            if (!originalArea.IsEmpty)
                            {
                                g.CompositingMode = CompositingMode.SourceCopy;
                                using (var fill = new SolidBrush(ClearColor)) g.FillRectangle(fill, originalArea);
                                g.CompositingMode = CompositingMode.SourceOver;
                            }
                            g.DrawImageUnscaled(floating, region.Location);
                        }
                        return result;
                    }
                    catch { result.Dispose(); throw; }
                });
                DropPreview();
                EditChanged();
            }
            DisposeFloat();
            selecting = regionDragging = false;
            Capture = false;
            region = originalArea = Rectangle.Empty;
            SetHot(null);
            Cursor = Cursors.Default;
            LayoutButtons();
            Invalidate();
        }

        Bitmap RegionPixels()
        {
            if (floating != null) return (Bitmap)floating.Clone();
            var part = image.Clone(region, image.PixelFormat);
            try
            {
                using (var g = Graphics.FromImage(part))
                    ink.Draw(g, image.Size, new Rectangle(-region.Left, -region.Top, image.Width, image.Height));
                return part;
            }
            catch { part.Dispose(); throw; }
        }

        bool CopyRegion()
        {
            if (!Gfx.HasArea(region)) return false;
            bool ok;
            using (var b = RegionPixels())
            {
#if SELFTEST
                if (testClipboard != null) { testClipboard(ImageIO.ClipboardData(b)); ok = true; }
                else
#endif
                ok = ImageIO.CopyToClipboard(b);
            }
            ShowToast(ok ? "Selection copied" : "Clipboard busy. Try again.", ok);
            return ok;
        }

        void CutRegion()
        {
            if (!CopyRegion()) return;
            if (floating != null && originalArea.IsEmpty) { FinishRegion(false); return; }
            Rectangle source = floating == null ? region : originalArea;
            FinishRegion(false);
            edits.Apply(b =>
            {
                var result = (Bitmap)b.Clone();
                using (var g = Graphics.FromImage(result))
                using (var fill = new SolidBrush(ClearColor))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.FillRectangle(fill, source);
                }
                return result;
            });
            DropPreview();
            EditChanged();
        }

        void PasteImage()
        {
            if (capturing) return;
            Bitmap pasted = null;
            try
            {
                pasted = ImageIO.ReadClipboard(Clipboard.GetDataObject());
                if (pasted == null) { ShowToast("No image on the clipboard", false); return; }
                PastePixels(pasted);
                pasted = null;
            }
            catch (Exception) { ShowToast("Couldn't paste that image", false); }
            finally { if (pasted != null) pasted.Dispose(); }
        }

        void PastePixels(Bitmap pasted)
        {
            if (image == null) { SetImage(pasted); return; }
            StartRegion(false);
            Rectangle view = Rectangle.Intersect(PreviewArea(), ImageRect());
            var center = CropPoint(new Point(view.Left + view.Width / 2, view.Top + view.Height / 2), ImageRect());
            floating = pasted;
            region = new Rectangle(FitRegion(new Point(center.X - pasted.Width / 2, center.Y - pasted.Height / 2), pasted.Size), pasted.Size);
            LayoutButtons();
            Invalidate();
        }

        Point FitRegion(Point p, Size size)
        {
            int dx = image.Width - size.Width, dy = image.Height - size.Height;
            return new Point(Limit(p.X, Math.Min(0, dx), Math.Max(0, dx)),
                             Limit(p.Y, Math.Min(0, dy), Math.Max(0, dy)));
        }

        bool RegionKey(Keys key)
        {
            if (key == Keys.Escape) { FinishRegion(false); return true; }
            if (regionDragging) return true;
            switch (key)
            {
                case Keys.Enter: FinishRegion(true); break;
                case Keys.Control | Keys.A: StartRegion(true); break;
                case Keys.Control | Keys.C: CopyRegion(); break;
                case Keys.Control | Keys.X: CutRegion(); break;
                case Keys.Control | Keys.Z:
                    bool pending = floating != null;
                    FinishRegion(false);
                    if (!pending) StepEdit(false);
                    break;
                case Keys.Control | Keys.Y:
                case Keys.Control | Keys.Shift | Keys.Z:
                    if (floating == null) { FinishRegion(false); StepEdit(true); }
                    break;
                case Keys.Control | Keys.S: FinishRegion(true); SaveImage(); break;
                case Keys.Up: case Keys.Down: case Keys.Left: case Keys.Right:
                    if (Gfx.HasArea(region))
                        SlideRegion(new Point(region.X + (key == Keys.Left ? -1 : key == Keys.Right ? 1 : 0),
                                              region.Y + (key == Keys.Up ? -1 : key == Keys.Down ? 1 : 0)));
                    break;
                default:
                    if (key >= Keys.A && key <= Keys.Z) FinishRegion(true);
                    return false;
            }
            return true;
        }

        Rectangle RegionView(Rectangle bounds, Rectangle area)
        {
            var a = Point.Round(ToView(area.Location, bounds));
            var b = Point.Round(ToView(new Point(area.Right, area.Bottom), bounds));
            return Rectangle.FromLTRB(a.X, a.Y, Math.Max(a.X + 1, b.X), Math.Max(a.Y + 1, b.Y));
        }

        Grip RegionGrip(Point p, Rectangle bounds)
        {
            if (!Gfx.HasArea(region)) return Grip.New;
            Rectangle box = RegionView(bounds, region);
            if (floating == null)
            {
                int d = Math.Min(S(5), Math.Min(box.Width, box.Height) / 4);
                Grip x = Math.Abs(p.X - box.Left) <= d ? Grip.Left : Math.Abs(p.X - box.Right) <= d ? Grip.Right : Grip.New;
                Grip y = Math.Abs(p.Y - box.Top) <= d ? Grip.Top : Math.Abs(p.Y - box.Bottom) <= d ? Grip.Bottom : Grip.New;
                if (d > 0 && x != Grip.New && y != Grip.New) return x | y;
            }
            return box.Contains(p) ? Grip.Move : Grip.New;
        }

        void BeginRegion(Point p)
        {
            var r = ImageRect();
            if (!Gfx.HasArea(r)) return;
            regionGrip = RegionGrip(p, r);
            if (regionGrip == Grip.New && floating != null) { FinishRegion(true); return; }
            if (regionGrip == Grip.New && !OnImage(p)) return;
            beforeDrag = region;
            regionAnchor = CropPoint(p, r);
            if (regionGrip != Grip.New && regionGrip != Grip.Move)
                regionAnchor = new Point((regionGrip & Grip.Left) != 0 ? region.Right : region.Left,
                                         (regionGrip & Grip.Top) != 0 ? region.Bottom : region.Top);
            regionDragging = Capture = true;
            MoveRegion(p);
        }

        void SlideRegion(Point next)
        {
            next = FitRegion(next, region.Size);
            if (region.Location == next) return;
            if (floating == null)
            {
                floating = RegionPixels();
                originalArea = region;
            }
            region.Location = next;
            Invalidate();
        }

        bool MoveRegion(Point p)
        {
            Rectangle r = ImageRect();
            if (!Gfx.HasArea(r)) return false;
            if (!regionDragging)
            {
                Grip h = RegionGrip(p, r);
                Cursor = !PreviewArea().Contains(p) ? Cursors.Default : PanModifier ? Cursors.Hand :
                    h == Grip.Move ? Cursors.SizeAll : h == Grip.New ? Cursors.Cross :
                    h == (Grip.Left | Grip.Top) || h == (Grip.Right | Grip.Bottom) ? Cursors.SizeNWSE : Cursors.SizeNESW;
                return false;
            }
            Point q = CropPoint(p, r);
            if (regionGrip == Grip.Move)
                SlideRegion(new Point(beforeDrag.X + q.X - regionAnchor.X, beforeDrag.Y + q.Y - regionAnchor.Y));
            else
            {
                region = Rectangle.FromLTRB(Math.Min(regionAnchor.X, q.X), Math.Min(regionAnchor.Y, q.Y),
                                            Math.Max(regionAnchor.X, q.X), Math.Max(regionAnchor.Y, q.Y));
                Invalidate();
            }
            return true;
        }

        void DrawRegion(Graphics g, Rectangle r)
        {
            if (!Gfx.HasArea(region)) return;
            var box = RegionView(r, region);
            var state = g.Save();
            if (floating != null)
            {
                g.SetClip(r, CombineMode.Intersect);
                if (!originalArea.IsEmpty)
                    using (var brush = new SolidBrush(ClearColor == Color.White ? Color.White : theme.Canvas))
                        g.FillRectangle(brush, RegionView(r, originalArea));
                g.InterpolationMode = zoom >= 1 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(floating, box, 0, 0, floating.Width, floating.Height, GraphicsUnit.Pixel);
            }
            g.Restore(state);
            using (var edge = new Pen(Color.White, Math.Max(1, s)))
            {
                g.DrawRectangle(edge, box);
                edge.Color = Color.FromArgb(35, 41, 49);
                edge.DashStyle = DashStyle.Dash;
                g.DrawRectangle(edge, box);
            }
            if (floating != null || Math.Min(box.Width, box.Height) < S(15)) return;
            int d = S(3);
            foreach (int x in new[] { box.Left, box.Right })
                foreach (int y in new[] { box.Top, box.Bottom })
                {
                    var handle = new Rectangle(x - d, y - d, d * 2, d * 2);
                    Gfx.FillRound(g, handle, S(1), Color.White);
                    Gfx.StrokeRound(g, handle, S(1), theme.Accent);
                }
        }
    }
}
