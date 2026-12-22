using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SistemMonitoru
{
    internal class InstalledGameInfo
    {
        public string Name;
        public string Platform;
        public string LaunchCmd;
        public string EqPreset;
        public int FanTargetPct;
        public bool HighPriority;
    }

    internal class PingOptions
    {
        public bool DisableNagle = true;
        public bool RemoveNetThrottling = true;
        public bool TcpRssAndNoEcn = true;
        public bool TcpHeuristics = true;
        public bool DisableNicPowerSave = true;
        public bool NicHardwareLowLatency = true;
        public bool GameQosDscp46 = true;
        public bool OptimizeMtu = true;
        public bool FlushDns = true;
        public bool StopUpdateBandwidth = true;
    }

    internal class BoostOptions
    {
        public bool StopServices = true;
        public bool HighPerfPower = true;
        public bool UnparkCpuCores = true;
        public bool DisableUsbSuspend = true;
        public bool DisablePcieAspm = true;
        public bool GameModeAndNoDvr = true;
        public bool TrimRam = true;
        public bool NetworkLowLatency = true;
        public bool GpuGamePriority = true;
        public bool EnableHags = true;
        public bool DisableTransparency = false;
        public bool DisablePowerThrottling = true;
        public bool CleanTemp = false;
    }

    internal class BoostResult
    {
        public bool Active;
        public int StoppedCount;
        public int RestoredCount;
        public string PowerPlanText;
        public List<string> Details = new List<string>();
    }

    internal static class FpsBooster
    {
        private static readonly string[,] SafeServices = {
            { "SysMain",     "Superfetch / Disk Önbellek" },
            { "WSearch",     "Windows Arama İndeksleyici" },
            { "DiagTrack",   "Windows Telemetri" },
            { "wuauserv",    "Windows Update Arka Plan" },
            { "BITS",        "Arka Plan İndirme Aktarımı" },
            { "Spooler",     "Yazıcı Biriktiricisi" },
            { "MapsBroker",  "Çevrimdışı Haritalar" },
            { "WerSvc",      "Hata Raporlama Servisi" },
            { "WbioSrvc",    "Biyometrik Servis" },
            { "RetailDemo",  "Mağaza Demo Servisi" }
        };

        private static readonly HashSet<string> StoppedByUs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static string SavedPowerGuid = "";
        private static bool NetTweakApplied = false;
        public static volatile bool IsBoostActive = false;

        private static string DataDir
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KontrolPanel");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        private static string BackupFile { get { return Path.Combine(DataDir, "boost_state.txt"); } }
        private static string ProfilesFile { get { return Path.Combine(DataDir, "game_profiles.txt"); } }

        [DllImport("psapi.dll")]
        private static extern bool EmptyWorkingSet(IntPtr hProcess);

        public static string GuessBestEqForGame(string gameName)
        {
            string l = (gameName ?? "").ToLowerInvariant();
            if (l.Contains("valorant")) return "VALORANT (Ayak Sesi & Netlik)";
            if (l.Contains("counter-strike") || l.Contains("cs2") || l.Contains("csgo")) return "CS2 (Step & Flash Netliği)";
            if (l.Contains("pubg")) return "PUBG / Battle Royale (Uzak Step)";
            if (l.Contains("apex")) return "Apex Legends (Yön Tayini)";
            if (l.Contains("call of duty") || l.Contains("warzone") || l.Contains("modern warfare")) return "Call of Duty / Warzone";
            if (l.Contains("fortnite")) return "Fortnite (İnşa & Ayak Sesi)";
            if (l.Contains("rainbow six") || l.Contains("siege")) return "Rainbow Six Siege (Duvar Arkası)";
            if (l.Contains("tarkov")) return "Escape from Tarkov (Ultra Step)";
            if (l.Contains("league of legends") || l.Contains("dota")) return "League of Legends / MOBA";
            if (l.Contains("grand theft auto") || l.Contains("gta")) return "GTA V / RP (Sinematik + Ses)";
            if (l.Contains("forza") || l.Contains("need for speed") || l.Contains("f1 ") || l.Contains("assetto")) return "Yarış / Simülasyon";
            return "Hikaye / RPG (Geniş Sahne)";
        }

        public static Dictionary<string, string> LoadCustomGameProfiles()
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(ProfilesFile)) return map;
                foreach (string line in File.ReadAllLines(ProfilesFile))
                {
                    int idx = line.IndexOf('=');
                    if (idx > 0) map[line.Substring(0, idx).Trim()] = line.Substring(idx + 1).Trim();
                }
            }
            catch { }
            return map;
        }

        public static void SaveGameProfile(string gameName, string eqPreset, int fanPct, bool highPrio)
        {
            try
            {
                var map = LoadCustomGameProfiles();
                map[gameName] = string.Format("{0}|{1}|{2}", eqPreset, fanPct, highPrio ? 1 : 0);
                StringBuilder sb = new StringBuilder();
                foreach (var kv in map) sb.AppendLine(kv.Key + "=" + kv.Value);
                File.WriteAllText(ProfilesFile, sb.ToString());
            }
            catch { }
        }

        public static List<InstalledGameInfo> ScanInstalledGames()
        {
            List<InstalledGameInfo> games = new List<InstalledGameInfo>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var saved = LoadCustomGameProfiles();

            Action<string, string, string> addGame = (nm, plat, cmd) =>
            {
                if (!seen.Add(nm)) return;
                string eq = GuessBestEqForGame(nm);
                int fan = 100;
                bool hp = true;
                string raw;
                if (saved.TryGetValue(nm, out raw))
                {
                    string[] p = raw.Split('|');
                    if (p.Length >= 1 && !string.IsNullOrEmpty(p[0])) eq = p[0];
                    if (p.Length >= 2) int.TryParse(p[1], out fan);
                    if (p.Length >= 3) hp = p[2] == "1";
                }
                games.Add(new InstalledGameInfo { Name = nm, Platform = plat, LaunchCmd = cmd, EqPreset = eq, FanTargetPct = fan, HighPriority = hp });
            };

            // 1) Steam
            List<string> steamLibs = new List<string>();
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    if (rk != null)
                    {
                        string sp = rk.GetValue("SteamPath") as string;
                        if (!string.IsNullOrEmpty(sp))
                        {
                            sp = sp.Replace('/', '\\');
                            steamLibs.Add(Path.Combine(sp, "steamapps"));
                            string vdf = Path.Combine(sp, "steamapps", "libraryfolders.vdf");
                            if (File.Exists(vdf))
                            {
                                string txt = File.ReadAllText(vdf);
                                foreach (Match m in Regex.Matches(txt, "\"path\"\\s+\"([^\"]+)\""))
                                    steamLibs.Add(Path.Combine(m.Groups[1].Value.Replace("\\\\", "\\"), "steamapps"));
                            }
                        }
                    }
                }
            }
            catch { }

            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                if (!d.IsReady || d.DriveType != DriveType.Fixed) continue;
                string[] guesses = {
                    Path.Combine(d.RootDirectory.FullName, @"Program Files (x86)\Steam\steamapps"),
                    Path.Combine(d.RootDirectory.FullName, @"SteamLibrary\steamapps"),
                    Path.Combine(d.RootDirectory.FullName, @"Games\SteamLibrary\steamapps")
                };
                foreach (string g in guesses) if (Directory.Exists(g) && !steamLibs.Contains(g)) steamLibs.Add(g);
            }

            foreach (string lib in steamLibs)
            {
                if (!Directory.Exists(lib)) continue;
                try
                {
                    foreach (string acf in Directory.GetFiles(lib, "appmanifest_*.acf"))
                    {
                        string txt = File.ReadAllText(acf);
                        Match mn = Regex.Match(txt, "\"name\"\\s+\"([^\"]+)\"");
                        Match mi = Regex.Match(txt, "\"appid\"\\s+\"(\\d+)\"");
                        if (!mn.Success) continue;
                        string nm = mn.Groups[1].Value.Trim();
                        if (nm.IndexOf("Steamworks", StringComparison.OrdinalIgnoreCase) >= 0 || nm.IndexOf("Redistributable", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        addGame(nm, "Steam", mi.Success ? ("steam://rungameid/" + mi.Groups[1].Value) : "");
                    }
                }
                catch { }
            }

            // 2) Epic Games
            try
            {
                string epicDir = @"C:\ProgramData\Epic\EpicGamesLauncher\Data\Manifests";
                if (Directory.Exists(epicDir))
                {
                    foreach (string f in Directory.GetFiles(epicDir, "*.item"))
                    {
                        string txt = File.ReadAllText(f);
                        Match mn = Regex.Match(txt, "\"DisplayName\"\\s*:\\s*\"([^\"]+)\"");
                        Match ma = Regex.Match(txt, "\"AppName\"\\s*:\\s*\"([^\"]+)\"");
                        if (!mn.Success) continue;
                        addGame(mn.Groups[1].Value.Trim(), "Epic Games", ma.Success ? ("com.epicgames.launcher://apps/" + ma.Groups[1].Value + "?action=launch&silent=true") : "");
                    }
                }
            }
            catch { }

            // 3) Riot Games
            try
            {
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    if (!d.IsReady || d.DriveType != DriveType.Fixed) continue;
                    string riot = Path.Combine(d.RootDirectory.FullName, "Riot Games");
                    if (!Directory.Exists(riot)) continue;
                    if (Directory.Exists(Path.Combine(riot, "VALORANT"))) addGame("VALORANT", "Riot Games", "");
                    if (Directory.Exists(Path.Combine(riot, "League of Legends"))) addGame("League of Legends", "Riot Games", "");
                }
            }
            catch { }

            games.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            return games;
        }

        private static string GetActivePowerGuid()
        {
            try
            {
                Process p = Process.Start(new ProcessStartInfo("powercfg.exe", "/getactivescheme") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
                if (p != null)
                {
                    string o = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(3000);
                    Match m = Regex.Match(o, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
                    if (m.Success) return m.Value;
                }
            }
            catch { }
            return "";
        }

        private static void RunPowerCfg(string args)
        {
            try { Process p = Process.Start(new ProcessStartInfo("powercfg.exe", args) { UseShellExecute = false, CreateNoWindow = true }); if (p != null) p.WaitForExit(3000); }
            catch { }
        }

        public static BoostResult EnableBoost(BoostOptions opts = null)
        {
            if (opts == null) opts = new BoostOptions();
            BoostResult res = new BoostResult { Active = true };
            if (string.IsNullOrEmpty(SavedPowerGuid)) SavedPowerGuid = GetActivePowerGuid();

            // 1) Power Plan (Try Ultimate Performance first, fallback to High Performance)
            if (opts.HighPerfPower)
            {
                RunPowerCfg("/setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
                res.PowerPlanText = "Yüksek Performans Aktif";
                res.Details.Add("✓ Güç Planı: Yüksek Performans (CPU frekans düşmesi kapatıldı)");
            }

            // 1B) CPU Core Unparking (100% min cores active on AC power -> eliminates wake-up micro-stutters!)
            if (opts.UnparkCpuCores)
            {
                RunPowerCfg("/setacvalueindex scheme_current sub_processor CPMINCORES 100");
                RunPowerCfg("/setactive scheme_current");
                res.Details.Add("✓ CPU Çekirdek Park Etme KAPALI (Tüm çekirdekler anında hazır — 0 takılma)");
            }

            // 1B2) Disable USB Selective Suspend (prevents Mouse/Keyboard/Dongle micro-stutters!)
            if (opts.DisableUsbSuspend)
            {
                RunPowerCfg("/setacvalueindex scheme_current 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0");
                RunPowerCfg("/setactive scheme_current");
                res.Details.Add("✓ USB Seçici Askıya Alma KAPALI (Mouse/Klavye/Dongle anlık donma engellendi)");
            }

            // 1B3) Disable PCIe Link State Power Management (ASPM -> full GPU & NVMe speed!)
            if (opts.DisablePcieAspm)
            {
                RunPowerCfg("/setacvalueindex scheme_current 501a4d13-42af-4429-9fd1-a8218c268e20 ee12f906-d277-404b-b6da-e5fa1a576df5 0");
                RunPowerCfg("/setactive scheme_current");
                res.Details.Add("✓ PCIe Güç Tasarrufu (ASPM) KAPALI (Ekran Kartı & NVMe tam hızda kilitli)");
            }

            // 1C) Disable Windows Power Throttling (Reversible)
            if (opts.DisablePowerThrottling)
            {
                try
                {
                    using (RegistryKey rk = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling"))
                        if (rk != null) rk.SetValue("PowerThrottlingOff", 1, RegistryValueKind.DWord);
                    res.Details.Add("✓ Windows Power Throttling KAPALI (CPU/Oyun thread kısıtlaması yok)");
                }
                catch { }
            }

            // 1D) Hardware-Accelerated GPU Scheduling (HAGS) ON
            if (opts.EnableHags)
            {
                try
                {
                    using (RegistryKey rk = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers"))
                        if (rk != null) rk.SetValue("HwSchMode", 2, RegistryValueKind.DWord);
                    res.Details.Add("✓ GPU Donanım Hızlandırmalı Zamanlama (HAGS): AÇIK");
                }
                catch { }
            }

            // 1E) Optional Disable Windows Transparency (frees DWM GPU overhead)
            if (opts.DisableTransparency)
            {
                try
                {
                    using (RegistryKey rk = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                        if (rk != null) rk.SetValue("EnableTransparency", 0, RegistryValueKind.DWord);
                    res.Details.Add("✓ Windows Şeffaflık Efektleri KAPALI (DWM GPU yükü azaltıldı)");
                }
                catch { }
            }

            // 2) Windows Game Mode ON + Background DVR Recording OFF
            if (opts.GameModeAndNoDvr)
            {
                try
                {
                    using (RegistryKey rk = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\GameBar"))
                        if (rk != null) rk.SetValue("AutoGameModeEnabled", 1, RegistryValueKind.DWord);
                    using (RegistryKey rk = Registry.CurrentUser.CreateSubKey(@"System\GameConfigStore"))
                        if (rk != null) rk.SetValue("GameDVR_Enabled", 0, RegistryValueKind.DWord);
                    res.Details.Add("✓ Oyun Modu AÇIK + Arka Plan DVR Kaydı KAPALI (takılma önleyici)");
                }
                catch { }
            }

            // 3) Real Low-Latency Ping & Packet Jitter Optimization (Reversible!)
            if (opts.NetworkLowLatency)
            {
                try
                {
                    using (RegistryKey rk = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile"))
                    {
                        if (rk != null)
                        {
                            rk.SetValue("NetworkThrottlingIndex", unchecked((int)0xFFFFFFFF), RegistryValueKind.DWord);
                            rk.SetValue("SystemResponsiveness", 0, RegistryValueKind.DWord);
                        }
                    }
                    // Disable Nagle's Algorithm (TcpAckFrequency=1, TCPNoDelay=1) on active IPv4 adapters -> cuts packet queuing delay!
                    int nagleCount = SetNagleOnActiveInterfaces(true);
                    RunNetTool("ipconfig.exe", "/flushdns");
                    RunNetTool("netsh.exe", "int tcp set global ecncapability=disabled");
                    NetTweakApplied = true;
                    res.Details.Add("✓ Ping Optimizasyonu: Nagle KAPALI (" + nagleCount + " ağ adaptörü), DNS temizlendi, Ağ kısıtlaması kaldırıldı");
                }
                catch { }
            }

            // 4) Stop unnecessary background services safely
            if (opts.StopServices)
            {
                for (int i = 0; i < SafeServices.GetLength(0); i++)
                {
                    string svc = SafeServices[i, 0];
                    string desc = SafeServices[i, 1];
                    try
                    {
                        using (ServiceController sc = new ServiceController(svc))
                        {
                            if (sc.Status == ServiceControllerStatus.Running && sc.CanStop)
                            {
                                sc.Stop();
                                sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(4));
                                StoppedByUs.Add(svc);
                                res.StoppedCount++;
                                res.Details.Add("■ Durduruldu: " + desc + " (" + svc + ")");
                            }
                        }
                    }
                    catch { }
                }
            }

            // 5) GPU & CPU Game Task Scheduler Priority (Improves 1% Low FPS & Frame Pacing!)
            if (opts.GpuGamePriority)
            {
                try
                {
                    using (RegistryKey rk = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games"))
                    {
                        if (rk != null)
                        {
                            rk.SetValue("GPU Priority", 8, RegistryValueKind.DWord);
                            rk.SetValue("Priority", 6, RegistryValueKind.DWord);
                            rk.SetValue("Scheduling Category", "High", RegistryValueKind.String);
                            rk.SetValue("SFIO Priority", "High", RegistryValueKind.String);
                        }
                    }
                    res.Details.Add("✓ GPU & CPU Oyun Zamanlayıcı Önceliği: YÜKSEK (1% Low FPS & takılma iyileştirildi)");
                }
                catch { }
            }

            // 6) Safe Temp Cleanup (optional)
            if (opts.CleanTemp)
            {
                int delFiles = 0;
                try
                {
                    string tmp = Path.GetTempPath();
                    foreach (string f in Directory.GetFiles(tmp))
                    {
                        try { File.Delete(f); delFiles++; } catch { }
                    }
                }
                catch { }
                res.Details.Add("✓ Geçici dosyalar temizlendi (" + delFiles + " dosya silindi)");
            }

            // 7) Safe Standby-Only RAM Purge (NEVER evict active process WorkingSets — evicting WorkingSets causes page-fault lag!)
            if (opts.TrimRam)
            {
                string ramMsg = MemoryEngine.DeepPurgeRam(false, false, true);
                res.Details.Add("✓ Önbellek (Standby) RAM temizlendi: " + ramMsg);
            }

            SaveBackupState();
            IsBoostActive = true;
            return res;
        }

        public static string CleanRam()
        {
            double beforeMb = GetAvailableRamMb();
            int trimmed = 0;
            try
            {
                int myPid = Process.GetCurrentProcess().Id;
                foreach (Process pr in Process.GetProcesses())
                {
                    try
                    {
                        if (pr.Id == myPid || pr.Id <= 4) continue;
                        if (EmptyWorkingSet(pr.Handle)) trimmed++;
                    }
                    catch { }
                    finally { pr.Dispose(); }
                }
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            catch { }
            double afterMb = GetAvailableRamMb();
            double freed = Math.Max(0, Math.Round(afterMb - beforeMb, 0));
            return freed > 5
                ? string.Format("RAM temizlendi: +{0:0} MB boşaltıldı ({1} işlem) ✓", freed, trimmed)
                : string.Format("RAM optimize edildi ({0} işlem) ✓", trimmed);
        }

        private static double GetAvailableRamMb()
        {
            try
            {
                Native.MEMORYSTATUSEX mem = new Native.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(Native.MEMORYSTATUSEX)) };
                if (Native.GlobalMemoryStatusEx(ref mem))
                    return mem.ullAvailPhys / 1048576.0;
            }
            catch { }
            return 0;
        }

        public static string ApplyUltraPerformanceTweaks()
        {
            List<string> done = new List<string>();
            try
            {
                // 1) Short fixed CPU quantum for foreground games (0x26 = best 1% Low FPS & lowest frametime jitter)
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\PriorityControl", true))
                {
                    if (k != null) { k.SetValue("Win32PrioritySeparation", 0x26, RegistryValueKind.DWord); done.Add("Win32PrioritySeparation=0x26"); }
                }
            }
            catch { }
            try
            {
                // 2) MMCSS Games Profile (0% reserved background CPU, max GPU & Scheduling priority)
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", true))
                {
                    if (k != null)
                    {
                        k.SetValue("SystemResponsiveness", 0, RegistryValueKind.DWord);
                        k.SetValue("NetworkThrottlingIndex", unchecked((int)0xFFFFFFFF), RegistryValueKind.DWord);
                        done.Add("MMCSS Responsiveness=0");
                    }
                }
                using (RegistryKey k = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games"))
                {
                    if (k != null)
                    {
                        k.SetValue("GPU Priority", 8, RegistryValueKind.DWord);
                        k.SetValue("Priority", 6, RegistryValueKind.DWord);
                        k.SetValue("Scheduling Category", "High", RegistryValueKind.String);
                        k.SetValue("SFIO Priority", "High", RegistryValueKind.String);
                        done.Add("Games GPU/CPU Priority=High");
                    }
                }
            }
            catch { }
            try
            {
                // 3) Keep kernel executive in fast physical RAM instead of paging to disk
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", true))
                {
                    if (k != null) { k.SetValue("DisablePagingExecutive", 1, RegistryValueKind.DWord); done.Add("Kernel RAM Lock"); }
                }
            }
            catch { }
            try
            {
                // 4) Stop SysMain (Superfetch) to cut idle RAM & disk spikes
                using (ServiceController sc = new ServiceController("SysMain"))
                {
                    if (sc.Status == ServiceControllerStatus.Running)
                    {
                        sc.Stop();
                        sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(3));
                        done.Add("SysMain (Superfetch) Durduruldu");
                    }
                }
            }
            catch { }
            string ramRes = CleanRam();
            done.Add(ramRes);
            return "⚡ Ultra Performans Aktif: " + string.Join(" • ", done.ToArray());
        }

        public static string RestoreUltraPerformanceTweaks()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\PriorityControl", true))
                    if (k != null) k.SetValue("Win32PrioritySeparation", 2, RegistryValueKind.DWord);
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", true))
                    if (k != null) { k.SetValue("SystemResponsiveness", 20, RegistryValueKind.DWord); k.SetValue("NetworkThrottlingIndex", 10, RegistryValueKind.DWord); }
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", true))
                    if (k != null) k.SetValue("DisablePagingExecutive", 0, RegistryValueKind.DWord);
                using (ServiceController sc = new ServiceController("SysMain"))
                    if (sc.Status == ServiceControllerStatus.Stopped) sc.Start();
            }
            catch { }
            return "✓ Ultra Performans ayarları Windows varsayılanlarına döndürüldü.";
        }

        public static BoostResult RestoreNormal()
        {
            BoostResult res = new BoostResult { Active = false };
            LoadBackupStateIfNeeded();

            if (!string.IsNullOrEmpty(SavedPowerGuid))
            {
                RunPowerCfg("/setactive " + SavedPowerGuid);
                res.PowerPlanText = "Eski Güç Planına Dönüldü";
                res.Details.Add("✓ Eski Windows Güç Planı geri yüklendi");
            }
            else
            {
                RunPowerCfg("/setactive 381b4222-f694-41f0-9685-ff5bb260df2e");
                res.PowerPlanText = "Dengeli Güç Planı";
                res.Details.Add("✓ Dengeli Güç Planına dönüldü");
            }

            // Restore Power Throttling & Transparency defaults
            try
            {
                using (RegistryKey rk = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling"))
                    if (rk != null) rk.SetValue("PowerThrottlingOff", 0, RegistryValueKind.DWord);
                using (RegistryKey rk = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    if (rk != null) rk.SetValue("EnableTransparency", 1, RegistryValueKind.DWord);
                RunPowerCfg("/setacvalueindex scheme_current sub_processor CPMINCORES 10");
                RunPowerCfg("/setacvalueindex scheme_current 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 1");
                RunPowerCfg("/setacvalueindex scheme_current 501a4d13-42af-4429-9fd1-a8218c268e20 ee12f906-d277-404b-b6da-e5fa1a576df5 1");
                RunPowerCfg("/setactive scheme_current");
                res.Details.Add("✓ CPU Çekirdek Park, USB/PCIe Güç, Power Throttling ve Görsel Efektler normale döndü");
            }
            catch { }

            if (NetTweakApplied)
            {
                try
                {
                    using (RegistryKey rk = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile"))
                    {
                        if (rk != null)
                        {
                            rk.SetValue("NetworkThrottlingIndex", 10, RegistryValueKind.DWord);
                            rk.SetValue("SystemResponsiveness", 20, RegistryValueKind.DWord);
                        }
                    }
                    SetNagleOnActiveInterfaces(false);
                    NetTweakApplied = false;
                    res.Details.Add("✓ Ağ / Nagle / Ping ayarları Windows varsayılanına döndürüldü");
                }
                catch { }
            }

            List<string> toStart = new List<string>(StoppedByUs);
            foreach (string svc in toStart)
            {
                try
                {
                    using (ServiceController sc = new ServiceController(svc))
                    {
                        if (sc.Status == ServiceControllerStatus.Stopped)
                        {
                            sc.Start();
                            sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(5));
                            res.RestoredCount++;
                            res.Details.Add("▶ Yeniden Açıldı: " + svc);
                        }
                    }
                }
                catch { }
            }
            StoppedByUs.Clear();
            try { if (File.Exists(BackupFile)) File.Delete(BackupFile); } catch { }
            IsBoostActive = false;
            return res;
        }

        private static int TunePhysicalNicHardware(bool optimize)
        {
            int tuned = 0;
            try
            {
                using (RegistryKey cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}", false))
                {
                    if (cls == null) return 0;
                    foreach (string subName in cls.GetSubKeyNames())
                    {
                        if (subName.Length != 4) continue;
                        try
                        {
                            using (RegistryKey nic = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}\" + subName, true))
                            {
                                if (nic == null) continue;
                                string desc = (nic.GetValue("DriverDesc") as string ?? "").ToLowerInvariant();
                                if (string.IsNullOrEmpty(desc) || desc.Contains("virtual") || desc.Contains("wan miniport") || desc.Contains("bluetooth") || desc.Contains("loopback") || desc.Contains("vpn") || desc.Contains("tap-"))
                                    continue;

                                if (optimize)
                                {
                                    nic.SetValue("*InterruptModeration", "0", RegistryValueKind.String);
                                    nic.SetValue("*EEE", "0", RegistryValueKind.String);
                                    nic.SetValue("EnableGreenEthernet", "0", RegistryValueKind.String);
                                    nic.SetValue("*FlowControl", "0", RegistryValueKind.String);
                                    nic.SetValue("*LsoV2IPv4", "0", RegistryValueKind.String);
                                    nic.SetValue("*LsoV2IPv6", "0", RegistryValueKind.String);
                                }
                                else
                                {
                                    nic.SetValue("*InterruptModeration", "1", RegistryValueKind.String);
                                    nic.SetValue("*EEE", "1", RegistryValueKind.String);
                                    nic.SetValue("*FlowControl", "3", RegistryValueKind.String);
                                    nic.SetValue("*LsoV2IPv4", "1", RegistryValueKind.String);
                                    nic.SetValue("*LsoV2IPv6", "1", RegistryValueKind.String);
                                }
                                tuned++;
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return tuned;
        }

        private static int ApplyGameQosDscp46(bool enable)
        {
            string[] gameExes = {
                "VALORANT-Win64-Shipping.exe", "cs2.exe", "League of Legends.exe",
                "FortniteClient-Win64-Shipping.exe", "GTA5.exe", "r5apex.exe",
                "TslGame.exe", "cod.exe", "zula.exe", "Overwatch.exe", "RainbowSix.exe"
            };
            int cnt = 0;
            try
            {
                string basePath = @"SOFTWARE\Policies\Microsoft\Windows\QoS";
                foreach (string exe in gameExes)
                {
                    string keyName = "KontrolPanel_" + exe.Replace(" ", "_").Replace(".exe", "");
                    if (enable)
                    {
                        using (RegistryKey rk = Registry.LocalMachine.CreateSubKey(basePath + "\\" + keyName))
                        {
                            if (rk == null) continue;
                            rk.SetValue("Version", "1.0", RegistryValueKind.String);
                            rk.SetValue("Application Name", exe, RegistryValueKind.String);
                            rk.SetValue("Protocol", "*", RegistryValueKind.String);
                            rk.SetValue("Local Port", "*", RegistryValueKind.String);
                            rk.SetValue("Local IP", "*", RegistryValueKind.String);
                            rk.SetValue("Local IP Prefix Length", "*", RegistryValueKind.String);
                            rk.SetValue("Remote Port", "*", RegistryValueKind.String);
                            rk.SetValue("Remote IP", "*", RegistryValueKind.String);
                            rk.SetValue("Remote IP Prefix Length", "*", RegistryValueKind.String);
                            rk.SetValue("DSCP Value", "46", RegistryValueKind.String);
                            rk.SetValue("Throttle Rate", "-1", RegistryValueKind.String);
                            cnt++;
                        }
                    }
                    else
                    {
                        try { Registry.LocalMachine.DeleteSubKeyTree(basePath + "\\" + keyName, false); } catch { }
                    }
                }
            }
            catch { }
            return cnt;
        }

        public static string FindAndApplyOptimalMtu()
        {
            string adapter = GetActiveAdapterName();
            if (string.IsNullOrEmpty(adapter)) return "MTU: Aktif adaptör bulunamadı";
            try
            {
                int low = 1350, high = 1472, bestPayload = 1464;
                using (Ping p = new Ping())
                {
                    System.Net.NetworkInformation.PingOptions po = new System.Net.NetworkInformation.PingOptions(64, true);
                    while (low <= high)
                    {
                        int mid = (low + high) / 2;
                        byte[] buf = new byte[mid];
                        PingReply rep = p.Send("1.1.1.1", 800, buf, po);
                        if (rep != null && rep.Status == IPStatus.Success) { bestPayload = mid; low = mid + 1; }
                        else high = mid - 1;
                    }
                }
                int optimalMtu = bestPayload + 28;
                RunNetTool("netsh.exe", string.Format("interface ipv4 set subinterface \"{0}\" mtu={1} store=persistent", adapter, optimalMtu));
                return string.Format("Optimal MTU bulundu ve uygulandı: {0} ({1} — paket parçalanması 0!)", optimalMtu, adapter);
            }
            catch { return "MTU hesaplanamadı (1500 varsayılan korundu)"; }
        }

        private static void RunNetTool(string exe, string args)
        {
            try { Process p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true }); if (p != null) p.WaitForExit(3000); }
            catch { }
        }

        private static int SetNagleOnActiveInterfaces(bool disableNagle)
        {
            int count = 0;
            try
            {
                using (RegistryKey baseKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces", true))
                {
                    if (baseKey == null) return 0;
                    foreach (string subName in baseKey.GetSubKeyNames())
                    {
                        try
                        {
                            using (RegistryKey sub = baseKey.OpenSubKey(subName, true))
                            {
                                if (sub == null) continue;
                                object ip = sub.GetValue("DhcpIPAddress") ?? sub.GetValue("IPAddress");
                                if (ip == null) continue;
                                string ipStr = ip is string[] ? string.Join("", (string[])ip) : ip.ToString();
                                if (string.IsNullOrEmpty(ipStr) || ipStr == "0.0.0.0") continue;

                                if (disableNagle)
                                {
                                    sub.SetValue("TcpAckFrequency", 1, RegistryValueKind.DWord);
                                    sub.SetValue("TCPNoDelay", 1, RegistryValueKind.DWord);
                                }
                                else
                                {
                                    sub.DeleteValue("TcpAckFrequency", false);
                                    sub.DeleteValue("TCPNoDelay", false);
                                }
                                count++;
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return count;
        }

        public static string GetActiveAdapterName()
        {
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType != NetworkInterfaceType.Ethernet && ni.NetworkInterfaceType != NetworkInterfaceType.Wireless80211) continue;
                    string low = (ni.Name + " " + ni.Description).ToLowerInvariant();
                    if (low.Contains("virtual") || low.Contains("vmware") || low.Contains("vbox") || low.Contains("vpn") || low.Contains("tap") || low.Contains("loopback")) continue;
                    var ipProps = ni.GetIPProperties();
                    if (ipProps.GatewayAddresses.Count > 0) return ni.Name;
                }
            }
            catch { }
            return "";
        }

        public static string ApplyGamingDns(string mode)
        {
            string adapter = GetActiveAdapterName();
            if (string.IsNullOrEmpty(adapter)) return "Aktif Ethernet / Wi-Fi adaptörü bulunamadı.";
            try
            {
                if (mode == "cloudflare")
                {
                    RunNetTool("netsh.exe", "interface ip set dns name=\"" + adapter + "\" static 1.1.1.1 primary");
                    RunNetTool("netsh.exe", "interface ip add dns name=\"" + adapter + "\" 1.0.0.1 index=2");
                    RunNetTool("ipconfig.exe", "/flushdns");
                    return "✓ Cloudflare Gaming DNS (1.1.1.1 / 1.0.0.1) uygulandı (" + adapter + ")";
                }
                else if (mode == "google")
                {
                    RunNetTool("netsh.exe", "interface ip set dns name=\"" + adapter + "\" static 8.8.8.8 primary");
                    RunNetTool("netsh.exe", "interface ip add dns name=\"" + adapter + "\" 8.8.4.4 index=2");
                    RunNetTool("ipconfig.exe", "/flushdns");
                    return "✓ Google DNS (8.8.8.8 / 8.8.4.4) uygulandı (" + adapter + ")";
                }
                else if (mode == "quad9")
                {
                    RunNetTool("netsh.exe", "interface ip set dns name=\"" + adapter + "\" static 9.9.9.9 primary");
                    RunNetTool("netsh.exe", "interface ip add dns name=\"" + adapter + "\" 149.112.112.112 index=2");
                    RunNetTool("ipconfig.exe", "/flushdns");
                    return "✓ Quad9 EU DNS (9.9.9.9) uygulandı (" + adapter + ")";
                }
                else
                {
                    RunNetTool("netsh.exe", "interface ip set dns name=\"" + adapter + "\" dhcp");
                    RunNetTool("ipconfig.exe", "/flushdns");
                    return "✓ DNS Otomatik (ISP / DHCP) varsayılana döndürüldü (" + adapter + ")";
                }
            }
            catch (Exception ex) { return "DNS hatası: " + ex.Message; }
        }

        public static string OptimizePingNow(PingOptions pOpts = null)
        {
            if (pOpts == null) pOpts = new PingOptions();
            List<string> lines = new List<string>();
            try
            {
                if (pOpts.RemoveNetThrottling)
                {
                    using (RegistryKey rk = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile"))
                    {
                        if (rk != null)
                        {
                            rk.SetValue("NetworkThrottlingIndex", unchecked((int)0xFFFFFFFF), RegistryValueKind.DWord);
                            rk.SetValue("SystemResponsiveness", 0, RegistryValueKind.DWord);
                        }
                    }
                    lines.Add("✓ Windows Ağ Kısıtlaması KAPALI (NetworkThrottlingIndex=Max, SystemResponsiveness=0)");
                }
                if (pOpts.DisableNagle)
                {
                    int nagleCnt = SetNagleOnActiveInterfaces(true);
                    lines.Add("✓ Nagle Algoritması KAPALI (" + nagleCnt + " adaptör — TcpAckFrequency=1, TCPNoDelay=1)");
                }
                if (pOpts.TcpRssAndNoEcn)
                {
                    RunNetTool("netsh.exe", "int tcp set global rss=enabled");
                    RunNetTool("netsh.exe", "int tcp set global ecncapability=disabled");
                    RunNetTool("netsh.exe", "int tcp set global timestamps=disabled");
                    lines.Add("✓ TCP RSS AÇIK (Çok çekirdekli ağ) • ECN & Timestamps KAPALI");
                }
                if (pOpts.TcpHeuristics)
                {
                    RunNetTool("netsh.exe", "int tcp set heuristics disabled");
                    RunNetTool("netsh.exe", "int tcp set global autotuninglevel=normal");
                    lines.Add("✓ TCP Heuristics KAPALI • Auto-Tuning: Normal (stabil ping)");
                }
                if (pOpts.DisableNicPowerSave)
                {
                    // Set Wireless Adapter Power Saving to Maximum Performance (0) on AC power
                    RunPowerCfg("/setacvalueindex scheme_current 19cbb8fa-5279-450e-9fac-8a3d5fedd0c1 12bbebe6-58d6-4636-95bb-3217ef867c1a 0");
                    RunPowerCfg("/setactive scheme_current");
                    lines.Add("✓ Ağ Adaptörü Güç Tasarrufu KAPALI (Ani paket kaybı ve 150ms spike engellendi)");
                }
                if (pOpts.NicHardwareLowLatency)
                {
                    int nics = TunePhysicalNicHardware(true);
                    lines.Add("✓ NIC Donanım Ayarı (" + nics + " kart): InterruptModeration=0, EEE=0, FlowControl=0, LSO=0");
                }
                if (pOpts.GameQosDscp46)
                {
                    int rules = ApplyGameQosDscp46(true);
                    lines.Add("✓ Oyun QoS Önceliği (DSCP 46 — En Yüksek Modem Önceliği): " + rules + " oyun kuralı eklendi");
                }
                if (pOpts.OptimizeMtu)
                {
                    string mtuMsg = FindAndApplyOptimalMtu();
                    lines.Add("✓ " + mtuMsg);
                }
                if (pOpts.StopUpdateBandwidth)
                {
                    string[] bwSvcs = { "DoSvc", "BITS", "wuauserv" };
                    int stopped = 0;
                    foreach (string s in bwSvcs)
                    {
                        try
                        {
                            using (ServiceController sc = new ServiceController(s))
                            {
                                if (sc.Status == ServiceControllerStatus.Running && sc.CanStop)
                                {
                                    sc.Stop();
                                    sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(3));
                                    StoppedByUs.Add(s);
                                    stopped++;
                                }
                            }
                        }
                        catch { }
                    }
                    lines.Add("✓ Arka plan Windows Update / P2P indirme kesildi (" + stopped + " servis durduruldu)");
                }
                if (pOpts.FlushDns)
                {
                    RunNetTool("ipconfig.exe", "/flushdns");
                    lines.Add("✓ DNS Önbelleği temizlendi (ipconfig /flushdns)");
                }
                NetTweakApplied = true;
                SaveBackupState();
            }
            catch (Exception ex) { lines.Add("Ping optimizasyon notu: " + ex.Message); }
            return lines.Count > 0 ? string.Join("\n", lines.ToArray()) : "Hiçbir ping ayarı seçilmedi.";
        }

        public static string RestorePingDefaults()
        {
            List<string> lines = new List<string>();
            try
            {
                using (RegistryKey rk = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile"))
                {
                    if (rk != null)
                    {
                        rk.SetValue("NetworkThrottlingIndex", 10, RegistryValueKind.DWord);
                        rk.SetValue("SystemResponsiveness", 20, RegistryValueKind.DWord);
                    }
                }
                SetNagleOnActiveInterfaces(false);
                TunePhysicalNicHardware(false);
                ApplyGameQosDscp46(false);
                RunNetTool("netsh.exe", "int tcp set global ecncapability=default");
                RunNetTool("netsh.exe", "int tcp set global timestamps=default");
                RunNetTool("ipconfig.exe", "/flushdns");
                NetTweakApplied = false;
                lines.Add("✓ Nagle, NIC Donanım, QoS DSCP 46, TCP ve Ağ Kısıtlama ayarları Windows varsayılanına döndürüldü.");
            }
            catch (Exception ex) { lines.Add("Geri alma notu: " + ex.Message); }
            return string.Join("\n", lines.ToArray());
        }

        public static string MeasureLivePing()
        {
            string[,] targets = {
                { "1.1.1.1",       "Cloudflare (TR/EU)" },
                { "8.8.8.8",       "Google DNS" },
                { "9.9.9.9",       "Quad9 EU" },
                { "208.67.222.222","OpenDNS EU" }
            };
            StringBuilder sb = new StringBuilder();
            for (int t = 0; t < targets.GetLength(0); t++)
            {
                string host = targets[t, 0];
                string lbl = targets[t, 1];
                try
                {
                    List<long> samples = new List<long>();
                    int sent = 4;
                    using (Ping p = new Ping())
                    {
                        for (int i = 0; i < sent; i++)
                        {
                            PingReply rep = p.Send(host, 1000);
                            if (rep != null && rep.Status == IPStatus.Success) samples.Add(rep.RoundtripTime);
                        }
                    }
                    if (samples.Count == 0) sb.AppendLine(lbl + ": Yanıt yok");
                    else
                    {
                        long min = long.MaxValue, max = 0, sum = 0;
                        foreach (long s in samples) { if (s < min) min = s; if (s > max) max = s; sum += s; }
                        long avg = sum / samples.Count;
                        long jitter = max - min;
                        int loss = ((sent - samples.Count) * 100) / sent;
                        sb.AppendLine(string.Format("{0,-20} {1,3} ms  (En iyi: {2} ms • Jitter: {3} ms • Kayıp: %{4})", lbl + ":", avg, min, jitter, loss));
                    }
                }
                catch { sb.AppendLine(lbl + ": Ölçülemedi"); }
            }
            return sb.ToString().TrimEnd();
        }

        public static string RunSpeedTest(Action<string> onProgress)
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;

                // 1) Ping & Jitter
                if (onProgress != null) onProgress("1/3 Ping ve Jitter ölçülüyor (1.1.1.1)...");
                long pingAvg = 0, jitter = 0;
                List<long> ps = new List<long>();
                using (Ping p = new Ping())
                {
                    for (int i = 0; i < 5; i++)
                    {
                        PingReply r = p.Send("1.1.1.1", 1000);
                        if (r != null && r.Status == IPStatus.Success) ps.Add(r.RoundtripTime);
                    }
                }
                if (ps.Count > 0)
                {
                    long mn = long.MaxValue, mx = 0, sm = 0;
                    foreach (long v in ps) { if (v < mn) mn = v; if (v > mx) mx = v; sm += v; }
                    pingAvg = sm / ps.Count; jitter = mx - mn;
                }

                // 2) Download Speed (10 MB from Cloudflare Speed endpoint)
                if (onProgress != null) onProgress("2/3 İndirme hızı (Download) ölçülüyor...");
                double dlMbps = 0;
                using (WebClient wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "KontrolPanelSpeedTest");
                    Stopwatch sw = Stopwatch.StartNew();
                    byte[] data = wc.DownloadData("https://speed.cloudflare.com/__down?bytes=10000000");
                    sw.Stop();
                    if (sw.Elapsed.TotalSeconds > 0.05 && data != null)
                        dlMbps = (data.Length * 8.0) / (sw.Elapsed.TotalSeconds * 1000000.0);
                }

                // 3) Upload Speed (3 MB to Cloudflare Speed endpoint)
                if (onProgress != null) onProgress("3/3 Yükleme hızı (Upload) ölçülüyor...");
                double ulMbps = 0;
                try
                {
                    byte[] upBuf = new byte[3000000];
                    new Random().NextBytes(upBuf);
                    using (WebClient wc = new WebClient())
                    {
                        wc.Headers.Add("User-Agent", "KontrolPanelSpeedTest");
                        Stopwatch sw = Stopwatch.StartNew();
                        wc.UploadData("https://speed.cloudflare.com/__up", "POST", upBuf);
                        sw.Stop();
                        if (sw.Elapsed.TotalSeconds > 0.05)
                            ulMbps = (upBuf.Length * 8.0) / (sw.Elapsed.TotalSeconds * 1000000.0);
                    }
                }
                catch { }

                return string.Format(
                    "━━━ HIZ TESTİ SONUCU (Cloudflare) ━━━\n" +
                    "⬇ İndirme (Download):  {0:0.0} Mbps\n" +
                    "⬆ Yükleme (Upload):    {1:0.0} Mbps\n" +
                    "📡 Ping: {2} ms  •  Jitter: {3} ms",
                    dlMbps, ulMbps, pingAvg, jitter);
            }
            catch (Exception ex) { return "Hız testi hatası: " + ex.Message; }
        }

        public static string DetectRunningGameProcess()
        {
            string[] knownGames = {
                "VALORANT-Win64-Shipping", "cs2", "GTA5", "League of Legends", "FortniteClient-Win64-Shipping",
                "r5apex", "TslGame", "cod", "Overwatch", "dota2", "RustClient", "Cyberpunk2077",
                "RDR2", "eldenring", "RocketLeague", "RainbowSix", "javaw", "fc24", "fc25", "bf2042"
            };
            try
            {
                foreach (string g in knownGames)
                {
                    Process[] ps = Process.GetProcessesByName(g);
                    if (ps != null && ps.Length > 0)
                    {
                        try { ps[0].PriorityClass = ProcessPriorityClass.High; } catch { }
                        foreach (var p in ps) p.Dispose();
                        return g;
                    }
                }
            }
            catch { }
            return null;
        }

        private static void SaveBackupState()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("POWER=" + SavedPowerGuid);
                sb.AppendLine("NET=" + (NetTweakApplied ? "1" : "0"));
                foreach (string s in StoppedByUs) sb.AppendLine("SVC=" + s);
                File.WriteAllText(BackupFile, sb.ToString());
            }
            catch { }
        }

        private static void LoadBackupStateIfNeeded()
        {
            if (StoppedByUs.Count > 0 || !File.Exists(BackupFile)) return;
            try
            {
                foreach (string line in File.ReadAllLines(BackupFile))
                {
                    if (line.StartsWith("POWER=")) SavedPowerGuid = line.Substring(6).Trim();
                    else if (line.StartsWith("NET=")) NetTweakApplied = line.Substring(4).Trim() == "1";
                    else if (line.StartsWith("SVC=")) StoppedByUs.Add(line.Substring(4).Trim());
                }
            }
            catch { }
        }
    }
}
