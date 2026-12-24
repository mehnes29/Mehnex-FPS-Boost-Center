using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace SistemMonitoru
{
    public static class AppSettings
    {
        public const string AutoStartTaskName = "MehnexFPSBoostCenter_AutoStart";

        public static bool StartMinimized = true;
        public static bool MinimizeToTray = true;
        public static bool AutoCheckUpdates = true;
        public static bool AutoRestorePoint24h = true;
        public static bool AutoHudOnGame = false;
        public static bool AlwaysOnTop = false;
        public static int PollIntervalMs = 1000;

        public static string SettingsDir
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KontrolPanel");
                try { if (!Directory.Exists(d)) Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }

        private static string SettingsFile { get { return Path.Combine(SettingsDir, "app_settings.txt"); } }

        public static void Load()
        {
            try
            {
                if (!File.Exists(SettingsFile)) return;
                foreach (string raw in File.ReadAllLines(SettingsFile, Encoding.UTF8))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = raw.Substring(0, eq).Trim();
                    string v = raw.Substring(eq + 1).Trim();
                    bool bv; int iv;
                    if (k == "StartMinimized" && bool.TryParse(v, out bv)) StartMinimized = bv;
                    else if (k == "MinimizeToTray" && bool.TryParse(v, out bv)) MinimizeToTray = bv;
                    else if (k == "AutoCheckUpdates" && bool.TryParse(v, out bv)) AutoCheckUpdates = bv;
                    else if (k == "AutoRestorePoint24h" && bool.TryParse(v, out bv)) AutoRestorePoint24h = bv;
                    else if (k == "AutoHudOnGame" && bool.TryParse(v, out bv)) AutoHudOnGame = bv;
                    else if (k == "AlwaysOnTop" && bool.TryParse(v, out bv)) AlwaysOnTop = bv;
                    else if (k == "PollIntervalMs" && int.TryParse(v, out iv) && iv >= 500 && iv <= 5000) PollIntervalMs = iv;
                }
            }
            catch { }
        }

        public static void Save()
        {
            try
            {
                string[] lines = {
                    "StartMinimized=" + StartMinimized,
                    "MinimizeToTray=" + MinimizeToTray,
                    "AutoCheckUpdates=" + AutoCheckUpdates,
                    "AutoRestorePoint24h=" + AutoRestorePoint24h,
                    "AutoHudOnGame=" + AutoHudOnGame,
                    "AlwaysOnTop=" + AlwaysOnTop,
                    "PollIntervalMs=" + PollIntervalMs
                };
                File.WriteAllLines(SettingsFile, lines, new UTF8Encoding(false));
            }
            catch { }
        }

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (Process p = new Process())
                {
                    p.StartInfo.FileName = "schtasks.exe";
                    p.StartInfo.Arguments = "/Query /TN \"" + AutoStartTaskName + "\"";
                    p.StartInfo.CreateNoWindow = true;
                    p.StartInfo.UseShellExecute = false;
                    p.Start();
                    p.WaitForExit(3000);
                    return p.ExitCode == 0;
                }
            }
            catch { return false; }
        }

        public static string SetAutoStart(bool enable, bool minimized)
        {
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                string args = enable
                    ? ("/Create /TN \"" + AutoStartTaskName + "\" /TR \"\\\"" + exePath + "\\\"" + (minimized ? " --minimized" : "") + "\" /SC ONLOGON /RL HIGHEST /F")
                    : ("/Delete /TN \"" + AutoStartTaskName + "\" /F");

                using (Process p = new Process())
                {
                    p.StartInfo.FileName = "schtasks.exe";
                    p.StartInfo.Arguments = args;
                    p.StartInfo.CreateNoWindow = true;
                    p.StartInfo.UseShellExecute = false;
                    p.Start();
                    p.WaitForExit(4000);
                    if (enable && p.ExitCode == 0)
                        return "✓ Windows açılışında otomatik başlatma AÇILDI (" + (minimized ? "Sistem Tepsisi" : "Normal Pencere") + ").";
                    if (!enable)
                        return "✓ Windows açılışında otomatik başlatma KAPATILDI.";
                    return "Görev Zamanlayıcı hatası (Kod " + p.ExitCode + ") — Yönetici yetkisi gerekir.";
                }
            }
            catch (Exception ex) { return "Hata: " + ex.Message; }
        }

        public static string ExportSettingsToDesktop()
        {
            try
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string dst = Path.Combine(desktop, "Mehnex_Ayar_Yedegi_" + DateTime.Now.ToString("yyyyMMdd_HHmm"));
                Directory.CreateDirectory(dst);
                int count = 0;
                if (Directory.Exists(SettingsDir))
                {
                    foreach (string f in Directory.GetFiles(SettingsDir))
                    {
                        File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
                        count++;
                    }
                }
                string langDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MehnexFPSBoostCenter");
                if (Directory.Exists(langDir))
                {
                    foreach (string f in Directory.GetFiles(langDir))
                    {
                        File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
                        count++;
                    }
                }
                return "✓ " + count + " ayar dosyası Masaüstüne yedeklendi: " + Path.GetFileName(dst);
            }
            catch (Exception ex) { return "Yedekleme hatası: " + ex.Message; }
        }

        public static string ClearLogs()
        {
            int n = 0;
            try
            {
                foreach (string name in new[] { "diagnostics_log.txt", "crash_log.txt" })
                {
                    string p = Path.Combine(SettingsDir, name);
                    if (File.Exists(p)) { File.Delete(p); n++; }
                }
            }
            catch { }
            return "✓ " + n + " hata/tanılama günlüğü temizlendi.";
        }

        public static string ResetAllSettings()
        {
            try
            {
                StartMinimized = true;
                MinimizeToTray = true;
                AutoCheckUpdates = true;
                AutoRestorePoint24h = true;
                AutoHudOnGame = false;
                AlwaysOnTop = false;
                PollIntervalMs = 1000;
                Save();
                foreach (string name in new[] { "hud_studio_cfg.txt", "hud_pos.txt", "theme.txt", "ui_studio.txt" })
                {
                    string p = Path.Combine(SettingsDir, name);
                    if (File.Exists(p)) { try { File.Delete(p); } catch { } }
                }
                return "✓ Tüm uygulama, tema ve HUD ayarları varsayılana sıfırlandı.";
            }
            catch (Exception ex) { return "Sıfırlama hatası: " + ex.Message; }
        }
    }
}
