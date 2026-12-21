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
        Action<object> testClipboard;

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
            Check(selectedMark == 3 && ink[selectedMark].Nodes.Length == 5 && !ink.Drawing, "Curve with three interior handles");
            Point centerHandle = Point.Round(ToView(ink[selectedMark].Nodes[2], r));
            var bend = at(50, 44);
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, centerHandle.X, centerHandle.Y, 0));
            OnMouseMove(new MouseEventArgs(MouseButtons.Left, 0, bend.X, bend.Y, 0));
            OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, bend.X, bend.Y, 0));
            Check(ink[3].Nodes[2].Y < ink[3].Start.Y && ink[3].Nodes[1].Y == ink[3].Start.Y, "Bend middle handle only");
            SaveTestView(path + ".curve.png");
            StepEdit(false);
            Check(ink[3].Nodes[2].Y == ink[3].Start.Y, "Undo node movement");
            StepEdit(true);
            Check(ink[3].Nodes[2].Y < ink[3].Start.Y, "Redo node movement");
            SelectTool(DrawingTool.Text);
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, at(49, 17).X, at(49, 17).Y, 0));
            labelBox.Text = "Review";
            Message msg = new Message();
            ProcessCmdKey(ref msg, Keys.Enter);
            Check(labelBox == null, "Text committed");
            Check(ink.Length == 5, "One editable label");
            int mark = selectedMark;
            Point start = Point.Round(ToView(ink[mark].Start, r));
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, start.X + 4, start.Y + 5, 0));
            OnMouseMove(new MouseEventArgs(MouseButtons.Left, 0, start.X + 24, start.Y + 15, 0));
            OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, start.X + 24, start.Y + 15, 0));
            Check(selectedMark == mark && Point.Round(ToView(ink[mark].Start, r)).X == start.X + 20, "Move label");
            SaveTestView(path + ".text.png");
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, start.X + 24, start.Y + 15, 0));
            OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, start.X + 24, start.Y + 15, 0));
            Check(labelBox != null && labelBox.Text == "Review", "Reopen text");
            labelBox.Text = "Reviewed";
            ProcessCmdKey(ref msg, Keys.Enter);
            Check(ink.Length == 5 && ink[mark].Text == "Reviewed", "Edit label in place");
            StepEdit(false);
            Check(ink[mark].Text == "Review", "Undo text edit");
            StepEdit(true);
            Check(ink[mark].Text == "Reviewed", "Redo text edit");
            ClickTool(Cmd.Done);
            ClickTool(Cmd.Annotate);
            StepEdit(false);
            TestShape(DrawingTool.Line, at(2, 90), at(86, 90));
            ClickTool(Cmd.CancelInk);
            Check(!annotating && ink.Length == 5 && ink[mark].Text == "Reviewed", "Cancel restores session");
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
            ink.Begin(new PointF(10, 10), Color.Red, 2, DrawingTool.Line);
            ink.Extend(new PointF(90, 19), true);
            edits.EndStroke();
            Check(ink.Sample(image, 45, 10).R > 180 && ink.Sample(image, 45, 14).R == 0, "Shift snap");

            // Cancelling also restores a redo branch when we undo past a transform.
            Transform(b => ScreenGrabber.Crop(b, new Rectangle(0, 0, 70, 60)));
            Rotate(RotateFlipType.Rotate90FlipNone);
            StepEdit(false);
            Check(image.Size == new Size(70, 60) && edits.CanRedo, "Undo before drawing session");
            ClickTool(Cmd.Annotate);
            StepEdit(false);
            var area = ImageRect();
            TestShape(DrawingTool.Pen, new Point(area.X + 5, area.Y + 5), new Point(area.X + 40, area.Y + 40));
            ProcessCmdKey(ref msg, Keys.Escape);
            Check(!annotating && image.Size == new Size(70, 60) && edits.CanRedo, "Cancel across frame");
            StepEdit(true);
            Check(image.Size == new Size(60, 70), "Redo restored");
            ClickTool(Cmd.Annotate);
            area = ImageRect();
            float previous = 0;
            for (int i = 0; i < 3; i++)
            {
                sizeIndex = i;
                TestShape(DrawingTool.Line, new Point(area.X + 4, area.Y + 5), new Point(area.X + 30, area.Y + 5));
                float next = ink[ink.Length - 1].Width;
                Check(next > previous, "Increasing stroke sizes");
                previous = next;
            }
            fine = true;
            TestShape(DrawingTool.Line, new Point(area.X + 4, area.Y + 5), new Point(area.X + 30, area.Y + 5));
            Check(ink[ink.Length - 1].Width == 1f, "Independent fine mode");
            ClickTool(Cmd.CancelInk);
            Check(ink.Length == 0, "Cancel new strokes");
            CheckEditRegressions();
        }

        void CheckEditRegressions()
        {
            var order = new[] { "Crop", "Pick color", "Rotate right 90°", "Rotate left 90°",
                                "Flip horizontally", "Flip vertically", "Resize and skew…" };
            for (int i = 0; i < order.Length; i++)
                Check(editMenu.Items[i].Text == order[i], "Edit order at " + i);

            SetImage(new Bitmap(420, 250, PixelFormat.Format24bppRgb));
            using (var g = Graphics.FromImage(image)) g.Clear(Color.White);
            var r = ImageRect();
            var a = new Point(r.X + 30, r.Y + 30);
            var b = new Point(r.X + 150, r.Y + 30);
            Message msg = new Message();
            penColor = 0;
            fine = false;
            sizeIndex = 1;
            TestShape(DrawingTool.Line, a, b);
            TestShape(DrawingTool.Line, a, new Point(b.X, b.Y + 20));
            StepEdit(false);
            foreach (var choice in new[] { DrawingTool.Pen, DrawingTool.Curve, DrawingTool.Rectangle })
            {
                SelectTool(choice);
                OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, a.X, a.Y, 0));
                OnMouseMove(new MouseEventArgs(MouseButtons.Left, 0, b.X, b.Y + 60, 0));
                Check(ink.Drawing, "Unfinished stroke");
                ProcessCmdKey(ref msg, Keys.Escape);
                OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, b.X, b.Y + 60, 0));
                Check(annotating && !ink.Drawing && !Capture && ink.Length == 1 && edits.CanRedo,
                      "Esc during drag keeps previous marks and redo");
            }
            StepEdit(true);
            Check(ink.Length == 2 && ink[1].Tool == DrawingTool.Line, "Redo after cancelled drag");

            // Capture what we send to Windows without touching the user's clipboard.
            object copied = null;
            testClipboard = data => copied = data;
            settings.AutoCopy = true;
            TestShape(DrawingTool.Picker, new Point(r.X + 6, r.Y + 6), a);
            Check((copied as string) == "#FFFFFF", "Immediately copy picked HEX");
            ClickTool(Cmd.Done);
            var output = copied as DataObject;
            Check(output != null && output.GetDataPresent(DataFormats.Bitmap), "Done copies artwork after picking");
            using (var png = (Stream)output.GetData("PNG"))
            using (var saved = new Bitmap(png))
                Check(saved.GetPixel(80, 30).ToArgb() == PenColors[0].ToArgb(), "Copied PNG includes earlier line");
            TestShape(DrawingTool.Picker, new Point(r.X + 6, r.Y + 6), a);
            ClickTool(Cmd.Done);
            Check((copied as string) == "#FFFFFF", "Picker alone keeps the HEX code");
            settings.AutoCopy = false;
            testClipboard = null;

            penColor = 0;
            SelectTool(DrawingTool.Text);
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, r.Right - 2, r.Bottom - 2, 0));
            labelBox.Text = "Edge";
            ProcessCmdKey(ref msg, Keys.Enter);
            int label = selectedMark;
            var bounds = ink[label].TextBounds;
            Check(bounds.Right <= image.Width && bounds.Bottom <= image.Height, "Place label at bottom-right");
            EditLabel(label);
            labelBox.Text = "Longer label";
            ProcessCmdKey(ref msg, Keys.Enter);
            var expanded = ink[label].TextBounds;
            Check(expanded.X < bounds.X && expanded.Right <= image.Width && expanded.Bottom <= image.Height,
                  "Keep edited label inside image");
            ink.Export(image, result =>
            {
                int visible = 0;
                for (int y = (int)expanded.Top; y < result.Height; y++)
                    for (int x = (int)expanded.Left; x < result.Width; x++)
                        if (result.GetPixel(x, y).G < 130) visible++;
                Check(visible > 20, "Label visible in exported pixels");
            });
            StepEdit(false);
            Check(ink[label].Text == "Edge" && ink[label].TextBounds == bounds, "Undo restores label and position");
            StepEdit(true);
            Check(ink[label].TextBounds == expanded, "Redo restores adjusted label");
            EditLabel(label);
            labelBox.Text = new string('W', 48);
            ProcessCmdKey(ref msg, Keys.Enter);
            Check(ink[label].TextBounds.Width <= image.Width, "Fit text longer than the capture");
            ProcessCmdKey(ref msg, Keys.Escape);
            Check(!annotating && ink.Length == 2, "Idle Esc still cancels the session");

        }
    }
}
#endif
