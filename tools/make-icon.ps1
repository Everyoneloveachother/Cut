# Draws the Cut app icon (scissors on a dark tile) at several sizes and writes a multi-size .ico file.
param([Parameter(Mandatory = $true)][string]$Out, [string]$PreviewPng)

$ErrorActionPreference = 'Stop'
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

public static class CutIconMaker
{
    static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static PointF Add(PointF a, PointF b, float k) { return new PointF(a.X + b.X * k, a.Y + b.Y * k); }

    // Open scissors, tips up, drawn in a 0..1 square; the caller maps that square onto the tile.
    // Small sizes get thicker blades and rings so the shape survives at 16 px.
    static void Scissors(Graphics g, bool small)
    {
        float hwOut = small ? 0.074f : 0.058f;   // blade half-width on the back edge
        float hwIn = small ? 0.040f : 0.027f;    // blade half-width on the cutting edge
        float ringR = small ? 0.122f : 0.112f;
        float ringW = small ? 0.088f : 0.064f;
        float ringY = small ? 0.785f : 0.800f;
        var pivot = new PointF(0.50f, 0.52f);

        using (var handle = new LinearGradientBrush(new PointF(0.16f, 0.80f), new PointF(0.84f, 0.80f),
                                                    Color.FromArgb(0xFF, 0x3F, 0x86), Color.FromArgb(0xFF, 0xA6, 0x3A)))
        {
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? 1f : -1f;     // first blade: tip on the left, ring on the right
                var tip = new PointF(0.50f - s * 0.215f, 0.105f);
                var ring = new PointF(0.50f + s * 0.190f, ringY);
                float dx = pivot.X - tip.X, dy = pivot.Y - tip.Y;
                float len = (float)Math.Sqrt(dx * dx + dy * dy);
                var d = new PointF(dx / len, dy / len);
                var n = new PointF(s * d.Y, -s * d.X);   // points at the other blade

                // Handle: neck plus ring
                var neck = Add(pivot, d, 0.07f);
                float hx = ring.X - neck.X, hy = ring.Y - neck.Y;
                float hl = (float)Math.Sqrt(hx * hx + hy * hy);
                var neckEnd = new PointF(neck.X + hx / hl * (hl - ringR), neck.Y + hy / hl * (hl - ringR));
                using (var pen = new Pen(handle, ringW))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    g.DrawLine(pen, neck, neckEnd);
                    g.DrawEllipse(pen, ring.X - ringR, ring.Y - ringR, ringR * 2, ringR * 2);
                }

                // Blade: straight cutting edge, curved back
                var sIn = Add(Add(pivot, n, hwIn), d, 0.02f);
                var rear = Add(pivot, d, 0.11f);
                var sOut = Add(pivot, n, -hwOut);
                var c1 = Add(Add(sOut, d, -0.16f), n, -0.012f);
                var c2 = Add(Add(tip, d, 0.10f), n, -0.030f);
                using (var blade = new GraphicsPath())
                {
                    blade.AddLine(tip, sIn);
                    blade.AddLine(sIn, rear);
                    blade.AddLine(rear, sOut);
                    blade.AddBezier(sOut, c1, c2, tip);
                    blade.CloseFigure();
                    using (var br = new SolidBrush(i == 0 ? Color.FromArgb(0xB9, 0xC1, 0xD3) : Color.White))
                        g.FillPath(br, blade);
                }
            }
        }

        float pr = small ? 0.034f : 0.024f;
        using (var br = new SolidBrush(Color.FromArgb(0x1C, 0x16, 0x33)))
            g.FillEllipse(br, pivot.X - pr, pivot.Y - pr, pr * 2, pr * 2);
    }

    public static Bitmap Render(int size)
    {
        var b = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(b))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            bool small = size <= 24;
            float pad = size <= 20 ? 0.5f : size * 0.055f;
            var r = new RectangleF(pad, pad, size - 2 * pad, size - 2 * pad);

            using (var path = Round(r, r.Width * 0.24f))
            {
                using (var br = new LinearGradientBrush(new PointF(r.Left, r.Top), new PointF(r.Right, r.Bottom),
                                                        Color.FromArgb(0x3A, 0x2A, 0x66), Color.FromArgb(0x10, 0x0D, 0x1C)))
                    g.FillPath(br, path);

                // Soft warm glow behind the handles
                var clip = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                using (var glow = new GraphicsPath())
                {
                    glow.AddEllipse(r.Left + r.Width * 0.02f, r.Top + r.Height * 0.18f, r.Width * 0.96f, r.Height * 0.96f);
                    using (var pg = new PathGradientBrush(glow))
                    {
                        pg.CenterColor = Color.FromArgb(105, 0xFF, 0x4F, 0x8F);
                        pg.SurroundColors = new[] { Color.FromArgb(0, 0xFF, 0x4F, 0x8F) };
                        g.FillPath(pg, glow);
                    }
                }
                g.Restore(clip);

                // Thin light rim so the dark tile keeps its edge on a dark taskbar
                if (size >= 32)
                    using (var pen = new Pen(Color.FromArgb(52, 255, 255, 255), Math.Max(1f, size / 128f)))
                        g.DrawPath(pen, path);
            }

            var world = g.Save();
            g.TranslateTransform(r.Left, r.Top);
            g.ScaleTransform(r.Width, r.Height);
            float k = small ? 1.04f : 1.07f;
            g.TranslateTransform(0.5f, 0.5f);
            g.ScaleTransform(k, k);
            g.TranslateTransform(-0.5f, -0.5f);
            Scissors(g, small);
            g.Restore(world);
        }
        return b;
    }

    static byte[] Png(Bitmap b)
    {
        using (var ms = new MemoryStream()) { b.Save(ms, ImageFormat.Png); return ms.ToArray(); }
    }

    static byte[] Dib(Bitmap b)
    {
        int w = b.Width, h = b.Height;
        int maskStride = ((w + 31) / 32) * 4;
        using (var ms = new MemoryStream())
        using (var bw = new BinaryWriter(ms))
        {
            bw.Write(40); bw.Write(w); bw.Write(h * 2); bw.Write((short)1); bw.Write((short)32);
            bw.Write(0); bw.Write(w * h * 4 + maskStride * h); bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);
            var data = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var row = new byte[w * 4];
                for (int y = h - 1; y >= 0; y--)
                {
                    System.Runtime.InteropServices.Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), row, 0, row.Length);
                    bw.Write(row);
                }
            }
            finally { b.UnlockBits(data); }
            bw.Write(new byte[maskStride * h]);
            return ms.ToArray();
        }
    }

    public static void Write(string path, string previewPng)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 256 };
        var images = new List<byte[]>();
        foreach (int s in sizes)
            using (var bmp = Render(s)) images.Add(s >= 256 ? Png(bmp) : Dib(bmp));

        using (var fs = File.Create(path))
        using (var bw = new BinaryWriter(fs))
        {
            bw.Write((short)0); bw.Write((short)1); bw.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                bw.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                bw.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                bw.Write((byte)0); bw.Write((byte)0);
                bw.Write((short)1); bw.Write((short)32);
                bw.Write(images[i].Length); bw.Write(offset);
                offset += images[i].Length;
            }
            foreach (var img in images) bw.Write(img);
        }

        if (!string.IsNullOrEmpty(previewPng))
        {
            // Every size once on a light and once on a dark background.
            int[] shown = { 256, 64, 48, 32, 24, 16 };
            int width = 0;
            foreach (int s in shown) width += s + 14;
            using (var sheet = new Bitmap(width + 14, 256 * 2 + 28))
            using (var g = Graphics.FromImage(sheet))
            using (var dark = new SolidBrush(Color.FromArgb(32, 32, 32)))
            {
                g.Clear(Color.FromArgb(243, 243, 243));
                g.FillRectangle(dark, 0, 256 + 14, sheet.Width, 256 + 14);
                for (int row = 0; row < 2; row++)
                {
                    int x = 14;
                    foreach (int s in shown)
                    {
                        using (var bmp = Render(s))
                            g.DrawImageUnscaledAndClipped(bmp, new Rectangle(x, 7 + row * (256 + 14) + (256 - s) / 2, s, s));
                        x += s + 14;
                    }
                }
                sheet.Save(previewPng, ImageFormat.Png);
            }
        }
    }
}
'@

$dir = Split-Path -Parent $Out
if ($dir -and -not (Test-Path $dir)) { New-Item -ItemType Directory -Force $dir | Out-Null }
[CutIconMaker]::Write($Out, $PreviewPng)
