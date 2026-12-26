using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace AntigravityPet
{
    public enum MovementMode
    {
        PerchAndPace = 0,
        FreeRoam = 1,
        Still = 2
    }

    public enum MeterViewMode
    {
        UltraMinimal = 0, // Tiny circular Gemini Weekly ring ONLY, smallest possible footprint!
        Compact = 1,      // Clean frosted card with Gemini 5h, Gemini Wk, Claude/GPT
        Expanded = 2      // Full breakdown with local reset clock times & quick actions
    }

    public sealed class PetSettings
    {
        public double WindowLeft { get; set; }
        public double WindowTop { get; set; }
        public bool HasSavedPosition { get; set; }
        public int RefreshIntervalSeconds { get; set; }
        public bool AlwaysOnTop { get; set; }
        public MeterViewMode ViewMode { get; set; }
        public bool ShowMeter { get; set; }
        public MovementMode MoveMode { get; set; }
        public int PetScale { get; set; }
        public double Opacity { get; set; }

        public PetSettings()
        {
            RefreshIntervalSeconds = 60;
            AlwaysOnTop = true;
            ViewMode = MeterViewMode.UltraMinimal;
            ShowMeter = true;
            MoveMode = MovementMode.Still;
            PetScale = 3;
            Opacity = 0.98;
        }

        private static string SettingsPath
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    ".gemini",
                    "antigravity-pet"
                );
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "settings.json");
            }
        }

        public static PetSettings Load()
        {
            var s = new PetSettings();
            try
            {
                string p = SettingsPath;
                if (!File.Exists(p)) return s;
                var js = new JavaScriptSerializer();
                var d = js.DeserializeObject(File.ReadAllText(p, Encoding.UTF8)) as Dictionary<string, object>;
                if (d == null) return s;

                s.WindowLeft = GetDouble(d, "windowLeft", 0);
                s.WindowTop = GetDouble(d, "windowTop", 0);
                s.HasSavedPosition = GetBool(d, "hasSavedPosition", false);
                s.RefreshIntervalSeconds = ClampInt(GetInt(d, "refreshIntervalSeconds", 60), 15, 600);
                s.AlwaysOnTop = GetBool(d, "alwaysOnTop", true);

                if (d.ContainsKey("viewMode"))
                {
                    s.ViewMode = (MeterViewMode)ClampInt(GetInt(d, "viewMode", 0), 0, 2);
                }
                else
                {
                    // Default newly upgraded installations to UltraMinimal so the user immediately sees the new ring mode
                    s.ViewMode = MeterViewMode.UltraMinimal;
                }

                s.ShowMeter = GetBool(d, "showMeter", true);
                s.MoveMode = (MovementMode)ClampInt(GetInt(d, "moveMode", 2), 0, 2);
                s.PetScale = ClampInt(GetInt(d, "petScale", 3), 2, 4);
                s.Opacity = Math.Max(0.45, Math.Min(1.0, GetDouble(d, "opacity", 0.98)));
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                var d = new Dictionary<string, object>
                {
                    { "windowLeft", Math.Round(WindowLeft, 1) },
                    { "windowTop", Math.Round(WindowTop, 1) },
                    { "hasSavedPosition", HasSavedPosition },
                    { "refreshIntervalSeconds", RefreshIntervalSeconds },
                    { "alwaysOnTop", AlwaysOnTop },
                    { "viewMode", (int)ViewMode },
                    { "showMeter", ShowMeter },
                    { "moveMode", (int)MoveMode },
                    { "petScale", PetScale },
                    { "opacity", Math.Round(Opacity, 2) }
                };
                var js = new JavaScriptSerializer();
                File.WriteAllText(SettingsPath, js.Serialize(d), new UTF8Encoding(false));
            }
            catch { }
        }

        private const string StartupRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string StartupAppName = "AntigravityCyberCat";

        public static bool IsStartupEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(StartupRegPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(StartupAppName);
                    return val != null && !string.IsNullOrWhiteSpace(val.ToString());
                }
            }
            catch { return false; }
        }

        public static void SetStartupEnabled(bool enable, string exePath)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(StartupRegPath, true))
                {
                    if (key == null) return;
                    if (enable) key.SetValue(StartupAppName, "\"" + exePath + "\"");
                    else key.DeleteValue(StartupAppName, false);
                }
            }
            catch { }
        }

        private static int ClampInt(int v, int min, int max)
        {
            return v < min ? min : (v > max ? max : v);
        }

        private static int GetInt(Dictionary<string, object> d, string k, int fb)
        {
            object v;
            if (d.TryGetValue(k, out v) && v != null)
            {
                try { return Convert.ToInt32(v); } catch { }
            }
            return fb;
        }

        private static double GetDouble(Dictionary<string, object> d, string k, double fb)
        {
            object v;
            if (d.TryGetValue(k, out v) && v != null)
            {
                try { return Convert.ToDouble(v); } catch { }
            }
            return fb;
        }

        private static bool GetBool(Dictionary<string, object> d, string k, bool fb)
        {
            object v;
            if (d.TryGetValue(k, out v) && v != null)
            {
                if (v is bool) return (bool)v;
                bool b;
                if (bool.TryParse(v.ToString(), out b)) return b;
            }
            return fb;
        }
    }
}
