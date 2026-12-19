using System;
using System.Drawing;
using System.Globalization;
using System.IO;

namespace Cut
{
    internal enum CaptureMode { Region = 0, FullScreen = 1, AllScreens = 2 }

    /// <summary>Small key=value settings file in %APPDATA%\Cut.</summary>
    internal sealed class Settings
    {
        public Rectangle Bounds = Rectangle.Empty;
        public bool Maximized;
        public CaptureMode Mode = CaptureMode.Region;
        public int Delay;
        public bool AutoCopy = true;
        public bool CaptureOnLaunch;
        public bool QuickLaunch;
        public bool AutoSave;
        public string SaveFolder = "";
        public int SaveFilter = 1;
#pragma warning disable 0649   // only set by the self-test build
        public bool ReadOnly;
#pragma warning restore 0649

        static string Folder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cut"); }
        }

        static string FilePath { get { return Path.Combine(Folder, "settings.ini"); } }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string key = line.Substring(0, i).Trim();
                    string val = line.Substring(i + 1).Trim();
                    int n;
                    switch (key)
                    {
                        case "Bounds": s.Bounds = ParseRect(val); break;
                        case "Maximized": s.Maximized = val == "1"; break;
                        case "Mode":
                            if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && Enum.IsDefined(typeof(CaptureMode), n))
                                s.Mode = (CaptureMode)n;
                            break;
                        case "Delay":
                            if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 0 && n <= 30) s.Delay = n;
                            break;
                        case "AutoCopy": s.AutoCopy = val != "0"; break;
                        case "CaptureOnLaunch": s.CaptureOnLaunch = val == "1"; break;
                        case "QuickLaunch": s.QuickLaunch = val == "1"; break;
                        case "AutoSave": s.AutoSave = val == "1"; break;
                        case "SaveFolder": s.SaveFolder = val; break;
                        case "SaveFilter":
                            if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 1 && n <= 3) s.SaveFilter = n;
                            break;
                    }
                }
            }
            catch (Exception) { }
            return s;
        }

        public void Save()
        {
            if (ReadOnly) return;
            try
            {
                Directory.CreateDirectory(Folder);
                var ci = CultureInfo.InvariantCulture;
                File.WriteAllLines(FilePath, new[]
                {
                    "Bounds=" + string.Format(ci, "{0},{1},{2},{3}", Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height),
                    "Maximized=" + (Maximized ? "1" : "0"),
                    "Mode=" + ((int)Mode).ToString(ci),
                    "Delay=" + Delay.ToString(ci),
                    "AutoCopy=" + (AutoCopy ? "1" : "0"),
                    "CaptureOnLaunch=" + (CaptureOnLaunch ? "1" : "0"),
                    "QuickLaunch=" + (QuickLaunch ? "1" : "0"),
                    "AutoSave=" + (AutoSave ? "1" : "0"),
                    "SaveFolder=" + (SaveFolder ?? ""),
                    "SaveFilter=" + SaveFilter.ToString(ci),
                });
            }
            catch (Exception) { }
        }

        static Rectangle ParseRect(string v)
        {
            var parts = v.Split(',');
            if (parts.Length != 4) return Rectangle.Empty;
            int[] n = new int[4];
            for (int i = 0; i < 4; i++)
                if (!int.TryParse(parts[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n[i])) return Rectangle.Empty;
            return new Rectangle(n[0], n[1], n[2], n[3]);
        }
    }
}
