#if SELFTEST
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace Cut
{
    internal sealed partial class MainForm
    {
        void DragPixels(int ax, int ay, int bx, int by)
        {
            var r = ImageRect();
            var start = Point.Round(ToView(new Point(ax, ay), r));
            var end = Point.Round(ToView(new Point(bx, by), r));
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, start.X, start.Y, 0));
            OnMouseMove(new MouseEventArgs(MouseButtons.Left, 0, end.X, end.Y, 0));
            OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, end.X, end.Y, 0));
        }

        void Press(Keys keys)
        {
            Message m = new Message();
            Check(ProcessCmdKey(ref m, keys), "Missing shortcut " + keys);
        }

        internal static void CheckWorkspace(string path, Bitmap demo)
        {
            string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var options = new Settings { ReadOnly = true, AutoCopy = false, Delay = 10 };
            string photo = Path.Combine(folder, "Photo of Québec.png");
            string file = Path.Combine(folder, "First tab.jpeg");
            string closed;
            try
            {
                using (var png = new Bitmap(160, 80, PixelFormat.Format32bppArgb))
                {
                    png.SetPixel(2, 3, Color.FromArgb(128, 0, 0, 255));
                    png.Save(photo, ImageFormat.Png);
                    png.Save(file, ImageFormat.Jpeg);
                }
                using (var f = new MainForm(options, new[] { file, photo }, folder))
                {
                    IntPtr h = f.Handle;
                    File.Delete(file);
                    Check(f.tabs.Count == 2 && f.current.Name == Path.GetFileName(photo) && f.image.GetPixel(2, 3).A == 128, "Open images and unlock");
                    f.SetImage(demo);
                    Check(f.tabs.Count == 3, "New capture made a tab");
                    f.DismissToast();
                    f.SaveTestView(path);
                    for (int i = 0; i < 3; i++)
                        f.OnMouseWheel(new MouseEventArgs(MouseButtons.None, 0, f.ClientSize.Width / 2, f.ClientSize.Height / 2, 120));
                    Check(f.zoom > 0, "Plain wheel zoom");
                    f.OnKeyDown(new KeyEventArgs(Keys.ShiftKey | Keys.Shift));
                    f.DragPixels(700, 430, 710, 430);
                    f.OnKeyUp(new KeyEventArgs(Keys.ShiftKey));
                    Check(f.panX != 0 && !f.panning && !f.dragCandidate, "Shift drag");
                    double lastZoom = f.zoom;
                    int lastX = f.panX;
                    f.Press(Keys.Control | Keys.Tab);
                    Check(f.current == f.tabs[0] && f.zoom == 0, "Cycle and independent zoom");
                    f.Press(Keys.Control | Keys.Shift | Keys.Tab);
                    Check(f.current == f.tabs[2] && f.zoom == lastZoom && f.panX == lastX, "Return to zoom");
                    f.ResetZoom();
                    f.ClickTool(Cmd.SelectArea);
                    f.DragPixels(34, 83, 382, 420);
                    Rectangle selected = f.region;
                    Check(f.selecting && selected.Width > 340, "Select with mouse");
                    f.SaveTestView(path + ".select.png");
                    foreach (int dpi in new[] { 96, 120, 144, 192 })
                    {
                        f.ApplyScale(dpi);
                        foreach (int w in new[] { 524, 560, 574, 600, 639, 640, 710, 746, 770, 790, 800, 810, 820, 840, 920 })
                        {
                            f.ClientSize = new Size(f.S(w), f.S(420));
                            f.CheckLayout();
                            f.FinishRegion(false);
                            f.CheckLayout();
                            f.StartRegion(true);
                        }
                    }
                    f.ApplyScale(96);
                    f.Press(Keys.Escape);
                    var b = new Bitmap(390, 210, PixelFormat.Format24bppRgb);
                    using (Graphics g = Graphics.FromImage(b))
                    {
                        g.Clear(Color.White);
                        g.FillRectangle(Brushes.Red, 20, 20, 60, 40);
                    }
                    f.SetImage(b);
                    f.Press(Keys.V);
                    f.DragPixels(80, 60, 20, 20);
                    Check(f.region == new Rectangle(20, 20, 60, 40), "Reverse selection");
                    IDataObject clip = null;
                    f.testClipboard = data => clip = (IDataObject)data;
                    f.Press(Keys.Control | Keys.C);
                    selected = f.region;
                    using (var part = ImageIO.ReadClipboard(clip))
                        Check(part.Size == selected.Size && part.GetPixel(0, 0).ToArgb() == Color.Red.ToArgb(), "Copy exact pixels");
                    f.DragPixels(50, 35, 80, 55);
                    selected = f.region;
                    Check(selected.Location == new Point(50, 40) && f.floating != null, "Move pixels");
                    f.Press(Keys.Enter);
                    Check(f.image.GetPixel(20, 20).ToArgb() == Color.White.ToArgb() &&
                          f.image.GetPixel(100, 60).ToArgb() == Color.Red.ToArgb(), "Overlapping move");
                    f.Press(Keys.Control | Keys.Z);
                    Check(f.image == b && f.edits.CanRedo, "Undo movement");
                    f.Press(Keys.V);
                    f.DragPixels(20, 20, 80, 60);
                    f.Press(Keys.Right);
                    f.Press(Keys.Escape);
                    Check(f.image == b && f.edits.CanRedo, "Cancel move keeps redo");
                    f.Press(Keys.V);
                    f.DragPixels(20, 20, 80, 60);
                    f.Press(Keys.Control | Keys.X);
                    Check(f.image.GetPixel(25, 25).ToArgb() == Color.White.ToArgb(), "Cut exact pixels");
                    f.StepEdit(false);
                    f.SwitchTo(f.tabs[1]);
                    f.PastePixels(ImageIO.ReadClipboard(clip));
                    f.Press(Keys.Right);
                    f.Press(Keys.Enter);
                    Check(f.image.GetPixel(51, 25).ToArgb() == Color.Red.ToArgb(), "Cross-tab paste and nudge");
                    f.Press(Keys.Control | Keys.Z);
                    Check(f.image.GetPixel(51, 25).A == 0, "Undo pasted content");
                    f.Press(Keys.Control | Keys.Y);
                    f.SwitchTo(f.tabs[3]);
                    var rect = f.ImageRect();
                    f.TestShape(DrawingTool.Curve, new Point(rect.Left + 5, rect.Top + 100), new Point(rect.Left + 330, rect.Top + 100));
                    f.SelectTool(DrawingTool.Text);
                    f.StartLabel(new Point(rect.Left + 30, rect.Top + 145), new PointF(30, 145), 1);
                    f.labelBox.Text = "Note";
                    f.Press(Keys.Enter);
                    f.ClickTool(Cmd.Done);
                    Check(f.ink.Length == 2, "Marks before save");
                    f.ZoomAt(new Point(rect.Left + 90, rect.Top + 90), 1);
                    Check(f.SaveWorkspace(false), "Background save");
                    Check(f.SaveWorkspace(true), "Close with pending save");
                    Check(File.Exists(f.IndexPath), "Manifest");
                    closed = f.tabs[0].FileName(folder);
                }
                using (var f = new MainForm(options, null, folder))
                {
                    IntPtr h = f.Handle;
                    Check(f.tabs.Count == 4 && f.current == f.tabs[3] && f.zoom > 1, "Restore active tab and zoom");
                    Check(f.tabs[0].Editor == null && f.tabs[1].Editor == null && f.tabs[2].Editor == null, "Lazy load");
                    Check(f.ink.Length == 2 && f.ink[0].Nodes.Length == 5 && f.ink[1].Text == "Note", "Restore editable curves and labels");
                    Check(f.image.GetPixel(20, 20).ToArgb() == Color.Red.ToArgb(), "Original pixels intact");
                    f.ClickTool(Cmd.Annotate);
                    f.EditLabel(1);
                    f.labelBox.Text = "Note revised";
                    f.Press(Keys.Enter);
                    f.ClickTool(Cmd.Done);
                    Check(f.ink[1].Text == "Note revised", "Edit after restore");
                    f.SwitchTo(f.tabs[1]);
                    Check(f.image.GetPixel(2, 3).A == 128 && f.image.GetPixel(51, 25).ToArgb() == Color.Red.ToArgb(), "Alpha and paste after restore");
                    f.SwitchTo(f.tabs[0]);
                    f.Press(Keys.Control | Keys.W);
                    Check(f.tabs.Count == 3 && !File.Exists(closed), "Close one tab and remove its session file");
                    string pipe = "Cut.Test." + Guid.NewGuid().ToString("N");
                    var worker = new Thread(() => { try { Program.Listen(pipe, f); } catch (Exception) { } });
                    worker.IsBackground = true;
                    worker.Start();
                    f.capturing = true;
                    Program.Forward(pipe, new[] { photo });
                    for (int i = 0; i < 150 && f.openQueue.Count == 0; i++) { Application.DoEvents(); Thread.Sleep(10); }
                    Check(f.openQueue.Dequeue()[0] == photo, "Open while running with Unicode and spaces");
                    f.openTimer.Stop();
                    f.capturing = false;
                    for (int i = 0; i < 15; i++) f.SetImage(new Bitmap(20, 20));
                    Check(f.firstTab > 0, "Scroll to new tab");
                    f.ScrollTabs(-100);
                    Check(f.firstTab == 0, "Scroll left");
                    f.SaveTestView(path + ".many.png");
                    f.OpenFiles(new[] { file });
                    Check(f.tabs.Count == 18, "Bad file leaves tabs intact");
                    f.OpenFiles(new[] { photo });
                    Check(f.tabs.Count == 19 && f.current.Name == Path.GetFileName(photo), "File added after startup");
                    f.FinishWork();
                    Check(f.SaveWorkspace(true), "Save all tabs");
                }
                using (var f = new MainForm(options, null, folder))
                {
                    Check(f.tabs.Count == 19 && f.image.Size == new Size(160, 80), "Restore after closing and adding tabs");
                    f.SwitchTo(f.tabs[2]);
                    Check(f.ink[1].Text == "Note revised", "Persist revised text");
                }
            }
            finally
            {
                foreach (var fileName in Directory.GetFiles(folder)) File.Delete(fileName);
                Directory.Delete(folder);
            }
        }
    }
}
#endif
