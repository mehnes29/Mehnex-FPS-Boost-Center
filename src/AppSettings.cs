using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace SistemMonitoru
{
    public static class AppSettings
    {
        public const string AutoStartTaskName = "MehnexFPSBoostCenter_AutoStart";

        public static bool StartMinimized = false;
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
                if (!enable)
                {
                    using (Process pd = new Process())
                    {
                        pd.StartInfo.FileName = "schtasks.exe";
                        pd.StartInfo.Arguments = "/Delete /TN \"" + AutoStartTaskName + "\" /F";
                        pd.StartInfo.CreateNoWindow = true;
                        pd.StartInfo.UseShellExecute = false;
                        pd.Start();
                        pd.WaitForExit(4000);
                    }
                    return "✓ Windows açılışında otomatik başlatma KAPATILDI.";
                }

                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                string workDir = Path.GetDirectoryName(exePath) ?? "";
                string userId = Environment.UserDomainName + "\\" + Environment.UserName;
                string argXml = minimized ? "<Arguments>--minimized</Arguments>" : "";

                // Official Task Scheduler XML: works on Laptop Battery, never stops on battery, 10s logon delay for Explorer Tray + PawnIO/GPU drivers, Admin HighestAvailable, WorkingDirectory set!
                string xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                    "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                    "  <RegistrationInfo><Description>Mehnex FPS Boost Center Otomatik Baslatma</Description></RegistrationInfo>\r\n" +
                    "  <Triggers><LogonTrigger><Enabled>true</Enabled><Delay>PT10S</Delay></LogonTrigger></Triggers>\r\n" +
                    "  <Principals><Principal id=\"Author\"><UserId>" + System.Security.SecurityElement.Escape(userId) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
                    "  <Settings>\r\n" +
                    "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
                    "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
                    "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
                    "    <AllowHardTerminate>false</AllowHardTerminate>\r\n" +
                    "    <StartWhenAvailable>true</StartWhenAvailable>\r\n" +
                    "    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n" +
                    "    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n" +
                    "    <Enabled>true</Enabled>\r\n" +
                    "  </Settings>\r\n" +
                    "  <Actions Context=\"Author\"><Exec>\r\n" +
                    "    <Command>\"" + System.Security.SecurityElement.Escape(exePath) + "\"</Command>\r\n" +
                    "    " + argXml + "\r\n" +
                    "    <WorkingDirectory>" + System.Security.SecurityElement.Escape(workDir) + "</WorkingDirectory>\r\n" +
                    "  </Exec></Actions>\r\n" +
                    "</Task>";

                string tmpXml = Path.Combine(Path.GetTempPath(), "mehnex_autostart_task.xml");
                File.WriteAllText(tmpXml, xml, Encoding.Unicode);
                int exitCode;
                using (Process p = new Process())
                {
                    p.StartInfo.FileName = "schtasks.exe";
                    p.StartInfo.Arguments = "/Create /TN \"" + AutoStartTaskName + "\" /XML \"" + tmpXml + "\" /F";
                    p.StartInfo.CreateNoWindow = true;
                    p.StartInfo.UseShellExecute = false;
                    p.Start();
                    p.WaitForExit(5000);
                    exitCode = p.ExitCode;
                }
                try { File.Delete(tmpXml); } catch { }

                if (exitCode == 0)
                    return "✓ Windows açılışında otomatik başlatma AÇILDI (Pil uyumlu + 10sn gecikmeli • " + (minimized ? "Sistem Tepsisi" : "Normal Pencere") + ").";
                return "Görev Zamanlayıcı hatası (Kod " + exitCode + ") — Yönetici yetkisi gerekir.";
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
