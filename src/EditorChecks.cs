#if SELFTEST
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace Cut
{
    internal sealed partial class MainForm
    {
        bool testQuick, testCopied;

        bool CheckQuickImage(Bitmap b)
        {
            var data = ImageIO.ClipboardData(b);
            using (var png = (Stream)data.GetData("PNG"))
            using (var saved = new Bitmap(png))
                testCopied = data.GetDataPresent(DataFormats.Bitmap) && saved.Size == new Size(137, 91);
            return testCopied;
        }

        internal static void CheckQuickLaunch()
        {
            bool visible = false, timedOut = false;
            using (var form = new MainForm(new Settings { QuickLaunch = true, ReadOnly = true }))
            using (var timeout = new Timer { Interval = 4000 })
            {
                form.testQuick = true;
                form.VisibleChanged += (o, e) => { if (form.Visible) visible = true; };
                timeout.Tick += (o, e) => { timedOut = true; form.Close(); };
                timeout.Start();
                Application.Run(form);
                Check(!visible && form.testCopied && !timedOut, "Quick launch should copy and exit without editor");
            }
        }

        void TestShape(DrawingTool choice, Point a, Point b)
        {
            SelectTool(choice);
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, a.X, a.Y, 0));
            OnMouseMove(new MouseEventArgs(MouseButtons.Left, 0, b.X, b.Y, 0));
            OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, b.X, b.Y, 0));
        }

        internal void CheckEditor(string path)
        {
            IntPtr handle = Handle;
            SaveTestView(path + ".empty.png");
            var bitmap = new Bitmap(1200, 760, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(bitmap)) g.Clear(Color.White);
            SetImage(bitmap);
            sampled = Color.FromArgb(21, 97, 162);
            var palette = (ToolStripControlHost)colorMenu.Items[0];
            var colors = (Palette)palette.Control;
            palette.Size = colors.Prepare();
            Check(colors.Width > S(205) && colors.Height > S(30), "Palette layout");
            using (var panel = new Bitmap(colors.Width, colors.Height))
            {
                colors.DrawToBitmap(panel, new Rectangle(Point.Empty, panel.Size));
                panel.Save(path + ".palette.png", ImageFormat.Png);
            }
            var launches = ((ToolStripMenuItem)moreMenu.Items[2]).DropDownItems;
            launches[2].PerformClick();
            Check(settings.QuickLaunch && !settings.CaptureOnLaunch, "Select quick launch");
            launches[1].PerformClick();
            Check(!settings.QuickLaunch && settings.CaptureOnLaunch, "Select capture on launch");
            launches[0].PerformClick();
            Check(!settings.QuickLaunch && !settings.CaptureOnLaunch, "Select editor on launch");
            foreach (int dpi in new[] { 96, 120, 144, 192 })
            {
                ApplyScale(dpi);
                SelectTool(DrawingTool.Rectangle);
                foreach (int w in new[] { 524, 560, 575, 602, 640, 665, 688, 710, 746, 806, 820, 920 })
                {
                    ClientSize = new Size(S(w), S(460));
                    CheckLayout();
                }
            }
            ApplyScale((int)Native.GetDpiForWindow(handle));
            Size = new Size(S(840), S(580));
            var r = ImageRect();
            Func<int,int,Point> at = (x,y) => new Point(r.X + r.Width * x / 100, r.Y + r.Height * y / 100);
            TestShape(DrawingTool.Line, at(10, 15), at(38, 15));
            PointF middle = InkPoint(at(20, 15), r);
            int x1 = (int)middle.X, y1 = (int)middle.Y;
            Check(Hex(ink.Sample(image, x1, y1)) == Hex(PenColors[0]), "Sample line");
            StepEdit(false);
            Check(Hex(ink.Sample(image, x1, y1)) == "#FFFFFF", "Undo line");
            StepEdit(true);
            penColor = 3;
            TestShape(DrawingTool.Arrow, at(12, 40), at(37, 25));
            TestShape(DrawingTool.Rectangle, at(43, 11), at(84, 34));
            TestShape(DrawingTool.Curve, at(12, 67), at(86, 67));
            Check(bending, "Curve adjustment");
            var bend = at(50, 44);
            OnMouseMove(new MouseEventArgs(MouseButtons.None, 0, bend.X, bend.Y, 0));
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, bend.X, bend.Y, 0));
            Check(!bending && !ink.Drawing, "Curve completed");
            SelectTool(DrawingTool.Text);
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, at(49, 17).X, at(49, 17).Y, 0));
            labelBox.Text = "Review";
            Message msg = new Message();
            ProcessCmdKey(ref msg, Keys.Enter);
            Check(labelBox == null, "Text committed");
            SelectTool(DrawingTool.Arrow);
            SaveTestView(path);
            string file1 = null, file2 = null;
            try
            {
                ink.Export(image, b => {
                    file1 = ImageIO.SaveCapture(b, Path.GetTempPath());
                    file2 = ImageIO.SaveCapture(b, Path.GetTempPath());
                });
                using (var saved = new Bitmap(file1))
                    Check(file1 != file2 && saved.GetPixel(x1, y1).ToArgb() == PenColors[0].ToArgb(), "PNG and unique names");
            }
            finally
            {
                if (file1 != null) File.Delete(file1);
                if (file2 != null) File.Delete(file2);
            }
            Point focus = at(50, 50);
            for (int i = 0; i < 20; i++) ZoomAt(focus, 1);
            Check(zoom == 32 && ImageRect().Width == 38400, "Zoom limit");
            PointF p = InkPoint(focus, ImageRect());
            Check(Math.Abs(p.X - 600) < 5 && Math.Abs(p.Y - 380) < 5, "Zoom anchor");
            int sampleX = (int)p.X, sampleY = (int)p.Y;
            image.SetPixel(sampleX, sampleY, Color.Magenta);
            Rectangle magnified = ImageRect();
            using (var view = new Bitmap(ClientSize.Width, ClientSize.Height))
            {
                using (var g = Graphics.FromImage(view)) OnPaint(new PaintEventArgs(g, ClientRectangle));
                int sx = magnified.Left + sampleX * 32, sy = magnified.Top + sampleY * 32;
                Check(view.GetPixel(sx + 1, sy + 1).ToArgb() == Color.Magenta.ToArgb() &&
                      view.GetPixel(sx + 30, sy + 30).ToArgb() == Color.Magenta.ToArgb() &&
                      view.GetPixel(sx - 2, sy).ToArgb() != Color.Magenta.ToArgb(), "Zoom pixel alignment");
            }
            image.SetPixel(sampleX, sampleY, Color.White);
            TestShape(DrawingTool.Line, new Point(focus.X - 95, focus.Y), new Point(focus.X + 95, focus.Y));
            SaveTestView(path + ".zoom.png");
            var blue = ink.Sample(image, (int)p.X, (int)p.Y);
            Check(blue.B > 180 && blue.R < 145, "Zoomed mark");
            OnMouseDown(new MouseEventArgs(MouseButtons.Middle, 1, focus.X, focus.Y, 0));
            OnMouseMove(new MouseEventArgs(MouseButtons.Middle, 0, focus.X + 64, focus.Y, 0));
            OnMouseUp(new MouseEventArgs(MouseButtons.Middle, 1, focus.X + 64, focus.Y, 0));
            Check(Math.Abs(InkPoint(focus, ImageRect()).X - p.X + 2) < 0.01, "Pan");
            ProcessCmdKey(ref msg, Keys.Control | Keys.D0);
            Check(ImageRect() == r, "Fit");
            SetImage(new Bitmap(100, 100));
            edits.BeginStroke(new PointF(10, 10), Color.Red, 2, DrawingTool.Line);
            ink.Extend(new PointF(90, 19), true);
            ink.End();
            Check(ink.Sample(image, 45, 10).R > 180 && ink.Sample(image, 45, 14).R == 0, "Shift snap");
        }
    }
}
#endif
