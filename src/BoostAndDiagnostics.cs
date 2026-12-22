using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Net.NetworkInformation;
using System.ServiceProcess;
using Microsoft.Win32;

namespace SistemMonitoru
{
    internal class SystemAuditIssue
    {
        public string Title;
        public string Detail;
        public string Severity; // "KRİTİK", "ORTA", "İYİ"
        public int Penalty;
        public string FixKey;   // Optional 1-click fix identifier
    }

    internal class SystemScoreReport
    {
        public int Score; // 0..100
        public string Grade;
        public List<SystemAuditIssue> Issues = new List<SystemAuditIssue>();
    }

    internal class FormatAppDef
    {
        public string Name;
        public string Category;
        public string WingetId;
        public bool DefaultChecked;
    }

    internal static class BoostAndDiagnostics
    {
        public static bool IsLaptopPc()
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT ChassisTypes FROM Win32_SystemEnclosure"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        ushort[] types = o["ChassisTypes"] as ushort[];
                        if (types != null)
                        {
                            foreach (ushort t in types)
                                if (t == 8 || t == 9 || t == 10 || t == 11 || t == 14 || t == 30 || t == 31 || t == 32) return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        // ==================== 1) SYSTEM SCORE & FPS LOSS ANALYZER ====================
        public static SystemScoreReport RunSystemScoreAudit(double cpuTemp, double gpuTemp, double ramUsedPct)
        {
            SystemScoreReport rep = new SystemScoreReport { Score = 100 };

            // 1. Fast Startup (causes AMD/NVIDIA driver resets & kernel bloat!)
            bool fastBootOn = IsFastStartupEnabled();
            if (fastBootOn)
            {
                rep.Score -= 10;
                rep.Issues.Add(new SystemAuditIssue
                {
                    Title = "Windows Hızlı Başlatma (Fast Startup) AÇIK",
                    Detail = "AMD/NVIDIA sürücü ayarlarının sıfırlanmasına ve çekirdek belleğinin şişmesine yol açar.",
                    Severity = "ORTA", Penalty = 10, FixKey = "disable_fastboot"
                });
            }
            else rep.Issues.Add(new SystemAuditIssue { Title = "Hızlı Başlatma Kapalı", Detail = "Temiz çekirdek başlatma aktif ✓", Severity = "İYİ" });

            // 2. Windows Game Mode
            bool gameModeOn = true;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\GameBar"))
                    if (k != null && k.GetValue("AutoGameModeEnabled") != null)
                        gameModeOn = Convert.ToInt32(k.GetValue("AutoGameModeEnabled")) != 0;
            }
            catch { }
            if (!gameModeOn)
            {
                rep.Score -= 8;
                rep.Issues.Add(new SystemAuditIssue { Title = "Windows Oyun Modu Kapalı", Detail = "Oyun sırasında arka plan kaynak önceliği düşük kalıyor.", Severity = "ORTA", Penalty = 8, FixKey = "enable_gamemode" });
            }
            else rep.Issues.Add(new SystemAuditIssue { Title = "Windows Oyun Modu Açık", Detail = "Oyun önceliği aktif ✓", Severity = "İYİ" });

            // 3. HAGS (Hardware Accelerated GPU Scheduling)
            bool hagsOn = false;
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers"))
                    if (k != null && k.GetValue("HwSchMode") != null) hagsOn = Convert.ToInt32(k.GetValue("HwSchMode")) == 2;
            }
            catch { }
            if (!hagsOn)
            {
                rep.Score -= 7;
                rep.Issues.Add(new SystemAuditIssue { Title = "Donanım Hızlandırmalı GPU Zamanlama (HAGS) Kapalı", Detail = "Modern RTX/RX kartlarda giriş gecikmesini ve DLSS Frame Gen desteğini iyileştirir.", Severity = "ORTA", Penalty = 7, FixKey = "enable_hags" });
            }
            else rep.Issues.Add(new SystemAuditIssue { Title = "GPU Zamanlama (HAGS) Aktif", Detail = "Düşük GPU gecikmesi açık ✓", Severity = "İYİ" });

            // 4. SysMain (Superfetch) & RAM Pressure
            bool sysMainRunning = false;
            try { using (var sc = new ServiceController("SysMain")) sysMainRunning = (sc.Status == ServiceControllerStatus.Running); } catch { }
            if (sysMainRunning)
            {
                rep.Score -= 8;
                rep.Issues.Add(new SystemAuditIssue { Title = "SysMain (Superfetch) Arka Planda Çalışıyor", Detail = "RAM ve disk önbelleğini gereksiz şişirerek oyunlarda anlık takılmaya (stutter) yol açabilir.", Severity = "ORTA", Penalty = 8, FixKey = "stop_sysmain" });
            }
            else rep.Issues.Add(new SystemAuditIssue { Title = "SysMain Devre Dışı", Detail = "Gereksiz disk/RAM ön-yüklemesi kapalı ✓", Severity = "İYİ" });

            // 5. High RAM Usage
            if (ramUsedPct >= 75)
            {
                rep.Score -= 12;
                rep.Issues.Add(new SystemAuditIssue { Title = string.Format("Yüksek RAM Kullanımı (%{0:0})", ramUsedPct), Detail = "Boş RAM azaldıkça Windows diske (Pagefile) yazar ve FPS düşer.", Severity = "KRİTİK", Penalty = 12, FixKey = "purge_ram" });
            }
            else rep.Issues.Add(new SystemAuditIssue { Title = string.Format("RAM Kullanımı Sağlıklı (%{0:0})", ramUsedPct), Detail = "Yeterli boş bellek mevcut ✓", Severity = "İYİ" });

            // 6. Win32PrioritySeparation (0x26 gaming quantum)
            int prioSep = 2;
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\PriorityControl"))
                    if (k != null && k.GetValue("Win32PrioritySeparation") != null) prioSep = Convert.ToInt32(k.GetValue("Win32PrioritySeparation"));
            }
            catch { }
            if (prioSep != 0x26)
            {
                rep.Score -= 8;
                rep.Issues.Add(new SystemAuditIssue { Title = "CPU Zamanlayıcı Oyun Profilinde Değil", Detail = "Win32PrioritySeparation=0x26 ile %1 Low FPS ve akıcılık artırılabilir.", Severity = "ORTA", Penalty = 8, FixKey = "ultra_perf" });
            }
            else rep.Issues.Add(new SystemAuditIssue { Title = "CPU Oyun Zamanlayıcısı (0x26) Aktif", Detail = "Düşük frametime dalgalanması aktif ✓", Severity = "İYİ" });

            // 7. Temperatures
            if (cpuTemp >= 85)
            {
                rep.Score -= 15;
                rep.Issues.Add(new SystemAuditIssue { Title = string.Format("İşlemci Çok Sıcak ({0:0}°C)", cpuTemp), Detail = "Thermal throttling (frekans düşüşü) FPS kaybettiriyor olabilir. Fanları artır!", Severity = "KRİTİK", Penalty = 15 });
            }
            if (gpuTemp >= 83)
            {
                rep.Score -= 15;
                rep.Issues.Add(new SystemAuditIssue { Title = string.Format("Ekran Kartı Çok Sıcak ({0:0}°C)", gpuTemp), Detail = "GPU boost saat hızı düşüyor olabilir. Fanları hızlandır!", Severity = "KRİTİK", Penalty = 15 });
            }

            if (rep.Score < 10) rep.Score = 10;
            rep.Grade = rep.Score >= 90 ? "MÜKEMMEL (S+)" : (rep.Score >= 75 ? "İYİ (A)" : (rep.Score >= 55 ? "ORTA (B — İyileştirilebilir)" : "DÜŞÜK (C — Boost Önerilir)"));
            return rep;
        }

        public static string ApplyQuickAuditFix(string fixKey)
        {
            if (fixKey == "disable_fastboot") return SetFastStartup(false);
            if (fixKey == "enable_gamemode")
            {
                try { using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\GameBar")) if (k != null) k.SetValue("AutoGameModeEnabled", 1, RegistryValueKind.DWord); } catch { }
                return "✓ Windows Oyun Modu açıldı.";
            }
            if (fixKey == "enable_hags")
            {
                try { using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", true)) if (k != null) k.SetValue("HwSchMode", 2, RegistryValueKind.DWord); } catch { }
                return "✓ HAGS (GPU Zamanlama) açıldı (yeniden başlatmada tam aktif olur).";
            }
            if (fixKey == "stop_sysmain") return MemoryEngine.FixWindowsRamManagement(false, true, false);
            if (fixKey == "purge_ram") return MemoryEngine.DeepPurgeRam(true, true, true);
            if (fixKey == "ultra_perf") return FpsBooster.ApplyUltraPerformanceTweaks();
            return "Uygulandı ✓";
        }

        // ==================== 2) BEFORE / AFTER MICRO-BENCHMARK ====================
        private static int _lastBenchScore = 0;

        public static string RunQuickPerformanceBench()
        {
            Stopwatch sw = Stopwatch.StartNew();
            // Pure CPU + Memory bandwidth + Timer latency micro-benchmark (takes ~0.7 sec, deterministic)
            long acc = 0;
            int[] arr = new int[2000000];
            for (int i = 0; i < arr.Length; i++) arr[i] = (i * 31) ^ (i >> 3);
            for (int r = 0; r < 6; r++)
                for (int i = 0; i < arr.Length; i += 4)
                    acc += arr[i] + arr[i + 1] - arr[i + 2] + arr[i + 3];
            sw.Stop();
            double ms = Math.Max(1.0, sw.Elapsed.TotalMilliseconds);
            int score = (int)Math.Round(100000.0 / ms) + (int)(acc & 0x3);
            string diffStr = "";
            if (_lastBenchScore > 0)
            {
                double pct = ((score - _lastBenchScore) / (double)_lastBenchScore) * 100.0;
                diffStr = string.Format("  |  Önceki: {0} ({1}{2:0.0}%)", _lastBenchScore, pct >= 0 ? "+" : "", pct);
            }
            _lastBenchScore = score;
            return string.Format("📈 Sistem Performans Skoru: {0} puan  ({1:0.0} ms){2}", score, ms, diffStr);
        }

        // ==================== 3) LAG DIAGNOSIS: HOME ROUTER vs ISP LINE ====================
        public static string DiagnoseLagSource()
        {
            string gw = "";
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    foreach (var g in ni.GetIPProperties().GatewayAddresses)
                    {
                        if (g.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                        {
                            gw = g.Address.ToString(); break;
                        }
                    }
                    if (!string.IsNullOrEmpty(gw)) break;
                }
            }
            catch { }

            double gwAvg, gwJitter; int gwLoss;
            MeasureHost(string.IsNullOrEmpty(gw) ? "192.168.1.1" : gw, out gwAvg, out gwJitter, out gwLoss);
            double ispAvg, ispJitter; int ispLoss;
            MeasureHost("1.1.1.1", out ispAvg, out ispJitter, out ispLoss);

            string verdict;
            if (gwLoss > 0 || gwAvg > 8 || gwJitter > 4)
                verdict = "⚠ TEŞHİS: Sorun EV AĞINDA (Wi-Fi sinyali veya modem gecikmesi yüksek — Ethernet kablosu önerilir!).";
            else if (ispLoss > 0 || ispJitter > 12 || ispAvg > 60)
                verdict = "🌐 TEŞHİS: Ev ağın kusursuz (" + gwAvg.ToString("0.0") + " ms), gecikme/dalgalanma İSS (İnternet Sağlayıcı) hattında.";
            else
                verdict = "✅ TEŞHİS: Hem ev ağın (" + gwAvg.ToString("0.0") + " ms) hem internet hattın (" + ispAvg.ToString("0.0") + " ms) oyun için MÜKEMMEL!";

            return string.Format("Ev Modemi ({0}): Ort {1:0.0} ms • Jitter {2:0.0} ms • Kayıp %{3}\nİnternet (1.1.1.1): Ort {4:0.0} ms • Jitter {5:0.0} ms • Kayıp %{6}\n{7}",
                string.IsNullOrEmpty(gw) ? "Modem" : gw, gwAvg, gwJitter, gwLoss, ispAvg, ispJitter, ispLoss, verdict);
        }

        private static void MeasureHost(string host, out double avgMs, out double jitterMs, out int lossPct)
        {
            avgMs = 0; jitterMs = 0; lossPct = 0;
            List<long> rtts = new List<long>();
            int sent = 6, ok = 0;
            using (Ping ping = new Ping())
            {
                for (int i = 0; i < sent; i++)
                {
                    try
                    {
                        PingReply r = ping.Send(host, 1200);
                        if (r != null && r.Status == IPStatus.Success) { rtts.Add(r.RoundtripTime); ok++; }
                    }
                    catch { }
                }
            }
            lossPct = (int)Math.Round(((sent - ok) / (double)sent) * 100.0);
            if (rtts.Count > 0)
            {
                long sum = 0; foreach (long x in rtts) sum += x;
                avgMs = sum / (double)rtts.Count;
                double jSum = 0;
                for (int i = 1; i < rtts.Count; i++) jSum += Math.Abs(rtts[i] - rtts[i - 1]);
                jitterMs = rtts.Count > 1 ? (jSum / (rtts.Count - 1)) : 0;
            }
        }

        // ==================== 4) BIOS & DRIVER STABILITY TOOLS (FAST STARTUP + WIN UPDATE GPU LOCK) ====================
        public static bool IsFastStartupEnabled()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power"))
                    if (k != null && k.GetValue("HiberbootEnabled") != null)
                        return Convert.ToInt32(k.GetValue("HiberbootEnabled")) == 1;
            }
            catch { }
            return false;
        }

        public static string SetFastStartup(bool enable)
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power", true))
                    if (k != null) k.SetValue("HiberbootEnabled", enable ? 1 : 0, RegistryValueKind.DWord);
                return enable
                    ? "Windows Hızlı Başlatma (Fast Startup) AÇILDI."
                    : "✓ Hızlı Başlatma KAPATILDI — AMD/NVIDIA sürücü ayarlarının sıfırlanması engellendi!";
            }
            catch (Exception ex) { return "Hata: " + ex.Message; }
        }

        public static bool IsWinUpdateDriverBlocked()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate"))
                    if (k != null && k.GetValue("ExcludeWUDriversInQualityUpdate") != null)
                        return Convert.ToInt32(k.GetValue("ExcludeWUDriversInQualityUpdate")) == 1;
            }
            catch { }
            return false;
        }

        public static string SetWinUpdateDriverBlock(bool block)
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate"))
                    if (k != null) k.SetValue("ExcludeWUDriversInQualityUpdate", block ? 1 : 0, RegistryValueKind.DWord);
                return block
                    ? "✓ Windows Update'in ekran kartı sürücünü otomatik ezmesi ENGELLENDİ (DDU güvenli mod)!"
                    : "Windows Update sürücü indirmesi tekrar AÇILDI.";
            }
            catch (Exception ex) { return "Hata: " + ex.Message; }
        }

        public static string RebootToBiosUefi()
        {
            try
            {
                Process.Start(new ProcessStartInfo("shutdown.exe", "/r /fw /t 3") { UseShellExecute = false, CreateNoWindow = true });
                return "Bilgisayar 3 saniye içinde doğrudan UEFI BIOS ekranında yeniden başlatılıyor...";
            }
            catch (Exception ex) { return "UEFI BIOS yeniden başlatma hatası: " + ex.Message; }
        }

        // ==================== 5) POST-FORMAT 1-CLICK APP INSTALLER LIST ====================
        public static readonly List<FormatAppDef> PostFormatApps = new List<FormatAppDef>
        {
            new FormatAppDef { Name = "Visual C++ 2015–2022 (x64)", Category = "Oyun Bileşeni", WingetId = "Microsoft.VCRedist.2015+.x64", DefaultChecked = true },
            new FormatAppDef { Name = "Visual C++ 2015–2022 (x86)", Category = "Oyun Bileşeni", WingetId = "Microsoft.VCRedist.2015+.x86", DefaultChecked = true },
            new FormatAppDef { Name = "DirectX Runtime", Category = "Oyun Bileşeni", WingetId = "Microsoft.DirectX", DefaultChecked = true },
            new FormatAppDef { Name = "7-Zip (Hızlı Arşiv)", Category = "Temel", WingetId = "7zip.7zip", DefaultChecked = true },
            new FormatAppDef { Name = "VLC Media Player", Category = "Medya", WingetId = "VideoLAN.VLC", DefaultChecked = false },
            new FormatAppDef { Name = "Discord", Category = "İletişim", WingetId = "Discord.Discord", DefaultChecked = false },
            new FormatAppDef { Name = "Steam", Category = "Oyun", WingetId = "Valve.Steam", DefaultChecked = false },
            new FormatAppDef { Name = "Epic Games Launcher", Category = "Oyun", WingetId = "EpicGames.EpicGamesLauncher", DefaultChecked = false },
            new FormatAppDef { Name = "OBS Studio", Category = "Yayın/Kayıt", WingetId = "OBSProject.OBSStudio", DefaultChecked = false },
            new FormatAppDef { Name = "HWiNFO64", Category = "Donanım", WingetId = "REALiX.HWiNFO", DefaultChecked = false },
            new FormatAppDef { Name = "CPU-Z", Category = "Donanım", WingetId = "CPUID.CPU-Z", DefaultChecked = false },
            new FormatAppDef { Name = "Display Driver Uninstaller (DDU)", Category = "Sürücü", WingetId = "Wagnardsoft.DisplayDriverUninstaller", DefaultChecked = false }
        };

        public static string InstallWingetApp(string wingetId, string displayName)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("winget.exe",
                    "install -e --id " + wingetId + " --silent --accept-package-agreements --accept-source-agreements")
                {
                    UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
                };
                using (Process p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(180000);
                    return (p != null && p.ExitCode == 0) ? ("✓ " + displayName + " kuruldu") : ("• " + displayName + " (zaten kurulu veya atlandı)");
                }
            }
            catch (Exception ex) { return "✗ " + displayName + ": " + ex.Message; }
        }

        // ==================== 6) DEEP CLEANER WITH REAL MB CALCULATION ====================
        public static double MeasureCleanableMb()
        {
            long bytes = 0;
            string[] dirs = {
                Path.GetTempPath(),
                @"C:\Windows\Temp",
                @"C:\Windows\Prefetch",
                @"C:\Windows\SoftwareDistribution\Download",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"NVIDIA\DXCache"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"D3DSCache"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"AMD\DxCache")
            };
            foreach (string d in dirs) bytes += DirSizeSafe(d);
            return Math.Round(bytes / 1048576.0, 1);
        }

        public static string RunDeepCleaner()
        {
            double beforeMb = MeasureCleanableMb();
            int deleted = 0;
            string[] dirs = {
                Path.GetTempPath(),
                @"C:\Windows\Temp",
                @"C:\Windows\Prefetch",
                @"C:\Windows\SoftwareDistribution\Download",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"NVIDIA\DXCache"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"D3DSCache"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"AMD\DxCache")
            };
            foreach (string d in dirs)
            {
                if (!Directory.Exists(d)) continue;
                try
                {
                    foreach (string f in Directory.GetFiles(d))
                    {
                        try { File.Delete(f); deleted++; } catch { }
                    }
                    foreach (string sub in Directory.GetDirectories(d))
                    {
                        try { Directory.Delete(sub, true); deleted++; } catch { }
                    }
                }
                catch { }
            }
            DailyTools.EmptyRecycleBin();
            double afterMb = MeasureCleanableMb();
            double freed = Math.Max(0, Math.Round(beforeMb - afterMb, 1));
            return string.Format("🧹 Derin Temizlik Tamamlandı: {0} dosya silindi • {1} temizlendi ✓",
                deleted, freed >= 1024 ? string.Format("{0:0.00} GB", freed / 1024.0) : (freed + " MB"));
        }

        private static long DirSizeSafe(string dir)
        {
            long total = 0;
            if (!Directory.Exists(dir)) return 0;
            try
            {
                foreach (string f in Directory.GetFiles(dir)) { try { total += new FileInfo(f).Length; } catch { } }
                foreach (string s in Directory.GetDirectories(dir)) total += DirSizeSafe(s);
            }
            catch { }
            return total;
        }
    }
}
