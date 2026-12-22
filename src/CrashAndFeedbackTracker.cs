using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace SistemMonitoru
{
    internal static class CrashAndFeedbackTracker
    {
        private static readonly object _logLock = new object();

        public static string LogFilePath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KontrolPanel");
                try { Directory.CreateDirectory(dir); } catch { }
                return Path.Combine(dir, "diagnostics_log.txt");
            }
        }

        public static void LogEvent(string category, string detail)
        {
            lock (_logLock)
            {
                try
                {
                    string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] [{1}] (v{2}) {3}",
                        DateTime.Now, category, AutoUpdater.CurrentVersion, (detail ?? "").Replace("\r", " ").Replace("\n", " | "));
                    File.AppendAllText(LogFilePath, line + Environment.NewLine, Encoding.UTF8);

                    // Keep log tidy (max ~200 KB)
                    FileInfo fi = new FileInfo(LogFilePath);
                    if (fi.Exists && fi.Length > 204800)
                    {
                        string[] all = File.ReadAllLines(LogFilePath, Encoding.UTF8);
                        int skip = Math.Max(0, all.Length - 150);
                        List<string> keep = new List<string>();
                        for (int i = skip; i < all.Length; i++) keep.Add(all[i]);
                        File.WriteAllLines(LogFilePath, keep.ToArray(), Encoding.UTF8);
                    }
                }
                catch { }
            }
        }

        public static string ReadRecentLogs(int maxLines)
        {
            lock (_logLock)
            {
                try
                {
                    if (!File.Exists(LogFilePath)) return "Henüz kaydedilmiş çökme veya FPS drop kaydı yok ✓";
                    string[] lines = File.ReadAllLines(LogFilePath, Encoding.UTF8);
                    if (lines.Length == 0) return "Henüz kaydedilmiş çökme veya FPS drop kaydı yok ✓";
                    int start = Math.Max(0, lines.Length - maxLines);
                    StringBuilder sb = new StringBuilder();
                    for (int i = start; i < lines.Length; i++) sb.AppendLine(lines[i]);
                    return sb.ToString().Trim();
                }
                catch { return "Log okunamadı."; }
            }
        }

        public static List<string> ReadRecentWindowsCrashEvents(int maxEvents)
        {
            List<string> list = new List<string>();
            try
            {
                using (EventLog el = new EventLog("Application"))
                {
                    for (int i = el.Entries.Count - 1; i >= 0 && list.Count < maxEvents; i--)
                    {
                        EventLogEntry e = el.Entries[i];
                        if (e.EntryType != EventLogEntryType.Error) continue;
                        string src = e.Source ?? "";
                        if (src.IndexOf("Application Error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            src.IndexOf("Application Hang", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            src.IndexOf(".NET Runtime", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            string msg = (e.Message ?? "").Replace("\r", " ").Replace("\n", " ");
                            if (msg.Length > 130) msg = msg.Substring(0, 130) + "...";
                            list.Add(string.Format("[{0:dd.MM HH:mm}] {1}: {2}", e.TimeGenerated, src, msg));
                        }
                    }
                }
            }
            catch { }
            return list;
        }

        public static string BuildGitHubIssueUrl(string category, string title, string userDescription, bool includeDiagnostics, Snapshot snap)
        {
            string repo = AutoUpdater.GetConfiguredRepo();
            string cleanTitle = string.Format("[{0}] {1}", category, string.IsNullOrEmpty(title) ? "Kullanıcı Hata Bildirimi" : title.Trim());

            StringBuilder body = new StringBuilder();
            body.AppendLine("### Hata / Geri Bildirim Açıklaması");
            body.AppendLine(string.IsNullOrEmpty(userDescription) ? "(Açıklama girilmedi)" : userDescription.Trim());
            body.AppendLine();
            body.AppendLine("### Uygulama Bilgisi");
            body.AppendLine("- **Uygulama:** Mehnex FPS Boost Center v" + AutoUpdater.CurrentVersion);
            body.AppendLine("- **Kategori:** " + category);
            body.AppendLine("- **İşletim Sistemi:** " + Environment.OSVersion.VersionString + " (64-bit)");

            if (includeDiagnostics)
            {
                body.AppendLine();
                body.AppendLine("### Anonim Donanım Özeti (Kişisel Veri İçermez)");
                if (snap != null)
                {
                    body.AppendLine("- **CPU:** " + snap.CpuName + " (" + snap.CpuTemp + "°C, " + snap.CpuClockMhz + " MHz)");
                    body.AppendLine("- **GPU:** " + snap.GpuName + " (" + snap.GpuTemp + "°C, " + snap.GpuClockMhz + " MHz)");
                    body.AppendLine("- **RAM:** " + snap.RamUsed + " / " + snap.RamTotal + " GB");
                    body.AppendLine("- **Fanlar:** " + snap.Fans.Count + " kanal | **Monitörler:** " + snap.Monitors.Count);
                }
                string recentLogs = ReadRecentLogs(12);
                if (!string.IsNullOrEmpty(recentLogs) && !recentLogs.StartsWith("Henüz"))
                {
                    body.AppendLine();
                    body.AppendLine("### Son Çökme / FPS Drop Kayıtları");
                    body.AppendLine("```");
                    body.AppendLine(recentLogs);
                    body.AppendLine("```");
                }
            }

            string bodyStr = body.ToString();
            if (bodyStr.Length > 3500) bodyStr = bodyStr.Substring(0, 3500) + "\n...";
            string label = category.Contains("Özellik") ? "enhancement" : "bug";
            return "https://github.com/" + repo + "/issues/new?labels=" + Uri.EscapeDataString(label)
                 + "&title=" + Uri.EscapeDataString(cleanTitle)
                 + "&body=" + Uri.EscapeDataString(bodyStr);
        }

        public static void ClearLogs()
        {
            lock (_logLock)
            {
                try { if (File.Exists(LogFilePath)) File.Delete(LogFilePath); } catch { }
            }
        }
    }
}
