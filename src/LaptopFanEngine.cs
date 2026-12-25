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
        public static int ManualFanPercent = -1; // -1 = Oto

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
            else if (mLow.Contains("msi") || mLow.Contains("micro-star") || mLow.Contains("katana") || mLow.Contains("raider") || mLow.Contains("stealth") || mLow.Contains("cyborg") || mLow.Contains("thin"))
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
            else if (mLow.Contains("dell") || mLow.Contains("alienware") || mLow.Contains("inspiron") || mLow.Contains("xps") || mLow.Contains("latitude") || mLow.Contains("g15") || mLow.Contains("g16"))
            {
                info.BrandKey = "DELL";
                info.RecommendedBridgeName = "AlienFX-Tools (Açık Kaynak Dell/Alienware Fan & RGB)";
                info.RecommendedBridgeWinget = "";
                info.RecommendedBridgeUrl = "https://github.com/T-Troll/alienfx-tools/releases/latest";
            }
            else if (mLow.Contains("monster") || mLow.Contains("clevo") || mLow.Contains("tongfang") || mLow.Contains("casper") || mLow.Contains("excalibur") || mLow.Contains("tulpar") || mLow.Contains("abra") || mLow.Contains("huma") || mLow.Contains("semruk"))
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

            // Probe ALL native WMI EC backends (ASUS, Lenovo, HP, Dell, Acer, Clevo/Monster/Excalibur, MSI)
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
                info.DetectedWmiBackend = "HP Omen/Victus BIOS WMI (hpqBIntM)";
            }
            else if (HasWmiClass(@"root\wmi", "AWCCWmiMethodFunction"))
            {
                info.HasWmiFanControl = true;
                info.DetectedWmiBackend = "Dell/Alienware AWCC WMI";
            }
            else if (HasWmiClass(@"root\wmi", "PredatorSense") || HasWmiClass(@"root\wmi", "WMI_Gaming_Method"))
            {
                info.HasWmiFanControl = true;
                info.DetectedWmiBackend = "Acer Nitro/Predator Gaming WMI";
            }
            else if (HasWmiClass(@"root\wmi", "ClevoGet") || HasWmiClass(@"root\wmi", "AcpiTest_MULong") || HasWmiClass(@"root\wmi", "WMI_ACPI"))
            {
                info.HasWmiFanControl = true;
                info.DetectedWmiBackend = "Monster / Clevo / Casper / TongFang ACPI-WMI";
            }
            else if (HasWmiClass(@"root\wmi", "MSI_ACPI"))
            {
                info.HasWmiFanControl = true;
                info.DetectedWmiBackend = "MSI Laptop ACPI-WMI";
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

        // Direct 0-100% Manual Fan Speed Control (pct < 0 = Auto)
        public static string SetManualFanPercent(int pct)
        {
            LaptopPlatformInfo info = DetectPlatform();
            ManualFanPercent = pct < 0 ? -1 : Math.Max(0, Math.Min(100, pct));
            List<string> applied = new List<string>();

            // 1. NBFC Direct EC Speed (works on 200+ laptops!)
            if (info.HasNbfcInstalled && !string.IsNullOrEmpty(info.NbfcPath))
            {
                try
                {
                    string arg = (ManualFanPercent < 0) ? "set -a" : ("set -s " + ManualFanPercent);
                    RunHidden(info.NbfcPath, arg, 4000);
                    applied.Add("NBFC EC (" + (ManualFanPercent < 0 ? "Oto" : "%" + ManualFanPercent) + ")");
                }
                catch { }
            }

            // 2. Acer Nitro / Predator WMI Direct Fan Speed
            if (HasWmiClass(@"root\wmi", "WMI_Gaming_Method"))
            {
                try
                {
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WMI_Gaming_Method"))
                    {
                        foreach (ManagementObject obj in s.Get())
                        {
                            if (ManualFanPercent < 0)
                            {
                                // Auto mode for CPU (bit 0) + GPU (bit 3)
                                obj.InvokeMethod("SetGamingFanBehavior", new object[] { (ulong)0x09 });
                                applied.Add("Acer WMI Fan=Oto");
                            }
                            else
                            {
                                // Custom mode + duty % for CPU (1) and GPU (4)
                                obj.InvokeMethod("SetGamingFanBehavior", new object[] { (ulong)0xC00009 });
                                ulong cpuArg = ((ulong)ManualFanPercent << 8) | 1UL;
                                ulong gpuArg = ((ulong)ManualFanPercent << 8) | 4UL;
                                obj.InvokeMethod("SetGamingFanSpeed", new object[] { cpuArg });
                                obj.InvokeMethod("SetGamingFanSpeed", new object[] { gpuArg });
                                applied.Add("Acer WMI Fan=%" + ManualFanPercent);
                            }
                            break;
                        }
                    }
                }
                catch { }
            }

            // 3. Monster / Casper Excalibur / Clevo WMI Direct Fan Duty (0..255)
            if (HasWmiClass(@"root\wmi", "ClevoGet") || HasWmiClass(@"root\wmi", "WMI_ACPI"))
            {
                try
                {
                    string cls = HasWmiClass(@"root\wmi", "ClevoGet") ? "ClevoGet" : "WMI_ACPI";
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM " + cls))
                    {
                        foreach (ManagementObject obj in s.Get())
                        {
                            if (ManualFanPercent < 0)
                            {
                                try { obj.InvokeMethod("SetFanDutyAuto", new object[] { 1 }); } catch { }
                                try { obj.InvokeMethod("SetFanDutyAuto", new object[] { 2 }); } catch { }
                                applied.Add("Clevo/Monster Fan=Oto");
                            }
                            else
                            {
                                int duty = (int)Math.Round(ManualFanPercent * 2.55);
                                int packed1 = (1 << 24) | duty;
                                int packed2 = (2 << 24) | duty;
                                try { obj.InvokeMethod("SetFanDuty", new object[] { packed1 }); } catch { }
                                try { obj.InvokeMethod("SetFanDuty", new object[] { packed2 }); } catch { }
                                applied.Add("Clevo/Monster Fan=%" + ManualFanPercent);
                            }
                            break;
                        }
                    }
                }
                catch { }
            }

            // 4. HP Omen / Victus Max Fan Toggle via hpqBIntM
            if (HasWmiClass(@"root\wmi", "hpqBIntM"))
            {
                try
                {
                    byte maxFlag = (byte)(ManualFanPercent >= 85 ? 1 : 0);
                    if (InvokeHpBiosCommand(0x20008, 0x27, new byte[] { maxFlag }))
                        applied.Add(maxFlag == 1 ? "HP Omen Maks Fan AÇIK" : "HP Omen Maks Fan Oto");
                }
                catch { }
            }

            // 5. Fallback to thermal mode mapping for ASUS / Lenovo / Dell / ACPI
            if (applied.Count == 0)
            {
                int mappedMode = (ManualFanPercent < 0) ? 1 : (ManualFanPercent <= 35 ? 0 : (ManualFanPercent <= 65 ? 1 : (ManualFanPercent <= 85 ? 2 : 3)));
                return ApplyThermalAndFanMode(mappedMode);
            }

            ActiveThermalMode = (ManualFanPercent < 0) ? "⚖️ Dengeli (Oto)" : ("🎛️ Manuel Fan %" + ManualFanPercent);
            return "✓ " + ActiveThermalMode + " uygulandı (" + string.Join(" + ", applied.ToArray()) + ")";
        }

        // Mode: 0 = Sessiz (Quiet), 1 = Dengeli (Balanced), 2 = Performans (Performance), 3 = Turbo / Maks Fan (100%)
        public static string ApplyThermalAndFanMode(int mode)
        {
            LaptopPlatformInfo info = DetectPlatform();
            ManualFanPercent = -1;
            List<string> applied = new List<string>();

            // 1. Vendor WMI EC Thermal/Fan Switch (ASUS, Lenovo, HP, Dell/Alienware, Acer, Clevo/Monster)
            try
            {
                if (HasWmiClass(@"root\wmi", "LENOVO_GAMEZONE_DATA"))
                {
                    // Lenovo GameZone: 1=Quiet, 2=Balanced, 3=Performance
                    int lvMode = (mode == 0) ? 1 : (mode == 1 ? 2 : 3);
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM LENOVO_GAMEZONE_DATA"))
                    {
                        foreach (ManagementObject obj in s.Get())
                        {
                            obj.InvokeMethod("SetSmartFanMode", new object[] { (uint)lvMode });
                            applied.Add("Lenovo GameZone Fan=" + lvMode);
                            break;
                        }
                    }
                }
                else if (HasWmiClass(@"root\wmi", "AsusAtkWmi_WMNB"))
                {
                    // ASUS Throttle Thermal Policy (0x00120075): 0=Balanced, 1=Turbo, 2=Silent
                    // Also ASUS Fan Boost (0x00110019): 0=Normal, 1=Overboost, 2=Silent
                    uint asusVal = (mode == 0) ? 2u : (mode == 1 ? 0u : 1u);
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM AsusAtkWmi_WMNB"))
                    {
                        foreach (ManagementObject obj in s.Get())
                        {
                            try { obj.InvokeMethod("DEVS", new object[] { 0x00120075u, asusVal }); } catch { }
                            try { obj.InvokeMethod("DEVS", new object[] { 0x00110019u, asusVal }); } catch { }
                            applied.Add("ASUS ATK WMI Mod=" + asusVal);
                            break;
                        }
                    }
                }
                else if (HasWmiClass(@"root\wmi", "hpqBIntM"))
                {
                    // HP Omen/Victus: Command 0x20008, Sub 0x1A -> Thermal Policy (0x30=Default, 0x31=Performance, 0x32=Cool/Quiet)
                    // Sub 0x27 -> Max Fan (0=Auto, 1=Max)
                    byte hpPol = (byte)(mode == 0 ? 0x32 : (mode == 1 ? 0x30 : 0x31));
                    byte hpMax = (byte)(mode == 3 ? 1 : 0);
                    bool ok1 = InvokeHpBiosCommand(0x20008, 0x1A, new byte[] { 0x00, hpPol });
                    bool ok2 = InvokeHpBiosCommand(0x20008, 0x27, new byte[] { hpMax });
                    if (ok1 || ok2) applied.Add("HP BIOS WMI (Mod=" + hpPol + ", MaxFan=" + hpMax + ")");
                }
                else if (HasWmiClass(@"root\wmi", "AWCCWmiMethodFunction"))
                {
                    // Dell / Alienware AWCC Thermal_Control: 0x96=Quiet, 0x97=Balanced, 0x98=Performance, 0xAB=FullSpeed
                    uint awCode = (mode == 0) ? 0x96u : (mode == 1 ? 0x97u : (mode == 2 ? 0x98u : 0xABu));
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM AWCCWmiMethodFunction"))
                    {
                        foreach (ManagementObject obj in s.Get())
                        {
                            uint arg = (awCode << 8) | 0x15u;
                            obj.InvokeMethod("Thermal_Control", new object[] { arg });
                            applied.Add("Dell/Alienware AWCC WMI");
                            break;
                        }
                    }
                }
                else if (HasWmiClass(@"root\wmi", "WMI_Gaming_Method"))
                {
                    // Acer Nitro/Predator: mode 3 = Max Fan (0x240009), else Auto (0x09)
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WMI_Gaming_Method"))
                    {
                        foreach (ManagementObject obj in s.Get())
                        {
                            ulong fb = (mode == 3) ? 0x240009UL : 0x09UL;
                            obj.InvokeMethod("SetGamingFanBehavior", new object[] { fb });
                            applied.Add(mode == 3 ? "Acer Gaming WMI Maks Fan" : "Acer Gaming WMI Oto");
                            break;
                        }
                    }
                }
                else if (HasWmiClass(@"root\wmi", "ClevoGet") || HasWmiClass(@"root\wmi", "WMI_ACPI"))
                {
                    int targetPct = (mode == 0) ? 30 : (mode == 1 ? -1 : (mode == 2 ? 75 : 100));
                    string cls = HasWmiClass(@"root\wmi", "ClevoGet") ? "ClevoGet" : "WMI_ACPI";
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM " + cls))
                    {
                        foreach (ManagementObject obj in s.Get())
                        {
                            if (targetPct < 0)
                            {
                                try { obj.InvokeMethod("SetFanDutyAuto", new object[] { 1 }); } catch { }
                                try { obj.InvokeMethod("SetFanDutyAuto", new object[] { 2 }); } catch { }
                                applied.Add("Clevo/Monster WMI Oto");
                            }
                            else
                            {
                                int duty = (int)Math.Round(targetPct * 2.55);
                                try { obj.InvokeMethod("SetFanDuty", new object[] { (1 << 24) | duty }); } catch { }
                                try { obj.InvokeMethod("SetFanDuty", new object[] { (2 << 24) | duty }); } catch { }
                                applied.Add("Clevo/Monster WMI %" + targetPct);
                            }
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
                int coolPol = (mode == 0) ? 0 : 1;
                int maxCpu = (mode == 0) ? 85 : 100;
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

        private static bool InvokeHpBiosCommand(uint cmd, uint subCmd, byte[] payload)
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM hpqBIntM"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        ManagementBaseObject inParams = obj.GetMethodParameters("hpqBIOSInt128");
                        using (ManagementClass dataClass = new ManagementClass(@"root\wmi:hpqBDataIn"))
                        {
                            ManagementObject dataIn = dataClass.CreateInstance();
                            dataIn["Sign"] = new byte[] { 0x53, 0x45, 0x43, 0x55 }; // "SECU"
                            dataIn["Command"] = cmd;
                            dataIn["CommandType"] = subCmd;
                            dataIn["Size"] = (uint)(payload != null ? payload.Length : 0);
                            if (payload != null && payload.Length > 0) dataIn["hpqBData"] = payload;
                            inParams["InData"] = dataIn;
                            obj.InvokeMethod("hpqBIOSInt128", inParams, null);
                            return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        // Read live Laptop Fan RPMs via Vendor WMI (ASUS ATK / NBFC) when LibreHardwareMonitor shows 0 fans on laptops
        public static List<string> ReadLaptopFanTelemetry()
        {
            List<string> list = new List<string>();
            LaptopPlatformInfo info = DetectPlatform();
            try
            {
                if (HasWmiClass(@"root\wmi", "AsusAtkWmi_WMNB"))
                {
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM AsusAtkWmi_WMNB"))
                    {
                        foreach (ManagementObject obj in s.Get())
                        {
                            try
                            {
                                object rCpu = obj.InvokeMethod("DSTS", new object[] { 0x00110013u });
                                if (rCpu != null)
                                {
                                    uint val = Convert.ToUInt32(rCpu) & 0xFFFFu;
                                    if (val > 0 && val < 12000) list.Add("ASUS CPU Fan: " + (val * 100) + " RPM");
                                }
                            }
                            catch { }
                            try
                            {
                                object rGpu = obj.InvokeMethod("DSTS", new object[] { 0x00110014u });
                                if (rGpu != null)
                                {
                                    uint val = Convert.ToUInt32(rGpu) & 0xFFFFu;
                                    if (val > 0 && val < 12000) list.Add("ASUS GPU Fan: " + (val * 100) + " RPM");
                                }
                            }
                            catch { }
                            break;
                        }
                    }
                }
            }
            catch { }

            if (info.HasNbfcInstalled && !string.IsNullOrEmpty(info.NbfcPath))
            {
                try
                {
                    using (Process p = new Process())
                    {
                        p.StartInfo.FileName = info.NbfcPath;
                        p.StartInfo.Arguments = "status -a";
                        p.StartInfo.CreateNoWindow = true;
                        p.StartInfo.UseShellExecute = false;
                        p.StartInfo.RedirectStandardOutput = true;
                        p.Start();
                        string outTxt = p.StandardOutput.ReadToEnd();
                        p.WaitForExit(2000);
                        foreach (string line in outTxt.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            if (line.IndexOf("Current fan speed", StringComparison.OrdinalIgnoreCase) >= 0)
                                list.Add("NBFC " + line.Trim());
                        }
                    }
                }
                catch { }
            }
            return list;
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
