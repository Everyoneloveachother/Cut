using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using Microsoft.Win32;

namespace Cut
{
    /// <summary>Colors that follow the Windows light/dark setting and accent color.</summary>
    internal sealed class Theme
    {
#pragma warning disable 0649   // only set by the self-test build
        public static bool? ForceDark;
#pragma warning restore 0649

        public static readonly string UiFamily = Pick("Segoe UI Variable Text", "Segoe UI");
        public static readonly string UiSemibold = Pick("Segoe UI Variable Text Semibold", "Segoe UI Semibold", "Segoe UI");
        public static readonly string IconFamily = Pick("Segoe Fluent Icons", "Segoe MDL2 Assets", "Segoe UI Symbol");

        public bool Dark;
        public Color Chrome, Canvas, Divider, Text, SubText, Disabled, Hover, Pressed;
        public Color Accent, AccentHover, AccentPressed, OnAccent, OverlayAccent;
        public Color MenuBg, MenuHover, MenuBorder, ToastBg, ToastText, ToastBorder, ImageEdge;
        public int ShadowStrength;

        public static Theme Load()
        {
            bool dark = ForceDark.HasValue ? ForceDark.Value : ReadDarkMode();
            byte[] palette = ReadAccentPalette();
            var t = new Theme { Dark = dark };
            if (dark)
            {
                t.Chrome = Rgb(0x21, 0x23, 0x27);
                t.Canvas = Rgb(0x17, 0x19, 0x1D);
                t.Divider = Rgb(0x37, 0x39, 0x3F);
                t.Text = Color.White;
                t.SubText = Rgb(0xB4, 0xB4, 0xB4);
                t.Disabled = Rgb(0x60, 0x60, 0x60);
                t.Hover = Rgb(0x2D, 0x2D, 0x2D);
                t.Pressed = Rgb(0x29, 0x29, 0x29);
                t.Accent = PaletteColor(palette, 1, Rgb(0x4C, 0xC2, 0xFF));
                t.OnAccent = Color.Black;
                t.MenuBg = Rgb(0x2C, 0x2C, 0x2C);
                t.MenuHover = Rgb(0x38, 0x38, 0x38);
                t.MenuBorder = Rgb(0x40, 0x40, 0x40);
                t.ToastBg = Rgb(0x3A, 0x3A, 0x3A);
                t.ToastText = Color.White;
                t.ToastBorder = Rgb(0x4A, 0x4A, 0x4A);
                t.ImageEdge = Color.FromArgb(34, 255, 255, 255);
                t.ShadowStrength = 40;
            }
            else
            {
                t.Chrome = Rgb(0xFD, 0xFD, 0xFE);
                t.Canvas = Rgb(0xF1, 0xF3, 0xF6);
                t.Divider = Rgb(0xDF, 0xE2, 0xE7);
                t.Text = Rgb(0x20, 0x24, 0x2A);
                t.SubText = Rgb(0x60, 0x68, 0x74);
                t.Disabled = Rgb(0xA6, 0xA6, 0xA6);
                t.Hover = Rgb(0xEB, 0xEE, 0xF2);
                t.Pressed = Rgb(0xE1, 0xE5, 0xEA);
                t.Accent = PaletteColor(palette, 4, Rgb(0x00, 0x5F, 0xB8));
                t.OnAccent = Color.White;
                t.MenuBg = Rgb(0xFB, 0xFB, 0xFB);
                t.MenuHover = Rgb(0xEC, 0xEC, 0xEC);
                t.MenuBorder = Rgb(0xD6, 0xD6, 0xD6);
                t.ToastBg = Rgb(0x2B, 0x2B, 0x2B);
                t.ToastText = Color.White;
                t.ToastBorder = Rgb(0x2B, 0x2B, 0x2B);
                t.ImageEdge = Color.FromArgb(30, 0, 0, 0);
                t.ShadowStrength = 22;
            }
            t.AccentHover = Gfx.Blend(t.Accent, t.Chrome, 0.90f);
            t.AccentPressed = Gfx.Blend(t.Accent, t.Chrome, 0.80f);
            t.OverlayAccent = PaletteColor(palette, 2, Rgb(0x4C, 0xC2, 0xFF));
            return t;
        }

        static Color Rgb(int r, int g, int b) { return Color.FromArgb(r, g, b); }

        static bool ReadDarkMode()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    if (v is int) return (int)v == 0;
                }
            }
            catch (Exception) { }
            return false;
        }

        static byte[] ReadAccentPalette()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                {
                    var p = k == null ? null : k.GetValue("AccentPalette") as byte[];
                    if (p != null && p.Length >= 32) return p;
                }
            }
            catch (Exception) { }
            return null;
        }

        // AccentPalette holds 8 RGBA colors: 0-2 lighter shades, 3 the accent, 4-6 darker shades.
        static Color PaletteColor(byte[] p, int index, Color fallback)
        {
            if (p == null) return fallback;
            return Color.FromArgb(p[index * 4], p[index * 4 + 1], p[index * 4 + 2]);
        }

        static string Pick(params string[] names)
        {
            foreach (var n in names)
            {
                try { using (new FontFamily(n)) return n; }
                catch (ArgumentException) { }
            }
            return "Segoe UI";
        }
    }

    internal static class Gfx
    {
        public const System.Windows.Forms.TextFormatFlags Center =
            System.Windows.Forms.TextFormatFlags.HorizontalCenter | System.Windows.Forms.TextFormatFlags.VerticalCenter |
            System.Windows.Forms.TextFormatFlags.SingleLine | System.Windows.Forms.TextFormatFlags.NoPadding |
            System.Windows.Forms.TextFormatFlags.NoPrefix;

        public const System.Windows.Forms.TextFormatFlags Left =
            System.Windows.Forms.TextFormatFlags.Left | System.Windows.Forms.TextFormatFlags.VerticalCenter |
            System.Windows.Forms.TextFormatFlags.SingleLine | System.Windows.Forms.TextFormatFlags.NoPadding |
            System.Windows.Forms.TextFormatFlags.NoPrefix;

        public static Color Blend(Color a, Color b, float weightOfA)
        {
            float w = Math.Max(0f, Math.Min(1f, weightOfA));
            return Color.FromArgb(
                (int)Math.Round(a.R * w + b.R * (1 - w)),
                (int)Math.Round(a.G * w + b.G * (1 - w)),
                (int)Math.Round(a.B * w + b.B * (1 - w)));
        }

        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRound(Graphics g, RectangleF r, float radius, Color color)
        {
            var sm = g.SmoothingMode;
            var po = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (var path = RoundRect(r, radius))
            using (var brush = new SolidBrush(color))
                g.FillPath(brush, path);
            g.SmoothingMode = sm;
            g.PixelOffsetMode = po;
        }

        public static void StrokeRound(Graphics g, RectangleF r, float radius, Color color)
        {
            var sm = g.SmoothingMode;
            var po = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            var inner = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
            using (var path = RoundRect(inner, radius))
            using (var pen = new Pen(color, 1f))
                g.DrawPath(pen, path);
            g.SmoothingMode = sm;
            g.PixelOffsetMode = po;
        }

        /// <summary>Fills a frame of the given thickness just inside a rectangle.</summary>
        public static void FillFrameInside(Graphics g, Brush b, Rectangle r, int t)
        {
            if (r.Width <= 2 * t || r.Height <= 2 * t) { g.FillRectangle(b, r); return; }
            g.FillRectangle(b, r.X, r.Y, r.Width, t);
            g.FillRectangle(b, r.X, r.Bottom - t, r.Width, t);
            g.FillRectangle(b, r.X, r.Y + t, t, r.Height - 2 * t);
            g.FillRectangle(b, r.Right - t, r.Y + t, t, r.Height - 2 * t);
        }

        /// <summary>Fills a frame of the given thickness just outside a rectangle.</summary>
        public static void FillFrameOutside(Graphics g, Brush b, Rectangle r, int t)
        {
            g.FillRectangle(b, r.X - t, r.Y - t, r.Width + 2 * t, t);
            g.FillRectangle(b, r.X - t, r.Bottom, r.Width + 2 * t, t);
            g.FillRectangle(b, r.X - t, r.Y, t, r.Height);
            g.FillRectangle(b, r.Right, r.Y, t, r.Height);
        }

        public static bool HasArea(Rectangle r) { return r.Width > 0 && r.Height > 0; }
    }
}
