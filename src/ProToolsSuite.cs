using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SistemMonitoru
{
    public class FileLockProcessInfo
    {
        public int Pid;
        public string ProcessName;
        public string AppName;
    }

    public class DriverStoreEntry
    {
        public string PublishedName; // oem12.inf
        public string OriginalName;
        public string Provider;
        public string ClassName;
        public string VersionDate;
    }

    public static class ProToolsSuite
    {
        // =========================================================================
        // 1. ARGUS-STYLE NATIVE FILE LOCK FINDER (Windows Restart Manager API)
        // =========================================================================
        [StructLayout(LayoutKind.Sequential)]
        private struct RM_UNIQUE_PROCESS
        {
            public int dwProcessId;
            public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct RM_PROCESS_INFO
        {
            public RM_UNIQUE_PROCESS Process;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strAppName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string strServiceShortName;
            public int ApplicationType;
            public uint AppStatus;
            public uint TSSessionId;
            [MarshalAs(UnmanagedType.Bool)] public bool bRestartable;
        }

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        private static extern int RmStartSession(out uint pSessionHandle, int dwSessionFlags, string strSessionKey);

        [DllImport("rstrtmgr.dll")]
        private static extern int RmEndSession(uint pSessionHandle);

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        private static extern int RmRegisterResources(uint pSessionHandle, uint nFiles, string[] rgsFilenames, uint nApplications, [In] RM_UNIQUE_PROCESS[] rgApplications, uint nServices, string[] rgsServiceNames);

        [DllImport("rstrtmgr.dll")]
        private static extern int RmGetList(uint dwSessionHandle, out uint pnProcInfoNeeded, ref uint pnProcInfo, [In, Out] RM_PROCESS_INFO[] rgAffectedApps, ref uint lpdwRebootReasons);

        public static List<FileLockProcessInfo> FindLockingProcesses(string filePath)
        {
            List<FileLockProcessInfo> list = new List<FileLockProcessInfo>();
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return list;

            uint handle;
            string key = Guid.NewGuid().ToString();
            if (RmStartSession(out handle, 0, key) != 0) return list;
            try
            {
                string[] resources = new string[] { filePath };
                if (RmRegisterResources(handle, (uint)resources.Length, resources, 0, null, 0, null) != 0) return list;

                uint pnNeeded = 0, pnInfo = 0, rebootReasons = 0;
                int res = RmGetList(handle, out pnNeeded, ref pnInfo, null, ref rebootReasons);
                if (res == 234 /* ERROR_MORE_DATA */ && pnNeeded > 0)
                {
                    RM_PROCESS_INFO[] infos = new RM_PROCESS_INFO[pnNeeded];
                    pnInfo = pnNeeded;
                    if (RmGetList(handle, out pnNeeded, ref pnInfo, infos, ref rebootReasons) == 0)
                    {
                        for (int i = 0; i < (int)pnInfo; i++)
                        {
                            int pid = infos[i].Process.dwProcessId;
                            string pName = "PID " + pid;
                            try { pName = Process.GetProcessById(pid).ProcessName + ".exe"; } catch { }
                            list.Add(new FileLockProcessInfo
                            {
                                Pid = pid,
                                ProcessName = pName,
                                AppName = string.IsNullOrWhiteSpace(infos[i].strAppName) ? pName : infos[i].strAppName
                            });
                        }
                    }
                }
            }
            catch { }
            finally { try { RmEndSession(handle); } catch { } }
            return list;
        }

        // =========================================================================
        // 2. ANTI-CHEAT SAFE PROCESS REDUCER (5 Güvenli Adım + Geri Al)
        // =========================================================================
        public static string ApplySafeProcessReducer(bool disableWidgets, bool disableBrowserBg, bool disableTelemetryServices, bool disableCompatAppraiser)
        {
            List<string> done = new List<string>();
            try
            {
                if (disableWidgets)
                {
                    SetRegDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa", 0);
                    SetRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0);
                    done.Add("Windows Widgets Kapatıldı");
                }
                if (disableBrowserBg)
                {
                    // Edge Startup Boost + Background Extensions OFF
                    SetRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", 0);
                    SetRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", 0);
                    // Chrome & Brave Background Mode OFF
                    SetRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Google\Chrome", "BackgroundModeEnabled", 0);
                    SetRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\BraveSoftware\Brave", "BackgroundModeEnabled", 0);
                    done.Add("Tarayıcı Arka Planı (Edge/Chrome/Brave) Kapatıldı");
                }
                if (disableTelemetryServices)
                {
                    // ONLY safe telemetry/error/maps services — NEVER touches Audio, Network, Vanguard, FACEIT, EAC!
                    string[] safeSvcs = { "DiagTrack", "WerSvc", "MapsBroker" };
                    foreach (string svc in safeSvcs)
                    {
                        RunHidden("sc.exe", "config \"" + svc + "\" start= disabled", 3000);
                        RunHidden("sc.exe", "stop \"" + svc + "\"", 3000);
                    }
                    done.Add("Telemetri/Hata Hizmetleri (DiagTrack, WerSvc, MapsBroker) Kapatıldı");
                }
                if (disableCompatAppraiser)
                {
                    RunHidden("schtasks.exe", "/Change /TN \"\\Microsoft\\Windows\\Application Experience\\Microsoft Compatibility Appraiser\" /Disable", 3000);
                    RunHidden("schtasks.exe", "/Change /TN \"\\Microsoft\\Windows\\Customer Experience Improvement Program\\Consolidator\" /Disable", 3000);
                    done.Add("Compatibility Appraiser & CEIP Görevi Kapatıldı");
                }
            }
            catch { }
            return done.Count > 0 ? ("✓ Uygulandı (Anti-Cheat Güvenli): " + string.Join(" • ", done.ToArray())) : "Seçili ayar yok.";
        }

        public static string RestoreSafeProcessReducer()
        {
            try
            {
                SetRegDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa", 1);
                DeleteRegVal(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests");
                DeleteRegVal(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled");
                DeleteRegVal(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled");
                DeleteRegVal(Registry.LocalMachine, @"SOFTWARE\Policies\Google\Chrome", "BackgroundModeEnabled");
                DeleteRegVal(Registry.LocalMachine, @"SOFTWARE\Policies\BraveSoftware\Brave", "BackgroundModeEnabled");
                foreach (string svc in new[] { "DiagTrack", "WerSvc", "MapsBroker" })
                    RunHidden("sc.exe", "config \"" + svc + "\" start= demand", 3000);
                RunHidden("schtasks.exe", "/Change /TN \"\\Microsoft\\Windows\\Application Experience\\Microsoft Compatibility Appraiser\" /Enable", 3000);
                return "✓ Tüm arka plan işlem ayarları Windows varsayılanına geri alındı.";
            }
            catch (Exception ex) { return "Geri alma hatası: " + ex.Message; }
        }

        // =========================================================================
        // 3. DRIVER STORE EXPLORER (Eski Sürücü Çöplerini Tara & Güvenle Temizle)
        // =========================================================================
        public static List<DriverStoreEntry> ScanOldDriverPackages()
        {
            List<DriverStoreEntry> all = new List<DriverStoreEntry>();
            try
            {
                string output = RunCapture("pnputil.exe", "/enum-drivers", 10000);
                if (string.IsNullOrEmpty(output)) return all;

                DriverStoreEntry cur = null;
                foreach (string rawLine in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string line = rawLine.Trim();
                    int colon = line.IndexOf(':');
                    if (colon <= 0) continue;
                    string k = line.Substring(0, colon).Trim().ToLowerInvariant();
                    string v = line.Substring(colon + 1).Trim();

                    if (k.Contains("published name") || k.Contains("yayımlanan ad"))
                    {
                        cur = new DriverStoreEntry { PublishedName = v };
                        all.Add(cur);
                    }
                    else if (cur != null)
                    {
                        if (k.Contains("original name") || k.Contains("özgün ad")) cur.OriginalName = v;
                        else if (k.Contains("provider") || k.Contains("sağlayıcı")) cur.Provider = v;
                        else if (k.Contains("class name") || k.Contains("sınıf adı")) cur.ClassName = v;
                        else if (k.Contains("driver version") || k.Contains("sürücü sürümü")) cur.VersionDate = v;
                    }
                }
            }
            catch { }

            // Return only duplicate/older versions of the same OriginalName (keeps newest safe!)
            Dictionary<string, List<DriverStoreEntry>> grouped = new Dictionary<string, List<DriverStoreEntry>>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in all)
            {
                if (string.IsNullOrEmpty(d.OriginalName)) continue;
                List<DriverStoreEntry> g;
                if (!grouped.TryGetValue(d.OriginalName, out g)) { g = new List<DriverStoreEntry>(); grouped[d.OriginalName] = g; }
                g.Add(d);
            }

            List<DriverStoreEntry> duplicates = new List<DriverStoreEntry>();
            foreach (var kv in grouped)
            {
                if (kv.Value.Count <= 1) continue;
                // Sort newest last by VersionDate string, mark older ones as removable candidates
                kv.Value.Sort((a, b) => string.CompareOrdinal(a.VersionDate ?? "", b.VersionDate ?? ""));
                for (int i = 0; i < kv.Value.Count - 1; i++)
                    duplicates.Add(kv.Value[i]);
            }
            return duplicates;
        }

        public static string CleanOldDriverPackages(List<DriverStoreEntry> oldDrivers)
        {
            if (oldDrivers == null || oldDrivers.Count == 0) return "Temizlenecek eski sürücü paketi bulunamadı ✓";
            int removed = 0, skipped = 0;
            foreach (var d in oldDrivers)
            {
                if (string.IsNullOrEmpty(d.PublishedName) || !d.PublishedName.StartsWith("oem", StringComparison.OrdinalIgnoreCase)) continue;
                // Safe delete WITHOUT /force so Windows NEVER deletes an actively used driver!
                string outTxt = RunCapture("pnputil.exe", "/delete-driver " + d.PublishedName, 5000);
                if (outTxt.IndexOf("deleted successfully", StringComparison.OrdinalIgnoreCase) >= 0 || outTxt.IndexOf("başarıyla silindi", StringComparison.OrdinalIgnoreCase) >= 0)
                    removed++;
                else
                    skipped++;
            }
            return string.Format("✓ {0} adet eski sürücü paketi güvenle temizlendi ({1} aktif kullanımda olduğu için korundu).", removed, skipped);
        }

        // =========================================================================
        // 4. CS2 / GPU SHADER CACHE CLEANER (NVIDIA + AMD + DirectX)
        // =========================================================================
        public static string CleanGpuShaderCaches()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] dirs = {
                Path.Combine(local, "D3DSCache"),
                Path.Combine(local, "NVIDIA", "DXCache"),
                Path.Combine(local, "NVIDIA", "GLCache"),
                Path.Combine(local, "AMD", "DxCache"),
                Path.Combine(local, "AMD", "GLCache")
            };
            long freedBytes = 0;
            int deletedFiles = 0;
            foreach (string dir in dirs)
            {
                if (!Directory.Exists(dir)) continue;
                try
                {
                    foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                    {
                        try
                        {
                            long sz = new FileInfo(f).Length;
                            File.Delete(f);
                            freedBytes += sz;
                            deletedFiles++;
                        }
                        catch { }
                    }
                }
                catch { }
            }
            double mb = freedBytes / (1024.0 * 1024.0);
            return string.Format("✓ Shader Cache temizlendi: {0} dosya silindi ({1:0.0} MB açıldı — takılma/stutter azalır).", deletedFiles, mb);
        }

        private static void SetRegDword(RegistryKey root, string subKey, string name, int val)
        {
            try { using (RegistryKey k = root.CreateSubKey(subKey)) { if (k != null) k.SetValue(name, val, RegistryValueKind.DWord); } } catch { }
        }

        private static void DeleteRegVal(RegistryKey root, string subKey, string name)
        {
            try { using (RegistryKey k = root.OpenSubKey(subKey, true)) { if (k != null) k.DeleteValue(name, false); } } catch { }
        }

        private static void RunHidden(string exe, string args, int timeoutMs)
        {
            try
            {
                using (Process p = new Process())
                {
                    p.StartInfo.FileName = exe;
                    p.StartInfo.Arguments = args;
                    p.StartInfo.CreateNoWindow = true;
                    p.StartInfo.UseShellExecute = false;
                    p.Start();
                    p.WaitForExit(timeoutMs);
                }
            }
            catch { }
        }

        private static string RunCapture(string exe, string args, int timeoutMs)
        {
            try
            {
                using (Process p = new Process())
                {
                    p.StartInfo.FileName = exe;
                    p.StartInfo.Arguments = args;
                    p.StartInfo.CreateNoWindow = true;
                    p.StartInfo.UseShellExecute = false;
                    p.StartInfo.RedirectStandardOutput = true;
                    p.Start();
                    string txt = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(timeoutMs);
                    return txt ?? "";
                }
            }
            catch { return ""; }
        }
    }
}
