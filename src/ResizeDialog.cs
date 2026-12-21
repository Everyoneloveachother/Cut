using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Cut
{
    // The preview uses a bounded copy of the capture. Only Apply renders the full image.
    internal sealed class ResizeDialog : Form
    {
        readonly Size source;
        readonly Theme theme;
        readonly float scale;
        readonly NumberField width, height, horizontal, vertical, rotation;
        readonly NumberField[] fields;
        readonly CheckBox linked;
        readonly Label output;
        readonly Button apply;
        readonly Canvas canvas;
        bool updating;
        public ResizePlan Plan { get; private set; }

        public ResizeDialog(Size source, Bitmap sample, Theme theme, float scale, Font font)
        {
            this.source = source;
            this.theme = theme;
            Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
            this.scale = Math.Min(scale, Math.Min((work.Width - 36) / 796f, (work.Height - 72) / 454f));
            Text = "Transform";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            MaximizeBox = MinimizeBox = ShowInTaskbar = ShowIcon = false;
            BackColor = theme.Chrome;
            ForeColor = theme.Text;
            Font = font;
            ClientSize = new Size(S(796), S(454));
            canvas = new Canvas(this, sample) { Bounds = new Rectangle(0, 0, S(468), ClientSize.Height) };
            Controls.Add(canvas);
            width = Field("Width", 17, 1, 1000, 100, "%");
            height = Field("Height", 76, 1, 1000, 100, "%");
            linked = new CheckBox { Text = "Keep proportions", Checked = true, AutoSize = true,
                                    Location = new Point(S(492), S(136)) };
            Controls.Add(linked);
            horizontal = Field("Horizontal skew", 179, -60, 60, 0, "°");
            vertical = Field("Vertical skew", 238, -60, 60, 0, "°");
            rotation = Field("Rotation", 306, -180, 180, 0, "°");
            output = new Label { Parent = canvas, ForeColor = theme.SubText, BackColor = theme.Canvas,
                TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(0, S(412), canvas.Width, S(26)) };
            var reset = ActionButton("Reset", 490, DialogResult.None, 68);
            reset.Click += (o, e) => ResetValues();
            CancelButton = ActionButton("Cancel", 590, DialogResult.Cancel, 84);
            apply = ActionButton("Apply", 684, DialogResult.OK, 88);
            AcceptButton = apply;
            fields = new[] { width, height, horizontal, vertical, rotation };
            foreach (var f in fields) f.ValueChanged += UpdatePlan;
            linked.CheckedChanged += UpdatePlan;
            UpdatePlan(this, EventArgs.Empty);
        }

        int S(int n) { return (int)Math.Round(n * scale); }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetDwmInt(Handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, theme.Dark ? 1 : 0);
            Native.SetDwmInt(Handle, Native.DWMWA_CAPTION_COLOR, Native.ColorRef(theme.Chrome));
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (DialogResult == DialogResult.OK)
            {
                if (Plan == null || !Plan.Valid) e.Cancel = true;
                else if (Plan.Unchanged) DialogResult = DialogResult.Cancel;
            }
            base.OnFormClosing(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(theme.Divider))
            {
                e.Graphics.DrawLine(pen, S(468), 0, S(468), ClientSize.Height);
                e.Graphics.DrawLine(pen, S(492), S(380), S(772), S(380));
            }
        }

        NumberField Field(string name, int y, int min, int max, int initial, string unit)
        {
            Controls.Add(new Label { Text = name, TextAlign = ContentAlignment.MiddleLeft,
                Bounds = new Rectangle(S(490), S(y), S(166), S(24)) });
            var number = new NumberField(min, max, initial) {
                AccessibleName = name, TextAlign = HorizontalAlignment.Right, BorderStyle = BorderStyle.None,
                BackColor = theme.Chrome, ForeColor = theme.Text, Bounds = new Rectangle(S(679), S(y + 2), S(66), S(24)) };
            number.Enter += (o,e) => number.SelectAll();
            Controls.Add(number);
            Controls.Add(new Label { Text = unit, ForeColor = theme.SubText, TextAlign = ContentAlignment.MiddleLeft,
                Bounds = new Rectangle(S(750), S(y), S(28), S(24)) });
            Controls.Add(new Slider(this, number, initial) {
                Bounds = new Rectangle(S(491), S(y + 25), S(282), S(26)), AccessibleName = name });
            return number;
        }

        Button ActionButton(string text, int x, DialogResult result, int w)
        {
            bool primary = result == DialogResult.OK;
            var button = new Button { Text = text, DialogResult = result, FlatStyle = FlatStyle.Flat,
                Bounds = new Rectangle(S(x), S(399), S(w), S(34)),
                BackColor = primary ? theme.Accent : theme.Chrome, ForeColor = primary ? theme.OnAccent : theme.Text };
            button.FlatAppearance.BorderSize = result == DialogResult.Cancel ? 1 : 0;
            button.FlatAppearance.BorderColor = theme.MenuBorder;
            Controls.Add(button);
            return button;
        }

        internal void ResetValues()
        {
            updating = true;
            width.Value = height.Value = 100;
            horizontal.Value = vertical.Value = rotation.Value = 0;
            linked.Checked = true;
            updating = false;
            UpdatePlan(this, EventArgs.Empty);
        }

        void UpdatePlan(object sender, EventArgs e)
        {
            if (updating) return;
            updating = true;
            try
            {
                if (linked.Checked)
                {
                    if (sender == height && height.IsValid) width.Value = height.Value;
                    else if ((sender == width || sender == linked) && width.IsValid) height.Value = width.Value;
                }
                foreach (var f in fields)
                {
                    if (f.IsValid) continue;
                    Plan = null;
                    apply.Enabled = false;
                    output.Text = f.AccessibleName + " needs a whole number from " + f.Minimum + " to " + f.Maximum;
                    canvas.Invalidate();
                    return;
                }
                Plan = new ResizePlan(source, width.Value, height.Value, horizontal.Value, vertical.Value, rotation.Value);
                output.Text = Plan.Valid ? Plan.Output.Width + " × " + Plan.Output.Height + " px" :
                              "Reduce the size or skew to apply";
                apply.Enabled = Plan.Valid;
                canvas.Invalidate();
            }
            finally { updating = false; }
        }

        internal sealed class NumberField : TextBox
        {
            public int Minimum { get; private set; }
            public int Maximum { get; private set; }
            public bool IsValid { get; private set; }
            public event EventHandler ValueChanged;
            int value;
            bool writing;

            public NumberField(int min, int max, int initial)
            {
                Minimum = min;
                Maximum = max;
                MaxLength = 32;
                Value = initial;
            }

            public int Value
            {
                get { return value; }
                set { Set(value, true); }
            }

            void Set(int next, bool refresh)
            {
                next = Math.Max(Minimum, Math.Min(Maximum, next));
                bool changed = !IsValid || value != next;
                IsValid = true;
                value = next;
                if (refresh)
                {
                    writing = true;
                    Text = value.ToString();
                    writing = false;
                }
                if (changed && ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }

            protected override void OnTextChanged(EventArgs e)
            {
                base.OnTextChanged(e);
                if (writing) return;
                int n;
                if (int.TryParse(Text, out n) && n >= Minimum && n <= Maximum) Set(n, false);
                else if (IsValid)
                {
                    IsValid = false;
                    if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
                }
            }

            protected override void OnLeave(EventArgs e)
            {
                if (IsValid) Set(value, true);
                base.OnLeave(e);
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
                {
                    Value += (e.KeyCode == Keys.Up ? 1 : -1) * (e.Shift ? 10 : 1);
                    SelectAll();
                    e.SuppressKeyPress = true;
                    return;
                }
                base.OnKeyDown(e);
            }
        }

        // Map 100% to the midpoint, leaving room for fine changes near actual size.
        internal sealed class Slider : Control
        {
            readonly ResizeDialog owner;
            readonly NumberField field;
            readonly int initial;

            public Slider(ResizeDialog owner, NumberField field, int initial)
            {
                this.owner = owner;
                this.field = field;
                this.initial = initial;
                TabStop = false;
                DoubleBuffered = true;
                Cursor = Cursors.Hand;
                field.ValueChanged += (o,e) => Invalidate();
            }

            double Fraction(double value)
            {
                if (initial == 100)
                    return value <= 100 ? (value - 1) / 198 : 0.5 + Math.Log10(value / 100) * 0.5;
                return (value - (double)field.Minimum) / (double)(field.Maximum - field.Minimum);
            }

            public void Slide(int x)
            {
                int inset = owner.S(9);
                double f = Math.Max(0, Math.Min(1, (x - inset) / (double)Math.Max(1, Width - 2 * inset)));
                double value = initial == 100 ? (f <= 0.5 ? 1 + f * 198 : 100 * Math.Pow(10, (f - 0.5) * 2)) :
                    (double)field.Minimum + f * (double)(field.Maximum - field.Minimum);
                field.Value = Math.Abs(f - 0.5) < 0.009 ? initial : (int)Math.Round(value);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button == MouseButtons.Left) { Capture = true; Slide(e.X); }
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (Capture && e.Button == MouseButtons.Left) Slide(e.X);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (e.Button == MouseButtons.Left) { Slide(e.X); Capture = false; }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                var t = owner.theme;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int x = owner.S(9), y = Height / 2, r = owner.S(6);
                int pos = x + (int)Math.Round((Width - 2*x) * Fraction((double)field.Value));
                using (var line = new Pen(t.MenuBorder, owner.S(3)))
                using (var active = new Pen(t.Accent, owner.S(3)))
                using (var fill = new SolidBrush(t.Chrome))
                {
                    line.StartCap = line.EndCap = active.StartCap = active.EndCap = LineCap.Round;
                    g.DrawLine(line, x, y, Width - x, y);
                    g.DrawLine(active, initial == 100 ? x : Width / 2, y, pos, y);
                    g.FillEllipse(fill, pos - r, y - r, 2*r, 2*r);
                    active.Width = owner.S(2);
                    g.DrawEllipse(active, pos - r, y - r, 2*r, 2*r);
                }
            }
        }

        internal sealed class Canvas : Control
        {
            readonly ResizeDialog owner;
            readonly Bitmap sample;
            bool turning;
            double offset;
            public Canvas(ResizeDialog owner, Bitmap sample)
            {
                this.owner = owner;
                this.sample = sample;
                DoubleBuffered = true;
                BackColor = owner.theme.Canvas;
                Cursor = Cursors.Hand;
                TabStop = false;
                AccessibleName = "Drag to rotate the picture";
            }

            Point Center { get { return new Point(Width / 2, Height / 2 - owner.S(10)); } }

            double Angle(Point p)
            {
                return Math.Atan2(p.Y - Center.Y, p.X - Center.X) * 180 / Math.PI;
            }

            public void Turn(Point p, bool snap)
            {
                double a = Angle(p) - offset;
                if (snap) a = Math.Round(a / 15) * 15;
                a = Math.Round(a);
                while (a > 180) a -= 360;
                while (a < -180) a += 360;
                owner.rotation.Value = (int)a;
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left) return;
                offset = Angle(e.Location) - (double)owner.rotation.Value;
                turning = Capture = true;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (turning) Turn(e.Location, (ModifierKeys & Keys.Shift) != 0);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (turning) Turn(e.Location, (ModifierKeys & Keys.Shift) != 0);
                turning = Capture = false;
            }

            protected override void OnMouseCaptureChanged(EventArgs e)
            {
                base.OnMouseCaptureChanged(e);
                if (!Capture) turning = false;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var plan = owner.Plan;
                if (plan == null || !plan.Valid) return;
                var g = e.Graphics;
                var t = owner.theme;
                var output = plan.Output;
                float maxW = Width - owner.S(52), maxH = Height - owner.S(110);
                var original = owner.source;
                float fit = Math.Min(maxW / original.Width, maxH / original.Height);
                float k = Math.Min(fit * 0.78f, Math.Min(maxW / output.Width, maxH / output.Height));
                float w = Math.Max(1, output.Width * k), h = Math.Max(1, output.Height * k);
                var box = new RectangleF(Center.X - w / 2, Center.Y - h / 2, w, h);
                using (var border = new Pen(t.MenuBorder))
                    g.DrawRectangle(border, box.X-1, box.Y-1, box.Width+2, box.Height+2);
                plan.Preview(g, sample, box);
                var caption = new Rectangle(0, 0, Width, owner.S(44));
                TextRenderer.DrawText(g, "Drag to rotate", Font, caption, t.SubText, Gfx.Center);
            }
        }
    }
}
