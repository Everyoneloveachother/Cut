using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

namespace Cut
{
    internal sealed partial class MainForm : Form
    {
        enum Cmd { SelectArea, Place, CancelArea, CutArea, PasteArea, New, Mode, Delay, Edit, Annotate, Done, CancelInk, Tool, Swatch, Undo, Redo, ApplyCrop, CancelCrop, Copy, Save, More, Minus, Fit, Plus }

        sealed class ToolButton
        {
            public Cmd Cmd;
            public char Glyph;
            public bool Footer;
            public string Label;
            public bool Chevron, Primary, Right, Enabled = true;
            public Rectangle Bounds;
        }

        static readonly int[] Delays = { 0, 3, 5, 10 };
        static readonly Color[] PenColors = {
            Color.FromArgb(230, 46, 59), Color.FromArgb(255, 189, 0), Color.FromArgb(0, 166, 92),
            Color.FromArgb(33, 110, 242), Color.Black, Color.White
        };
        Ink ink { get { return edits.Ink; } }
        bool annotating, editsPending;
        int penColor;

        readonly Settings settings;
        Theme theme;
        float s = 1f;
        Font uiFont, smallFont, titleFont, iconFont, chevronFont, bigIconFont, toastIconFont;

        readonly List<ToolButton> buttons = new List<ToolButton>();
        ToolButton hot, pressed, menuOwner, menuClosedFor;
        int menuClosedAt;
        MenuRenderer menuRenderer;
        ContextMenuStrip modeMenu, delayMenu, editMenu, moreMenu, toolMenu, colorMenu;
        ToolStripMenuItem allScreensItem, undoItem, redoItem;

        readonly ToolTip tip;
        readonly Timer tipTimer;
        string tipText;

        Bitmap image { get { return edits.Image; } }
        DateTime imageTime;
        string dragTempPath;
        Bitmap preview;
        Size previewSize;
        bool previewHQ, resizing;
        bool dragCandidate;
        Point dragStart;

        string toastText;
        bool toastOk;
        int toastStart;
        float toastAlpha;
        readonly Timer toastTimer;

        bool capturing, startHidden, showNoActivate;

        public MainForm(Settings settings, string[] files = null, string folder = null)
        {
            this.settings = settings;
            theme = Theme.Load();
            Text = "Cut 1.4";
            AllowDrop = true;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            try
            {
                using (var st = typeof(MainForm).Assembly.GetManifestResourceStream("Cut.app.ico"))
                    if (st != null) Icon = new Icon(st);
            }
            catch (Exception) { }

            // Reuse one back buffer for painting instead of allocating a new one every frame.
            Rectangle vs = SystemInformation.VirtualScreen;
            BufferedGraphicsManager.Current.MaximumBuffer = new Size(vs.Width + 1, vs.Height + 1);

            buttons.Add(new ToolButton { Cmd = Cmd.New, Glyph = '', Label = "New", Primary = true });
            buttons.Add(new ToolButton { Cmd = Cmd.Mode, Chevron = true });
            buttons.Add(new ToolButton { Cmd = Cmd.Delay, Glyph = '', Chevron = true });
            buttons.Add(new ToolButton { Cmd = Cmd.Done, Glyph = '\uE73E', Label = "Done", Primary = true });
            buttons.Add(new ToolButton { Cmd = Cmd.CancelInk, Glyph = '\uE711', Label = "Cancel" });
            buttons.Add(new ToolButton { Cmd = Cmd.Tool, Chevron = true, Glyph = '\uE70F' });
            buttons.Add(new ToolButton { Cmd = Cmd.Swatch, Chevron = true });
            buttons.Add(new ToolButton { Cmd = Cmd.Undo, Glyph = '\uE7A7' });
            buttons.Add(new ToolButton { Cmd = Cmd.Redo, Glyph = '\uE7A6' });
            buttons.Add(new ToolButton { Cmd = Cmd.ApplyCrop, Glyph = '\uE73E', Label = "Apply crop", Primary = true });
            buttons.Add(new ToolButton { Cmd = Cmd.CancelCrop, Glyph = '\uE711', Label = "Cancel" });
            buttons.Add(new ToolButton { Cmd = Cmd.Place, Glyph = '\uE73E', Label = "Done", Primary = true });
            buttons.Add(new ToolButton { Cmd = Cmd.CancelArea, Glyph = '\uE711', Label = "Cancel" });
            buttons.Add(new ToolButton { Cmd = Cmd.CutArea, Glyph = '\uE8C6', Label = "Cut" });
            buttons.Add(new ToolButton { Cmd = Cmd.PasteArea, Glyph = '\uE77F', Label = "Paste" });
            buttons.Add(new ToolButton { Cmd = Cmd.More, Glyph = '', Right = true });
            buttons.Add(new ToolButton { Cmd = Cmd.Save, Glyph = '', Label = "Save", Right = true });
            buttons.Add(new ToolButton { Cmd = Cmd.Copy, Glyph = '', Label = "Copy", Right = true });
            buttons.Add(new ToolButton { Cmd = Cmd.Annotate, Glyph = '\uE70F', Label = "Annotate", Right = true });
            buttons.Add(new ToolButton { Cmd = Cmd.SelectArea, Label = "Select", Right = true });
            buttons.Add(new ToolButton { Cmd = Cmd.Edit, Glyph = '\uE7A8', Chevron = true, Right = true });
            buttons.Add(new ToolButton { Cmd = Cmd.Minus, Glyph = '\uE738', Footer = true });
            buttons.Add(new ToolButton { Cmd = Cmd.Fit, Footer = true });
            buttons.Add(new ToolButton { Cmd = Cmd.Plus, Glyph = '\uE710', Footer = true });

            toastTimer = new Timer { Interval = 15 };
            toastTimer.Tick += ToastTick;
            tipTimer = new Timer { Interval = 600 };
            tipTimer.Tick += TipTick;
            tip = new ToolTip { OwnerDraw = true, UseAnimation = false, UseFading = false, ShowAlways = true };
            tip.Popup += TipPopup;
            tip.Draw += TipDraw;

            Bounds = InitialBounds();
            if (settings.Maximized) WindowState = FormWindowState.Maximized;
            startHidden = settings.CaptureOnLaunch || settings.QuickLaunch;

            StartWorkspace(files, folder);
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        }

        int S(float v) { return (int)Math.Round(v * s); }
        int ToolbarHeight { get { return S(52); } }

        Rectangle InitialBounds()
        {
            Rectangle saved = settings.Bounds;
            if (saved.Width >= 300 && saved.Height >= 200)
            {
                var titleStrip = new Rectangle(saved.X + 40, saved.Y, Math.Max(1, saved.Width - 80), 30);
                foreach (var sc in Screen.AllScreens)
                    if (sc.WorkingArea.IntersectsWith(titleStrip)) return saved;
            }
            Point cursor = Cursor.Position;
            float k = Native.DpiForPoint(cursor) / 96f;
            Rectangle wa = Screen.FromPoint(cursor).WorkingArea;
            int w = Math.Min((int)(840 * k), wa.Width), h = Math.Min((int)(580 * k), wa.Height);
            return new Rectangle(wa.X + (wa.Width - w) / 2, wa.Y + (wa.Height - h) / 2, w, h);
        }

        // ---------- window setup, DPI and theme ----------

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyScale((int)Native.GetDpiForWindow(Handle));
            ApplyWindowChrome();
        }

        protected override void SetVisibleCore(bool value)
        {
            if (value && startHidden)
            {
                // "Start capturing when Cut opens": go straight to the capture without flashing the window.
                startHidden = false;
                if (!IsHandleCreated) CreateHandle();
                base.SetVisibleCore(false);
                BeginInvoke(new Action(() => { if (settings.QuickLaunch) QuickCopy(true); else StartCapture(); }));
                return;
            }
            base.SetVisibleCore(value);
        }

        protected override bool ShowWithoutActivation { get { return showNoActivate; } }

        void ApplyScale(int dpi)
        {
            s = dpi > 0 ? dpi / 96f : 1f;
            Font[] old = { uiFont, smallFont, titleFont, iconFont, chevronFont, bigIconFont, toastIconFont };
            uiFont = new Font(Theme.UiFamily, 14f * s, GraphicsUnit.Pixel);
            smallFont = new Font(Theme.UiFamily, 12f * s, GraphicsUnit.Pixel);
            titleFont = new Font(Theme.UiSemibold, 18f * s, GraphicsUnit.Pixel);
            iconFont = new Font(Theme.IconFamily, 16f * s, GraphicsUnit.Pixel);
            chevronFont = new Font(Theme.IconFamily, 10f * s, GraphicsUnit.Pixel);
            bigIconFont = new Font(Theme.IconFamily, 44f * s, GraphicsUnit.Pixel);
            toastIconFont = new Font(Theme.IconFamily, 14f * s, GraphicsUnit.Pixel);
            BuildMenus();
            foreach (var f in old) if (f != null) f.Dispose();
            MinimumSize = new Size(S(540), S(380));
            LayoutButtons();
            DropPreview();
            Invalidate();
        }

        void ApplyWindowChrome()
        {
            if (!IsHandleCreated) return;
            Native.SetDwmInt(Handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, theme.Dark ? 1 : 0);
            Native.SetDwmInt(Handle, Native.DWMWA_CAPTION_COLOR, Native.ColorRef(theme.Chrome));
            Native.SetDwmInt(Handle, Native.DWMWA_TEXT_COLOR, Native.ColorRef(theme.Text));
        }

        void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (!IsHandleCreated || IsDisposed) return;
            try { BeginInvoke(new Action(RefreshTheme)); }
            catch (Exception) { }
        }

        void RefreshTheme()
        {
            theme = Theme.Load();
            if (menuRenderer != null) menuRenderer.T = theme;
            ApplyWindowChrome();
            Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_DPICHANGED)
            {
                int dpi = (int)(m.WParam.ToInt64() & 0xFFFF);
                var r = (Native.RECT)Marshal.PtrToStructure(m.LParam, typeof(Native.RECT));
                ApplyScale(dpi);
                Native.SetWindowPos(Handle, IntPtr.Zero, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top,
                                    Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            EnsureVisibleTab();
            LayoutButtons();
            HideTip();
        }

        protected override void OnResizeBegin(EventArgs e) { base.OnResizeBegin(e); resizing = true; }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            resizing = false;
            if (preview != null && !previewHQ) { DropPreview(); Invalidate(); }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel) return;
            FinishWork();
            if (!SaveWorkspace(true) && MessageBox.Show(this,
                "Cut couldn't save all open tabs. Closing now may lose recent changes. Close anyway?",
                "Cut", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                e.Cancel = true;
                LayoutButtons();
                Invalidate();
                return;
            }
            settings.Bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            settings.Maximized = WindowState == FormWindowState.Maximized;
            settings.Save();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeMenus();
                if (pendingMark != null) { pendingMark.Path.Dispose(); pendingMark = null; }
                sessionTimer.Dispose();
                openTimer.Dispose();
                DisposeFloat();
                foreach (var tab in tabs) tab.Dispose();
                blank.Dispose();
                DropPreview();
                tip.Dispose();
                tipTimer.Dispose();
                toastTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        public void ActivateFromOtherInstance()
        {
            if (capturing || IsDisposed) return;
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            Native.SetForegroundWindow(Handle);
        }

        // ---------- toolbar ----------

        static char ModeGlyph(CaptureMode m)
        {
            switch (m)
            {
                case CaptureMode.FullScreen: return '';
                case CaptureMode.AllScreens: return '';
                default: return '';
            }
        }

        static string ModeName(CaptureMode m)
        {
            switch (m)
            {
                case CaptureMode.FullScreen: return "Full screen";
                case CaptureMode.AllScreens: return "All screens";
                default: return "Region";
            }
        }

        void LayoutButtons()
        {
            if (uiFont == null) return;
            int h = S(32), y = (ToolbarHeight - h) / 2;
            int x = S(12), xr = ClientSize.Width - S(12);
            bool compact = ClientSize.Width < S(annotating ? 774 : 822);
            foreach (var b in buttons)
            {
                if (b.Footer)
                {
                    int offset = b.Cmd == Cmd.Plus ? 40 : b.Cmd == Cmd.Minus ? 128 : 100;
                    b.Bounds = image == null || cropping ? Rectangle.Empty :
                        new Rectangle(ClientSize.Width - S(offset), ClientSize.Height - S(36), S(b.Cmd == Cmd.Fit ? 60 : 28), S(28));
                    continue;
                }
                bool cropTool = b.Cmd == Cmd.ApplyCrop || b.Cmd == Cmd.CancelCrop;
                bool penTool = b.Cmd == Cmd.CancelInk || b.Cmd == Cmd.Done || b.Cmd == Cmd.Tool || b.Cmd == Cmd.Swatch || b.Cmd == Cmd.Undo || b.Cmd == Cmd.Redo;
                bool areaTool = b.Cmd == Cmd.Place || b.Cmd == Cmd.CancelArea || b.Cmd == Cmd.CutArea || b.Cmd == Cmd.PasteArea;
                if (selecting ? !areaTool && b.Cmd != Cmd.Copy : areaTool)
                {
                    b.Bounds = Rectangle.Empty;
                    continue;
                }
                if (b.Cmd == Cmd.CutArea) b.Enabled = Gfx.HasArea(region);
                bool needsImage = b.Cmd == Cmd.Annotate || b.Cmd == Cmd.Edit || b.Cmd == Cmd.SelectArea;
                if (cropping != cropTool || (!b.Right && penTool != annotating) || (needsImage && (annotating || image == null)))
                {
                    b.Bounds = Rectangle.Empty;
                    continue;
                }
                if (b.Cmd == Cmd.Mode) b.Glyph = ModeGlyph(settings.Mode);
                if (b.Cmd == Cmd.Done) b.Label = ClientSize.Width < S(605) ? null : "Done";
                if (b.Cmd == Cmd.CancelInk) b.Label = ClientSize.Width < S(670) ? null : "Cancel";
                if (b.Cmd == Cmd.Tool) b.Label = ToolNames[(int)tool];
                if (b.Cmd == Cmd.Edit) b.Label = compact ? null : "Edit";
                if (b.Cmd == Cmd.SelectArea) b.Label = ClientSize.Width < S(710) ? null : "Select";
                if (b.Cmd == Cmd.Annotate) b.Label = ClientSize.Width < S(640) ? null : "Annotate";
                if (b.Cmd == Cmd.ApplyCrop) b.Enabled = Gfx.HasArea(crop);
                if (b.Cmd == Cmd.Delay) b.Label = settings.Delay > 0 && ClientSize.Width >= S(574) ? settings.Delay + "s" : null;
                if (b.Cmd == Cmd.Copy || b.Cmd == Cmd.Save)
                {
                    b.Enabled = image != null && (!selecting || Gfx.HasArea(region));
                    b.Label = compact && !selecting ? null : (b.Cmd == Cmd.Copy ? "Copy" : "Save");
                }
                if (b.Cmd == Cmd.Undo) { b.Enabled = edits.CanUndo; x += S(12); }
                if (b.Cmd == Cmd.Redo) b.Enabled = edits.CanRedo;
                int w = b.Cmd == Cmd.Tool ? S(128) : ButtonWidth(b);
                if (b.Right)
                {
                    xr -= w;
                    b.Bounds = new Rectangle(xr, y, w, h);
                    xr -= S(4);
                    if (b.Cmd == Cmd.Copy) xr -= S(12);
                }
                else
                {
                    b.Bounds = new Rectangle(x, y, w, h);
                    x += w + (b.Primary ? S(12) : S(4));
                }
            }
        }

        int ButtonWidth(ToolButton b)
        {
            if (b.Label == null && !b.Chevron) return S(36);
            int pad = b.Primary ? S(14) : S(10);
            int w = pad * 2 + S(16);
            if (b.Label != null) w += S(8) + TextRenderer.MeasureText(b.Label, uiFont, Size.Empty, Gfx.Center).Width;
            if (b.Chevron) w += S(6) + S(10);
            return w;
        }

        ToolButton HitButton(Point p)
        {
            foreach (var b in buttons) if (b.Bounds.Contains(p)) return b;
            return null;
        }

        void SetHot(ToolButton b)
        {
            if (b == hot) return;
            if (hot != null) Invalidate(hot.Bounds);
            hot = b;
            if (hot != null) Invalidate(hot.Bounds);
            HideTip();
            if (hot != null && menuOwner == null && !capturing) tipTimer.Start();
        }

        void Execute(ToolButton button)
        {
            switch (button.Cmd)
            {
                case Cmd.SelectArea: StartRegion(false); break;
                case Cmd.Place: FinishRegion(true); break;
                case Cmd.CancelArea: FinishRegion(false); break;
                case Cmd.CutArea: CutRegion(); break;
                case Cmd.PasteArea: PasteImage(); break;
                case Cmd.New: StartCapture(); break;
                case Cmd.Annotate:
                case Cmd.Done: ToggleAnnotation(); break;
                case Cmd.CancelInk: CancelAnnotation(); break;
                case Cmd.Minus: ZoomAt(new Point(-1, -1), -1); break;
                case Cmd.Plus: ZoomAt(new Point(-1, -1), 1); break;
                case Cmd.Fit: ResetZoom(); break;
                case Cmd.Undo: StepEdit(false); break;
                case Cmd.Redo: StepEdit(true); break;
                case Cmd.ApplyCrop: FinishCrop(true); break;
                case Cmd.CancelCrop: FinishCrop(false); break;
                case Cmd.Copy: CopyImage(); break;
                case Cmd.Save: SaveImage(); break;
            }
        }

        // ---------- tooltips ----------

        string TipFor(ToolButton b)
        {
            switch (b.Cmd)
            {
                case Cmd.SelectArea: return "Select pixels (V)";
                case Cmd.Place: return "Keep selection edits (Enter)";
                case Cmd.CancelArea: return "Cancel selection (Esc)";
                case Cmd.CutArea: return "Cut selection (Ctrl+X)";
                case Cmd.PasteArea: return "Paste (Ctrl+V)";
                case Cmd.New: return "New capture (Ctrl+N)";
                case Cmd.Mode: return "Mode: " + ModeName(settings.Mode);
                case Cmd.Delay: return settings.Delay == 0 ? "Delay: none" : "Delay: " + settings.Delay + " seconds";
                case Cmd.Annotate: return "Draw on the capture (P)";
                case Cmd.Edit: return "Crop, rotate, flip or resize";
                case Cmd.ApplyCrop: return "Apply crop (Enter)";
                case Cmd.CancelCrop: return "Cancel crop (Esc)";
                case Cmd.Done: return "Finish drawing (Enter)";
                case Cmd.CancelInk: return "Discard this round of annotations (Esc)";
                case Cmd.Tool: return ToolNames[(int)tool] + " · Drawing tools";
                case Cmd.Swatch: return "Color and size · " + Hex(Swatch(penColor));
                case Cmd.Plus: return "Zoom in (Ctrl++)";
                case Cmd.Minus: return "Zoom out (Ctrl+-)";
                case Cmd.Fit: return "Fit image (Ctrl+0)";
                case Cmd.Undo: return "Undo (Ctrl+Z)";
                case Cmd.Redo: return "Redo (Ctrl+Y)";
                case Cmd.Copy: return "Copy to clipboard (Ctrl+C)";
                case Cmd.Save: return "Save as (Ctrl+S)";
                default: return "More options";
            }
        }

        void HideTip()
        {
            if (tipTimer == null) return;
            tipTimer.Stop();
            if (tipText != null) { tip.Hide(this); tipText = null; }
        }

        void TipTick(object sender, EventArgs e)
        {
            tipTimer.Stop();
            if (hot == null || menuOwner != null || capturing || !Visible || MouseButtons != MouseButtons.None) return;
            tipText = TipFor(hot);
            Size ts = TextRenderer.MeasureText(tipText, smallFont, Size.Empty, Gfx.Center);
            int w = ts.Width + S(18);
            int x = hot.Right ? hot.Bounds.Right - w : hot.Bounds.Left;
            if (hot.Footer) x = Math.Min(x, ClientSize.Width - w - S(6));
            tip.Show(tipText, this, x, hot.Footer ? hot.Bounds.Top - ts.Height - S(20) : hot.Bounds.Bottom + S(6), 4000);
        }

        void TipPopup(object sender, PopupEventArgs e)
        {
            Size ts = TextRenderer.MeasureText(tipText ?? "", smallFont, Size.Empty, Gfx.Center);
            e.ToolTipSize = new Size(ts.Width + S(18), ts.Height + S(12));
        }

        void TipDraw(object sender, DrawToolTipEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle r = e.Bounds;
            using (var b = new SolidBrush(theme.MenuBg)) g.FillRectangle(b, r);
            using (var p = new Pen(theme.MenuBorder)) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
            TextRenderer.DrawText(g, e.ToolTipText, smallFont, r, theme.Text, Gfx.Center);
        }

        // ---------- menus ----------

        void BuildMenus()
        {
            DisposeMenus();
            menuRenderer = new MenuRenderer(theme, s);
            BuildToolMenu();

            modeMenu = NewMenu();
            AddItem(modeMenu, "Region", () => settings.Mode == CaptureMode.Region, () => SetMode(CaptureMode.Region));
            AddItem(modeMenu, "Full screen", () => settings.Mode == CaptureMode.FullScreen, () => SetMode(CaptureMode.FullScreen));
            allScreensItem = AddItem(modeMenu, "All screens", () => settings.Mode == CaptureMode.AllScreens, () => SetMode(CaptureMode.AllScreens));

            delayMenu = NewMenu();
            foreach (int d in Delays)
            {
                int seconds = d;
                AddItem(delayMenu, seconds == 0 ? "No delay" : seconds + " seconds", () => settings.Delay == seconds, () => SetDelay(seconds));
            }

            editMenu = NewMenu();
            editMenu.ShowCheckMargin = false;
            AddItem(editMenu, "Crop", null, StartCrop).ShortcutKeyDisplayString = "C";
            AddItem(editMenu, "Pick color", null, () => SelectTool(DrawingTool.Picker)).ShortcutKeyDisplayString = "I";
            AddItem(editMenu, "Rotate right 90°", null, () => Rotate(RotateFlipType.Rotate90FlipNone));
            AddItem(editMenu, "Rotate left 90°", null, () => Rotate(RotateFlipType.Rotate270FlipNone));
            AddItem(editMenu, "Flip horizontally", null, () => Rotate(RotateFlipType.RotateNoneFlipX));
            AddItem(editMenu, "Flip vertically", null, () => Rotate(RotateFlipType.RotateNoneFlipY));
            AddItem(editMenu, "Resize and skew…", null, ResizePicture);
            editMenu.Items.Add(new ToolStripSeparator { AutoSize = false, Height = S(9) });
            undoItem = AddItem(editMenu, "Undo", null, () => StepEdit(false));
            undoItem.ShortcutKeyDisplayString = "Ctrl+Z";
            redoItem = AddItem(editMenu, "Redo", null, () => StepEdit(true));
            redoItem.ShortcutKeyDisplayString = "Ctrl+Y";

            moreMenu = NewMenu();
            AddItem(moreMenu, "Copy to clipboard after capture", () => settings.AutoCopy, () =>
            {
                settings.AutoCopy = !settings.AutoCopy;
                settings.Save();
            });
            AddItem(moreMenu, "Auto-save captures to Pictures", () => settings.AutoSave, () =>
            {
                settings.AutoSave = !settings.AutoSave;
                settings.Save();
            });
            var launch = AddItem(moreMenu, "When Cut opens", null, () => { });
            launch.DropDown = NewMenu();
            var options = (ContextMenuStrip)launch.DropDown;
            AddItem(options, "Show the editor", () => !settings.CaptureOnLaunch && !settings.QuickLaunch, () => SetLaunch(false, false));
            AddItem(options, "Capture and edit", () => settings.CaptureOnLaunch, () => SetLaunch(true, false));
            AddItem(options, "Select, copy and exit", () => settings.QuickLaunch, () => SetLaunch(false, true));
            moreMenu.Items.Add(new ToolStripSeparator { AutoSize = false, Height = S(9) });
            AddItem(moreMenu, "Open image…", null, ChooseFiles).ShortcutKeyDisplayString = "Ctrl+O";
            AddItem(moreMenu, "Paste image", null, PasteImage).ShortcutKeyDisplayString = "Ctrl+V";
            AddItem(moreMenu, "Quick copy", null, () => BeginInvoke(new Action(() => QuickCopy(false)))).ShortcutKeyDisplayString = "Ctrl+Shift+N";
            AddItem(moreMenu, "Open screenshots folder", null, OpenSaveFolder);
            AddItem(moreMenu, "Default image viewer…", null, ViewerSettings);
        }

        void DisposeMenus()
        {
            foreach (var m in new[] { modeMenu, delayMenu, editMenu, moreMenu, toolMenu, colorMenu })
                if (m != null) m.Dispose();
            modeMenu = delayMenu = editMenu = moreMenu = toolMenu = colorMenu = null;
            allScreensItem = null;
            if (menuRenderer != null) { menuRenderer.Dispose(); menuRenderer = null; }
        }

        ContextMenuStrip NewMenu()
        {
            var m = new ContextMenuStrip();
            m.Renderer = menuRenderer;
            m.Font = uiFont;
            m.ShowImageMargin = false;
            m.ShowCheckMargin = true;
            m.ImageScalingSize = new Size(S(16), S(16));
            m.Padding = new Padding(0, S(4), 0, S(4));
            m.DropShadowEnabled = !Native.IsWin11;
            m.HandleCreated += MenuHandleCreated;
            m.Opening += MenuOpening;
            m.Closed += MenuClosed;
            return m;
        }

        ToolStripMenuItem AddItem(ContextMenuStrip m, string text, Func<bool> isChecked, Action action)
        {
            var it = new ToolStripMenuItem(text);
            it.Tag = isChecked;
            it.Padding = new Padding(0, S(5), S(16), S(5));
            it.Click += (o, e) => action();
            m.Items.Add(it);
            return it;
        }

        void MenuHandleCreated(object sender, EventArgs e)
        {
            if (Native.IsWin11)
                Native.SetDwmInt(((Control)sender).Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, Native.DWMWCP_ROUND);
        }

        void MenuOpening(object sender, CancelEventArgs e)
        {
            undoItem.Enabled = edits.CanUndo;
            redoItem.Enabled = edits.CanRedo;
            foreach (ToolStripItem item in ((ContextMenuStrip)sender).Items)
            {
                var mi = item as ToolStripMenuItem;
                if (mi == null) continue;
                var f = mi.Tag as Func<bool>;
                mi.Checked = f != null && f();
            }
            if (allScreensItem != null)
                allScreensItem.Available = Screen.AllScreens.Length > 1 || settings.Mode == CaptureMode.AllScreens;
        }

        void MenuClosed(object sender, ToolStripDropDownClosedEventArgs e)
        {
            if (((ContextMenuStrip)sender).OwnerItem != null) return;
            menuClosedFor = menuOwner;
            menuClosedAt = Environment.TickCount;
            menuOwner = null;
            pressed = null;
            Invalidate(new Rectangle(0, 0, ClientSize.Width, ToolbarHeight));
            hot = HitButton(PointToClient(Cursor.Position));
        }

        void OpenMenu(ToolButton b)
        {
            ContextMenuStrip m = b.Cmd == Cmd.Mode ? modeMenu : b.Cmd == Cmd.Delay ? delayMenu :
                                 b.Cmd == Cmd.Edit ? editMenu : b.Cmd == Cmd.Tool ? toolMenu :
                                 b.Cmd == Cmd.Swatch ? colorMenu : moreMenu;
            if (m == null) return;
            HideTip();
            menuOwner = b;
            Invalidate(b.Bounds);
            Update();
            if (b.Right) m.Show(this, new Point(b.Bounds.Right, b.Bounds.Bottom + S(4)), ToolStripDropDownDirection.BelowLeft);
            else m.Show(this, new Point(b.Bounds.Left, b.Bounds.Bottom + S(4)), ToolStripDropDownDirection.BelowRight);
        }

        void SetMode(CaptureMode mode)
        {
            settings.Mode = mode;
            settings.Save();
            LayoutButtons();
            Invalidate();
        }

        void SetDelay(int seconds)
        {
            settings.Delay = seconds;
            settings.Save();
            LayoutButtons();
            Invalidate();
        }

        string SaveFolder()
        {
            if (!string.IsNullOrEmpty(settings.SaveFolder) && Directory.Exists(settings.SaveFolder)) return settings.SaveFolder;
            string pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            if (string.IsNullOrEmpty(pictures)) return null;
            string shots = Path.Combine(pictures, "Screenshots");
            if (Directory.Exists(shots)) return shots;
            return Directory.Exists(pictures) ? pictures : null;
        }

        void OpenSaveFolder()
        {
            try
            {
                string folder = settings.AutoSave ? Directory.CreateDirectory(ImageIO.AutoFolder).FullName : SaveFolder();
                if (folder != null) Process.Start("explorer.exe", "\"" + folder + "\"");
            }
            catch (Exception) { ShowToast("Couldn't open the screenshots folder", false); }
        }

        // ---------- keyboard and mouse ----------

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (labelBox != null)
            {
                if (keyData == Keys.Enter || keyData == Keys.Escape) { FinishLabel(keyData == Keys.Enter); return true; }
                return base.ProcessCmdKey(ref msg, keyData);
            }
            if (markHeld)
            {
                if (keyData == Keys.Escape) FinishMove(false, markAnchor);
                return true;
            }
            if (capturing) return base.ProcessCmdKey(ref msg, keyData);
            if (ink.Drawing && keyData != Keys.Escape && keyData != (Keys.Shift | Keys.ShiftKey) &&
                keyData != (Keys.Control | Keys.ControlKey)) EndStroke();
            if (keyData == (Keys.Control | Keys.W))
            {
                if (current == null) Close(); else CloseTab(current);
                return true;
            }
            if (keyData == (Keys.Control | Keys.Tab) || keyData == (Keys.Control | Keys.Shift | Keys.Tab))
            {
                CycleTab((keyData & Keys.Shift) != 0 ? -1 : 1);
                return true;
            }
            if (keyData == (Keys.Control | Keys.O)) { ChooseFiles(); return true; }
            if (keyData == (Keys.Control | Keys.V)) { PasteImage(); return true; }
            if (keyData == (Keys.Control | Keys.N)) { StartCapture(); return true; }
            if (selecting && RegionKey(keyData)) return true;
            if (cropping)
            {
                if (keyData == Keys.Enter || keyData == Keys.Escape) FinishCrop(keyData == Keys.Enter);
                else return base.ProcessCmdKey(ref msg, keyData);
                return true;
            }
            if (keyData == (Keys.Shift | Keys.ShiftKey) || keyData == (Keys.Control | Keys.ControlKey))
                return base.ProcessCmdKey(ref msg, keyData);
            if (ink.Drawing && keyData == Keys.Escape)
            {
                ink.CancelStroke();
                Capture = false;
                Invalidate();
                return true;
            }
            if (annotating && keyData >= Keys.D1 && keyData <= Keys.D6)
            {
                ChooseColor((int)keyData - (int)Keys.D1);
                return true;
            }
            if (keyData >= Keys.A && keyData <= Keys.Z && (annotating || keyData == Keys.I))
            {
                int index = ToolKeys.IndexOf((char)keyData);
                if (index >= 0) { SelectTool((DrawingTool)index); return true; }
            }
            switch (keyData)
            {
                case Keys.Control | Keys.Oemplus:
                case Keys.Control | Keys.Shift | Keys.Oemplus:
                case Keys.Control | Keys.Add: ZoomAt(new Point(-1, -1), 1); return true;
                case Keys.Control | Keys.OemMinus:
                case Keys.Control | Keys.Subtract: ZoomAt(new Point(-1, -1), -1); return true;
                case Keys.Control | Keys.D0:
                case Keys.Control | Keys.NumPad0: ResetZoom(); return true;
                case Keys.Control | Keys.Shift | Keys.N: QuickCopy(false); return true;
                case Keys.V: StartRegion(false); return true;
                case Keys.Control | Keys.A: StartRegion(true); return true;
                case Keys.C: StartCrop(); return true;
                case Keys.P:
                    SelectTool(DrawingTool.Pen);
                    return true;
                case Keys.Escape:
                    if (!annotating) break;
                    CancelAnnotation();
                    return true;
                case Keys.Control | Keys.Z:
                    StepEdit(false);
                    return true;
                case Keys.Control | Keys.Y:
                case Keys.Control | Keys.Shift | Keys.Z:
                    StepEdit(true);
                    return true;
                case Keys.Enter:
                    if (annotating) ToggleAnnotation();
                    else StartCapture();
                    return true;
                case Keys.Control | Keys.C:
                    CopyImage();
                    return true;
                case Keys.Control | Keys.S:
                    SaveImage();
                    return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (panning)
            {
                panX += e.X - panStart.X;
                panY += e.Y - panStart.Y;
                panStart = e.Location;
                ViewBounds();
                Invalidate(PreviewArea());
                return;
            }
            if (!regionDragging && !cropDragging && !ink.Drawing && !markHeld && pressed == null && InStrip(e.Location))
            {
                Cursor = Cursors.Default;
                SetHot(null);
                InvalidateStrip();
                stripHover = true;
                return;
            }
            if (stripHover) { stripHover = false; InvalidateStrip(); }
            if (selecting && pressed == null && MoveRegion(e.Location)) return;
            if (cropping && pressed == null && MoveCrop(e.Location)) return;
            if (markHeld)
            {
                MoveMark(e.Location);
                return;
            }
            if (ink.Drawing)
            {
                if ((e.Button & MouseButtons.Left) == 0) EndStroke();
                else ExtendStroke(e.Location);
                return;
            }
            if (!cropping && !selecting) Cursor = image == null && EmptyTarget().Contains(e.Location) ? Cursors.Hand :
                !OnImage(e.Location) ? Cursors.Default : PanModifier ? Cursors.Hand :
                !annotating ? Cursors.Default : tool == DrawingTool.Text ? Cursors.IBeam : Cursors.Cross;
            if (annotating && !PanModifier && OnImage(e.Location))
            {
                var bounds = ImageRect();
                if (tool == DrawingTool.Text && HitLabel(e.Location, bounds) >= 0) Cursor = Cursors.SizeAll;
                if (tool == DrawingTool.Curve && (HitNode(e.Location, bounds) >= 0 || HitCurve(e.Location, bounds) >= 0))
                    Cursor = Cursors.Hand;
            }
            if (dragCandidate)
            {
                if ((e.Button & MouseButtons.Left) == 0) dragCandidate = false;
                else
                {
                    Size ds = SystemInformation.DragSize;
                    if (Math.Abs(e.X - dragStart.X) > ds.Width || Math.Abs(e.Y - dragStart.Y) > ds.Height)
                    {
                        dragCandidate = false;
                        StartDragOut();
                    }
                    return;
                }
            }
            if (menuOwner == null) SetHot(HitButton(e.Location));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            HideTip();
            if (labelBox != null) FinishLabel(true);
            if (markHeld || capturing || ink.Drawing || panning || cropDragging || regionDragging) return;
            if (ClickTab(e)) return;
            if (zoom > 0 && (e.Button == MouseButtons.Middle ||
                (PanModifier && e.Button == MouseButtons.Left)) && OnImage(e.Location))
            {
                panStart = e.Location;
                panning = Capture = true;
                Cursor = Cursors.Hand;
                return;
            }
            if (selecting && e.Button == MouseButtons.Right) { FinishRegion(false); return; }
            if (cropping && e.Button == MouseButtons.Right) { FinishCrop(false); return; }
            if (e.Button != MouseButtons.Left || capturing) return;
            ToolButton b = HitButton(e.Location);
            if (b != null)
            {
                if (!b.Enabled) return;
                if (b.Chevron || b.Cmd == Cmd.More)
                {
                    // A click on the button whose menu just closed should only close it.
                    bool justClosed = b == menuClosedFor && unchecked(Environment.TickCount - menuClosedAt) < 300;
                    menuClosedFor = null;
                    if (!justClosed) OpenMenu(b);
                    return;
                }
                pressed = b;
                Capture = true;
                Invalidate(b.Bounds);
                return;
            }
            if (selecting) { BeginRegion(e.Location); return; }
            if (cropping) { BeginCropDrag(e.Location); return; }
            if (image == null && EmptyTarget().Contains(e.Location))
            {
                emptyPressed = Capture = true;
                return;
            }
            if (image != null && OnImage(e.Location))
            {
                if (annotating)
                {
                    StartMark(e.Location);
                    return;
                }
                if (e.Clicks >= 2)
                {
                    int label = HitLabel(e.Location, ImageRect());
                    if (label >= 0)
                    {
                        SelectTool(DrawingTool.Text);
                        selectedMark = label;
                        EditLabel(label);
                        return;
                    }
                }
                dragCandidate = true;
                dragStart = e.Location;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            dragCandidate = false;
            if (markHeld && e.Button == MouseButtons.Left) { FinishMove(true, e.Location); return; }
            if (emptyPressed)
            {
                emptyPressed = Capture = false;
                if (e.Button == MouseButtons.Left && EmptyTarget().Contains(e.Location)) StartCapture();
                return;
            }
            if (panning) { panning = Capture = false; Cursor = Cursors.Default; return; }
            if (regionDragging && e.Button == MouseButtons.Left)
            {
                MoveRegion(e.Location);
                regionDragging = Capture = false;
                LayoutButtons();
                Invalidate();
                return;
            }
            if (cropDragging && e.Button == MouseButtons.Left)
            {
                MoveCrop(e.Location);
                cropDragging = Capture = false;
                return;
            }
            if (ink.Drawing && e.Button == MouseButtons.Left)
            {
                ExtendStroke(e.Location);
                EndStroke();
                return;
            }
            if (pressed == null) return;
            ToolButton b = pressed;
            pressed = null;
            Capture = false;
            Invalidate(b.Bounds);
            if (e.Button == MouseButtons.Left && b.Enabled && b.Bounds.Contains(e.Location)) Execute(b);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) regionDragging = cropDragging = false;
            if (!Capture) panning = false;
            if (!Capture) emptyPressed = false;
            if (!Capture && markHeld) FinishMove(false, markAnchor);
            if (!Capture && ink.Drawing) EndStroke();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (stripHover) { stripHover = false; InvalidateStrip(); }
            if (menuOwner == null && pressed == null) SetHot(null);
        }

        // ---------- pen ----------

        bool pendingBefore;

        void CancelAnnotation()
        {
            if (!annotating) return;
            FinishLabel(false);
            EndStroke();
            ClearSelection();
            edits.EndSession(true);
            ScheduleSave(true);
            annotating = false;
            editsPending = pendingBefore;
            dragTempPath = null;
            DropPreview();
            DismissToast();
            SetHot(null);
            Cursor = Cursors.Default;
            LayoutButtons();
            Invalidate();
        }

        void ToggleAnnotation()
        {
            if (image == null || capturing) return;
            dragCandidate = false;
            FinishLabel(true);
            EndStroke();
            SetHot(null);
            DismissToast();
            ClearSelection();
            if (annotating) { edits.EndSession(false); ScheduleSave(true); }
            else { pendingBefore = editsPending; edits.BeginSession(); }
            annotating = !annotating;
            Cursor = Cursors.Default;
            LayoutButtons();
            Invalidate();
            if (!annotating && editsPending && settings.AutoCopy) CopyImage();
        }

        PointF InkPoint(Point p, Rectangle r)
        {
            return new PointF((p.X - r.X + 0.5f) * image.Width / r.Width,
                              (p.Y - r.Y + 0.5f) * image.Height / r.Height);
        }

        void ExtendStroke(Point p)
        {
            Rectangle r = ImageRect();
            if (!Gfx.HasArea(r)) return;
            PointF q = InkPoint(p, r);
            ink.Extend(fine ? PixelCenter(q) : q, (ModifierKeys & Keys.Shift) != 0);
            Invalidate(PreviewArea());
        }

        void EndStroke()
        {
            if (!ink.Drawing) return;
            edits.EndStroke();
            if (tool == DrawingTool.Curve) selectedMark = ink.Length - 1;
            Capture = false;
            EditChanged();
        }

        void EditChanged()
        {
            editsPending = true;
            if (!annotating) ScheduleSave(true);
            dragCandidate = false;
            dragTempPath = null;
            LayoutButtons();
            Invalidate();
        }

        void StepEdit(bool redo)
        {
            ClearSelection();
            Bitmap before = image;
            if (capturing || cropping || !edits.Step(redo)) return;
            if (before != image) { DropPreview(); ResetZoom(); }
            EditChanged();
            if (!annotating && settings.AutoCopy) CopyImage();
        }

        // ---------- capture ----------

        void SetLaunch(bool capture, bool quick)
        {
            settings.CaptureOnLaunch = capture;
            settings.QuickLaunch = quick;
            settings.Save();
        }

        string SaveAutomatic(Bitmap capture)
        {
            if (!settings.AutoSave) return null;
            try { ImageIO.SaveCapture(capture, ImageIO.AutoFolder); return null; }
            catch (Exception ex) { return "Auto-save failed: " + ex.Message; }
        }

        void QuickCopy(bool exitOnSuccess)
        {
            if (capturing) return;
            capturing = true;
            HideTip();
            SetHot(null);
            bool copied = false;
            string error = null;
            try
            {
                if (Visible) Hide();
                ScreenGrabber.WaitForCompositor();
                using (Bitmap picked = PickRegion(true))
                {
                    if (picked != null)
                    {
#if SELFTEST
                        if (testQuick) copied = CheckQuickImage(picked);
                        else
#endif
                        copied = ImageIO.CopyToClipboard(picked);
                        error = SaveAutomatic(picked);
                        if (!copied || error != null)
                        {
                            if (image == null) SetImage((Bitmap)picked.Clone());
                            if (!copied) error = "Clipboard busy. Try again.";
                        }
                    }
                }
            }
            catch (Exception ex) { error = ex.Message; }
            finally
            {
                capturing = false;
                BufferedGraphicsManager.Current.Invalidate();
            }
            if (exitOnSuccess && copied && error == null) { Close(); return; }
            Reveal();
            if (error != null) ShowToast(error, false);
            else if (copied) ShowToast("Copied to clipboard", true);
        }

        async void StartCapture()
        {
            if (capturing) return;
            capturing = true;
            HideTip();
            SetHot(null);
            pressed = null;
            dragCandidate = false;

            Bitmap result = null;
            string error = null;
            try
            {
                if (Visible)
                {
                    Native.SetDwmInt(Handle, Native.DWMWA_TRANSITIONS_FORCEDISABLED, 1);
                    Hide();
                }
                bool go = true;
                if (settings.Delay > 0) go = await Countdown(settings.Delay);
                if (go)
                {
                    ScreenGrabber.WaitForCompositor();
                    if (settings.Mode == CaptureMode.Region)
                    {
                        result = PickRegion();
                    }
                    else
                    {
                        Rectangle area = settings.Mode == CaptureMode.FullScreen
                            ? Screen.FromPoint(Cursor.Position).Bounds
                            : SystemInformation.VirtualScreen;
                        using (Bitmap shot = ScreenGrabber.Grab(area))
                            result = ScreenGrabber.Crop(shot, new Rectangle(Point.Empty, area.Size));
                    }
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
            finally
            {
                BufferedGraphicsManager.Current.Invalidate();   // release the full-screen back buffer
            }

            if (result != null && !ReferenceEquals(result, image)) SetImage(result);
            Reveal();
            capturing = false;

            if (error != null) ShowToast("Capture failed: " + error, false);
            else if (result != null)
            {
                Update();       // show the new capture first, then copy
                if (settings.AutoCopy) CopyImage();
                string problem = SaveAutomatic(result);
                if (problem != null) ShowToast(problem, false);
            }
        }

        Bitmap PickRegion(bool quick = false)
        {
#if SELFTEST
            if (testQuick && quick) return new Bitmap(137, 91);
#endif
            Rectangle vs = SystemInformation.VirtualScreen;
            List<Rectangle> windows = ScreenGrabber.VisibleWindows();
            Bitmap picked = null;
            using (Bitmap shot = ScreenGrabber.Grab(vs))
            using (var overlay = new CaptureOverlay(shot, vs, windows, theme.OverlayAccent))
            {
                if (quick)
                {
                    overlay.Quick = true;
                    return overlay.ShowDialog(this) == DialogResult.OK && Gfx.HasArea(overlay.Result)
                        ? ScreenGrabber.Crop(shot, overlay.Result) : null;
                }
                overlay.FormClosing += (o, e) =>
                {
                    // Put the result in place and slip the main window in behind the overlay
                    // before it disappears, so there is no flash and focus comes straight back.
                    try
                    {
                        if (overlay.DialogResult == DialogResult.OK && Gfx.HasArea(overlay.Result))
                        {
                            picked = ScreenGrabber.Crop(shot, overlay.Result);
                            SetImage(picked);
                        }
                        ShowBehind();
                    }
                    catch (Exception) { }
                };
                overlay.ShowDialog(this);
            }
            return picked;
        }

        async Task<bool> Countdown(int seconds)
        {
            using (var pill = new CountdownPill(theme, seconds))
            {
                pill.Show();
                int end = Environment.TickCount + seconds * 1000;
                while (true)
                {
                    if (pill.Cancelled) return false;
                    int left = unchecked(end - Environment.TickCount);
                    if (left <= 0) break;
                    pill.SetSeconds((left + 999) / 1000);
                    await Task.Delay(Math.Min(100, left));
                }
                pill.Hide();
            }
            return true;
        }

        void ShowBehind()
        {
            if (Visible) return;
            showNoActivate = true;
            try { Show(); }
            finally { showNoActivate = false; }
            Update();
        }

        void Reveal()
        {
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            Native.ForceForeground(Handle);
            BeginInvoke(new Action(() =>
            {
                if (IsHandleCreated) Native.SetDwmInt(Handle, Native.DWMWA_TRANSITIONS_FORCEDISABLED, 0);
            }));
        }

        // ---------- copy, save, drag out ----------

        string BaseName() { return "Capture " + imageTime.ToString("yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture); }

        bool CopyOutput()
        {
            bool copied = false;
            ink.Export(image, b =>
            {
#if SELFTEST
                if (testClipboard != null) { testClipboard(ImageIO.ClipboardData(b)); copied = true; return; }
#endif
                copied = ImageIO.CopyToClipboard(b);
            });
            if (copied) editsPending = false;
            return copied;
        }

        void CopyImage()
        {
            if (image == null) return;
            if (selecting) { CopyRegion(); return; }
            bool ok = CopyOutput();
            ShowToast(ok ? "Copied to clipboard" : "Couldn't copy – the clipboard is busy. Try again.", ok);
        }

        void SaveImage()
        {
            if (image == null) return;
            HideTip();
            using (var dlg = new SaveFileDialog())
            {
                dlg.Title = "Save image";
                dlg.Filter = "PNG image (*.png)|*.png|JPEG image (*.jpg)|*.jpg;*.jpeg|Bitmap image (*.bmp)|*.bmp";
                dlg.FilterIndex = settings.SaveFilter;
                dlg.DefaultExt = "png";
                dlg.AddExtension = true;
                dlg.OverwritePrompt = true;
                dlg.FileName = current != null && Path.HasExtension(current.Name) ? Path.GetFileNameWithoutExtension(current.Name) + " - edited" : BaseName();
                string folder = SaveFolder();
                if (folder != null) dlg.InitialDirectory = folder;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    ink.Export(image, b => ImageIO.Save(b, dlg.FileName));
                    settings.SaveFolder = Path.GetDirectoryName(dlg.FileName);
                    settings.SaveFilter = dlg.FilterIndex;
                    settings.Save();
                    ShowToast("Saved " + Path.GetFileName(dlg.FileName), true);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Couldn't save the image.\n\n" + ex.Message, "Cut",
                                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        void StartDragOut()
        {
            if (image == null) return;
            try
            {
                if (dragTempPath == null || !File.Exists(dragTempPath))
                {
                    Directory.CreateDirectory(ImageIO.TempFolder);
                    string path = Path.Combine(ImageIO.TempFolder, BaseName() + "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".png");
                    ink.Export(image, b => ImageIO.Save(b, path));
                    dragTempPath = path;
                }
                var data = new DataObject();
                data.SetData(DataFormats.FileDrop, new[] { dragTempPath });
                exporting = true;
                try { DoDragDrop(data, DragDropEffects.Copy); }
                finally { exporting = false; }
            }
            catch (Exception) { }
        }

        // ---------- painting ----------

        bool emptyPressed, stripHover;

        Rectangle EmptyTarget()
        {
            int mid = (ToolbarHeight + ClientSize.Height) / 2 - S(10);
            return new Rectangle(ClientSize.Width / 2 - S(80), mid - S(62), S(160), S(130));
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (uiFont == null) return;
            Graphics g = e.Graphics;
            int tb = ToolbarHeight;
            int w = ClientSize.Width, h = ClientSize.Height;
            int top = tb + TabsHeight;
            var canvas = new Rectangle(0, top, w, Math.Max(0, h - top));

            using (var b = new SolidBrush(theme.Chrome)) g.FillRectangle(b, 0, 0, w, top);
            using (var b = new SolidBrush(theme.Canvas)) g.FillRectangle(b, canvas);
            using (var b = new SolidBrush(theme.Divider)) g.FillRectangle(b, 0, top, w, Math.Max(1, (int)s));
            if (tabs.Count > 0 && e.ClipRectangle.Top < top) DrawTabs(g);

            if (e.ClipRectangle.Top < tb)
                foreach (var btn in buttons) if (!btn.Footer && !btn.Bounds.IsEmpty) DrawButton(g, btn);

            if (e.ClipRectangle.Bottom <= top) return;
            if (image == null) DrawEmpty(g, canvas);
            else
            {
                DrawPreview(g);
                foreach (var btn in buttons) if (btn.Footer && !btn.Bounds.IsEmpty) DrawButton(g, btn);
            }

            if (toastText != null && toastAlpha > 0f) DrawToast(g);
        }

        static void PaintText(Graphics g, string value, Font font, Rectangle bounds, Color color,
                              StringAlignment alignment = StringAlignment.Center)
        {
            var hint = g.TextRenderingHint;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (var format = new StringFormat(StringFormatFlags.NoWrap | StringFormatFlags.NoClip))
            using (var brush = new SolidBrush(color))
            {
                format.Alignment = alignment;
                format.LineAlignment = StringAlignment.Center;
                g.DrawString(value, font, brush, bounds, format);
            }
            g.TextRenderingHint = hint;
        }

        void DrawButton(Graphics g, ToolButton b)
        {
            Rectangle r = b.Bounds;
            bool down = b.Enabled && (b == menuOwner || (b == pressed && b == hot));
            bool over = b.Enabled && b == hot;
            Color fg = b.Enabled ? theme.Text : theme.Disabled;
            Color fill = Color.Empty;
            if (!b.Enabled && b.Primary) fill = theme.Pressed;
            else if (b.Primary)
            {
                fill = down ? theme.AccentPressed : over ? theme.AccentHover : theme.Accent;
                fg = theme.OnAccent;
            }
            else if (down) fill = theme.Pressed;
            else if (over) fill = theme.Hover;
            if (b.Cmd == Cmd.Undo || (b.Cmd == Cmd.Copy && image != null && !annotating))
                using (var line = new SolidBrush(theme.Divider))
                    g.FillRectangle(line, r.Left - S(8), r.Top + S(7), Math.Max(1, S(1)), S(18));
            if (!fill.IsEmpty) Gfx.FillRound(g, r, S(6), fill);
            if (b.Footer) { DrawZoomButton(g, b); return; }

            if (b.Cmd == Cmd.SelectArea && b.Label == null)
            {
                SelectIcon(g, new Rectangle(r.Left + (r.Width - S(16)) / 2, r.Y + (r.Height - S(16)) / 2, S(16), S(16)), fg);
                return;
            }
            if (b.Label == null && !b.Chevron)
            {
                PaintText(g, b.Glyph.ToString(), iconFont, r, fg);
                return;
            }
            int x = r.X + (b.Primary ? S(14) : S(10));
            var icon = new Rectangle(x, r.Y + (r.Height - S(16)) / 2, S(16), S(16));
            if (b.Cmd == Cmd.SelectArea) SelectIcon(g, icon, fg);
            else if (b.Cmd == Cmd.Swatch) DrawColor(g, icon, Swatch(penColor), theme.Text);
            else if (b.Cmd == Cmd.Tool && tool != DrawingTool.Pen) DrawTool(g, icon, fg);
            else PaintText(g, b.Glyph.ToString(), iconFont, new Rectangle(x, r.Y, S(16), r.Height), fg);
            x += S(16);
            if (b.Label != null)
            {
                x += S(8);
                int tw = TextRenderer.MeasureText(b.Label, uiFont, Size.Empty, Gfx.Center).Width;
                PaintText(g, b.Label, uiFont, new Rectangle(x, r.Y, tw, r.Height), fg);
                x += tw;
            }
            if (b.Chevron)
            {
                x = b.Cmd == Cmd.Tool ? r.Right - S(20) : x + S(6);
                PaintText(g, "", chevronFont, new Rectangle(x, r.Y, S(10), r.Height),
                                      b.Enabled ? theme.SubText : theme.Disabled);
            }
        }

        void DrawEmpty(Graphics g, Rectangle canvas)
        {
            int mid = canvas.Y + canvas.Height / 2 - S(10);
            PaintText(g, "", bigIconFont, new Rectangle(0, mid - S(51), canvas.Width, S(50)),
                                  Gfx.Blend(theme.SubText, theme.Canvas, 0.68f));
            PaintText(g, "New capture", titleFont, new Rectangle(0, mid + S(10), canvas.Width, S(28)),
                                  theme.Text);
            PaintText(g, "Ctrl + N", uiFont, new Rectangle(0, mid + S(43), canvas.Width, S(22)),
                                  theme.SubText);
        }

        Rectangle PreviewArea()
        {
            int tb = ToolbarHeight + TabsHeight;
            return new Rectangle(S(24), tb + S(20), ClientSize.Width - S(48), ClientSize.Height - tb - S(20) - S(44));
        }

        Rectangle ImageRect()
        {
            return ViewBounds();
        }

        void DrawPreview(Graphics g)
        {
            Rectangle r = ImageRect();
            if (Gfx.HasArea(r))
            {
                var state = g.Save();
                if (zoom == 0) DrawShadow(g, r);
                else g.SetClip(PreviewArea(), CombineMode.Intersect);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.CompositingMode = CompositingMode.SourceOver;
                if (zoom > 0) DrawMagnified(g, r);
                else if (r.Size == image.Size)
                    g.DrawImage(image, r, new Rectangle(Point.Empty, image.Size), GraphicsUnit.Pixel);
                else
                    g.DrawImage(GetPreview(r.Size), r, new Rectangle(Point.Empty, r.Size), GraphicsUnit.Pixel);
                g.CompositingMode = CompositingMode.SourceOver;
                g.PixelOffsetMode = PixelOffsetMode.Default;
                ink.Draw(g, image.Size, r, pendingMark != null ? selectedMark : labelIndex, pendingMark);
                DrawSelection(g, r);
                if (cropping) DrawCrop(g, r);
                if (selecting) DrawRegion(g, r);
                using (var b = new SolidBrush(theme.ImageEdge)) Gfx.FillFrameOutside(g, b, r, 1);
                g.Restore(state);
            }

            var info = new Rectangle(S(16), ClientSize.Height - S(36), ClientSize.Width - S(32), S(28));
            Size dims = selecting && Gfx.HasArea(region) ? region.Size :
                cropping && Gfx.HasArea(crop) ? crop.Size : image.Size;
            string hint = cropping ? "Enter to apply   ·   Esc to cancel" : annotating ? DrawingHint() : "";
            if (selecting) hint = RegionHint();
            if (hint == "" && zoom > 0) hint = "Shift + drag to pan";
            PaintText(g, dims.Width + " × " + dims.Height + " px", smallFont, info, theme.SubText, StringAlignment.Near);
            if (hint.Length > 0)
                PaintText(g, hint, smallFont, Rectangle.Inflate(info, -S(112), 0), theme.SubText);
        }

        void DrawShadow(Graphics g, Rectangle r)
        {
            int n = Math.Max(4, S(10));
            int alpha = Math.Max(1, theme.ShadowStrength / n);
            var sm = g.SmoothingMode;
            var po = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (var brush = new SolidBrush(Color.FromArgb(alpha, 0, 0, 0)))
            {
                for (int i = n; i >= 1; i--)
                {
                    var outer = new RectangleF(r.X - i, r.Y - i + S(2), r.Width + 2 * i, r.Height + 2 * i);
                    using (var path = Gfx.RoundRect(outer, i + S(2)))
                    {
                        path.AddRectangle(r);   // ring only: the picture covers the inside anyway
                        g.FillPath(brush, path);
                    }
                }
            }
            g.SmoothingMode = sm;
            g.PixelOffsetMode = po;
        }

        Bitmap GetPreview(Size size)
        {
            bool hq = !resizing;
            if (preview != null && previewSize == size && (previewHQ || !hq)) return preview;
            DropPreview();
            var p = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(p))
            using (var attrs = new ImageAttributes())
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = hq ? InterpolationMode.HighQualityBicubic : InterpolationMode.Bilinear;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                attrs.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(image, new Rectangle(Point.Empty, size), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attrs);
            }
            preview = p;
            previewSize = size;
            previewHQ = hq;
            return preview;
        }

        void DropPreview()
        {
            if (preview != null) { preview.Dispose(); preview = null; }
        }

        // ---------- toast ----------

        void DismissToast()
        {
            if (toastText == null) return;
            toastTimer.Stop();
            InvalidateToast();
            toastText = null;
            toastAlpha = 0f;
        }

        void ShowToast(string text, bool ok)
        {
            InvalidateToast();
            toastText = text;
            toastOk = ok;
            toastStart = Environment.TickCount;
            toastAlpha = 0.01f;
            toastTimer.Start();
            InvalidateToast();
        }

        Rectangle ToastRect()
        {
            if (toastText == null || uiFont == null) return Rectangle.Empty;
            Size ts = TextRenderer.MeasureText(toastText, uiFont, Size.Empty, Gfx.Center);
            int h = S(38), w = S(14) + S(16) + S(10) + ts.Width + S(18);
            w = Math.Min(w, ClientSize.Width - S(24));
            return new Rectangle((ClientSize.Width - w) / 2, ClientSize.Height - S(56) - h, w, h);
        }

        void InvalidateToast()
        {
            Rectangle r = ToastRect();
            if (Gfx.HasArea(r)) Invalidate(Rectangle.Inflate(r, S(2), S(2)));
        }

        void ToastTick(object sender, EventArgs e)
        {
            int t = unchecked(Environment.TickCount - toastStart);
            float a;
            if (t < 150) a = t / 150f;
            else if (t < 2000) a = 1f;
            else if (t < 2300) a = 1f - (t - 2000) / 300f;
            else a = 0f;
            if (a <= 0f)
            {
                InvalidateToast();
                toastTimer.Stop();
                toastText = null;
                toastAlpha = 0f;
                return;
            }
            if (Math.Abs(a - toastAlpha) > 0.001f)
            {
                toastAlpha = a;
                InvalidateToast();
            }
        }

        void DrawToast(Graphics g)
        {
            Rectangle r = ToastRect();
            float a = toastAlpha * toastAlpha * (3 - 2 * toastAlpha);   // smoothstep
            Gfx.FillRound(g, r, r.Height / 2f, Color.FromArgb((int)(a * 245), theme.ToastBg));
            if (theme.Dark) Gfx.StrokeRound(g, r, r.Height / 2f, Color.FromArgb((int)(a * 255), theme.ToastBorder));
            Color iconColor = toastOk ? Color.FromArgb(0x6C, 0xCB, 0x5F) : Color.FromArgb(0xFF, 0x99, 0xA4);
            var iconRect = new Rectangle(r.X + S(14), r.Y, S(16), r.Height);
            TextRenderer.DrawText(g, toastOk ? "" : "", toastIconFont, iconRect,
                                  Gfx.Blend(iconColor, theme.ToastBg, a), Gfx.Center);
            var textRect = new Rectangle(iconRect.Right + S(10), r.Y, r.Right - iconRect.Right - S(10) - S(14), r.Height);
            TextRenderer.DrawText(g, toastText, uiFont, textRect, Gfx.Blend(theme.ToastText, theme.ToastBg, a),
                                  Gfx.Left | TextFormatFlags.EndEllipsis);
        }

#if SELFTEST
        internal void TestSetImage(Bitmap b) { SetImage(b); }

        internal ContextMenuStrip TestOpenMenu(string which)
        {
            Cmd c = which == "mode" ? Cmd.Mode : which == "delay" ? Cmd.Delay : Cmd.More;
            ToolButton b = buttons.Find(x => x.Cmd == c);
            OpenMenu(b);
            return c == Cmd.Mode ? modeMenu : c == Cmd.Delay ? delayMenu : moreMenu;
        }

        internal void TestHover(string which)
        {
            Cmd c = which == "new" ? Cmd.New : which == "copy" ? Cmd.Copy : Cmd.Save;
            hot = buttons.Find(x => x.Cmd == c);
            Invalidate();
        }

        internal void TestToast(string text)
        {
            toastText = text;
            toastOk = true;
            toastAlpha = 1f;
            Invalidate();
        }

        internal bool TestCopy() { return image != null && CopyOutput(); }
        internal void TestStartCapture() { StartCapture(); }
        internal bool TestCapturing { get { return capturing; } }
        internal Size TestImageSize { get { return image == null ? Size.Empty : image.Size; } }
        internal void TestSetMode(CaptureMode m) { settings.Mode = m; }
        internal void TestSetDelay(int d) { settings.Delay = d; }
#endif
    }
}
