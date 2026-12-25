using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace Cut
{
    // The small index holds the tab strip and viewport. Only the selected tab
    // needs decoding at startup. Never write back to the user's original file.
    internal sealed class TabDocument : IDisposable
    {
        public Guid Id = Guid.NewGuid();
        public string Name;
        public DateTime Created = DateTime.Now;
        public double Zoom;
        public int X, Y;
        public Edits Editor;
        public bool Dirty;
        public long Used;
        Task writer;
        public bool HasWriter { get { return writer != null; } }

        public string IndexLine()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:N}\t{1}\t{2:R}\t{3}\t{4}\t{5}",
                Id, Created.Ticks, Zoom, X, Y, Name);
        }

        public static TabDocument Parse(string line)
        {
            var fields = line.Split('\t');
            var ci = CultureInfo.InvariantCulture;
            var doc = new TabDocument {
                Id = Guid.ParseExact(fields[0], "N"), Created = new DateTime(long.Parse(fields[1], ci)),
                Zoom = double.Parse(fields[2], ci), X = int.Parse(fields[3], ci),
                Y = int.Parse(fields[4], ci), Name = fields[5]
            };
            if (!(doc.Zoom >= 0 && doc.Zoom <= 32) || doc.Name.Length > 512) throw new InvalidDataException();
            return doc;
        }

        public string FileName(string folder) { return Path.Combine(folder, Id.ToString("N") + ".cut"); }

        public static void AtomicWrite(string path, Action<Stream> write)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    write(stream);
                    stream.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        // Serialize visible marks separately from the pixels. A label or
        // curve remains editable after a restart. Undo history is session-only.
        static byte[] Marks(Ink ink)
        {
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream))
            {
                w.Write(0x43555401);
                w.Write(ink.Length);
                for (int i = 0; i < ink.Length; i++)
                {
                    var mark = ink[i];
                    w.Write((int)mark.Tool);
                    w.Write(mark.Color.ToArgb());
                    w.Write(mark.Width);
                    w.Write(mark.Start.X); w.Write(mark.Start.Y);
                    w.Write(mark.Last.X); w.Write(mark.Last.Y);
                    w.Write(mark.Text ?? "");
                    w.Write(mark.Nodes != null);
                    if (mark.Nodes != null)
                        foreach (PointF n in mark.Nodes) { w.Write(n.X); w.Write(n.Y); }
                    w.Write(mark.Path.PointCount);
                    if (mark.Path.PointCount == 0) continue;
                    w.Write(mark.Path.PathTypes);
                    foreach (PointF p in mark.Path.PathPoints) { w.Write(p.X); w.Write(p.Y); }
                }
                return stream.ToArray();
            }
        }

        static void ReadMarks(BinaryReader r, Ink ink)
        {
            if (r.ReadInt32() != 0x43555401) throw new InvalidDataException();
            int length = r.ReadInt32();
            if (length < 0 || length > 1000000) throw new InvalidDataException();
            for (int i = 0; i < length; i++)
            {
                var mark = new Ink.Stroke();
                try
                {
                    mark.Tool = (DrawingTool)r.ReadInt32();
                    mark.Color = Color.FromArgb(r.ReadInt32());
                    mark.Width = r.ReadSingle();
                    mark.Start = new PointF(r.ReadSingle(), r.ReadSingle());
                    mark.Last = new PointF(r.ReadSingle(), r.ReadSingle());
                    mark.Text = r.ReadString();
                    if (r.ReadBoolean())
                    {
                        mark.Nodes = new PointF[5];
                        for (int j = 0; j < 5; j++) mark.Nodes[j] = new PointF(r.ReadSingle(), r.ReadSingle());
                    }
                    int count = r.ReadInt32();
                    if (count < 0 || count > 8000000 || count * 9L > r.BaseStream.Length - r.BaseStream.Position)
                        throw new InvalidDataException();
                    if (count > 0)
                    {
                        byte[] types = r.ReadBytes(count);
                        var points = new PointF[count];
                        for (int j = 0; j < count; j++) points[j] = new PointF(r.ReadSingle(), r.ReadSingle());
                        mark.Path.Dispose();
                        mark.Path = new GraphicsPath(points, types);
                    }
                    ink.Replace(i, mark);
                }
                catch { mark.Path.Dispose(); throw; }
            }
        }

        public void Load(string folder)
        {
            if (Editor != null) return;
            var loaded = new Edits();
            try
            {
                using (var stream = File.OpenRead(FileName(folder)))
                using (var r = new BinaryReader(stream))
                {
                    int length = r.ReadInt32();
                    if (length < 8 || length > stream.Length - 4 || length > 128 * 1024 * 1024)
                        throw new InvalidDataException();
                    byte[] marks = r.ReadBytes(length);
                    using (var encoded = new MemoryStream())
                    {
                        stream.CopyTo(encoded);
                        encoded.Position = 0;
                        loaded.Reset(ImageIO.Decode(encoded, false));
                    }
                    using (var reader = new BinaryReader(new MemoryStream(marks))) ReadMarks(reader, loaded.Ink);
                }
                Editor = loaded;
            }
            catch { loaded.Dispose(); throw; }
        }

        public void FinishWrite()
        {
            var task = writer;
            writer = null;
            if (task == null) return;
            try { task.GetAwaiter().GetResult(); }
            catch { Dirty = true; throw; }
        }

        public void Save(string folder, bool wait)
        {
            if (writer != null && (wait || writer.IsCompleted)) FinishWrite();
            if (!Dirty || writer != null || Editor == null) return;
            byte[] marks = Marks(Editor.Ink);
            if (marks.Length > 128 * 1024 * 1024) throw new IOException("Too many marks to store.");
            string path = FileName(folder);
            // A worker owns its copy, never the bitmap used for drawing.
            Bitmap pixels = wait ? Editor.Image : (Bitmap)Editor.Image.Clone();
            Action save = () => AtomicWrite(path, stream =>
            {
                stream.Write(BitConverter.GetBytes(marks.Length), 0, 4);
                stream.Write(marks, 0, marks.Length);
                pixels.Save(stream, ImageFormat.Png);
            });
            if (wait) save();
            else writer = Task.Run(() => { using (pixels) save(); });
            Dirty = false;
        }

        public void Dispose()
        {
            if (Editor != null) Editor.Dispose();
            Editor = null;
        }
    }
}
