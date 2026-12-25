using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Cut
{
    internal sealed partial class MainForm
    {
        bool exporting;
        readonly Timer openTimer = new Timer { Interval = 150 };
        readonly Queue<string[]> openQueue = new Queue<string[]>();

        void ChooseFiles()
        {
            using (var open = new OpenFileDialog { Title = "Open image", Filter = ImageIO.OpenFilter, Multiselect = true })
                if (open.ShowDialog(this) == DialogResult.OK) OpenFiles(open.FileNames);
        }

        void OpenFiles(string[] files)
        {
            int failed = 0;
            foreach (string file in files)
            {
                try
                {
                    Bitmap pixels;
                    using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        pixels = ImageIO.Decode(stream, true);
                    SetImage(pixels, Path.GetFileName(file));
                }
                catch (Exception) { failed++; }
            }
            if (failed != 0) ShowToast(failed == 1 ? "Couldn't open that image" : "Couldn't open " + failed + " images", false);
        }

        public void OpenFromExplorer(string[] files)
        {
            if (IsDisposed) return;
            openQueue.Enqueue(files);
            DrainOpenQueue();
        }

        void DrainOpenQueue()
        {
            openTimer.Stop();
            openTimer.Tick -= RetryOpen;
            if (capturing || Capture || !Enabled || Form.ActiveForm != null && Form.ActiveForm != this)
            {
                openTimer.Tick += RetryOpen;
                openTimer.Start();
                return;
            }
            while (openQueue.Count != 0) OpenFiles(openQueue.Dequeue());
            ActivateFromOtherInstance();
        }

        void RetryOpen(object sender, EventArgs e) { DrainOpenQueue(); }

        protected override void OnDragEnter(DragEventArgs e)
        {
            base.OnDragEnter(e);
            if (!exporting && !capturing && e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (!exporting && !capturing && files != null) OpenFiles(files);
        }

        void ViewerSettings()
        {
            try
            {
                ViewerRegistration.Register();
                Process.Start("ms-settings:defaultapps?registeredAppUser=Cut");
            }
            catch (Exception)
            {
                ShowToast("Use Open with → Cut in File Explorer", false);
            }
        }
    }

    internal static class ViewerRegistration
    {
        const string Capabilities = @"Software\Cut\Capabilities";
        const string ProgId = "Cut.Image";
        static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".jfif", ".bmp", ".tif", ".tiff", ".gif" };
        static string Command { get { return "\"" + Application.ExecutablePath + "\" \"%1\""; } }

        public static void Register()
        {
            string exe = Application.ExecutablePath;
            using (var app = Registry.CurrentUser.CreateSubKey(Capabilities))
            {
                app.SetValue("ApplicationName", "Cut");
                app.SetValue("ApplicationDescription", "View, capture and edit images");
                app.SetValue("ApplicationIcon", "\"" + exe + "\",0");
                using (var formats = app.CreateSubKey("FileAssociations"))
                    foreach (var ext in Extensions)
                        formats.SetValue(ext, ProgId);
            }
            using (var cls = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ProgId))
            {
                cls.SetValue("", "Cut image");
                using (var icon = cls.CreateSubKey("DefaultIcon")) icon.SetValue("", "\"" + exe + "\",0");
                using (var cmd = cls.CreateSubKey(@"shell\open\command")) cmd.SetValue("", Command);
            }
            foreach (string ext in Extensions)
                using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ext + @"\OpenWithProgids"))
                    key.SetValue(ProgId, new byte[0], RegistryValueKind.None);
            using (var apps = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications"))
                apps.SetValue("Cut", Capabilities);
            Notify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }

        public static void Unregister()
        {
            var root = Registry.CurrentUser;
            using (var cmd = root.OpenSubKey(@"Software\Classes\" + ProgId + @"\shell\open\command"))
                if (cmd == null || !string.Equals(cmd.GetValue("") as string, Command, StringComparison.OrdinalIgnoreCase)) return;
            foreach (string ext in Extensions)
                using (var key = root.OpenSubKey(@"Software\Classes\" + ext + @"\OpenWithProgids", true))
                    if (key != null) key.DeleteValue(ProgId, false);
            using (var apps = root.OpenSubKey(@"Software\RegisteredApplications", true))
                if (apps != null && apps.GetValue("Cut") as string == Capabilities) apps.DeleteValue("Cut", false);
            root.DeleteSubKeyTree(Capabilities, false);
            root.DeleteSubKeyTree(@"Software\Classes\" + ProgId, false);
            Notify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }

        [System.Runtime.InteropServices.DllImport("shell32.dll", EntryPoint = "SHChangeNotify")]
        static extern void Notify(int id, int flags, IntPtr item1, IntPtr item2);
    }
}
