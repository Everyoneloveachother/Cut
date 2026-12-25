using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace Cut
{
    internal sealed partial class MainForm
    {
        readonly List<TabDocument> tabs = new List<TabDocument>();
        readonly Timer sessionTimer = new Timer { Interval = 800 };
        readonly Edits blank = new Edits();
        TabDocument current;
        long usage;
        string sessionFolder;
        int firstTab, serial;
        bool indexDirty;
        Edits edits { get { return current == null ? blank : current.Editor; } }
        int TabsHeight { get { return tabs.Count == 0 ? 0 : S(36); } }
        string IndexPath { get { return Path.Combine(sessionFolder, "tabs.txt"); } }

        void StartWorkspace(string[] files, string folder)
        {
            sessionFolder = folder ?? (settings.ReadOnly ? null :
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cut", "Tabs"));
            sessionTimer.Tick += (o, e) => SaveWorkspace(false);
            string active = null;
            bool problem = false;
            if (sessionFolder != null && File.Exists(IndexPath))
            {
                try
                {
                    var ids = new HashSet<Guid>();
                    foreach (string line in File.ReadAllLines(IndexPath))
                    {
                        if (active == null) { active = line; continue; }
                        try
                        {
                            var tab = TabDocument.Parse(line);
                            if (!ids.Add(tab.Id)) continue;
                            tabs.Add(tab);
                            int n;
                            if (tab.Name.StartsWith("Capture ") && int.TryParse(tab.Name.Substring(8), out n))
                                serial = Math.Max(serial, n);
                        }
                        catch (Exception) { problem = true; }
                    }
                }
                catch (IOException) { problem = true; }
                catch (UnauthorizedAccessException) { problem = true; }
            }

            if (files != null && files.Length != 0)
            {
                startHidden = false;
                OpenFiles(files);
            }
            if (current == null && tabs.Count > 0)
            {
                var last = tabs.Find(d => d.Id.ToString("N") == active) ?? tabs[0];
                if (!SwitchTo(last))
                    foreach (var tab in tabs)
                        if (tab != last && SwitchTo(tab)) { problem = true; break; }
            }
            if (problem) ShowToast("Some tabs couldn't be restored", false);
        }

        void ScheduleSave(bool content)
        {
            if (sessionFolder == null) return;
            if (content && current != null) current.Dirty = true;
            indexDirty = true;
            sessionTimer.Stop();
            sessionTimer.Interval = 800;
            sessionTimer.Start();
        }

        bool SaveWorkspace(bool wait)
        {
            sessionTimer.Stop();
            if (sessionFolder == null) return true;
            try
            {
                RememberView();
                bool busy = false;
                foreach (var tab in tabs)
                {
                    if (!wait && tab == current && annotating && tab.Dirty) continue;
                    if (wait || !busy || !tab.Dirty) tab.Save(sessionFolder, wait);
                    if (tab.HasWriter || tab.Dirty) busy = true;
                }
                if (busy)
                {
                    sessionTimer.Interval = 200;
                    sessionTimer.Start();
                    return true;
                }
                if (indexDirty || wait)
                {
                    var text = new StringBuilder();
                    text.AppendLine(current == null ? "" : current.Id.ToString("N"));
                    foreach (var tab in tabs) text.AppendLine(tab.IndexLine());
                    var data = Encoding.UTF8.GetBytes(text.ToString());
                    TabDocument.AtomicWrite(IndexPath, stream => stream.Write(data, 0, data.Length));
                    indexDirty = false;
                }
                TrimInactive();
                return true;
            }
            catch (Exception)
            {
                ShowToast("Couldn't save tabs. Check free disk space.", false);
                return false;
            }
        }

        void TrimInactive()
        {
            const long budget = 128L * 1024 * 1024;
            var loaded = tabs.FindAll(d => d.Editor != null && d != current);
            loaded.Sort((a, b) => b.Used.CompareTo(a.Used));
            long used = 0;
            foreach (var d in loaded)
            {
                used += d.Editor.BitmapBytes;
                if (used > budget && !d.Dirty && !d.HasWriter) d.Dispose();
            }
        }

        void RememberView()
        {
            if (current == null) return;
            current.Zoom = zoom;
            current.X = panX;
            current.Y = panY;
        }

        void FinishWork()
        {
            FinishLabel(true);
            EndStroke();
            ClearSelection();
            if (selecting) FinishRegion(true);
            if (cropping) FinishCrop(false);
            if (annotating)
            {
                edits.EndSession(false);
                annotating = false;
                ScheduleSave(true);
            }
            RememberView();
        }

        void SetImage(Bitmap b, string name = null)
        {
            var tab = new TabDocument { Name = name ?? "Capture " + (++serial), Editor = new Edits() };
            tab.Editor.Reset(b);
            tabs.Add(tab);
            SwitchTo(tab);
            ScheduleSave(true);
        }

        bool SwitchTo(TabDocument tab)
        {
            if (current == tab) return true;
            if (tab != null)
            {
                try { tab.Load(sessionFolder); }
                catch (Exception) { ShowToast("Couldn't open " + tab.Name, false); return false; }
            }
            FinishWork();
            current = tab;
            SetHot(null);
            DismissToast();
            ResetZoom();
            if (tab != null)
            {
                tab.Used = ++usage;
                imageTime = tab.Created;
                zoom = tab.Zoom;
                panX = tab.X;
                panY = tab.Y;
            }
            tool = DrawingTool.Pen;
            dragCandidate = editsPending = false;
            dragTempPath = null;
            DropPreview();
            Cursor = Cursors.Default;
            Text = tab == null ? "Cut 1.4" : tab.Name + "  –  Cut 1.4";
            LayoutButtons();
            EnsureVisibleTab();
            ScheduleSave(false);
            Invalidate();
            return true;
        }

        void CloseTab(TabDocument tab)
        {
            int i = tabs.IndexOf(tab);
            if (i < 0) return;
            if (current == tab)
            {
                if (selecting) FinishRegion(false);
                var other = tabs.Count < 2 ? null : tabs[i + 1 < tabs.Count ? i + 1 : i - 1];
                if (!SwitchTo(other)) SwitchTo(null);
            }
            tabs.RemoveAt(i);
            try
            {
                try { tab.FinishWrite(); } catch (Exception) { }
                if (sessionFolder != null) File.Delete(tab.FileName(sessionFolder));
            }
            catch (Exception) { ShowToast("Couldn't remove the saved tab", false); }
            tab.Dispose();
            EnsureVisibleTab();
            LayoutButtons();
            ScheduleSave(false);
            Invalidate();
        }

        void CycleTab(int delta)
        {
            if (tabs.Count != 0) SwitchTo(tabs[(tabs.IndexOf(current) + delta + tabs.Count) % tabs.Count]);
        }

        // Tab strip uses the same sizing, color and drawing system as the toolbar.
        int Slots
        {
            get
            {
                int count = (ClientSize.Width - S(24)) / S(128);
                return count >= tabs.Count ? Math.Max(1, count) :
                    Math.Max(1, (ClientSize.Width - S(88)) / S(128));
            }
        }
        int TabWidth
        {
            get
            {
                int room = ClientSize.Width - S(tabs.Count > Slots ? 88 : 24);
                return Math.Min(S(180), room / Math.Max(1, Math.Min(Slots, tabs.Count)));
            }
        }

        void EnsureVisibleTab()
        {
            int index = tabs.IndexOf(current);
            firstTab = Limit(firstTab, 0, Math.Max(0, tabs.Count - Slots));
            if (index < 0) return;
            if (index < firstTab) firstTab = index;
            if (index >= firstTab + Slots) firstTab = index - Slots + 1;
        }

        Rectangle TabBox(int i)
        {
            return new Rectangle(S(12) + (i - firstTab) * TabWidth, ToolbarHeight + S(2), TabWidth - S(3), TabsHeight - S(5));
        }
        Rectangle CloseBox(Rectangle r) { return new Rectangle(r.Right - S(26), r.Y + (r.Height - S(22)) / 2, S(22), S(22)); }
        Rectangle ScrollBox(int i) { return new Rectangle(ClientSize.Width - S(i == 0 ? 72 : 42), ToolbarHeight, S(30), TabsHeight); }
        bool InStrip(Point point) { return point.Y >= ToolbarHeight && point.Y < ToolbarHeight + TabsHeight; }
        void ScrollTabs(int delta)
        {
            firstTab = Limit(firstTab + delta, 0, Math.Max(0, tabs.Count - Slots));
            InvalidateStrip();
        }

        void InvalidateStrip() { Invalidate(new Rectangle(0, ToolbarHeight, ClientSize.Width, TabsHeight)); }

        bool ClickTab(MouseEventArgs e)
        {
            if (!InStrip(e.Location)) return false;
            if (e.Button != MouseButtons.Left && e.Button != MouseButtons.Middle) return true;
            if (tabs.Count > Slots)
                for (int i = 0; i < 2; i++)
                    if (ScrollBox(i).Contains(e.Location)) { ScrollTabs(i == 0 ? -1 : 1); return true; }
            for (int i = firstTab; i < Math.Min(firstTab + Slots, tabs.Count); i++)
            {
                var r = TabBox(i);
                if (!r.Contains(e.Location)) continue;
                if (CloseBox(r).Contains(e.Location) || e.Button == MouseButtons.Middle) CloseTab(tabs[i]);
                else SwitchTo(tabs[i]);
                break;
            }
            return true;
        }

        void DrawTabs(Graphics g)
        {
            var mouse = PointToClient(Cursor.Position);
            int end = Math.Min(firstTab + Slots, tabs.Count);
            for (int i = firstTab; i < end; i++)
            {
                var r = TabBox(i);
                bool active = tabs[i] == current;
                bool over = r.Contains(mouse);
                if (active || over) Gfx.FillRound(g, r, S(5), active ? theme.Canvas : theme.Hover);
                if (active)
                    using (var accent = new SolidBrush(theme.Accent))
                        g.FillRectangle(accent, r.Left + S(9), r.Bottom - S(2), r.Width - S(18), Math.Max(2, S(2)));
                else if (i > firstTab && !over && tabs[i - 1] != current)
                    using (var edge = new SolidBrush(theme.Divider))
                        g.FillRectangle(edge, r.X - S(2), r.Y + S(8), 1, r.Height - S(16));
                var label = new Rectangle(r.Left + S(11), r.Top, r.Width - S(39), r.Height);
                var hint = g.TextRenderingHint;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                using (var format = new StringFormat(StringFormatFlags.NoWrap)
                    { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                using (var brush = new SolidBrush(active || over ? theme.Text : theme.SubText))
                    g.DrawString(tabs[i].Name, smallFont, brush, label, format);
                g.TextRenderingHint = hint;
                var close = CloseBox(r);
                if (close.Contains(mouse)) Gfx.FillRound(g, close, S(4), theme.Divider);
                PaintText(g, "\uE711", chevronFont, close, theme.SubText);
            }
            if (tabs.Count <= Slots) return;
            for (int i = 0; i < 2; i++)
            {
                bool can = i == 0 ? firstTab > 0 : end < tabs.Count;
                var r = ScrollBox(i);
                if (can && r.Contains(mouse)) Gfx.FillRound(g, Rectangle.Inflate(r, 0, -S(4)), S(5), theme.Hover);
                PaintText(g, i == 0 ? "\uE76B" : "\uE76C", chevronFont, r, can ? theme.Text : theme.Disabled);
            }
        }
    }
}
