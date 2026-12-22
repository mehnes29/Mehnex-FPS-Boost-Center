using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;
using System.ServiceProcess;
using Microsoft.Win32;

namespace SistemMonitoru
{
    internal class X3dSystemStatus
    {
        public string CpuName = "İşlemci";
        public bool IsX3d = false;
        public bool IsDualCcd = false; // 7900X3D, 7950X3D, 9900X3D, 9950X3D
        public int LogicalCores = Environment.ProcessorCount;
        public string VCacheServiceStatus = "Kurulu Değil";
        public bool VbsEnabled = false;
        public bool GameModeEnabled = true;
        public string ActivePowerPlan = "Bilinmiyor";
        public string Recommendation = "";
    }

    internal static class X3dOptimizer
    {
        public static X3dSystemStatus Inspect()
        {
            X3dSystemStatus st = new X3dSystemStatus();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name FROM Win32_Processor"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        st.CpuName = (o["Name"] ?? "İşlemci").ToString().Trim();
                        break;
                    }
                }
            }
            catch { }

            string up = st.CpuName.ToUpperInvariant();
            st.IsX3d = up.Contains("X3D");
            st.IsDualCcd = up.Contains("7900X3D") || up.Contains("7950X3D") || up.Contains("9900X3D") || up.Contains("9950X3D");

            // Check AMD 3D V-Cache Performance Optimizer service
            string[] svcNames = { "amd3dvcacheSvc", "AMD 3D V-Cache Performance Optimizer Service" };
            foreach (string sn in svcNames)
            {
                try
                {
                    using (ServiceController sc = new ServiceController(sn))
                    {
                        st.VCacheServiceStatus = sc.Status.ToString();
                        break;
                    }
                }
                catch { }
            }

            // Check VBS / Memory Integrity (HVCI)
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity"))
                {
                    if (k != null && k.GetValue("Enabled") != null)
                        st.VbsEnabled = Convert.ToInt32(k.GetValue("Enabled")) == 1;
                }
            }
            catch { }

            // Check Windows Game Mode
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\GameBar"))
                {
                    if (k != null && k.GetValue("AutoGameModeEnabled") != null)
                        st.GameModeEnabled = Convert.ToInt32(k.GetValue("AutoGameModeEnabled")) != 0;
                }
            }
            catch { }

            // Active Power Plan
            st.ActivePowerPlan = ReadPowerCfgActive();

            if (st.IsDualCcd)
                st.Recommendation = "Çift CCD X3D (" + st.CpuName + ") algılandı: AMD resmi önerisi 'Dengeli (Balanced)' güç planı + Oyun Modu AÇIK + AMD 3D V-Cache servisi AÇIK (oyunlar otomatik V-Cache CCD0'a park edilir).";
            else if (st.IsX3d)
                st.Recommendation = "Tek CCD X3D (" + st.CpuName + ") algılandı: Tüm çekirdekler 3D V-Cache'e doğrudan erişir! Yüksek Performans + VBS/HVCI Kapalı + Win32Priority=0x26 + Oyun Modu AÇIK maksimum FPS verir.";
            else
                st.Recommendation = "İşlemcin (" + st.CpuName + ") X3D değil ama VBS/HVCI kapatma, Oyun Modu ve CCD/Çekirdek optimizasyonları bu işlemcide de FPS artırır.";

            return st;
        }

        public static string ApplyOptimalX3dProfile(X3dSystemStatus st)
        {
            List<string> done = new List<string>();
            if (st == null) st = Inspect();

            // 1. Ensure Windows Game Mode ON (mandatory for AMD 3D V-Cache scheduler!)
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\GameBar"))
                    if (k != null) { k.SetValue("AutoGameModeEnabled", 1, RegistryValueKind.DWord); done.Add("Oyun Modu=AÇIK"); }
            }
            catch { }

            // 2. Power Plan according to Single-CCD vs Dual-CCD X3D architecture!
            if (st.IsDualCcd)
            {
                RunHidden("powercfg.exe", "/setactive 381b4222-f694-41f0-9685-ff5bb260df2e"); // Balanced (required for AMD 3D V-Cache Core Parking)
                done.Add("Güç Planı=Dengeli (Dual-CCD Core Parking)");
                // Ensure AMD 3D V-Cache service is running
                try
                {
                    using (ServiceController sc = new ServiceController("amd3dvcacheSvc"))
                    {
                        if (sc.Status != ServiceControllerStatus.Running) sc.Start();
                        done.Add("AMD 3D V-Cache Servisi=AKTİF");
                    }
                }
                catch { }
            }
            else
            {
                // Single-CCD X3D (5800X3D, 7800X3D, 9800X3D): High Performance + 100% min CPU state + Zero Core Parking
                RunHidden("powercfg.exe", "/setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
                RunHidden("powercfg.exe", "/setacvalueindex SCHEME_CURRENT SUB_PROCESSOR CPMINCORES 100");
                RunHidden("powercfg.exe", "/setacvalueindex SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMIN 100");
                RunHidden("powercfg.exe", "/setactive SCHEME_CURRENT");
                done.Add("Tek-CCD X3D Yüksek Performans + Core Unpark");
            }

            // 3. Gaming CPU Quantum (0x26) & MMCSS Games High Priority
            FpsBooster.ApplyUltraPerformanceTweaks();
            done.Add("Win32Priority=0x26 & MMCSS Games High");

            // 4. Disable Power Throttling & USB Selective Suspend for 8K mouse/keyboard stability on X3D
            try
            {
                using (RegistryKey k = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling"))
                    if (k != null) k.SetValue("PowerThrottlingOff", 1, RegistryValueKind.DWord);
                done.Add("Power Throttling=KAPALI");
            }
            catch { }

            return "🔥 X3D Profili Uygulandı: " + string.Join(" • ", done.ToArray());
        }

        public static string SetVbsMemoryIntegrity(bool enable)
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity"))
                    if (k != null) k.SetValue("Enabled", enable ? 1 : 0, RegistryValueKind.DWord);
                using (RegistryKey k2 = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Control\DeviceGuard"))
                    if (k2 != null) k2.SetValue("EnableVirtualizationBasedSecurity", enable ? 1 : 0, RegistryValueKind.DWord);

                return enable
                    ? "VBS / Çekirdek Yalıtımı AÇILDI (yeniden başlatmada aktif olur)."
                    : "✓ VBS / Çekirdek Yalıtımı KAPATILDI — X3D oyunlarda +%5–%12 FPS artışı (yeniden başlatmada aktif olur)!";
            }
            catch (Exception ex) { return "VBS ayar hatası: " + ex.Message; }
        }

        public static string PinRunningGamesToCcd0()
        {
            // Pin running game processes to first half of logical cores (CCD0 = 3D V-Cache cores on Dual-CCD X3D)
            int total = Environment.ProcessorCount;
            int ccd0Cores = Math.Max(4, total / 2);
            if (ccd0Cores > 16) ccd0Cores = 16;
            long mask = (1L << ccd0Cores) - 1L;
            int pinned = 0;
            string[] gameHints = { "cs2", "valorant", "fortnite", "r5apex", "league of legends", "gta5", "pubg", "cod", "cyberpunk", "eldenring", "zula", "rustclient", "overwatch" };
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    string pn = p.ProcessName.ToLowerInvariant();
                    foreach (string h in gameHints)
                    {
                        if (pn.Contains(h))
                        {
                            p.ProcessorAffinity = new IntPtr(mask);
                            p.PriorityClass = ProcessPriorityClass.High;
                            pinned++;
                            break;
                        }
                    }
                }
                catch { }
                finally { try { p.Dispose(); } catch { } }
            }
            return pinned > 0
                ? string.Format("✓ {0} çalışan oyun CCD0 (3D V-Cache: İlk {1} izlek) + Yüksek Öncelik'e sabitlendi!", pinned, ccd0Cores)
                : "Şu an çalışan oyun bulunamadı (oyunu açıp tekrar basabilirsin).";
        }

        private static string ReadPowerCfgActive()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("powercfg.exe", "/getactivescheme")
                {
                    UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true,
                    StandardOutputEncoding = System.Text.Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage)
                };
                using (Process p = Process.Start(psi))
                {
                    string outp = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(2000);
                    int idx = outp.IndexOf('(');
                    int idx2 = outp.LastIndexOf(')');
                    if (idx >= 0 && idx2 > idx) return outp.Substring(idx + 1, idx2 - idx - 1).Trim();
                }
            }
            catch { }
            return "Standart";
        }

        private static void RunHidden(string file, string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
                using (Process p = Process.Start(psi)) { if (p != null) p.WaitForExit(4000); }
            }
            catch { }
        }
    }
}
