using System;
using System.Drawing;
using System.Windows.Forms;

namespace Cut
{
    internal sealed class ResizeDialog : Form
    {
        readonly Size source;
        readonly Theme theme;
        readonly float scale;
        readonly NumericUpDown width, height, horizontal, vertical;
        readonly CheckBox linked;
        readonly Label output;
        readonly Button apply;
        bool updating;
        public ResizePlan Plan { get; private set; }

        public ResizeDialog(Size source, Theme theme, float scale, Font font)
        {
            this.source = source;
            this.theme = theme;
            this.scale = scale;
            Text = "Resize and skew";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            MaximizeBox = MinimizeBox = ShowInTaskbar = ShowIcon = false;
            BackColor = theme.Chrome;
            ForeColor = theme.Text;
            Font = font;
            ClientSize = new Size(S(360), S(312));

            width = Field("Width (%)", 22, 18, 1, 1000, 100);
            height = Field("Height (%)", 190, 18, 1, 1000, 100);
            linked = new CheckBox { Text = "Keep proportions", Checked = true, AutoSize = true,
                                    Location = new Point(S(22), S(84)) };
            Controls.Add(linked);
            horizontal = Field("Horizontal skew (°)", 22, 126, -60, 60, 0);
            vertical = Field("Vertical skew (°)", 190, 126, -60, 60, 0);
            output = Caption("", 22, 200, 320);
            apply = ActionButton("Apply", 146, DialogResult.OK);
            AcceptButton = apply;
            CancelButton = ActionButton("Cancel", 246, DialogResult.Cancel);
            foreach (var f in new[] { width, height, horizontal, vertical }) f.ValueChanged += UpdatePlan;
            linked.CheckedChanged += UpdatePlan;
            UpdatePlan(this, EventArgs.Empty);
        }

        int S(int n) { return (int)Math.Round(n * scale); }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetDwmInt(Handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, theme.Dark ? 1 : 0);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (DialogResult == DialogResult.OK)
            {
                // Commit typed values even when Enter was pressed inside a number box.
                UpdatePlan(height.ContainsFocus ? height : width, EventArgs.Empty);
                if (!Plan.Valid) e.Cancel = true;
                else if (Plan.Output == source && horizontal.Value == 0 && vertical.Value == 0)
                    DialogResult = DialogResult.Cancel;
            }
            base.OnFormClosing(e);
        }

        Label Caption(string text, int x, int y, int w)
        {
            var label = new Label { Text = text, Bounds = new Rectangle(S(x), S(y), S(w), S(26)) };
            Controls.Add(label);
            return label;
        }

        NumericUpDown Field(string title, int x, int y, int min, int max, int value)
        {
            Caption(title, x, y, 154);
            var field = new NumericUpDown { Minimum = min, Maximum = max, Value = value, AccessibleName = title,
                BackColor = theme.MenuBg, ForeColor = theme.Text, BorderStyle = BorderStyle.FixedSingle,
                Bounds = new Rectangle(S(x), S(y + 26), S(148), S(30)) };
            field.Enter += (o, e) => field.Select(0, field.Text.Length);
            Controls.Add(field);
            return field;
        }

        Button ActionButton(string text, int x, DialogResult result)
        {
            bool primary = result == DialogResult.OK;
            var button = new Button { Text = text, DialogResult = result, FlatStyle = FlatStyle.Flat,
                Bounds = new Rectangle(S(x), S(258), S(92), S(34)),
                BackColor = primary ? theme.Accent : theme.MenuBg, ForeColor = primary ? theme.OnAccent : theme.Text };
            button.FlatAppearance.BorderSize = primary ? 0 : 1;
            button.FlatAppearance.BorderColor = theme.MenuBorder;
            Controls.Add(button);
            return button;
        }

        void UpdatePlan(object sender, EventArgs e)
        {
            if (updating) return;
            updating = true;
            try
            {
                if (linked.Checked)
                {
                    if (sender == height) width.Value = height.Value;
                    else height.Value = width.Value;
                }
                Plan = new ResizePlan(source, (int)width.Value, (int)height.Value,
                                      (int)horizontal.Value, (int)vertical.Value);
                output.Text = Plan.Valid ? Plan.Output.Width + " × " + Plan.Output.Height + " px" :
                              "Choose a smaller size or skew.";
                output.ForeColor = Plan.Valid ? theme.SubText : theme.Text;
                apply.Enabled = Plan.Valid;
            }
            finally { updating = false; }
        }
    }
}
