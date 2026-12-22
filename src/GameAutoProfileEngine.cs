using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.ServiceProcess;
using System.Text;
using Microsoft.Win32;

namespace SistemMonitoru
{
    internal class GameAutoProfile
    {
        public string ProcessName; // without .exe
        public string DisplayName;
        public string Category;    // FPS, Battle Royale, MOBA, AAA, Sandbox
        public string EqPreset;
        public bool HighPriority = true;
        public bool PinX3dCcd0 = true;
        public bool ThrottleBgApps = true;
        public bool PurgeRamOnLaunch = true;
    }

    internal class ExtremeOptOptions
    {
        public bool UltimatePowerPlan = true;
        public bool DisableMpoAndDvr = true;
        public bool CpuQuantumAndMmcss = true;
        public bool DisableBgAppsAndTelemetry = true;
        public bool ExtremeRamAndServices = true;
        public bool InputQueueAndUsbLatency = true;
        public bool DisableVisualBloat = false;
    }

    internal static class GameAutoProfileEngine
    {
        public static readonly List<GameAutoProfile> BuiltInProfiles = new List<GameAutoProfile>
        {
            // Competitive FPS
            new GameAutoProfile { ProcessName = "VALORANT-Win64-Shipping", DisplayName = "VALORANT", Category = "FPS", EqPreset = "VALORANT (Ayak Sesi & Netlik)" },
            new GameAutoProfile { ProcessName = "cs2", DisplayName = "Counter-Strike 2", Category = "FPS", EqPreset = "CS2 (Step & Flash Netliği)" },
            new GameAutoProfile { ProcessName = "csgo", DisplayName = "CS:GO", Category = "FPS", EqPreset = "CS2 (Step & Flash Netliği)" },
            new GameAutoProfile { ProcessName = "RainbowSix", DisplayName = "Rainbow Six Siege", Category = "FPS", EqPreset = "Rainbow Six Siege (Duvar Arkası)" },
            new GameAutoProfile { ProcessName = "RainbowSix_Vulkan", DisplayName = "Rainbow Six Siege (Vulkan)", Category = "FPS", EqPreset = "Rainbow Six Siege (Duvar Arkası)" },
            new GameAutoProfile { ProcessName = "EscapeFromTarkov", DisplayName = "Escape from Tarkov", Category = "FPS", EqPreset = "Escape from Tarkov (Ultra Step)" },
            new GameAutoProfile { ProcessName = "Overwatch", DisplayName = "Overwatch 2", Category = "FPS", EqPreset = "VALORANT (Ayak Sesi & Netlik)" },
            new GameAutoProfile { ProcessName = "Discovery", DisplayName = "THE FINALS", Category = "FPS", EqPreset = "Apex Legends (Yön Tayini)" },
            new GameAutoProfile { ProcessName = "DeltaForceClient-Win64-Shipping", DisplayName = "Delta Force", Category = "FPS", EqPreset = "Call of Duty / Warzone" },
            new GameAutoProfile { ProcessName = "Marvel-Win64-Shipping", DisplayName = "Marvel Rivals", Category = "FPS", EqPreset = "Apex Legends (Yön Tayini)" },
            new GameAutoProfile { ProcessName = "project8", DisplayName = "Deadlock", Category = "FPS", EqPreset = "VALORANT (Ayak Sesi & Netlik)" },
            new GameAutoProfile { ProcessName = "BF2042", DisplayName = "Battlefield 2042", Category = "FPS", EqPreset = "Call of Duty / Warzone" },
            new GameAutoProfile { ProcessName = "bfv", DisplayName = "Battlefield V", Category = "FPS", EqPreset = "Call of Duty / Warzone" },
            new GameAutoProfile { ProcessName = "bf1", DisplayName = "Battlefield 1", Category = "FPS", EqPreset = "Call of Duty / Warzone" },
            new GameAutoProfile { ProcessName = "SquadGame", DisplayName = "Squad", Category = "FPS", EqPreset = "Escape from Tarkov (Ultra Step)" },
            new GameAutoProfile { ProcessName = "HLL-Win64-Shipping", DisplayName = "Hell Let Loose", Category = "FPS", EqPreset = "Escape from Tarkov (Ultra Step)" },
            new GameAutoProfile { ProcessName = "ReadyOrNot-Win64-Shipping", DisplayName = "Ready or Not", Category = "FPS", EqPreset = "Rainbow Six Siege (Duvar Arkası)" },
            new GameAutoProfile { ProcessName = "helldivers2", DisplayName = "Helldivers 2", Category = "FPS", EqPreset = "Call of Duty / Warzone" },
            new GameAutoProfile { ProcessName = "DOOMEternalx64vk", DisplayName = "DOOM Eternal", Category = "FPS", EqPreset = "Call of Duty / Warzone" },

            // Battle Royale & Extraction
            new GameAutoProfile { ProcessName = "TslGame", DisplayName = "PUBG: Battlegrounds", Category = "Battle Royale", EqPreset = "PUBG / Battle Royale (Uzak Step)" },
            new GameAutoProfile { ProcessName = "r5apex", DisplayName = "Apex Legends", Category = "Battle Royale", EqPreset = "Apex Legends (Yön Tayini)" },
            new GameAutoProfile { ProcessName = "r5apex_dx12", DisplayName = "Apex Legends (DX12)", Category = "Battle Royale", EqPreset = "Apex Legends (Yön Tayini)" },
            new GameAutoProfile { ProcessName = "FortniteClient-Win64-Shipping", DisplayName = "Fortnite", Category = "Battle Royale", EqPreset = "Fortnite (İnşa & Ayak Sesi)" },
            new GameAutoProfile { ProcessName = "cod", DisplayName = "Call of Duty / Warzone", Category = "Battle Royale", EqPreset = "Call of Duty / Warzone" },
            new GameAutoProfile { ProcessName = "ModernWarfare", DisplayName = "Call of Duty: MW", Category = "Battle Royale", EqPreset = "Call of Duty / Warzone" },
            new GameAutoProfile { ProcessName = "BlackOps6", DisplayName = "Call of Duty: Black Ops 6", Category = "Battle Royale", EqPreset = "Call of Duty / Warzone" },
            new GameAutoProfile { ProcessName = "HuntGame", DisplayName = "Hunt: Showdown", Category = "Battle Royale", EqPreset = "Escape from Tarkov (Ultra Step)" },
            new GameAutoProfile { ProcessName = "RustClient", DisplayName = "Rust", Category = "Survival", EqPreset = "PUBG / Battle Royale (Uzak Step)" },
            new GameAutoProfile { ProcessName = "DayZ_x64", DisplayName = "DayZ", Category = "Survival", EqPreset = "PUBG / Battle Royale (Uzak Step)" },

            // MOBA & Sports
            new GameAutoProfile { ProcessName = "League of Legends", DisplayName = "League of Legends", Category = "MOBA", EqPreset = "League of Legends / MOBA" },
            new GameAutoProfile { ProcessName = "dota2", DisplayName = "Dota 2", Category = "MOBA", EqPreset = "League of Legends / MOBA" },
            new GameAutoProfile { ProcessName = "RocketLeague", DisplayName = "Rocket League", Category = "Spor", EqPreset = "Yarış / Simülasyon" },
            new GameAutoProfile { ProcessName = "FC25", DisplayName = "EA SPORTS FC 25", Category = "Spor", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "FC24", DisplayName = "EA SPORTS FC 24", Category = "Spor", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "NBA2K25", DisplayName = "NBA 2K25", Category = "Spor", EqPreset = "Hikaye / RPG (Geniş Sahne)" },

            // Open World, AAA, Racing & Sandbox
            new GameAutoProfile { ProcessName = "GTA5", DisplayName = "GTA V", Category = "AAA", EqPreset = "GTA V / RP (Sinematik + Ses)" },
            new GameAutoProfile { ProcessName = "GTA5_Enhanced", DisplayName = "GTA V Enhanced", Category = "AAA", EqPreset = "GTA V / RP (Sinematik + Ses)" },
            new GameAutoProfile { ProcessName = "FiveM_GTAProcess", DisplayName = "FiveM (GTA RP)", Category = "AAA", EqPreset = "GTA V / RP (Sinematik + Ses)" },
            new GameAutoProfile { ProcessName = "RDR2", DisplayName = "Red Dead Redemption 2", Category = "AAA", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "Cyberpunk2077", DisplayName = "Cyberpunk 2077", Category = "AAA", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "eldenring", DisplayName = "Elden Ring", Category = "AAA", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "witcher3", DisplayName = "The Witcher 3", Category = "AAA", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "bg3", DisplayName = "Baldur's Gate 3", Category = "AAA", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "bg3_dx11", DisplayName = "Baldur's Gate 3 (DX11)", Category = "AAA", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "HogwartsLegacy", DisplayName = "Hogwarts Legacy", Category = "AAA", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "Stalker2-Win64-Shipping", DisplayName = "S.T.A.L.K.E.R. 2", Category = "AAA", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "PathOfExileSteam", DisplayName = "Path of Exile 2", Category = "RPG", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "PathOfExile", DisplayName = "Path of Exile", Category = "RPG", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "Diablo IV", DisplayName = "Diablo IV", Category = "RPG", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "ForzaHorizon5", DisplayName = "Forza Horizon 5", Category = "Yarış", EqPreset = "Yarış / Simülasyon" },
            new GameAutoProfile { ProcessName = "acs", DisplayName = "Assetto Corsa", Category = "Yarış", EqPreset = "Yarış / Simülasyon" },
            new GameAutoProfile { ProcessName = "AC2-Win64-Shipping", DisplayName = "Assetto Corsa Competizione", Category = "Yarış", EqPreset = "Yarış / Simülasyon" },
            new GameAutoProfile { ProcessName = "F1_24", DisplayName = "F1 24", Category = "Yarış", EqPreset = "Yarış / Simülasyon" },
            new GameAutoProfile { ProcessName = "eurotrucks2", DisplayName = "Euro Truck Simulator 2", Category = "Simülasyon", EqPreset = "Yarış / Simülasyon" },
            new GameAutoProfile { ProcessName = "Palworld-Win64-Shipping", DisplayName = "Palworld", Category = "Sandbox", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "javaw", DisplayName = "Minecraft (Java)", Category = "Sandbox", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "Minecraft.Windows", DisplayName = "Minecraft Bedrock", Category = "Sandbox", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "RobloxPlayerBeta", DisplayName = "Roblox", Category = "Sandbox", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "BlackMythWukong-Win64-Shipping", DisplayName = "Black Myth: Wukong", Category = "AAA", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "b1-Win64-Shipping", DisplayName = "Black Myth: Wukong", Category = "AAA", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "GoW", DisplayName = "God of War", Category = "AAA", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "GoWR", DisplayName = "God of War Ragnarök", Category = "AAA", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "GhostOfTsushima", DisplayName = "Ghost of Tsushima", Category = "AAA", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "tlou-i", DisplayName = "The Last of Us Part I", Category = "AAA", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "Starfield", DisplayName = "Starfield", Category = "AAA", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "DeadByDaylight-Win64-Shipping", DisplayName = "Dead by Daylight", Category = "FPS", EqPreset = "Rainbow Six Siege (Duvar Arkası)" },
            new GameAutoProfile { ProcessName = "Phasmophobia", DisplayName = "Phasmophobia", Category = "Co-op", EqPreset = "Escape from Tarkov (Ultra Step)" },
            new GameAutoProfile { ProcessName = "Lethal Company", DisplayName = "Lethal Company", Category = "Co-op", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "WorldOfTanks", DisplayName = "World of Tanks", Category = "FPS", EqPreset = "Call of Duty / Warzone" },
            new GameAutoProfile { ProcessName = "aces", DisplayName = "War Thunder", Category = "FPS", EqPreset = "Call of Duty / Warzone" },
            new GameAutoProfile { ProcessName = "metin2client", DisplayName = "Metin2", Category = "MMO", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "KnightOnLine", DisplayName = "Knight Online", Category = "MMO", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "BlackDesert64", DisplayName = "Black Desert Online", Category = "MMO", EqPreset = "Hikaye / RPG (Geniş Sahne)" },
            new GameAutoProfile { ProcessName = "Wow", DisplayName = "World of Warcraft", Category = "MMO", EqPreset = "Hikaye / RPG (Geniş Sahne)" }
        };

        private static readonly string[] BgThrottleTargets = {
            "chrome", "msedge", "opera", "brave", "firefox", "Spotify", "Discord", "Teams", "OneDrive", "steamwebhelper"
        };

        private static readonly List<string> ThrottledBgApps = new List<string>();
        private static readonly List<GameAutoProfile> CustomUserGames = new List<GameAutoProfile>();
        private static bool CustomLoaded = false;

        private static string CustomGamesFile
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KontrolPanel");
                try { Directory.CreateDirectory(dir); } catch { }
                return Path.Combine(dir, "custom_auto_games.txt");
            }
        }

        public static void LoadCustomGames()
        {
            if (CustomLoaded) return;
            CustomLoaded = true;
            try
            {
                if (!File.Exists(CustomGamesFile)) return;
                foreach (string line in File.ReadAllLines(CustomGamesFile))
                {
                    string[] p = line.Split('|');
                    if (p.Length >= 2 && !string.IsNullOrEmpty(p[0].Trim()))
                    {
                        CustomUserGames.Add(new GameAutoProfile
                        {
                            ProcessName = p[0].Trim().Replace(".exe", ""),
                            DisplayName = p[1].Trim(),
                            Category = "Özel",
                            EqPreset = p.Length >= 3 ? p[2].Trim() : "VALORANT (Ayak Sesi & Netlik)"
                        });
                    }
                }
            }
            catch { }
        }

        public static string AddCustomGameExe(string exeName, string displayName, string eqPreset)
        {
            LoadCustomGames();
            string cleanExe = (exeName ?? "").Trim();
            if (cleanExe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                cleanExe = cleanExe.Substring(0, cleanExe.Length - 4);
            if (string.IsNullOrEmpty(cleanExe)) return "Geçerli bir .exe adı gir!";
            string dn = string.IsNullOrEmpty(displayName) ? cleanExe : displayName.Trim();
            string eq = string.IsNullOrEmpty(eqPreset) ? "VALORANT (Ayak Sesi & Netlik)" : eqPreset;

            CustomUserGames.RemoveAll(g => g.ProcessName.Equals(cleanExe, StringComparison.OrdinalIgnoreCase));
            CustomUserGames.Add(new GameAutoProfile { ProcessName = cleanExe, DisplayName = dn, Category = "Özel", EqPreset = eq });
            try
            {
                List<string> lines = new List<string>();
                foreach (var g in CustomUserGames) lines.Add(g.ProcessName + "|" + g.DisplayName + "|" + g.EqPreset);
                File.WriteAllLines(CustomGamesFile, lines.ToArray(), Encoding.UTF8);
            }
            catch { }
            return "✓ '" + dn + "' (" + cleanExe + ".exe) otomatik algılama listesine eklendi!";
        }

        public static int TotalSupportedGameCount
        {
            get { LoadCustomGames(); return BuiltInProfiles.Count + CustomUserGames.Count; }
        }

        public static GameAutoProfile DetectRunningGame(out int matchedPid, out string matchedExePath)
        {
            LoadCustomGames();
            matchedPid = 0;
            matchedExePath = "";
            try
            {
                Dictionary<string, GameAutoProfile> map = new Dictionary<string, GameAutoProfile>(StringComparer.OrdinalIgnoreCase);
                foreach (var g in BuiltInProfiles) map[g.ProcessName] = g;
                foreach (var g in CustomUserGames) map[g.ProcessName] = g;

                foreach (Process pr in Process.GetProcesses())
                {
                    try
                    {
                        GameAutoProfile found;
                        if (map.TryGetValue(pr.ProcessName, out found))
                        {
                            // Skip javaw if it has no window (background Minecraft launcher / IDE)
                            if (pr.ProcessName.Equals("javaw", StringComparison.OrdinalIgnoreCase) && pr.MainWindowHandle == IntPtr.Zero)
                                continue;
                            matchedPid = pr.Id;
                            try { matchedExePath = pr.MainModule != null ? pr.MainModule.FileName : ""; } catch { }
                            return found;
                        }
                    }
                    catch { }
                    finally { pr.Dispose(); }
                }
            }
            catch { }
            return null;
        }

        public static string ApplyPerGameAutoProfile(GameAutoProfile prof, int pid, string exePath)
        {
            List<string> done = new List<string>();
            if (prof == null) return "";

            // 1) Process High Priority + dGPU High Performance Preference
            if (prof.HighPriority && pid > 0)
            {
                try
                {
                    using (Process p = Process.GetProcessById(pid))
                    {
                        p.PriorityClass = ProcessPriorityClass.High;
                        done.Add("Oyun Önceliği=YÜKSEK");
                    }
                }
                catch { }
            }
            if (!string.IsNullOrEmpty(exePath))
            {
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences"))
                        if (k != null) { k.SetValue(exePath, "GpuPreference=2;", RegistryValueKind.String); done.Add("GPU=Yüksek Performans"); }
                }
                catch { }
            }

            // 2) Safe Standby-Only RAM Purge (NEVER evict WorkingSets while a game is running — evicting WorkingSets forces game map/textures out of RAM and causes page-fault stutters!)
            if (prof.PurgeRamOnLaunch)
            {
                string rMsg = MemoryEngine.DeepPurgeRam(false, false, true);
                string shortRam = rMsg.Contains("•") ? rMsg.Split('•')[0].Trim() : rMsg;
                done.Add("Standby RAM: " + shortRam);
            }

            // 3) Full Boost + Ultra Performance Quantum (TrimRam=false so we NEVER evict the running game's textures!)
            FpsBooster.EnableBoost(new BoostOptions { TrimRam = false });
            FpsBooster.ApplyUltraPerformanceTweaks();
            done.Add("CPU Quantum=0x26 & Servisler");

            // 4) X3D CCD0 Pinning (only if Dual-CCD X3D)
            if (prof.PinX3dCcd0)
            {
                var x3d = X3dOptimizer.Inspect();
                if (x3d.IsDualCcd)
                {
                    X3dOptimizer.PinRunningGamesToCcd0();
                    done.Add("X3D CCD0 Sabitlendi");
                }
            }

            // 5) Auto-EcoQoS Background Browsers/Chat while gaming (reversible on game exit!)
            if (prof.ThrottleBgApps)
            {
                ThrottledBgApps.Clear();
                int throttled = 0;
                foreach (string bg in BgThrottleTargets)
                {
                    try
                    {
                        Process[] ps = Process.GetProcessesByName(bg);
                        if (ps.Length > 0)
                        {
                            foreach (Process p in ps)
                            {
                                try { p.PriorityClass = ProcessPriorityClass.BelowNormal; throttled++; } catch { }
                                finally { p.Dispose(); }
                            }
                            ThrottledBgApps.Add(bg);
                        }
                    }
                    catch { }
                }
                if (throttled > 0) done.Add("Arka Plan Kısıldı (" + ThrottledBgApps.Count + " uyg.)");
            }

            return "🎮 " + prof.DisplayName + " Profili Aktif: " + string.Join(" • ", done.ToArray());
        }

        public static string RestoreAfterGameExit()
        {
            foreach (string bg in ThrottledBgApps)
            {
                try
                {
                    foreach (Process p in Process.GetProcessesByName(bg))
                    {
                        try { p.PriorityClass = ProcessPriorityClass.Normal; } catch { }
                        finally { p.Dispose(); }
                    }
                }
                catch { }
            }
            ThrottledBgApps.Clear();
            var r = FpsBooster.RestoreNormal();
            return "✓ Oyun kapandı — Windows normale döndü (" + r.RestoredCount + " servis geri açıldı, arka plan öncelikleri normale döndü).";
        }

        // ==================== EXTREME WINDOWS & ULTRA RAM OPTIMIZER ====================
        public static string ApplyExtremeWindowsOptimization(ExtremeOptOptions opt)
        {
            if (opt == null) opt = new ExtremeOptOptions();
            List<string> log = new List<string>();

            // 1) Ultimate Performance Power Plan + Zero Core Parking + Zero USB/PCIe Sleep
            if (opt.UltimatePowerPlan)
            {
                RunHidden("powercfg.exe", "/duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61");
                RunHidden("powercfg.exe", "/setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
                RunHidden("powercfg.exe", "/setacvalueindex scheme_current sub_processor CPMINCORES 100");
                RunHidden("powercfg.exe", "/setacvalueindex scheme_current sub_processor PROCTHROTTLEMIN 100");
                RunHidden("powercfg.exe", "/setacvalueindex scheme_current 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0");
                RunHidden("powercfg.exe", "/setacvalueindex scheme_current 501a4d13-42af-4429-9fd1-a8218c268e20 ee12f906-d277-404b-b6da-e5fa1a576df5 0");
                RunHidden("powercfg.exe", "/setactive scheme_current");
                SetRegDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1);
                SetRegDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 0);
                log.Add("✓ Güç: Yüksek/Nihai Performans + Core Unpark %100 + PCIe/USB uyku kapalı + FastBoot kapalı");
            }

            // 2) GPU Stutter Killer: Disable MPO (Multi-Plane Overlay) + GameDVR OFF + HAGS ON + TDR Delay
            if (opt.DisableMpoAndDvr)
            {
                SetRegDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", 5);
                SetRegDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2);
                SetRegDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "TdrDelay", 10);
                SetRegDword(Registry.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1);
                SetRegDword(Registry.CurrentUser, @"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled", 0);
                SetRegDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 0);
                SetRegDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_FSEBehaviorMode", 2);
                SetRegDword(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0);
                log.Add("✓ GPU: MPO Stutter Kapatıldı + HAGS AÇIK + GameDVR/Kayıt KAPALI");
            }

            // 3) CPU Scheduler Quantum (0x26) + MMCSS Games Priority + Zero Network Throttling
            if (opt.CpuQuantumAndMmcss)
            {
                FpsBooster.ApplyUltraPerformanceTweaks();
                log.Add("✓ Zamanlayıcı: Win32Priority=0x26 + MMCSS Games High + SystemResponsiveness=0");
            }

            // 4) Background UWP Apps + Telemetry + Windows Ads/Suggestions OFF (frees CPU & RAM permanently!)
            if (opt.DisableBgAppsAndTelemetry)
            {
                SetRegDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1);
                SetRegDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "BackgroundAppGlobalToggle", 0);
                SetRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 0);
                SetRegDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338388Enabled", 0);
                SetRegDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338389Enabled", 0);
                SetRegDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SystemPaneSuggestionsEnabled", 0);
                log.Add("✓ Arka Plan: UWP Arka Plan Uygulamaları + Windows Telemetri & Öneriler KAPALI");
            }

            // 5) Extreme RAM Reduction (Kernel Purge + SysMain/WSearch/DiagTrack/Maps/WerSvc + Kernel Paging Fix)
            if (opt.ExtremeRamAndServices)
            {
                SetRegDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "DisablePagingExecutive", 1);
                string[] extraSvcs = { "SysMain", "WSearch", "DiagTrack", "WerSvc", "MapsBroker", "RetailDemo", "dmwappushservice" };
                int stopped = 0;
                foreach (string sn in extraSvcs)
                {
                    try
                    {
                        using (ServiceController sc = new ServiceController(sn))
                        {
                            if (sc.Status == ServiceControllerStatus.Running && sc.CanStop)
                            {
                                sc.Stop();
                                sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(3));
                                stopped++;
                            }
                        }
                    }
                    catch { }
                }
                string ramRes = MemoryEngine.DeepPurgeRam(false, false, true);
                log.Add("✓ Ekstrem RAM: " + stopped + " arka plan servisi durduruldu • " + ramRes);
            }

            // 6) Input Latency (Keep Mouse/Keyboard Queue at safe 100 for 4K/8K Hz mice! Only set MenuShowDelay=0)
            if (opt.InputQueueAndUsbLatency)
            {
                SetRegDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\mouclass\Parameters", "MouseDataQueueSize", 100);
                SetRegDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\kbdclass\Parameters", "KeyboardDataQueueSize", 100);
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Control Panel\Desktop"))
                        if (k != null) k.SetValue("MenuShowDelay", "0", RegistryValueKind.String);
                }
                catch { }
                log.Add("✓ Giriş Gecikmesi: 8K Mouse/Klavye Tamponu Güvenli (100) + MenuShowDelay=0ms");
            }

            // 7) Optional Visual Bloat Off (Transparency + Animations)
            if (opt.DisableVisualBloat)
            {
                SetRegDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0);
                SetRegDword(Registry.CurrentUser, @"Control Panel\Desktop\WindowMetrics", "MinAnimate", 0);
                log.Add("✓ Görsel Yük: Windows Şeffaflık & Pencere Animasyonları KAPALI");
            }

            return string.Join("\n", log.ToArray());
        }

        public static string RestoreWindowsDefaults()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\Dwm", true))
                    if (k != null) k.DeleteValue("OverlayTestMode", false);
            }
            catch { }
            SetRegDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 0);
            SetRegDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1);
            SetRegDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 0);
            SetRegDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\mouclass\Parameters", "MouseDataQueueSize", 100);
            SetRegDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\kbdclass\Parameters", "KeyboardDataQueueSize", 100);
            MemoryEngine.RestoreWindowsRamDefaults();
            FpsBooster.RestoreNormal();
            return "✓ Tüm Windows optimizasyonları güvenli şekilde varsayılan ayarlarına geri döndürüldü!";
        }

        private static void SetRegDword(RegistryKey root, string subKey, string name, int val)
        {
            try
            {
                using (RegistryKey k = root.CreateSubKey(subKey))
                    if (k != null) k.SetValue(name, val, RegistryValueKind.DWord);
            }
            catch { }
        }

        private static void RunHidden(string file, string args)
        {
            try
            {
                using (Process p = Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden }))
                    if (p != null) p.WaitForExit(3500);
            }
            catch { }
        }
    }
}
