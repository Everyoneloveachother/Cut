using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Cut
{
    internal static class ScreenGrabber
    {
        /// <summary>Waits until the desktop compositor has drawn a fresh frame (so hidden windows are really gone).</summary>
        public static void WaitForCompositor()
        {
            try { Native.DwmFlush(); Native.DwmFlush(); }
            catch (Exception) { System.Threading.Thread.Sleep(50); }
        }

        /// <summary>Copies an area of the screen (physical pixels) into a fast 32-bit bitmap.</summary>
        public static Bitmap Grab(Rectangle area)
        {
            var bmp = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppPArgb);
            try
            {
                using (var g = Graphics.FromImage(bmp))
                    g.CopyFromScreen(area.Left, area.Top, 0, 0, area.Size, CopyPixelOperation.SourceCopy);
                return bmp;
            }
            catch
            {
                bmp.Dispose();
                throw;
            }
        }

        /// <summary>Cuts a piece out of a capture as a standard 24-bit image.</summary>
        public static Bitmap Crop(Bitmap source, Rectangle r)
        {
            r.Intersect(new Rectangle(Point.Empty, source.Size));
            var b = source.Clone(r, PixelFormat.Format24bppRgb);
            b.SetResolution(96f, 96f);
            return b;
        }

        /// <summary>Visible top-level windows, front to back, in physical screen coordinates.</summary>
        public static List<Rectangle> VisibleWindows()
        {
            var list = new List<Rectangle>();
            var cls = new StringBuilder(256);
            int rectSize = Marshal.SizeOf(typeof(Native.RECT));
            Native.EnumWindowsProc proc = (h, l) =>
            {
                if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) return true;
                int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
                if ((ex & Native.WS_EX_TRANSPARENT) != 0) return true;
                int cloaked;
                if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out cloaked, 4) == 0 && cloaked != 0) return true;
                cls.Length = 0;
                Native.GetClassName(h, cls, cls.Capacity);
                string c = cls.ToString();
                if (c == "Progman" || c == "WorkerW") return true;   // the desktop itself: fall back to the monitor
                Native.RECT r;
                Rectangle rc;
                if (Native.DwmGetWindowAttribute(h, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out r, rectSize) == 0) rc = r.ToRectangle();
                else if (Native.GetWindowRect(h, out r)) rc = r.ToRectangle();
                else return true;
                if (rc.Width < 12 || rc.Height < 12) return true;
                list.Add(rc);
                return true;
            };
            Native.EnumWindows(proc, IntPtr.Zero);
            GC.KeepAlive(proc);
            return list;
        }
    }

    internal static class ImageIO
    {
        public const string OpenFilter = "Images|*.png;*.jpg;*.jpeg;*.jfif;*.bmp;*.gif;*.tif;*.tiff|All files|*.*";

        // Decode to an independent, editable bitmap. Disposing the stream
        // releases Explorer's file immediately, including when a tab stays open.
        public static Bitmap Decode(Stream stream, bool orient)
        {
            using (var source = Image.FromStream(stream, orient, false))
            {
                if (!(source is Bitmap) || (orient && (source.Width > 65535 || source.Height > 65535 ||
                    (long)source.Width * source.Height > 100000000)))
                    throw new InvalidDataException("Unsupported image or image too large.");
                if (orient && Array.IndexOf(source.PropertyIdList, 0x112) >= 0)
                {
                    var v = source.GetPropertyItem(0x112).Value;
                    int n = v.Length >= 2 ? BitConverter.ToUInt16(v, 0) : 0;
                    // EXIF 2 through 8 include mirrored and transposed photos.
                    var turns = new[] { 0, 0, 4, 2, 6, 5, 1, 7, 3 };
                    if (n >= 2 && n < turns.Length) source.RotateFlip((RotateFlipType)turns[n]);
                }
                return EditableBitmap(source);
            }
        }

        public static Bitmap EditableBitmap(Image source)
        {
            bool alpha = Image.IsAlphaPixelFormat(source.PixelFormat) || (source.Flags & (int)ImageFlags.HasAlpha) != 0;
            var result = new Bitmap(source.Width, source.Height, alpha ? PixelFormat.Format32bppArgb : PixelFormat.Format24bppRgb);
            try
            {
                using (Graphics g = Graphics.FromImage(result))
                {
                    g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                    g.DrawImage(source, new Rectangle(Point.Empty, source.Size), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel);
                }
                return result;
            }
            catch { result.Dispose(); throw; }
        }

        public static Bitmap ReadClipboard(IDataObject data)
        {
            if (data == null) return null;
            var png = data.GetData("PNG", false) as Stream;
            if (png != null)
            {
                try { if (png.CanSeek) png.Position = 0; return Decode(png, true); }
                catch (ArgumentException) { }
                catch (InvalidDataException) { }
            }
            var pixels = data.GetData(DataFormats.Bitmap) as Image;
            return pixels == null ? null : EditableBitmap(pixels);
        }

        public static string AutoFolder
        {
            get
            {
                string photos = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                if (string.IsNullOrEmpty(photos)) throw new DirectoryNotFoundException("No Pictures folder is available.");
                return Path.Combine(photos, "Screenshots", "Cut");
            }
        }

        public static string SaveCapture(Bitmap image, string folder)
        {
            Directory.CreateDirectory(folder);
            string name = "Cut " + DateTime.Now.ToString("yyyy-MM-dd HHmmss.fff", System.Globalization.CultureInfo.InvariantCulture);
            for (int i = 0; ; i++)
            {
                string path = Path.Combine(folder, name + (i == 0 ? "" : "-" + i) + ".png");
                FileStream stream;
                try { stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
                catch (IOException) { if (File.Exists(path) && i < 100) continue; throw; }
                try { using (stream) image.Save(stream, ImageFormat.Png); }
                catch { try { File.Delete(path); } catch (IOException) { } throw; }
                return path;
            }
        }

        /// <summary>
        /// Puts the image on the clipboard as both a bitmap and a PNG, and flushes it so it
        /// stays on the clipboard after Capture is closed.
        /// </summary>
        public static DataObject ClipboardData(Bitmap image)
        {
            var data = new DataObject();
            data.SetData(DataFormats.Bitmap, false, image);
            var png = new MemoryStream();
            image.Save(png, ImageFormat.Png);
            png.Position = 0;
            data.SetData("PNG", false, png);
            return data;
        }

        public static bool CopyToClipboard(Bitmap image)
        {
            try
            {
                Clipboard.SetDataObject(ClipboardData(image), true, 10, 60);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static void Save(Bitmap image, string path)
        {
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            switch (ext)
            {
                case ".jpg":
                case ".jpeg":
                case ".jfif":
                    ImageCodecInfo jpeg = null;
                    foreach (var c in ImageCodecInfo.GetImageEncoders())
                        if (c.FormatID == ImageFormat.Jpeg.Guid) jpeg = c;
                    using (var ps = new EncoderParameters(1))
                    {
                        ps.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 95L);
                        image.Save(path, jpeg, ps);
                    }
                    break;
                case ".bmp": image.Save(path, ImageFormat.Bmp); break;
                case ".gif": image.Save(path, ImageFormat.Gif); break;
                case ".tif":
                case ".tiff": image.Save(path, ImageFormat.Tiff); break;
                default: image.Save(path, ImageFormat.Png); break;
            }
        }

        public static string TempFolder { get { return Path.Combine(Path.GetTempPath(), "Cut"); } }

        /// <summary>Removes drag-and-drop temp files older than two days.</summary>
        public static void CleanTemp()
        {
            try
            {
                if (!Directory.Exists(TempFolder)) return;
                foreach (var f in Directory.GetFiles(TempFolder, "*.png"))
                {
                    try { if (File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-2)) File.Delete(f); }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
        }
    }
}
