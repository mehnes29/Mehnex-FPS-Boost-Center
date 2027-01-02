using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using HidSharp;

namespace SistemMonitoru
{
    public class DetectedBrandDevice
    {
        public string Brand;
        public string Manufacturer;
        public string SerialNumber;
        public string MacAddress;
        public string Category; // Klavye, Mouse, Kulaklık / Ses, Ekran Kartı (GPU), USB / RGB Çevre Birimi
        public string DeviceName;
        public string VidPid;
        public string NativeSuiteName;
        public string NativeProcessName;
        public string OpenBridgeName;
        public string WingetId;
        public string OfficialUrl;
        public string AccentHex = "#00E5FF";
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
            public string Accent;
            public BrandRule(string b, string s, string p, string br, string w, string u, string acc)
            { Brand = b; Suite = s; Proc = p; Bridge = br; Winget = w; Url = u; Accent = acc; }
        }

        // 70+ Gaming, Peripheral, Audio, RGB & GPU Brand VID Database
        private static readonly Dictionary<string, BrandRule> VidTable = new Dictionary<string, BrandRule>(StringComparer.OrdinalIgnoreCase)
        {
            { "046D", new BrandRule("Logitech G", "Logitech G HUB", "lghub", "OpenRGB + Evrensel HID", "Logitech.GHUB", "https://www.logitechg.com/en-us/innovation/g-hub.html", "#00B8FC") },
            { "1532", new BrandRule("Razer", "Razer Synapse", "Razer Synapse", "OpenRGB + Evrensel HID", "", "https://www.razer.com/synapse-3", "#44D62C") },
            { "1038", new BrandRule("SteelSeries", "SteelSeries GG & Sonar", "SteelSeriesGG", "OpenRGB + Equalizer APO", "SteelSeries.GG", "https://steelseries.com/gg", "#FF6B00") },
            { "03F0", new BrandRule("HyperX / HP", "HyperX NGENUITY", "NGenuity2Helper", "DTS HPX v2 + OpenRGB + 10-Bant EQ", "9P1TBXR6QDCX", "ms-windows-store://pdp/?ProductId=9P1TBXR6QDCX", "#FF2E54") },
            { "0951", new BrandRule("HyperX / Kingston", "HyperX NGENUITY", "NGenuity2Helper", "DTS HPX v2 + OpenRGB + 10-Bant EQ", "9P1TBXR6QDCX", "ms-windows-store://pdp/?ProductId=9P1TBXR6QDCX", "#FF2E54") },
            { "1B1C", new BrandRule("Corsair", "Corsair iCUE", "iCUE", "OpenRGB + Fan Kontrol", "Corsair.iCUE.5", "https://www.corsair.com/us/en/s/icue", "#FACC15") },
            { "0B05", new BrandRule("ASUS ROG / TUF", "G-Helper / Armoury Crate", "ArmouryCrate", "G-Helper + OpenRGB", "seerge.g-helper", "https://github.com/seerge/g-helper/releases/latest", "#FF2A5F") },
            { "1462", new BrandRule("MSI", "MSI Center / Afterburner", "MSI.CentralServer", "Mehnex Fan + OpenRGB", "Guru3D.Afterburner", "https://www.msi.com/Landing/afterburner", "#EF4444") },
            { "0414", new BrandRule("Gigabyte / AORUS", "Gigabyte Control Center", "GCC", "OpenRGB + Fan Kontrol", "", "https://www.gigabyte.com/Consumer/Software/GIGABYTE-Control-Center", "#F97316") },
            { "1044", new BrandRule("Gigabyte / AORUS", "Gigabyte Control Center", "GCC", "OpenRGB + Fan Kontrol", "", "https://www.gigabyte.com/Consumer/Software/GIGABYTE-Control-Center", "#F97316") },
            { "3554", new BrandRule("ATK / VXE / VGN / GamePower (Compx 8K)", "ATK V-Hub / Compx 8K", "ATK", "Mehnex Native 8K HID + OpenRGB", "", "https://hub.atk.pro", "#38BDF8") },
            { "373B", new BrandRule("ATK / VXE / Attack Shark (Compx 8K)", "ATK V-Hub / Compx 8K", "ATK", "Mehnex Native 8K HID + OpenRGB", "", "https://hub.atk.pro", "#38BDF8") },
            { "1EA7", new BrandRule("GamePower / Attack Shark / Sharkoon", "GamePower Control HUB", "", "Mehnex 8K HID + OpenRGB", "", "https://controlhub.top/gamepower/", "#F59E0B") },
            { "25A7", new BrandRule("Ajazz / Attack Shark / Areson", "Ajazz / Compx Driver", "", "Mehnex HID + OpenRGB", "", "https://openrgb.org", "#A855F7") },
            { "3151", new BrandRule("Tirus / Rongyuan / YUNZII / AULA", "Rongyuan Web-Driver (QMK/RT)", "", "Mehnex Native RGB + OpenRGB", "", "https://iotdriver.qmk.top/", "#22D3EE") },
            { "258A", new BrandRule("AULA / Glorious / Redragon / Rampage", "AULA / Glorious Core", "GloriousCore", "OpenRGB + Mehnex HID", "", "https://www.aulastar.com/driver/", "#EC4899") },
            { "0C45", new BrandRule("Havit / Redragon / Rampage / Sonix", "Havit / Sonix RGB", "", "OpenRGB + Mehnex HID", "", "https://www.prohavit.com/downloads/", "#FB923C") },
            { "1A2C", new BrandRule("Havit / Rampage", "Havit Control", "", "OpenRGB + Mehnex HID", "", "https://www.prohavit.com/downloads/", "#FB923C") },
            { "1C4F", new BrandRule("SiGma / Evrensel Klavye", "Evrensel USB Klavye", "", "Mehnex HID + OpenRGB", "", "https://openrgb.org", "#94A3B8") },
            { "31E3", new BrandRule("Wooting", "Wootility (Rapid Trigger)", "wootility", "Wootility Web + OpenRGB", "", "https://wootility.io", "#FACC15") },
            { "3434", new BrandRule("Keychron", "Keychron Launcher (QMK/VIA)", "", "VIA Web + OpenRGB", "", "https://launcher.keychron.com", "#60A5FA") },
            { "3710", new BrandRule("Pulsar Gaming", "Pulsar Fusion", "", "Mehnex HID + OpenRGB", "", "https://www.pulsar.gg/pages/download", "#38BDF8") },
            { "3367", new BrandRule("Endgame Gear", "Endgame Gear Config", "", "Mehnex HID + Evrensel", "", "https://www.endgamegear.com/downloads", "#E2E8F0") },
            { "04A5", new BrandRule("ZOWIE / BenQ", "ZOWIE Sürücüsüz Donanım", "", "Mehnex 1:1 FPS Pro", "", "https://zowie.benq.com", "#EF4444") },
            { "09DA", new BrandRule("Bloody / A4Tech", "Bloody7 Software", "Bloody", "Mehnex HID + Evrensel", "", "https://www.bloody.com/en/download.php", "#DC2626") },
            { "1E7D", new BrandRule("ROCCAT / Turtle Beach", "Swarm II", "ROCCAT_Swarm", "OpenRGB + Evrensel HID", "", "https://www.turtlebeach.com", "#38BDF8") },
            { "2516", new BrandRule("Cooler Master", "MasterPlus+", "MasterPlus", "OpenRGB", "", "https://masterplus.coolermaster.com", "#A855F7") },
            { "1E71", new BrandRule("NZXT", "NZXT CAM", "NZXT CAM", "OpenRGB + Fan Kontrol", "NZXT.CAM", "https://nzxt.com/software/cam", "#8B5CF6") },
            { "0CF2", new BrandRule("Lian Li", "L-Connect 3", "L-Connect", "OpenRGB", "", "https://lian-li.com/l-connect3/", "#06B6D4") },
            { "264A", new BrandRule("Thermaltake", "TT RGB Plus", "TTRGBPlus", "OpenRGB", "", "https://www.thermaltake.com/downloads", "#EF4444") },
            { "04D9", new BrandRule("Ducky / Akko / Epomaker / Holtek", "Akko Cloud / OpenRGB", "", "OpenRGB + Mehnex HID", "", "https://openrgb.org", "#F472B6") },
            { "320F", new BrandRule("Akko / MonsGeek / Keydous", "MonsGeek Driver", "", "OpenRGB + Mehnex HID", "", "https://www.monsgeek.com/download/", "#C084FC") },
            { "1395", new BrandRule("Sennheiser / EPOS", "EPOS Gaming Suite", "EPOS", "Mehnex 10-Bant EQ", "", "https://www.eposaudio.com", "#38BDF8") },
            { "054C", new BrandRule("Sony / PlayStation", "INZONE Hub", "INZONEHub", "Mehnex 10-Bant EQ", "", "https://www.sony.com", "#60A5FA") },
            { "0ECB", new BrandRule("JBL Quantum", "JBL QuantumENGINE", "QuantumEngine", "Mehnex 10-Bant EQ", "", "https://www.jbl.com", "#F97316") },
            { "0FD9", new BrandRule("Elgato", "Elgato Wave Link / Stream Deck", "WaveLink", "Mehnex 10-Bant EQ", "Elgato.WaveLink", "https://www.elgato.com/downloads", "#38BDF8") },
            { "3142", new BrandRule("Fifine Audio", "Fifine USB Mic / Headset", "", "Mehnex 10-Bant EQ", "", "https://fifinemicrophone.com", "#EC4899") },
            { "145F", new BrandRule("Trust Gaming", "Trust GXT Software", "", "Mehnex HID + EQ", "", "https://www.trust.com/en/support/downloads", "#22C55E") },
            { "262A", new BrandRule("FiiO / Moondrop / USB DAC", "USB Hi-Fi DAC", "", "Mehnex 10-Bant EQ", "", "https://sourceforge.net/projects/equalizerapo/", "#10B981") },
            { "10DE", new BrandRule("NVIDIA GeForce", "NVIDIA App / Afterburner / GALAX Xtreme Tuner", "nvcontainer", "Mehnex GPU + Afterburner", "Guru3D.Afterburner", "https://www.nvidia.com/software/nvidia-app/", "#76B900") },
            { "1002", new BrandRule("AMD Radeon", "AMD Adrenalin Edition", "RadeonSoftware", "Mehnex GPU + X3D", "", "https://www.amd.com/en/products/software/adrenalin.html", "#ED1C24") },
            { "8086", new BrandRule("Intel Arc / Platform", "Intel Graphics Software", "ArcControl", "Mehnex GPU + Sensör", "", "https://www.intel.com", "#0071C5") }
        };

        private static BrandRule MatchByDeviceName(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            string l = name.ToLowerInvariant();
            if (l.Contains("hyperx") || l.Contains("cloud ii") || l.Contains("cloud iii") || l.Contains("cloud alpha") || l.Contains("pulsefire") || l.Contains("alloy")) return VidTable["03F0"];
            if (l.Contains("razer") || l.Contains("deathadder") || l.Contains("viper") || l.Contains("huntsman") || l.Contains("blackshark") || l.Contains("basilisk")) return VidTable["1532"];
            if (l.Contains("logitech") || l.Contains("g pro") || l.Contains("superlight") || l.Contains("g502") || l.Contains("g733")) return VidTable["046D"];
            if (l.Contains("steelseries") || l.Contains("arctis") || l.Contains("aerox") || l.Contains("apex pro") || l.Contains("rival")) return VidTable["1038"];
            if (l.Contains("tirus") || l.Contains("he80")) return new BrandRule("Tirus", "Tirus Web-Driver (RT / SOCD)", "", "Mehnex Native RGB + OpenRGB", "", "https://iotdriver.qmk.top/", "#22D3EE");
            if (l.Contains("aula") || l.Contains("f75") || l.Contains("f99") || l.Contains("win60") || l.Contains("hero 68") || l.Contains("m87") || l.Contains("m75")) return VidTable["3151"];
            if (l.Contains("flow pro") || l.Contains("gamepower")) return new BrandRule("GamePower", "GamePower Control HUB", "", "Mehnex 8K HID + OpenRGB", "", "https://controlhub.top/gamepower/", "#F59E0B");
            if (l.Contains("atk") || l.Contains("vxe") || l.Contains("vgn") || l.Contains("lamzu")) return VidTable["3554"];
            if (l.Contains("attack shark")) return VidTable["1EA7"];
            if (l.Contains("havit") || l.Contains("fuxi")) return VidTable["0C45"];
            if (l.Contains("rampage") || l.Contains("redragon") || l.Contains("glorious")) return VidTable["258A"];
            if (l.Contains("corsair") || l.Contains("virtuoso") || l.Contains("hs80")) return VidTable["1B1C"];
            if (l.Contains("wooting")) return VidTable["31E3"];
            if (l.Contains("keychron")) return VidTable["3434"];
            if (l.Contains("asus") || l.Contains("rog ") || l.Contains("tuf ")) return VidTable["0B05"];
            if (l.Contains("msi ")) return VidTable["1462"];
            if (l.Contains("gigabyte") || l.Contains("aorus")) return VidTable["0414"];
            if (l.Contains("pulsar")) return VidTable["3710"];
            if (l.Contains("zowie")) return VidTable["04A5"];
            if (l.Contains("bloody")) return VidTable["09DA"];
            if (l.Contains("fifine")) return VidTable["3142"];
            if (l.Contains("elgato")) return VidTable["0FD9"];
            if (l.Contains("jbl")) return VidTable["0ECB"];
            if (l.Contains("sony") || l.Contains("inzone")) return VidTable["054C"];
            if (l.Contains("sennheiser") || l.Contains("epos")) return VidTable["1395"];
            return null;
        }

        private static bool IsGenericJunkName(string name)
        {
            if (string.IsNullOrEmpty(name)) return true;
            string l = name.Trim().ToLowerInvariant();
            return l.StartsWith("hid uyumlu") || l.StartsWith("hid klavye") || l.StartsWith("hid-compliant") ||
                   l.StartsWith("usb bileşik") || l.StartsWith("usb giriş") || l.StartsWith("usb input") ||
                   l.StartsWith("usb composite") || l.StartsWith("generic ") || l.StartsWith("standart ");
        }

        public static List<DetectedBrandDevice> ScanAllConnectedBrandDevices()
        {
            List<DetectedBrandDevice> result = new List<DetectedBrandDevice>();
            HashSet<string> seenVidPid = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            HashSet<string> runningProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try { foreach (Process p in Process.GetProcesses()) try { runningProcs.Add(p.ProcessName); } catch { } } catch { }

            // 1. Scan GPUs (NVIDIA / AMD / Intel)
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
                        BrandRule rule = null;
                        if (!string.IsNullOrEmpty(vid)) VidTable.TryGetValue(vid, out rule);
                        if (rule == null)
                        {
                            if (name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0) rule = VidTable["10DE"];
                            else if (name.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0) rule = VidTable["1002"];
                            else if (name.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0) rule = VidTable["8086"];
                            else continue;
                        }
                        if (seenVidPid.Add("GPU|" + name))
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
                                AccentHex = rule.Accent,
                                IsNativeRunning = !string.IsNullOrEmpty(rule.Proc) && IsProcRunning(runningProcs, rule.Proc)
                            });
                        }
                    }
                }
            }
            catch { }

            // 2. PRIMARY USB HID FIRMWARE SCANNER via HidSharp (reads REAL hardware ProductName & Manufacturer from USB chip — ZERO "USB Bileşik Aygıt" junk!)
            try
            {
                foreach (HidDevice hd in DeviceList.Local.GetHidDevices())
                {
                    try
                    {
                        string vid = hd.VendorID.ToString("X4");
                        string pid = hd.ProductID.ToString("X4");
                        string vpKey = vid + ":" + pid;
                        if (seenVidPid.Contains(vpKey)) continue;

                        string prod = "";
                        string mfg = "";
                        string sn = "";
                        try { prod = (hd.GetProductName() ?? "").Trim(); } catch { }
                        try { mfg = (hd.GetManufacturer() ?? "").Trim(); } catch { }
                        try { sn = (hd.GetSerialNumber() ?? "").Trim(); } catch { }
                        if (string.IsNullOrEmpty(prod) && string.IsNullOrEmpty(mfg)) continue;

                        string cleanProd = prod.Replace("_2.4G", " (2.4GHz)").Replace("_", " ").Trim();
                        string cleanMfg = (!string.IsNullOrEmpty(mfg) && !mfg.ToLowerInvariant().Contains("standard")) ? mfg : "";
                        string fullName = !string.IsNullOrEmpty(cleanProd) ? cleanProd : cleanMfg;

                        // Optional official software link lookup ONLY — NEVER overwrite real device name or invent a fake brand!
                        BrandRule rule = MatchByDeviceName(fullName + " " + cleanMfg);
                        string cat = ClassifyHidDevice(fullName, hd.DevicePath, vid);
                        seenVidPid.Add(vpKey);
                        result.Add(new DetectedBrandDevice
                        {
                            Brand = cleanMfg,
                            Manufacturer = cleanMfg,
                            SerialNumber = sn,
                            Category = cat,
                            DeviceName = fullName,
                            VidPid = "VID:" + vid + " PID:" + pid,
                            NativeSuiteName = rule != null ? rule.Suite : "",
                            NativeProcessName = rule != null ? rule.Proc : "",
                            OpenBridgeName = rule != null ? rule.Bridge : "Doğrudan HID",
                            WingetId = rule != null ? rule.Winget : "",
                            OfficialUrl = rule != null ? rule.Url : "",
                            AccentHex = rule != null ? rule.Accent : "#38BDF8",
                            IsNativeRunning = rule != null && !string.IsNullOrEmpty(rule.Proc) && IsProcRunning(runningProcs, rule.Proc)
                        });
                    }
                    catch { }
                }
            }
            catch { }

            // 3. Secondary Audio/Bluetooth PnP scan (ONLY MEDIA & Bluetooth, skipping AudioEndpoint duplicates & generic junk!)
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, PNPClass, DeviceID FROM Win32_PnPEntity WHERE Status='OK' AND (PNPClass='MEDIA' OR PNPClass='Bluetooth')"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        string name = o["Name"] != null ? o["Name"].ToString().Trim() : "";
                        if (IsGenericJunkName(name)) continue;
                        string devId = o["DeviceID"] != null ? o["DeviceID"].ToString().ToUpperInvariant() : "";
                        string pnpClass = o["PNPClass"] != null ? o["PNPClass"].ToString() : "";

                        string vid = devId.Contains("VID_") ? ExtractHexTag(devId, "VID_") : "";
                        string pid = devId.Contains("PID_") ? ExtractHexTag(devId, "PID_") : "";
                        string vpKey = (!string.IsNullOrEmpty(vid) && !string.IsNullOrEmpty(pid)) ? (vid + ":" + pid) : ("AUDIO|" + name);
                        if (seenVidPid.Contains(vpKey)) continue;

                        BrandRule rule = MatchByDeviceName(name);
                        if (rule == null && !string.IsNullOrEmpty(vid)) VidTable.TryGetValue(vid, out rule);
                        if (rule == null) continue;

                        // Skip generic GPU HDMI audio endpoints
                        if (name.IndexOf("High Definition Audio", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("Streaming Audio", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("Virtual Audio", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                        string cat = ClassifyHidDevice(name, pnpClass, vid);
                        seenVidPid.Add(vpKey);
                        result.Add(new DetectedBrandDevice
                        {
                            Brand = rule.Brand,
                            Category = cat,
                            DeviceName = name,
                            VidPid = !string.IsNullOrEmpty(vid) ? ("VID_" + vid + (string.IsNullOrEmpty(pid) ? "" : " / PID_" + pid)) : pnpClass,
                            NativeSuiteName = rule.Suite,
                            NativeProcessName = rule.Proc,
                            OpenBridgeName = rule.Bridge,
                            WingetId = rule.Winget,
                            OfficialUrl = rule.Url,
                            AccentHex = rule.Accent,
                            IsNativeRunning = !string.IsNullOrEmpty(rule.Proc) && IsProcRunning(runningProcs, rule.Proc)
                        });
                    }
                }
            }
            catch { }

            return result;
        }

        public static DetectedBrandDevice FindPrimaryByCategory(List<DetectedBrandDevice> all, string targetCategory)
        {
            if (all == null) return null;
            foreach (DetectedBrandDevice d in all)
                if (string.Equals(d.Category, targetCategory, StringComparison.OrdinalIgnoreCase))
                    return d;
            return null;
        }

        public static List<EcosystemToolEntry> GetEcosystemIntegrations()
        {
            HashSet<string> running = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try { foreach (Process p in Process.GetProcesses()) try { running.Add(p.ProcessName); } catch { } } catch { }

            List<EcosystemToolEntry> tools = new List<EcosystemToolEntry>
            {
                new EcosystemToolEntry { Name = "OpenRGB (Tüm Marka RGB Köprüsü)", Category = "RGB", Description = "Logitech, Razer, Corsair, HyperX, ASUS, MSI, Gigabyte, SteelSeries, AULA, Havit, ATK tek SDK'dan kontrol", ProcessHint = "OpenRGB", WingetId = "CalcProgrammer1.OpenRGB", DownloadUrl = "https://openrgb.org" },
                new EcosystemToolEntry { Name = "MSI Afterburner & RTSS", Category = "GPU OC / Fan", Description = "Tüm NVIDIA & AMD ekran kartları (GALAX, ASUS, MSI, Palit, Gigabyte) için voltaj/OC/fan eğrisi", ProcessHint = "MSIAfterburner", WingetId = "Guru3D.Afterburner", DownloadUrl = "https://www.msi.com/Landing/afterburner" },
                new EcosystemToolEntry { Name = "OCCT (Stres & Stabilite Testi)", Category = "Test & Kararlılık", Description = "CPU, GPU, VRAM, RAM ve PSU kararlılık/hata testi — overclock sonrası %100 doğrulama", ProcessHint = "OCCT", WingetId = "OCBase.OCCT.Personal", DownloadUrl = "https://www.ocbase.com" },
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
                new EcosystemToolEntry { Name = "Corsair iCUE / Havit / Rampage Sürücü Merkezi", Category = "Corsair / Havit", Description = "Corsair iCUE ve Havit/Rampage çevre birimleri resmi sürücü bağlantıları", ProcessHint = "iCUE", WingetId = "Corsair.iCUE.5", DownloadUrl = "https://www.prohavit.com/downloads/" }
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

        private static string ClassifyHidDevice(string name, string hint, string vid)
        {
            string l = (name + " " + hint).ToLowerInvariant();
            if (l.Contains("cloud") || l.Contains("headset") || l.Contains("headphone") || l.Contains("audio") || l.Contains("arctis") || l.Contains("blackshark") || l.Contains("virtuoso") || l.Contains("mic") || l.Contains("hoparlör") || l.Contains("mikrofon") || vid == "03F0" || vid == "0951" || vid == "1395" || vid == "0ECB" || vid == "3142") return "Kulaklık / Ses";
            if (l.Contains("mouse") || l.Contains("fare") || l.Contains("flow pro") || l.Contains("superlight") || l.Contains("viper") || l.Contains("deathadder") || l.Contains("aerox") || l.Contains("pulsar") || l.Contains("lamzu") || l.Contains("zowie") || vid == "3554" || vid == "373B" || vid == "1EA7" || vid == "3710") return "Mouse";
            if (l.Contains("keyboard") || l.Contains("klavye") || l.Contains("key") || l.Contains("aula") || l.Contains("f75") || l.Contains("f99") || l.Contains("he") || l.Contains("wooting") || l.Contains("keychron") || l.Contains("huntsman") || l.Contains("apex") || l.Contains("alloy") || vid == "3151" || vid == "31E3" || vid == "3434" || vid == "1C4F") return "Klavye";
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
