using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace MiniEditorApp
{
    // 設定は %APPDATA%\MiniEditor\settings.ini に key=value 形式で保存する
    class AppSettings
    {
        public const int MaxRecent = 10;

        public string FontName = "MS Gothic";
        public float FontSize = 11f;
        public int Zoom = 100;
        public bool WordWrap = false;
        public bool AutoIndent = true;
        public bool IndentWithSpaces = false;
        public int IndentSize = 4;
        public bool AutoSave = true;
        public int AutoSaveSeconds = 60;
        public Rectangle WindowBounds = Rectangle.Empty;
        public bool Maximized = false;
        public bool ShowPreview = false;
        public List<string> RecentFiles = new List<string>();

        public static string Folder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiniEditor"); }
        }

        static string FilePath
        {
            get { return Path.Combine(Folder, "settings.ini"); }
        }

        public static AppSettings Load()
        {
            AppSettings s = new AppSettings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                Dictionary<string, string> d = new Dictionary<string, string>();
                foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1);
                }

                string v;
                if (d.TryGetValue("FontName", out v) && v.Length > 0) s.FontName = v;
                s.FontSize = GetFloat(d, "FontSize", s.FontSize);
                s.Zoom = GetInt(d, "Zoom", s.Zoom);
                s.WordWrap = GetBool(d, "WordWrap", s.WordWrap);
                s.AutoIndent = GetBool(d, "AutoIndent", s.AutoIndent);
                s.IndentWithSpaces = GetBool(d, "IndentWithSpaces", s.IndentWithSpaces);
                s.IndentSize = GetInt(d, "IndentSize", s.IndentSize);
                s.AutoSave = GetBool(d, "AutoSave", s.AutoSave);
                s.AutoSaveSeconds = GetInt(d, "AutoSaveSeconds", s.AutoSaveSeconds);
                s.Maximized = GetBool(d, "Maximized", s.Maximized);
                s.ShowPreview = GetBool(d, "ShowPreview", s.ShowPreview);

                if (d.TryGetValue("WindowBounds", out v))
                {
                    string[] p = v.Split(',');
                    int x, y, w, h;
                    if (p.Length == 4 &&
                        int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out x) &&
                        int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out y) &&
                        int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out w) &&
                        int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out h))
                        s.WindowBounds = new Rectangle(x, y, w, h);
                }

                for (int i = 0; i < MaxRecent; i++)
                    if (d.TryGetValue("Recent" + i, out v) && v.Length > 0) s.RecentFiles.Add(v);

                if (s.IndentSize < 1 || s.IndentSize > 16) s.IndentSize = 4;
                if (s.AutoSaveSeconds < 10) s.AutoSaveSeconds = 10;
                if (s.FontSize < 4f || s.FontSize > 96f) s.FontSize = 11f;
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                StringBuilder sb = new StringBuilder();
                Put(sb, "FontName", FontName);
                Put(sb, "FontSize", FontSize.ToString(CultureInfo.InvariantCulture));
                Put(sb, "Zoom", Zoom.ToString(CultureInfo.InvariantCulture));
                Put(sb, "WordWrap", WordWrap.ToString());
                Put(sb, "AutoIndent", AutoIndent.ToString());
                Put(sb, "IndentWithSpaces", IndentWithSpaces.ToString());
                Put(sb, "IndentSize", IndentSize.ToString(CultureInfo.InvariantCulture));
                Put(sb, "AutoSave", AutoSave.ToString());
                Put(sb, "AutoSaveSeconds", AutoSaveSeconds.ToString(CultureInfo.InvariantCulture));
                Put(sb, "Maximized", Maximized.ToString());
                Put(sb, "ShowPreview", ShowPreview.ToString());
                Put(sb, "WindowBounds", string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3}",
                    WindowBounds.X, WindowBounds.Y, WindowBounds.Width, WindowBounds.Height));
                for (int i = 0; i < RecentFiles.Count && i < MaxRecent; i++)
                    Put(sb, "Recent" + i, RecentFiles[i]);
                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        public void AddRecent(string path)
        {
            RecentFiles.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
            RecentFiles.Insert(0, path);
            while (RecentFiles.Count > MaxRecent) RecentFiles.RemoveAt(RecentFiles.Count - 1);
        }

        static void Put(StringBuilder sb, string key, string value)
        {
            sb.Append(key).Append('=').Append(value).Append("\r\n");
        }

        static int GetInt(Dictionary<string, string> d, string key, int def)
        {
            string v; int r;
            return d.TryGetValue(key, out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out r) ? r : def;
        }

        static float GetFloat(Dictionary<string, string> d, string key, float def)
        {
            string v; float r;
            return d.TryGetValue(key, out v) && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out r) ? r : def;
        }

        static bool GetBool(Dictionary<string, string> d, string key, bool def)
        {
            string v; bool r;
            return d.TryGetValue(key, out v) && bool.TryParse(v, out r) ? r : def;
        }
    }
}
