using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace SistemMonitoru
{
    internal class UpdateCheckResult
    {
        public bool Success;
        public bool HasUpdate;
        public string CurrentVersion = AutoUpdater.CurrentVersion;
        public string LatestVersion = "";
        public string ReleaseNotes = "";
        public string DownloadUrl = "";
        public string ReleasePageUrl = "";
        public string Message = "";
    }

    internal static class AutoUpdater
    {
        public const string CurrentVersion = "2.5.2";
        // Default GitHub repository (can be overridden via update_repo.txt next to MehnexFPSBoostCenter.exe)
        public const string DefaultGitHubRepo = "mehnes29/Mehnex-FPS-Boost-Center";

        public static string GetConfiguredRepo()
        {
            try
            {
                string cfg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "update_repo.txt");
                if (File.Exists(cfg))
                {
                    string txt = File.ReadAllText(cfg, Encoding.UTF8).Trim();
                    if (!string.IsNullOrEmpty(txt) && txt.Contains("/")) return txt;
                }
            }
            catch { }
            return DefaultGitHubRepo;
        }

        public static UpdateCheckResult CheckForUpdate()
        {
            UpdateCheckResult res = new UpdateCheckResult { CurrentVersion = CurrentVersion };
            string repo = GetConfiguredRepo();
            string apiUrl = "https://api.github.com/repos/" + repo + "/releases/latest";
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(apiUrl);
                req.UserAgent = "MehnexFPSBoostCenter-AutoUpdater/" + CurrentVersion;
                req.Accept = "application/vnd.github+json";
                req.Timeout = 8000;

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    string json = sr.ReadToEnd();
                    string tag = ExtractJsonString(json, "tag_name");
                    string htmlUrl = ExtractJsonString(json, "html_url");
                    string body = ExtractJsonString(json, "body");
                    string assetUrl = ExtractSetupAssetUrl(json);

                    string cleanLatest = (tag ?? "").Trim().TrimStart('v', 'V');
                    res.Success = true;
                    res.LatestVersion = string.IsNullOrEmpty(cleanLatest) ? CurrentVersion : cleanLatest;
                    res.ReleasePageUrl = string.IsNullOrEmpty(htmlUrl) ? ("https://github.com/" + repo + "/releases/latest") : htmlUrl;
                    res.DownloadUrl = assetUrl;
                    res.ReleaseNotes = string.IsNullOrEmpty(body) ? "Yeni Ã¶zellikler, performans iyileÅŸtirmeleri ve hata dÃ¼zeltmeleri." : body.Replace("\\r\\n", "\n").Replace("\\n", "\n");
                    res.HasUpdate = IsNewerVersion(res.LatestVersion, CurrentVersion);
                    res.Message = res.HasUpdate
                        ? string.Format("Yeni sÃ¼rÃ¼m hazÄ±r: v{0} (Mevcut: v{1})", res.LatestVersion, CurrentVersion)
                        : string.Format("Uygulama gÃ¼ncel âœ“ (v{0})", CurrentVersion);
                }
            }
            catch (WebException wex)
            {
                HttpWebResponse hr = wex.Response as HttpWebResponse;
                if (hr != null && (int)hr.StatusCode == 404)
                {
                    res.Success = true;
                    res.HasUpdate = false;
                    res.Message = "GÃ¼ncel (v" + CurrentVersion + ") â€” HenÃ¼z GitHub Release yayÄ±nlanmamÄ±ÅŸ (" + repo + ").";
                }
                else
                {
                    res.Success = false;
                    res.Message = "GÃ¼ncelleme sunucusuna baÄŸlanÄ±lamadÄ±: " + wex.Message;
                }
            }
            catch (Exception ex)
            {
                res.Success = false;
                res.Message = "GÃ¼ncelleme kontrol hatasÄ±: " + ex.Message;
            }
            return res;
        }

        public static string DownloadAndInstallUpdate(UpdateCheckResult info, Action<int> onProgress)
        {
            if (info == null || string.IsNullOrEmpty(info.DownloadUrl))
            {
                if (info != null && !string.IsNullOrEmpty(info.ReleasePageUrl))
                {
                    try { Process.Start(info.ReleasePageUrl); } catch { }
                    return "Ä°ndirme sayfasÄ± tarayÄ±cÄ±da aÃ§Ä±ldÄ±.";
                }
                return "GeÃ§erli indirme baÄŸlantÄ±sÄ± bulunamadÄ±.";
            }

            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;
                string tmpSetup = Path.Combine(Path.GetTempPath(), "Mehnex_FPS_Boost_Center_Update.exe");
                try { if (File.Exists(tmpSetup)) File.Delete(tmpSetup); } catch { }

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(info.DownloadUrl);
                req.UserAgent = "MehnexFPSBoostCenter-AutoUpdater/" + CurrentVersion;
                req.Timeout = 30000;

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream src = resp.GetResponseStream())
                using (FileStream dst = new FileStream(tmpSetup, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    long total = resp.ContentLength;
                    byte[] buf = new byte[32768];
                    long readTotal = 0;
                    int n;
                    while ((n = src.Read(buf, 0, buf.Length)) > 0)
                    {
                        dst.Write(buf, 0, n);
                        readTotal += n;
                        if (total > 0 && onProgress != null)
                        {
                            int pct = (int)Math.Min(100, Math.Round((readTotal * 100.0) / total));
                            onProgress(pct);
                        }
                    }
                }

                if (!File.Exists(tmpSetup) || new FileInfo(tmpSetup).Length < 500000)
                    return "Ä°ndirilen kurulum dosyasÄ± eksik gÃ¶rÃ¼nÃ¼yor.";

                // Launch silent updater (PrepareToInstall automatically closes current KontrolPanel.exe and relaunches updated version!)
                Process.Start(new ProcessStartInfo(tmpSetup, "/SILENT /NORESTART")
                {
                    UseShellExecute = true,
                    Verb = "runas"
                });
                return "âœ“ GÃ¼ncelleme indirildi â€” kurulum otomatik baÅŸlatÄ±lÄ±yor...";
            }
            catch (Exception ex)
            {
                return "GÃ¼ncelleme indirilemedi: " + ex.Message;
            }
        }

        public static bool IsNewerVersion(string latest, string current)
        {
            try
            {
                Version v1 = new Version(NormalizeVer(latest));
                Version v2 = new Version(NormalizeVer(current));
                return v1 > v2;
            }
            catch { return false; }
        }

        private static string NormalizeVer(string v)
        {
            string s = Regex.Replace(v ?? "0.0.0", @"[^0-9\.]", "");
            string[] parts = s.Split(new[] { '.' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 1) return parts[0] + ".0.0";
            if (parts.Length == 2) return parts[0] + "." + parts[1] + ".0";
            if (parts.Length >= 3) return parts[0] + "." + parts[1] + "." + parts[2];
            return "0.0.0";
        }

        private static string ExtractJsonString(string json, string key)
        {
            Match m = Regex.Match(json ?? "", "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? m.Groups[1].Value : "";
        }

        private static string ExtractSetupAssetUrl(string json)
        {
            // Prefer KontrolPanel_Setup.exe asset
            foreach (Match m in Regex.Matches(json ?? "", "\"browser_download_url\"\\s*:\\s*\"([^\"]+)\""))
            {
                string u = m.Groups[1].Value;
                if (u.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return u;
            }
            return "";
        }
    }
}









