using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;

namespace SistemMonitoru
{
    public class DetectedBrandDevice
    {
        public string Brand;
        public string Category; // Klavye, Mouse, Kulaklık, Ekran Kartı, Anakart/Laptop, Soğutma/RGB
        public string DeviceName;
        public string VidPid;
        public string NativeSuiteName;
        public string NativeProcessName;
        public string OpenBridgeName;
        public string WingetId;
        public string OfficialUrl;
        public bool IsNativeRunning;
    }

    public class EcosystemToolEntry
    {
        public string Name;
        public string Category;
        public string Description;
        public string ProcessHint;
        public string WingetId;
        public string DownloadUrl;
        public bool IsInstalledOrRunning;
    }

    public static class UniversalEcosystemHub
    {
        private class BrandRule
        {
            public string Brand;
            public string Suite;
            public string Proc;
            public string Bridge;
            public string Winget;
            public string Url;
            public BrandRule(string b, string s, string p, string br, string w, string u)
            { Brand = b; Suite = s; Proc = p; Bridge = br; Winget = w; Url = u; }
        }

        // Comprehensive USB VID -> Brand + Suite + Open-Source Bridge Database (45+ Gaming & Hardware Brands!)
        private static readonly Dictionary<string, BrandRule> VidTable = new Dictionary<string, BrandRule>(StringComparer.OrdinalIgnoreCase)
        {
            { "046D", new BrandRule("Logitech G", "Logitech G HUB", "lghub", "OpenRGB + Evrensel HID", "Logitech.GHUB", "https://www.logitechg.com/en-us/innovation/g-hub.html") },
            { "1532", new BrandRule("Razer", "Razer Synapse", "Razer Synapse", "OpenRGB + Evrensel HID", "", "https://www.razer.com/synapse-3") },
            { "1038", new BrandRule("SteelSeries", "SteelSeries GG", "SteelSeriesGG", "OpenRGB + Equalizer APO", "SteelSeries.GG", "https://steelseries.com/gg") },
            { "03F0", new BrandRule("HyperX / HP", "HyperX NGENUITY", "NGenuity2Helper", "OpenRGB + Equalizer APO", "9P1TBXR6QDCX", "https://hyperx.com/pages/ngenuity") },
            { "0951", new BrandRule("HyperX / Kingston", "HyperX NGENUITY", "NGenuity2Helper", "OpenRGB + Equalizer APO", "9P1TBXR6QDCX", "https://hyperx.com/pages/ngenuity") },
            { "1B1C", new BrandRule("Corsair", "Corsair iCUE", "iCUE", "OpenRGB + Fan Kontrol", "Corsair.iCUE.5", "https://www.corsair.com/us/en/s/icue") },
            { "0B05", new BrandRule("ASUS ROG / TUF", "Armoury Crate / G-Helper", "ArmouryCrate", "G-Helper + OpenRGB", "seerge.g-helper", "https://github.com/seerge/g-helper/releases/latest") },
            { "1462", new BrandRule("MSI", "MSI Center / Afterburner", "MSI.CentralServer", "Mehnex Fan + OpenRGB", "Guru3D.Afterburner", "https://www.msi.com/Landing/afterburner") },
            { "0414", new BrandRule("Gigabyte / AORUS", "Gigabyte Control Center", "GCC", "OpenRGB + Fan Kontrol", "", "https://www.gigabyte.com/Consumer/Software/GIGABYTE-Control-Center") },
            { "1044", new BrandRule("Gigabyte / AORUS", "Gigabyte Control Center", "GCC", "OpenRGB + Fan Kontrol", "", "https://www.gigabyte.com/Consumer/Software/GIGABYTE-Control-Center") },
            { "3151", new BrandRule("Aula / YUNZII / Royal Kludge / Rongyuan", "Aula Driver / Rongyuan HID", "AULA", "Mehnex Native 83-Tuş RGB + OpenRGB", "", "https://www.aulastar.com/driver/") },
            { "258A", new BrandRule("Aula / Glorious / Redragon / Rampage", "Aula / Glorious Core / Evrensel HID", "GloriousCore", "OpenRGB + Mehnex HID", "", "https://www.aulastar.com/driver/") },
            { "31E3", new BrandRule("Wooting", "Wootility (Rapid Trigger)", "wootility", "Wootility Web + OpenRGB", "", "https://wootility.io") },
            { "3434", new BrandRule("Keychron", "Keychron Launcher (QMK/VIA)", "", "VIA Web + OpenRGB", "", "https://launcher.keychron.com") },
            { "3554", new BrandRule("ATK / VXE / VGN / Lamzu / GamePower", "ATK V-Hub / Compx 8K", "ATK", "Mehnex 8K HID + OpenRGB", "", "https://hub.atk.pro") },
            { "373B", new BrandRule("ATK / VXE / Attack Shark / Compx", "ATK V-Hub / Compx 8K", "ATK", "Mehnex 8K HID + OpenRGB", "", "https://hub.atk.pro") },
            { "1EA7", new BrandRule("GamePower / Attack Shark / SHARKOON", "GamePower / Compx", "", "Mehnex HID + OpenRGB", "", "https://openrgb.org") },
            { "25A7", new BrandRule("Areson / Attack Shark / Ajazz", "Ajazz / Compx Driver", "", "Mehnex HID + OpenRGB", "", "https://openrgb.org") },
            { "0C45", new BrandRule("Havit / Redragon / Rampage / Sonix", "Havit / Sonix RGB", "", "OpenRGB + Mehnex HID", "", "https://openrgb.org") },
            { "1A2C", new BrandRule("Havit / China Semico", "Havit Control", "", "OpenRGB + Mehnex HID", "", "https://openrgb.org") },
            { "1E7D", new BrandRule("ROCCAT / Turtle Beach", "Swarm II", "ROCCAT_Swarm", "OpenRGB + Evrensel HID", "", "https://www.turtlebeach.com") },
            { "2516", new BrandRule("Cooler Master", "MasterPlus+", "MasterPlus", "OpenRGB", "", "https://masterplus.coolermaster.com") },
            { "1E71", new BrandRule("NZXT", "NZXT CAM", "NZXT CAM", "OpenRGB + LiquidCtl", "NZXT.CAM", "https://nzxt.com/software/cam") },
            { "0CF2", new BrandRule("Lian Li", "L-Connect 3", "L-Connect", "OpenRGB", "", "https://lian-li.com/l-connect3/") },
            { "3710", new BrandRule("Pulsar Gaming", "Pulsar Fusion", "", "Mehnex HID + OpenRGB", "", "https://www.pulsar.gg/pages/download") },
            { "04D9", new BrandRule("Ducky / Akko / Epomaker / Holtek", "Akko Cloud / OpenRGB", "", "OpenRGB + Mehnex HID", "", "https://openrgb.org") },
            { "320F", new BrandRule("Akko / MonsGeek / Keydous", "MonsGeek Driver", "", "OpenRGB + Mehnex HID", "", "https://openrgb.org") },
            { "1395", new BrandRule("Sennheiser / EPOS", "EPOS Gaming Suite", "EPOS", "Mehnex 10-Bant EQ", "", "https://www.eposaudio.com") },
            { "054C", new BrandRule("Sony / PlayStation", "INZONE Hub", "INZONEHub", "Mehnex 10-Bant EQ", "", "https://www.sony.com") },
            { "0ECB", new BrandRule("JBL Quantum", "JBL QuantumENGINE", "QuantumEngine", "Mehnex 10-Bant EQ", "", "https://www.jbl.com") },
            { "262A", new BrandRule("Savitech / FiiO / Moondrop DAC", "USB Hi-Fi DAC", "", "Mehnex 10-Bant EQ", "", "https://sourceforge.net/projects/equalizerapo/") },
            { "10DE", new BrandRule("NVIDIA GeForce", "NVIDIA App / Afterburner / GALAX Xtreme Tuner", "nvcontainer", "Mehnex GPU + Afterburner", "Guru3D.Afterburner", "https://www.nvidia.com/software/nvidia-app/") },
            { "1002", new BrandRule("AMD Radeon", "AMD Adrenalin Edition", "RadeonSoftware", "Mehnex GPU + X3D", "", "https://www.amd.com/en/products/software/adrenalin.html") },
            { "8086", new BrandRule("Intel Arc / Platform", "Intel Graphics Software", "ArcControl", "Mehnex GPU + Sensör", "", "https://www.intel.com") }
        };

        public static List<DetectedBrandDevice> ScanAllConnectedBrandDevices()
        {
            List<DetectedBrandDevice> result = new List<DetectedBrandDevice>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Snapshot running process names once
            HashSet<string> runningProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (Process p in Process.GetProcesses())
                {
                    try { runningProcs.Add(p.ProcessName); } catch { }
                }
            }
            catch { }

            // 1. Scan GPUs (PCI VEN_10DE / VEN_1002 / VEN_8086)
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, PNPDeviceID FROM Win32_VideoController"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        string name = o["Name"] != null ? o["Name"].ToString().Trim() : "";
                        string pnp = o["PNPDeviceID"] != null ? o["PNPDeviceID"].ToString().ToUpperInvariant() : "";
                        if (string.IsNullOrEmpty(name)) continue;
                        string vid = ExtractHexTag(pnp, "VEN_");
                        BrandRule rule;
                        if (string.IsNullOrEmpty(vid) || !VidTable.TryGetValue(vid, out rule))
                        {
                            if (name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0) rule = VidTable["10DE"];
                            else if (name.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0) rule = VidTable["1002"];
                            else if (name.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0) rule = VidTable["8086"];
                            else continue;
                        }
                        string key = "GPU|" + name;
                        if (seen.Add(key))
                        {
                            result.Add(new DetectedBrandDevice
                            {
                                Brand = rule.Brand,
                                Category = "Ekran Kartı (GPU)",
                                DeviceName = name,
                                VidPid = !string.IsNullOrEmpty(vid) ? ("VEN_" + vid) : "PCI-GPU",
                                NativeSuiteName = rule.Suite,
                                NativeProcessName = rule.Proc,
                                OpenBridgeName = rule.Bridge,
                                WingetId = rule.Winget,
                                OfficialUrl = rule.Url,
                                IsNativeRunning = !string.IsNullOrEmpty(rule.Proc) && IsProcRunning(runningProcs, rule.Proc)
                            });
                        }
                    }
                }
            }
            catch { }

            // 2. Scan all USB/HID peripherals (Keyboards, Mice, Headsets, RGB Controllers)
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, PNPClass, DeviceID FROM Win32_PnPEntity WHERE Status='OK'"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        string devId = o["DeviceID"] != null ? o["DeviceID"].ToString().ToUpperInvariant() : "";
                        if (!devId.Contains("VID_")) continue;
                        string vid = ExtractHexTag(devId, "VID_");
                        string pid = ExtractHexTag(devId, "PID_");
                        if (string.IsNullOrEmpty(vid)) continue;

                        BrandRule rule;
                        if (!VidTable.TryGetValue(vid, out rule)) continue;

                        string name = o["Name"] != null ? o["Name"].ToString().Trim() : (rule.Brand + " USB Cihazı");
                        string pnpClass = o["PNPClass"] != null ? o["PNPClass"].ToString() : "";
                        string cat = ClassifyDevice(name, pnpClass);
                        string key = vid + "|" + pid + "|" + cat;
                        if (seen.Add(key))
                        {
                            result.Add(new DetectedBrandDevice
                            {
                                Brand = rule.Brand,
                                Category = cat,
                                DeviceName = name,
                                VidPid = "VID_" + vid + (string.IsNullOrEmpty(pid) ? "" : " / PID_" + pid),
                                NativeSuiteName = rule.Suite,
                                NativeProcessName = rule.Proc,
                                OpenBridgeName = rule.Bridge,
                                WingetId = rule.Winget,
                                OfficialUrl = rule.Url,
                                IsNativeRunning = !string.IsNullOrEmpty(rule.Proc) && IsProcRunning(runningProcs, rule.Proc)
                            });
                        }
                    }
                }
            }
            catch { }

            return result;
        }

        public static List<EcosystemToolEntry> GetEcosystemIntegrations()
        {
            HashSet<string> running = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try { foreach (Process p in Process.GetProcesses()) try { running.Add(p.ProcessName); } catch { } } catch { }

            List<EcosystemToolEntry> tools = new List<EcosystemToolEntry>
            {
                new EcosystemToolEntry { Name = "OpenRGB (Tüm Marka RGB Köprüsü)", Category = "RGB", Description = "Logitech, Razer, Corsair, HyperX, ASUS, MSI, Gigabyte, SteelSeries, Havit, ATK tek SDK'dan kontrol", ProcessHint = "OpenRGB", WingetId = "CalcProgrammer1.OpenRGB", DownloadUrl = "https://openrgb.org" },
                new EcosystemToolEntry { Name = "MSI Afterburner & RTSS", Category = "GPU OC / Fan", Description = "Tüm NVIDIA & AMD ekran kartları (GALAX, ASUS, MSI, Palit, Gigabyte) için voltaj/OC/fan eğrisi", ProcessHint = "MSIAfterburner", WingetId = "Guru3D.Afterburner", DownloadUrl = "https://www.msi.com/Landing/afterburner" },
                new EcosystemToolEntry { Name = "OCCT (Stres & Stabilite Testi)", Category = "Test & Kararlılık", Description = "CPU, GPU, VRAM, RAM ve PSU kararlılık/hata testi — overclock sonrası 100% doğrulama", ProcessHint = "OCCT", WingetId = "OCBase.OCCT.Personal", DownloadUrl = "https://www.ocbase.com" },
                new EcosystemToolEntry { Name = "HWiNFO64 (Derin Sensör Köprüsü)", Category = "Sensör", Description = "Shared Memory açıksa Mehnex FPS Boost Center tüm sensörleri doğrudan HWiNFO64'ten de okur", ProcessHint = "HWiNFO64", WingetId = "REALiX.HWiNFO", DownloadUrl = "https://www.hwinfo.com" },
                new EcosystemToolEntry { Name = "Equalizer APO (10-Bant Canlı EQ)", Category = "Kulaklık & Ses", Description = "Tüm kulaklıklarda (HyperX, Logitech, SteelSeries, Havit, Rampage) sıfır gecikmeli canlı EQ", ProcessHint = "", WingetId = "jthedering.EqualizerAPO", DownloadUrl = "https://sourceforge.net/projects/equalizerapo/" },
                new EcosystemToolEntry { Name = "NBFC-Revived (200+ Laptop Fan Profili)", Category = "Laptop Fan", Description = "HP, Acer, MSI, Monster, Casper, Gigabyte, Dell laptoplar için doğrudan EC fan kontrol köprüsü", ProcessHint = "NbfcService", WingetId = "", DownloadUrl = "https://github.com/hirschmann/nbfc/releases" },
                new EcosystemToolEntry { Name = "G-Helper (ASUS ROG/TUF Laptop)", Category = "Laptop Fan & RGB", Description = "Armoury Crate yerine %95 daha hafif açık kaynaklı ASUS laptop fan, güç ve RGB kontrolü", ProcessHint = "GHelper", WingetId = "seerge.g-helper", DownloadUrl = "https://github.com/seerge/g-helper/releases/latest" },
                new EcosystemToolEntry { Name = "Lenovo Legion Toolkit", Category = "Laptop Fan & RGB", Description = "Lenovo Vantage yerine hafif açık kaynaklı Legion/LOQ/IdeaPad fan ve performans aracı", ProcessHint = "Lenovo Legion Toolkit", WingetId = "BartoszCichecki.LenovoLegionToolkit", DownloadUrl = "https://github.com/BartoszCichecki/LenovoLegionToolkit/releases/latest" },
                new EcosystemToolEntry { Name = "GALAX Xtreme Tuner / GPU Tweak III", Category = "GPU Marka", Description = "GALAX / ASUS ekran kartlarına özel RGB & 1-Click OC desteği", ProcessHint = "XtremeTuner", WingetId = "", DownloadUrl = "https://www.galax.com/en/xtreme-tuner-plus" },
                new EcosystemToolEntry { Name = "HyperX NGENUITY (Cloud II/III Wireless & Klavye/Mouse)", Category = "HyperX", Description = "HyperX kulaklık, DTS Headphone:X, pil ve klavye/mouse resmi yazılımı", ProcessHint = "NGenuity2Helper", WingetId = "9P1TBXR6QDCX", DownloadUrl = "ms-windows-store://pdp/?ProductId=9P1TBXR6QDCX" },
                new EcosystemToolEntry { Name = "Logitech G HUB (G Pro / Superlight / Klavye / Kulaklık)", Category = "Logitech G", Description = "Logitech G fare, klavye ve kulaklık DPI/LIGHTSYNC/Blue VO!CE sürücüsü", ProcessHint = "lghub", WingetId = "Logitech.GHUB", DownloadUrl = "https://www.logitechg.com/en-us/innovation/g-hub.html" },
                new EcosystemToolEntry { Name = "Razer Synapse (DeathAdder / Viper / Huntsman / BlackShark)", Category = "Razer", Description = "Razer Chroma RGB, Hypershift, Rapid Trigger ve THX Spatial sürücüsü", ProcessHint = "Razer Synapse", WingetId = "", DownloadUrl = "https://www.razer.com/synapse-3" },
                new EcosystemToolEntry { Name = "SteelSeries GG & Sonar (Apex / Aerox / Arctis)", Category = "SteelSeries", Description = "SteelSeries Sonar EQ, Rapid Trigger, Prism RGB ve Moments sürücüsü", ProcessHint = "SteelSeriesGG", WingetId = "SteelSeries.GG", DownloadUrl = "https://steelseries.com/gg" },
                new EcosystemToolEntry { Name = "ATK V-Hub / VXE / GamePower (8K Web & Masaüstü)", Category = "ATK / GamePower", Description = "ATK, VXE, VGN, GamePower 8K mouse & HE klavye resmi kontrol merkezi", ProcessHint = "ATK", WingetId = "", DownloadUrl = "https://hub.atk.pro" },
                new EcosystemToolEntry { Name = "AULA Resmi Sürücü Merkezi (F75 / F99 / Hero 68 / Win60)", Category = "AULA", Description = "AULA mekanik & manyetik (HE) klavye ve mouse resmi sürücü sayfası", ProcessHint = "AULA", WingetId = "", DownloadUrl = "https://www.aulastar.com/driver/" },
                new EcosystemToolEntry { Name = "Havit / Rampage / Corsair iCUE Sürücü Merkezi", Category = "Havit / Corsair", Description = "Corsair iCUE ve Havit/Rampage çevre birimleri resmi sürücü bağlantıları", ProcessHint = "iCUE", WingetId = "Corsair.iCUE.5", DownloadUrl = "https://www.prohavit.com/downloads/" }
            };

            foreach (EcosystemToolEntry t in tools)
            {
                if (!string.IsNullOrEmpty(t.ProcessHint) && IsProcRunning(running, t.ProcessHint))
                    t.IsInstalledOrRunning = true;
            }
            return tools;
        }

        public static string InstallOrOpenTool(string name, string wingetId, string url)
        {
            if (!string.IsNullOrEmpty(wingetId))
            {
                try
                {
                    Process.Start(new ProcessStartInfo("cmd.exe", "/c echo " + name + " kuruluyor... && winget install -e --id " + wingetId + " --accept-package-agreements --accept-source-agreements & pause")
                    {
                        UseShellExecute = true
                    });
                    return "✓ " + name + " resmi winget kurulumu başlatıldı.";
                }
                catch { }
            }
            if (!string.IsNullOrEmpty(url))
            {
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
                return "✓ " + name + " resmi sayfası açıldı.";
            }
            return "Kurulum bağlantısı bulunamadı.";
        }

        private static string ClassifyDevice(string name, string pnpClass)
        {
            string l = (name + " " + pnpClass).ToLowerInvariant();
            if (l.Contains("mouse") || l.Contains("fare") || l.Contains("pointer")) return "Mouse";
            if (l.Contains("keyboard") || l.Contains("klavye")) return "Klavye";
            if (l.Contains("audio") || l.Contains("headset") || l.Contains("headphone") || l.Contains("mic") || l.Contains("speaker") || l.Contains("media")) return "Kulaklık / Ses";
            return "USB / RGB Çevre Birimi";
        }

        private static string ExtractHexTag(string src, string prefix)
        {
            int i = src.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
            if (i < 0) return "";
            int start = i + prefix.Length;
            if (start + 4 > src.Length) return "";
            return src.Substring(start, 4);
        }

        private static bool IsProcRunning(HashSet<string> running, string hint)
        {
            foreach (string p in running)
                if (p.IndexOf(hint, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }
    }
}
