using System;
using System.Drawing;
using System.Windows.Forms;

namespace Cut
{
    /// <summary>Flat Windows 11 style renderer for the drop-down menus.</summary>
    internal sealed class MenuRenderer : ToolStripRenderer, IDisposable
    {
        public Theme T;
        readonly float s;
        readonly Font checkFont;

        public MenuRenderer(Theme theme, float scale)
        {
            T = theme;
            s = scale;
            checkFont = new Font(Theme.IconFamily, 12f * scale, GraphicsUnit.Pixel);
        }

        public void Dispose() { checkFont.Dispose(); }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (var b = new SolidBrush(T.MenuBg)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (Native.IsWin11) return;   // DWM draws the rounded border and shadow
            using (var p = new Pen(T.MenuBorder))
                e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            int inset = (int)Math.Round(4 * s);
            var r = new Rectangle(inset, 0, e.Item.Width - inset * 2, e.Item.Height);
            Gfx.FillRound(e.Graphics, r, 4 * s, T.MenuHover);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? T.Text : T.Disabled;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = T.SubText;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            TextRenderer.DrawText(e.Graphics, "", checkFont, e.ImageRectangle, T.Text, Gfx.Center);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            int inset = (int)Math.Round(4 * s);
            using (var b = new SolidBrush(T.Divider))
                e.Graphics.FillRectangle(b, inset, y, e.Item.Width - inset * 2, Math.Max(1, (int)s));
        }
    }

    /// <summary>Small "Capturing in 3" pill shown during a delayed capture. Click it to cancel.</summary>
    internal sealed class CountdownPill : Form
    {
        readonly Theme theme;
        readonly float s;
        readonly Font textFont, smallFont, iconFont;
        int seconds;

        public bool Cancelled { get; private set; }

        public CountdownPill(Theme theme, int seconds)
        {
            this.theme = theme;
            this.seconds = seconds;
            Point cursor = Cursor.Position;
            s = Native.DpiForPoint(cursor) / 96f;
            textFont = new Font(Theme.UiFamily, 14f * s, GraphicsUnit.Pixel);
            smallFont = new Font(Theme.UiFamily, 12f * s, GraphicsUnit.Pixel);
            iconFont = new Font(Theme.IconFamily, 20f * s, GraphicsUnit.Pixel);

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            Text = "Cut";
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);

            Rectangle wa = Screen.FromPoint(cursor).WorkingArea;
            var size = new Size(S(236), S(58));
            Bounds = new Rectangle(wa.X + (wa.Width - size.Width) / 2, wa.Bottom - size.Height - S(36), size.Width, size.Height);
        }

        int S(float v) { return (int)Math.Round(v * s); }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetDwmInt(Handle, Native.DWMWA_TRANSITIONS_FORCEDISABLED, 1);
            if (Native.IsWin11) Native.SetDwmInt(Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, Native.DWMWCP_ROUND);
        }

        public void SetSeconds(int value)
        {
            if (value == seconds) return;
            seconds = value;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(theme.MenuBg);
            if (!Native.IsWin11)
                using (var p = new Pen(theme.MenuBorder)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);

            var icon = new Rectangle(S(14), 0, S(28), Height);
            TextRenderer.DrawText(g, "", iconFont, icon, theme.Accent, Gfx.Center);
            int x = icon.Right + S(12);
            int lineH = Height / 2;
            TextRenderer.DrawText(g, "Capturing in " + seconds + "…", textFont,
                new Rectangle(x, S(9), Width - x - S(12), lineH - S(7)), theme.Text, Gfx.Left);
            TextRenderer.DrawText(g, "Click here to cancel", smallFont,
                new Rectangle(x, lineH, Width - x - S(12), lineH - S(9)), theme.SubText, Gfx.Left);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Cancelled = true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                textFont.Dispose();
                smallFont.Dispose();
                iconFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
