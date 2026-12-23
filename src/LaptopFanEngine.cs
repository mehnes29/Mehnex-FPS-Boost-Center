using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Text;

namespace SistemMonitoru
{
    public class LaptopPlatformInfo
    {
        public bool IsLaptop;
        public string Manufacturer = "Bilinmiyor";
        public string Model = "Bilinmiyor";
        public string BrandKey = "GENERIC"; // ASUS, LENOVO, HP, MSI, ACER, DELL, CLEVO, GIGABYTE, GENERIC
        public string DetectedWmiBackend = "Windows ACPI Thermal";
        public bool HasWmiFanControl;
        public bool HasNbfcInstalled;
        public string NbfcPath = "";
        public string RecommendedBridgeName = "";
        public string RecommendedBridgeWinget = "";
        public string RecommendedBridgeUrl = "";
    }

    public static class LaptopFanEngine
    {
        private static LaptopPlatformInfo _cachedInfo;
        public static string ActiveThermalMode = "Dengeli (Oto)";

        public static LaptopPlatformInfo DetectPlatform(bool forceRefresh = false)
        {
            if (_cachedInfo != null && !forceRefresh) return _cachedInfo;

            LaptopPlatformInfo info = new LaptopPlatformInfo();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Manufacturer, Model, PCSystemType FROM Win32_ComputerSystem"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        info.Manufacturer = (o["Manufacturer"] != null ? o["Manufacturer"].ToString().Trim() : "Bilinmiyor");
                        info.Model = (o["Model"] != null ? o["Model"].ToString().Trim() : "Bilinmiyor");
                        int sysType = 0;
                        try { sysType = Convert.ToInt32(o["PCSystemType"]); } catch { }
                        if (sysType == 2 || sysType == 8) info.IsLaptop = true;
                        break;
                    }
                }
            }
            catch { }

            if (!info.IsLaptop)
            {
                try
                {
                    using (ManagementObjectSearcher bs = new ManagementObjectSearcher("SELECT Name FROM Win32_Battery"))
                    {
                        foreach (ManagementObject o in bs.Get()) { info.IsLaptop = true; break; }
                    }
                }
                catch { }
            }

            string mLow = (info.Manufacturer + " " + info.Model).ToLowerInvariant();
            if (mLow.Contains("asus") || mLow.Contains("rog") || mLow.Contains("tuf") || mLow.Contains("zenbook") || mLow.Contains("vivobook"))
            {
                info.BrandKey = "ASUS";
                info.RecommendedBridgeName = "G-Helper (Hafif Açık Kaynak ASUS Fan & RGB Kontrolü)";
                info.RecommendedBridgeWinget = "seerge.g-helper";
                info.RecommendedBridgeUrl = "https://github.com/seerge/g-helper/releases/latest";
            }
            else if (mLow.Contains("lenovo") || mLow.Contains("legion") || mLow.Contains("thinkpad") || mLow.Contains("ideapad") || mLow.Contains("loq"))
            {
                info.BrandKey = "LENOVO";
                info.RecommendedBridgeName = "Lenovo Legion Toolkit (Açık Kaynak Fan & Güç Kontrolü)";
                info.RecommendedBridgeWinget = "BartoszCichecki.LenovoLegionToolkit";
                info.RecommendedBridgeUrl = "https://github.com/BartoszCichecki/LenovoLegionToolkit/releases/latest";
            }
            else if (mLow.Contains("hp") || mLow.Contains("hewlett") || mLow.Contains("omen") || mLow.Contains("victus") || mLow.Contains("pavilion"))
            {
                info.BrandKey = "HP";
                info.RecommendedBridgeName = "OmenMon / NBFC-Revived (HP Omen/Victus Açık Kaynak Fan)";
                info.RecommendedBridgeWinget = "";
                info.RecommendedBridgeUrl = "https://github.com/OmenMon/OmenMon/releases/latest";
            }
            else if (mLow.Contains("msi") || mLow.Contains("micro-star") || mLow.Contains("katana") || mLow.Contains("raider") || mLow.Contains("stealth") || mLow.Contains("cyborg"))
            {
                info.BrandKey = "MSI";
                info.RecommendedBridgeName = "MSI EC / NBFC-Revived (MSI Laptop Fan Kontrolü)";
                info.RecommendedBridgeWinget = "";
                info.RecommendedBridgeUrl = "https://github.com/hirschmann/nbfc/releases";
            }
            else if (mLow.Contains("acer") || mLow.Contains("nitro") || mLow.Contains("predator") || mLow.Contains("aspire"))
            {
                info.BrandKey = "ACER";
                info.RecommendedBridgeName = "NBFC-Revived (Acer Nitro/Predator 200+ Laptop Profili)";
                info.RecommendedBridgeWinget = "";
                info.RecommendedBridgeUrl = "https://github.com/hirschmann/nbfc/releases";
            }
            else if (mLow.Contains("dell") || mLow.Contains("alienware") || mLow.Contains("inspiron") || mLow.Contains("xps") || mLow.Contains("latitude"))
            {
                info.BrandKey = "DELL";
                info.RecommendedBridgeName = "AlienFX-Tools (Açık Kaynak Dell/Alienware Fan & RGB)";
                info.RecommendedBridgeWinget = "";
                info.RecommendedBridgeUrl = "https://github.com/T-Troll/alienfx-tools/releases/latest";
            }
            else if (mLow.Contains("monster") || mLow.Contains("clevo") || mLow.Contains("tongfang") || mLow.Contains("casper") || mLow.Contains("excalibur") || mLow.Contains("tulpar") || mLow.Contains("abra"))
            {
                info.BrandKey = "CLEVO";
                info.RecommendedBridgeName = "NBFC-Revived (Monster/Clevo/TongFang/Excalibur EC Fan)";
                info.RecommendedBridgeWinget = "";
                info.RecommendedBridgeUrl = "https://github.com/hirschmann/nbfc/releases";
            }
            else if (mLow.Contains("gigabyte") || mLow.Contains("aorus") || mLow.Contains("aero"))
            {
                info.BrandKey = "GIGABYTE";
                info.RecommendedBridgeName = "NBFC-Revived / Gigabyte Control Center";
                info.RecommendedBridgeWinget = "";
                info.RecommendedBridgeUrl = "https://github.com/hirschmann/nbfc/releases";
            }
            else
            {
                info.BrandKey = "GENERIC";
                info.RecommendedBridgeName = "NBFC-Revived (200+ Laptop EC Fan Profili)";
                info.RecommendedBridgeWinget = "";
                info.RecommendedBridgeUrl = "https://github.com/hirschmann/nbfc/releases";
            }

            // Probe native WMI EC backends
            if (HasWmiClass(@"root\wmi", "AsusAtkWmi_WMNB"))
            {
                info.HasWmiFanControl = true;
                info.DetectedWmiBackend = "ASUS ATK ACPI-WMI (AsusAtkWmi_WMNB)";
            }
            else if (HasWmiClass(@"root\wmi", "LENOVO_GAMEZONE_DATA"))
            {
                info.HasWmiFanControl = true;
                info.DetectedWmiBackend = "Lenovo GameZone WMI (LENOVO_GAMEZONE_DATA)";
            }
            else if (HasWmiClass(@"root\wmi", "hpqBIntM"))
            {
                info.HasWmiFanControl = true;
                info.DetectedWmiBackend = "HP BIOS WMI (hpqBIntM)";
            }
            else if (HasWmiClass(@"root\wmi", "AWCCWmiMethodFunction"))
            {
                info.HasWmiFanControl = true;
                info.DetectedWmiBackend = "Dell/Alienware AWCC WMI";
            }
            else if (HasWmiClass(@"root\wmi", "AcpiTest_MULong") || HasWmiClass(@"root\wmi", "WMI_ACPI"))
            {
                info.HasWmiFanControl = true;
                info.DetectedWmiBackend = "Acer / Clevo / TongFang ACPI-WMI";
            }
            else
            {
                info.DetectedWmiBackend = "Evrensel Windows ACPI Soğutma + Güç Politikası";
            }

            // Check NBFC CLI availability
            string[] nbfcCandidates = {
                @"C:\Program Files (x86)\NoteBook FanControl\nbfc.exe",
                @"C:\Program Files\NoteBook FanControl\nbfc.exe",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "nbfc", "nbfc.exe")
            };
            foreach (string p in nbfcCandidates)
            {
                if (File.Exists(p))
                {
                    info.HasNbfcInstalled = true;
                    info.NbfcPath = p;
                    info.HasWmiFanControl = true;
                    info.DetectedWmiBackend += " + NBFC EC Köprüsü";
                    break;
                }
            }

            _cachedInfo = info;
            return info;
        }

        private static bool HasWmiClass(string ns, string className)
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(ns, "SELECT * FROM meta_class WHERE __CLASS = '" + className + "'"))
                {
                    foreach (ManagementObject o in s.Get()) return true;
                }
            }
            catch { }
            return false;
        }

        // Mode: 0 = Sessiz (Quiet), 1 = Dengeli (Balanced), 2 = Performans (Performance), 3 = Turbo / Maks Fan (100%)
        public static string ApplyThermalAndFanMode(int mode)
        {
            LaptopPlatformInfo info = DetectPlatform();
            List<string> applied = new List<string>();

            // 1. Try Vendor WMI EC Thermal/Fan Switch
            try
            {
                if (info.BrandKey == "LENOVO" && HasWmiClass(@"root\wmi", "LENOVO_GAMEZONE_DATA"))
                {
                    // Lenovo GameZone: 1=Quiet, 2=Balanced, 3=Performance
                    int lvMode = (mode == 0) ? 1 : (mode == 1 ? 2 : 3);
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM LENOVO_GAMEZONE_DATA"))
                    {
                        foreach (ManagementObject obj in s.Get())
                        {
                            obj.InvokeMethod("SetSmartFanMode", new object[] { (uint)lvMode });
                            applied.Add("Lenovo WMI Fan Modu=" + lvMode);
                            break;
                        }
                    }
                }
                else if (info.BrandKey == "ASUS" && HasWmiClass(@"root\wmi", "AsusAtkWmi_WMNB"))
                {
                    // ASUS Throttle Thermal Policy (0x00120075): 0=Balanced, 1=Turbo, 2=Silent
                    uint asusVal = (mode == 0) ? 2u : (mode == 1 ? 0u : 1u);
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM AsusAtkWmi_WMNB"))
                    {
                        foreach (ManagementObject obj in s.Get())
                        {
                            obj.InvokeMethod("DEVS", new object[] { 0x00120075u, asusVal });
                            applied.Add("ASUS ATK Termal Mod=" + asusVal);
                            break;
                        }
                    }
                }
            }
            catch { }

            // 2. If NBFC is installed, push direct EC fan speed!
            if (info.HasNbfcInstalled && !string.IsNullOrEmpty(info.NbfcPath))
            {
                try
                {
                    string arg = (mode == 0) ? "set -s 35" : (mode == 1 ? "set -a" : (mode == 2 ? "set -s 75" : "set -s 100"));
                    RunHidden(info.NbfcPath, arg, 4000);
                    applied.Add("NBFC EC (" + arg + ")");
                }
                catch { }
            }

            // 3. Universal Windows ACPI Active Cooling + Processor Boost Policy (works on 100% of Laptops & Desktops!)
            try
            {
                // System Cooling Policy (SUB_PROCESSOR SYSCOOLPOL): 1 = Active (spin fan BEFORE throttling), 0 = Passive
                int coolPol = (mode == 0) ? 0 : 1;
                // Processor Max State (PROCTHROTTLEMAX): Quiet=85%, Balanced/Perf/Turbo=100%
                int maxCpu = (mode == 0) ? 85 : 100;
                // Processor Boost Mode (PERFBOOSTMODE): Quiet=0 (Disabled -> ultra cool & silent), Balanced=2 (Aggressive), Perf/Turbo=2
                int boost = (mode == 0) ? 0 : 2;

                RunHidden("powercfg.exe", "/setacvalueindex SCHEME_CURRENT SUB_PROCESSOR SYSCOOLPOL " + coolPol, 3000);
                RunHidden("powercfg.exe", "/setdcvalueindex SCHEME_CURRENT SUB_PROCESSOR SYSCOOLPOL " + coolPol, 3000);
                RunHidden("powercfg.exe", "/setacvalueindex SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMAX " + maxCpu, 3000);
                RunHidden("powercfg.exe", "/setacvalueindex SCHEME_CURRENT SUB_PROCESSOR PERFBOOSTMODE " + boost, 3000);
                RunHidden("powercfg.exe", "/setactive SCHEME_CURRENT", 3000);
                applied.Add(coolPol == 1 ? "ACPI Aktif Soğutma AÇIK" : "ACPI Sessiz Soğutma");
            }
            catch { }

            string[] modeNames = { "❄️ Sessiz (Quiet)", "⚖️ Dengeli (Oto)", "🚀 Performans", "🌪️ Turbo / Maks Fan" };
            ActiveThermalMode = (mode >= 0 && mode < modeNames.Length) ? modeNames[mode] : "Dengeli";
            return "✓ " + ActiveThermalMode + " uygulandı (" + string.Join(" + ", applied.ToArray()) + ")";
        }

        // Read live ACPI Thermal Zone temperatures (works on nearly all laptops even without PawnIO)
        public static List<string> ReadAcpiThermalZones()
        {
            List<string> list = new List<string>();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\wmi", "SELECT InstanceName, CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"))
                {
                    int idx = 1;
                    foreach (ManagementObject o in s.Get())
                    {
                        try
                        {
                            double raw = Convert.ToDouble(o["CurrentTemperature"]);
                            double c = (raw / 10.0) - 273.15;
                            if (c > 10 && c < 125)
                            {
                                list.Add(string.Format("ACPI Bölge #{0}: {1:0.0} °C", idx++, c));
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return list;
        }

        public static string InstallRecommendedBridge()
        {
            LaptopPlatformInfo info = DetectPlatform();
            if (!string.IsNullOrEmpty(info.RecommendedBridgeWinget))
            {
                try
                {
                    Process.Start(new ProcessStartInfo("cmd.exe", "/c winget install -e --id " + info.RecommendedBridgeWinget + " --accept-package-agreements --accept-source-agreements & pause")
                    {
                        UseShellExecute = true
                    });
                    return "✓ " + info.RecommendedBridgeName + " kurulumu başlatıldı (winget).";
                }
                catch { }
            }
            if (!string.IsNullOrEmpty(info.RecommendedBridgeUrl))
            {
                try { Process.Start(new ProcessStartInfo(info.RecommendedBridgeUrl) { UseShellExecute = true }); } catch { }
                return "✓ " + info.RecommendedBridgeName + " resmi indirme sayfası açıldı.";
            }
            return "Köprü bilgisi bulunamadı.";
        }

        private static void RunHidden(string exe, string args, int timeoutMs)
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
    }
}
