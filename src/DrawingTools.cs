using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Cut
{
    internal sealed partial class MainForm
    {
        static readonly string[] ToolNames = { "Pen", "Arrow", "Line", "Rectangle", "Curve", "Text", "Pick color" };
        const string ToolKeys = "PALRBTI";
        DrawingTool tool, previousTool;
        bool fine;
        int sizeIndex = 1;
        static readonly float[] Weights = { 2f, 3.5f, 6f };
        static readonly float[] TypeSizes = { 14f, 18f, 26f };
        Color sampled;
        TextBox labelBox;
        PointF labelStart;
        float labelSize;

        Color Swatch(int i) { return i < PenColors.Length ? PenColors[i] : sampled; }
        static string Hex(Color c) { return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B); }

        void BuildToolMenu()
        {
            toolMenu = NewMenu();
            for (int i = 0; i < ToolNames.Length; i++)
            {
                DrawingTool choice = (DrawingTool)i;
                AddItem(toolMenu, ToolNames[i], () => tool == choice, () => SelectTool(choice))
                    .ShortcutKeyDisplayString = ToolKeys[i].ToString();
            }
            toolMenu.Items.Add(new ToolStripSeparator { AutoSize = false, Height = S(9) });
            AddItem(toolMenu, "Fine lines (1 px)", () => fine, () => { fine = !fine; Invalidate(); });
            colorMenu = NewMenu();
            colorMenu.ShowCheckMargin = false;
            var row = new Palette(this);
            var host = new ToolStripControlHost(row) { AutoSize = false, Margin = Padding.Empty };
            colorMenu.Items.Add(host);
            colorMenu.Opening += (o, e) =>
            {
                host.Size = row.Prepare();
                row.Invalidate();
            };
            colorMenu.Items.Add(new ToolStripSeparator { AutoSize = false, Height = S(9) });
            AddItem(colorMenu, "Pick color", null, () => SelectTool(DrawingTool.Picker)).ShortcutKeyDisplayString = "I";
        }

        sealed class Palette : Control
        {
            readonly MainForm owner;
            int hover = -1, count, cell, inset;
            public Palette(MainForm owner)
            {
                this.owner = owner;
                DoubleBuffered = true;
                AccessibleName = "Drawing colors";
            }

            public Size Prepare()
            {
                hover = -1;
                BackColor = owner.theme.MenuBg;
                Color extra = owner.sampled;
                count = PenColors.Length + (extra.IsEmpty ? 0 : 1);
                cell = owner.S(33);
                inset = owner.S(8);
                return new Size(2 * inset + count * cell, owner.S(81));
            }

            int Index(int x)
            {
                if (cell == 0 || x < inset || x >= inset + count * cell) return -1;
                return (x - inset) / cell;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                int index = e.Y < owner.S(42) ? Index(e.X) : -1;
                if (index != hover) { hover = index; Invalidate(); }
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                hover = -1;
                Invalidate();
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                int index = Index(e.X);
                if (e.Button != MouseButtons.Left || index < 0) return;
                if (e.Y >= owner.S(42))
                {
                    owner.sizeIndex = Math.Min(2, (e.X - inset) * 3 / (cell * count));
                    if (owner.tool != DrawingTool.Text) owner.fine = false;
                    owner.Invalidate();
                }
                else owner.ChooseColor(index);
                owner.colorMenu.Close();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                int w = cell * count / 3;
                var theme = owner.theme;
                for (int i = 0; i < 3; i++)
                {
                    var b = new Rectangle(inset + i * w, owner.S(43), w - owner.S(2), owner.S(31));
                    bool chosen = owner.sizeIndex == i && (!owner.fine || owner.tool == DrawingTool.Text);
                    Gfx.FillRound(e.Graphics, b, owner.S(5),
                        chosen ? Gfx.Blend(theme.Accent, theme.MenuBg, 0.13f) : theme.MenuHover);
                    var fg = chosen ? theme.Accent : theme.SubText;
                    var caption = b;
                    caption.Width = w / 2;
                    PaintText(e.Graphics, new[] { "S", "M", "L" }[i], owner.smallFont, caption, fg);
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var pen = new Pen(fg, Weights[i] * owner.s) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        e.Graphics.DrawLine(pen, b.X + w / 2, b.Y + b.Height / 2, b.Right - owner.S(12), b.Y + b.Height / 2);
                }
                for (int i = 0; i < count; i++)
                {
                    int d = owner.S(17);
                    var dot = new Rectangle(inset + cell * i + (cell - d) / 2, (owner.S(42) - d) / 2, d, d);
                    DrawColor(e.Graphics, dot, owner.Swatch(i), owner.theme.Text);
                    if (i == hover || i == owner.penColor)
                    {
                        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                        using (var ring = new Pen(i == owner.penColor ? owner.theme.Text : owner.theme.SubText, owner.s * 1.5f))
                            e.Graphics.DrawEllipse(ring, Rectangle.Inflate(dot, owner.S(3), owner.S(3)));
                    }
                }
            }
        }

        void ChooseColor(int index)
        {
            penColor = index;
            if (tool == DrawingTool.Picker) SelectTool(previousTool);
            Invalidate();
        }

        static void DrawColor(Graphics g, Rectangle r, Color color, Color border)
        {
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(color)) g.FillEllipse(brush, r);
            using (var pen = new Pen(Color.FromArgb(52, border))) g.DrawEllipse(pen, r);
            g.Restore(state);
        }

        void DrawTool(Graphics g, Rectangle r, Color color)
        {
            var state = g.Save();
            g.TranslateTransform(r.X, r.Y);
            g.ScaleTransform(r.Width / 16f, r.Height / 16f);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(color, 1.35f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                switch (tool)
                {
                    case DrawingTool.Arrow:
                        g.DrawLine(pen, 2, 14, 14, 2);
                        g.DrawLines(pen, new[] { new Point(6,2), new Point(14,2), new Point(14,10) });
                        break;
                    case DrawingTool.Line: g.DrawLine(pen, 2, 14, 14, 2); break;
                    case DrawingTool.Rectangle: g.DrawRectangle(pen, 1, 3, 14, 10); break;
                    case DrawingTool.Curve: g.DrawBezier(pen, 1, 13, 10, 13, 6, 3, 15, 3); break;
                    case DrawingTool.Text:
                        g.DrawLine(pen, 2, 2, 14, 2);
                        g.DrawLine(pen, 8, 2, 8, 14);
                        g.DrawLine(pen, 5, 14, 11, 14);
                        break;
                    case DrawingTool.Picker:
                        g.DrawLines(pen, new[] { new Point(7,6), new Point(2,11), new Point(1,15), new Point(5,14), new Point(10,9) });
                        g.DrawLine(pen, 6, 5, 11, 10);
                        pen.Width = 3.4f;
                        g.DrawLine(pen, 10, 6, 13, 3);
                        break;
                }
            }
            g.Restore(state);
        }

        void SelectTool(DrawingTool choice)
        {
            if (image == null || cropping) return;
            if (!annotating) ToggleAnnotation();
            FinishLabel(true);
            EndStroke();
            ClearSelection();
            if (choice == DrawingTool.Picker && tool != DrawingTool.Picker) previousTool = tool;
            tool = choice;
            SetHot(null);
            DismissToast();
            LayoutButtons();
            Invalidate();
        }

        string DrawingHint()
        {
            if (tool == DrawingTool.Curve && selectedMark >= 0) return "Drag a point to bend";
            switch (tool)
            {
                case DrawingTool.Picker: return "Click a pixel to copy its HEX color";
                case DrawingTool.Text: return labelBox == null ? "Click to edit   ·   Drag to move" : "Enter to place   ·   Esc to cancel";
                case DrawingTool.Curve: return "Draw a line, then drag its points";
                case DrawingTool.Rectangle: return "Hold Shift during drag for a square";
                case DrawingTool.Arrow:
                case DrawingTool.Line: return "Hold Shift during drag to snap";
                default: return "";
            }
        }

        void PickColor(PointF point)
        {
            int x = Limit((int)point.X, 0, image.Width - 1);
            int y = Limit((int)point.Y, 0, image.Height - 1);
            sampled = ink.Sample(image, x, y);
            penColor = PenColors.Length;
            SelectTool(previousTool);
            try
            {
                // Picking alone leaves HEX on the clipboard. Pending artwork still copies on Done.
#if SELFTEST
                if (testClipboard != null) testClipboard(Hex(sampled));
                else
#endif
                    Clipboard.SetDataObject(Hex(sampled), true, 10, 50);
                ShowToast(Hex(sampled) + " copied", true);
            }
            catch (Exception) { ShowToast(Hex(sampled) + " selected · clipboard busy", false); }
        }

        void StartLabel(Point point, PointF source, float scale, int index = -1)
        {
            labelStart = source;
            labelIndex = index;
            var existing = index >= 0 ? ink[index] : null;
            labelSize = existing == null ? Math.Max(3, TypeSizes[sizeIndex] * s / scale) : existing.Width;
            Color color = existing == null ? Swatch(penColor) : existing.Color;
            labelBox = new TextBox {
                BorderStyle = BorderStyle.FixedSingle, MaxLength = 256,
                Font = new Font(Theme.UiSemibold, Math.Min(S(40), Math.Max(S(12), labelSize * scale)), GraphicsUnit.Pixel),
                ForeColor = color, BackColor = color.GetBrightness() > 0.48f ? Color.FromArgb(30, 30, 30) : Color.White,
                Width = Math.Min(S(300), Math.Max(S(105), ClientSize.Width - point.X - S(20))),
                AccessibleName = "Annotation text"
            };
            if (existing != null) labelBox.Text = existing.Text;
            var visible = Rectangle.Intersect(ImageRect(), PreviewArea());
            labelBox.Left = Limit(Math.Min(point.X, visible.Right - labelBox.Width), S(8), ClientSize.Width - labelBox.Width - S(8));
            labelBox.Top = Limit(Math.Min(point.Y, visible.Bottom - labelBox.Height), ToolbarHeight + TabsHeight + S(4), ClientSize.Height - labelBox.Height - S(6));
            Controls.Add(labelBox);
            labelBox.Focus();
            if (existing != null) labelBox.SelectAll();
            Invalidate();
        }

        void FinishLabel(bool keep)
        {
            if (labelBox == null) return;
            var box = labelBox;
            labelBox = null;
            int index = labelIndex;
            labelIndex = -1;
            string text = string.IsNullOrWhiteSpace(box.Text) ? "" : box.Text;
            if (keep && text != (index >= 0 ? ink[index].Text : ""))
            {
                var label = new Ink.Stroke { Tool = DrawingTool.Text, Color = box.ForeColor,
                                             Width = labelSize, Start = labelStart };
                label.SetText(text, image.Size);
                selectedMark = index >= 0 ? index : ink.Length;
                edits.Replace(selectedMark, label);
                EditChanged();
            }
            Font font = box.Font;
            box.Dispose();
            font.Dispose();
            Invalidate();
        }

        void StartMark(Point point)
        {
            DismissToast();
            Rectangle r = ImageRect();
            float scale = Math.Max((float)r.Width / image.Width, (float)r.Height / image.Height);
            PointF source = InkPoint(point, r);
            if (GrabMark(point, r)) return;
            if (tool == DrawingTool.Picker) { PickColor(source); return; }
            if (tool == DrawingTool.Text) { StartLabel(point, source, scale); return; }
            if (fine) source = PixelCenter(source);
            ink.Begin(source, Swatch(penColor), fine ? 1f : Math.Max(1f, Weights[sizeIndex] * s / scale), tool);
            Capture = true;
            Invalidate();
        }

        static PointF PixelCenter(PointF p)
        {
            return new PointF((float)Math.Floor(p.X) + 0.5f, (float)Math.Floor(p.Y) + 0.5f);
        }

    }
}
