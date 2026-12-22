using System;
using System.Collections.Generic;
using System.Management;
using Microsoft.Win32;

namespace SistemMonitoru
{
    internal class SpecPair { public string Key, Val; public SpecPair(string k, string v) { Key = k; Val = v; } }

    internal class FullHardwareSpecs
    {
        public List<SpecPair> CpuSpecs = new List<SpecPair>();
        public List<SpecPair> MoboSpecs = new List<SpecPair>();
        public List<SpecPair> RamSpecs = new List<SpecPair>();
        public List<SpecPair> GpuSpecs = new List<SpecPair>();
        public List<SpecPair> DiskSpecs = new List<SpecPair>();
    }

    internal static class HardwareSpecsScanner
    {
        public static FullHardwareSpecs ScanAll()
        {
            FullHardwareSpecs sp = new FullHardwareSpecs();

            // 1) CPU-Z Style CPU Specs
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, Manufacturer, SocketDesignation, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, CurrentClockSpeed, L2CacheSize, L3CacheSize, Architecture FROM Win32_Processor"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        sp.CpuSpecs.Add(new SpecPair("İşlemci Modeli", Str(o["Name"])));
                        sp.CpuSpecs.Add(new SpecPair("Üretici / Soket", Str(o["Manufacturer"]) + "  •  " + Str(o["SocketDesignation"])));
                        sp.CpuSpecs.Add(new SpecPair("Çekirdek / İş Parçacığı", Str(o["NumberOfCores"]) + " Çekirdek / " + Str(o["NumberOfLogicalProcessors"]) + " Thread"));
                        sp.CpuSpecs.Add(new SpecPair("Saat Hızı (Anlık / Temel)", Str(o["CurrentClockSpeed"]) + " MHz  /  " + Str(o["MaxClockSpeed"]) + " MHz"));
                        int l2 = Int(o["L2CacheSize"]), l3 = Int(o["L3CacheSize"]);
                        sp.CpuSpecs.Add(new SpecPair("Önbellek (L2 / L3)", (l2 / 1024.0).ToString("0.#") + " MB L2  •  " + (l3 / 1024.0).ToString("0.#") + " MB L3"));
                        break;
                    }
                }
            }
            catch { }

            // 2) Motherboard & BIOS Specs
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Manufacturer, Product, Version FROM Win32_BaseBoard"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        sp.MoboSpecs.Add(new SpecPair("Anakart", (Str(o["Manufacturer"]) + " " + Str(o["Product"])).Trim()));
                        if (!string.IsNullOrEmpty(Str(o["Version"]))) sp.MoboSpecs.Add(new SpecPair("Revizyon", Str(o["Version"])));
                        break;
                    }
                }
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        string dt = Str(o["ReleaseDate"]);
                        if (dt.Length >= 8) dt = dt.Substring(6, 2) + "." + dt.Substring(4, 2) + "." + dt.Substring(0, 4);
                        sp.MoboSpecs.Add(new SpecPair("BIOS Sürümü & Tarih", Str(o["SMBIOSBIOSVersion"]) + "  (" + dt + ")"));
                        break;
                    }
                }
                sp.MoboSpecs.Add(new SpecPair("Secure Boot / TPM 2.0", ReadSecureBootStatus() + "  •  " + ReadTpmStatus()));
            }
            catch { }

            // 3) RAM Modules (WMI + Real Hardware SPD EEPROM: SK Hynix / Samsung / Micron + A-Die / M-Die / B-Die!)
            List<RamSpdModuleInfo> spdList = RamSpdScanner.ScanModules(false);
            try
            {
                int slotIdx = 1;
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT DeviceLocator, Manufacturer, Capacity, ConfiguredClockSpeed, Speed, ConfiguredVoltage, PartNumber, SMBIOSMemoryType FROM Win32_PhysicalMemory"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        double gb = o["Capacity"] != null ? Math.Round(Convert.ToUInt64(o["Capacity"]) / 1073741824.0) : 0;
                        int mhz = Int(o["ConfiguredClockSpeed"]); if (mhz <= 0) mhz = Int(o["Speed"]);
                        int mv = Int(o["ConfiguredVoltage"]);
                        int mt = Int(o["SMBIOSMemoryType"]);
                        string ddr = mt == 34 ? "DDR5" : (mt == 26 ? "DDR4" : (mt == 24 ? "DDR3" : "RAM"));
                        string loc = Str(o["DeviceLocator"]);
                        string mfg = Str(o["Manufacturer"]);
                        string pn  = Str(o["PartNumber"]);

                        RamSpdModuleInfo spd = (slotIdx - 1 < spdList.Count) ? spdList[slotIdx - 1] : null;
                        if (spd != null && (string.IsNullOrEmpty(mfg) || mfg.Equals("Unknown", StringComparison.OrdinalIgnoreCase)) && !string.IsNullOrEmpty(spd.ModuleBrand))
                            mfg = spd.ModuleBrand;
                        if (string.IsNullOrEmpty(mfg) || mfg.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
                            mfg = GuessBrandFromPartNumber(pn);

                        string voltStr = mv > 500 ? string.Format(" • {0:0.00}V", mv / 1000.0) : "";
                        sp.RamSpecs.Add(new SpecPair("Slot " + slotIdx + " (" + loc + ")", string.Format("{0} GB {1} @ {2} MHz{3}  •  {4} {5}", gb, ddr, mhz, voltStr, mfg, pn).Trim()));
                        if (spd != null)
                        {
                            string dtStr = !string.IsNullOrEmpty(spd.MfgDate) ? ("  •  Üretim: " + spd.MfgDate) : "";
                            sp.RamSpecs.Add(new SpecPair("  ↳ Slot " + slotIdx + " Çip & Die (SPD)", string.Format("{0}  |  Stepping: {1}{2}", spd.SummaryLine, spd.SteppingHex, dtStr)));
                        }
                        slotIdx++;
                    }
                }
            }
            catch { }

            // 4) GPU-Z Style GPU Specs (uses 64-bit Registry qwMemorySize so 8GB/12GB/16GB/24GB GPUs show EXACT VRAM!)
            Dictionary<string, long> regVram = ReadGpuVramFromRegistry();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, DriverVersion, DriverDate, AdapterRAM, VideoProcessor, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate FROM Win32_VideoController"))
                {
                    int gi = 1;
                    foreach (ManagementObject o in s.Get())
                    {
                        string name = Str(o["Name"]);
                        if (string.IsNullOrEmpty(name)) continue;
                        string ver = Str(o["DriverVersion"]);
                        string dt = Str(o["DriverDate"]);
                        if (dt.Length >= 8) dt = dt.Substring(6, 2) + "." + dt.Substring(4, 2) + "." + dt.Substring(0, 4);

                        long vramBytes = 0;
                        foreach (var kv in regVram)
                            if (name.IndexOf(kv.Key, StringComparison.OrdinalIgnoreCase) >= 0 || kv.Key.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0)
                            { vramBytes = kv.Value; break; }
                        if (vramBytes <= 0 && o["AdapterRAM"] != null) vramBytes = Convert.ToInt64(o["AdapterRAM"]);
                        string vramStr = vramBytes > 0 ? (Math.Round(vramBytes / 1073741824.0, 1) + " GB VRAM") : "Paylaşımlı";

                        sp.GpuSpecs.Add(new SpecPair("GPU #" + gi + " Model", name + "  (" + vramStr + ")"));
                        sp.GpuSpecs.Add(new SpecPair("GPU #" + gi + " Sürücü", "v" + ver + "  (" + dt + ")"));
                        gi++;
                    }
                }
            }
            catch { }

            // 5) Storage Drives
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Model, Size, InterfaceType, MediaType FROM Win32_DiskDrive"))
                {
                    int di = 1;
                    foreach (ManagementObject o in s.Get())
                    {
                        double gb = o["Size"] != null ? Math.Round(Convert.ToUInt64(o["Size"]) / 1000000000.0) : 0;
                        string cap = gb >= 1000 ? ((gb / 1000.0).ToString("0.##") + " TB") : (gb + " GB");
                        sp.DiskSpecs.Add(new SpecPair("Disk #" + di, Str(o["Model"]) + "  •  " + cap + " (" + Str(o["InterfaceType"]) + ")"));
                        di++;
                    }
                }
            }
            catch { }

            return sp;
        }

        private static Dictionary<string, long> ReadGpuVramFromRegistry()
        {
            Dictionary<string, long> map = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (RegistryKey cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}", false))
                {
                    if (cls == null) return map;
                    foreach (string sub in cls.GetSubKeyNames())
                    {
                        if (sub.Length != 4) continue;
                        try
                        {
                            using (RegistryKey rk = cls.OpenSubKey(sub, false))
                            {
                                if (rk == null) continue;
                                string desc = rk.GetValue("DriverDesc") as string;
                                object qw = rk.GetValue("HardwareInformation.qwMemorySize");
                                if (!string.IsNullOrEmpty(desc) && qw != null)
                                {
                                    long bytes = Convert.ToInt64(qw);
                                    if (bytes > 0) map[desc] = bytes;
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return map;
        }

        public static string ReadSecureBootStatus()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", false))
                {
                    if (k != null && k.GetValue("UEFISecureBootEnabled") != null)
                        return Convert.ToInt32(k.GetValue("UEFISecureBootEnabled")) == 1 ? "Secure Boot: AÇIK ✓" : "Secure Boot: KAPALI";
                }
            }
            catch { }
            return "Secure Boot: Bilinmiyor";
        }

        public static string ReadTpmStatus()
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\CIMV2\Security\MicrosoftTpm", "SELECT SpecVersion, IsActivated_InitialValue, IsEnabled_InitialValue FROM Win32_Tpm"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        string ver = Str(o["SpecVersion"]);
                        if (ver.Contains(",")) ver = ver.Split(',')[0].Trim();
                        bool act = o["IsActivated_InitialValue"] != null && Convert.ToBoolean(o["IsActivated_InitialValue"]);
                        bool en  = o["IsEnabled_InitialValue"] != null && Convert.ToBoolean(o["IsEnabled_InitialValue"]);
                        return "TPM " + (string.IsNullOrEmpty(ver) ? "2.0" : ver) + ((act && en) ? ": AKTİF ✓" : ": Pasif");
                    }
                }
            }
            catch { }
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\TPM", false))
                    if (k != null) return "TPM 2.0: Kurulu ✓";
            }
            catch { }
            return "TPM: Bulunamadı";
        }

        public static string ReadBiosSecuritySummary()
        {
            string biosVer = "Bilinmiyor", ramSpeed = "";
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        string dt = Str(o["ReleaseDate"]);
                        if (dt.Length >= 8) dt = dt.Substring(6, 2) + "." + dt.Substring(4, 2) + "." + dt.Substring(0, 4);
                        biosVer = Str(o["SMBIOSBIOSVersion"]) + " (" + dt + ")";
                        break;
                    }
                }
            }
            catch { }
            try
            {
                int maxMhz = 0, sticks = 0;
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT ConfiguredClockSpeed, Speed FROM Win32_PhysicalMemory"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        int m = Int(o["ConfiguredClockSpeed"]); if (m <= 0) m = Int(o["Speed"]);
                        if (m > maxMhz) maxMhz = m;
                        sticks++;
                    }
                }
                if (maxMhz > 0) ramSpeed = "RAM XMP/EXPO: " + maxMhz + " MHz (" + sticks + " Slot)";
            }
            catch { }
            string sb = ReadSecureBootStatus();
            string tpm = ReadTpmStatus();
            return "BIOS: " + biosVer + "  •  " + sb + "  •  " + tpm + (string.IsNullOrEmpty(ramSpeed) ? "" : ("  •  " + ramSpeed));
        }

        private static string GuessBrandFromPartNumber(string pn)
        {
            string u = (pn ?? "").ToUpperInvariant();
            if (u.StartsWith("CMK") || u.StartsWith("CMH") || u.StartsWith("CMT") || u.StartsWith("CMP") || u.StartsWith("CMW")) return "Corsair";
            if (u.StartsWith("F5-") || u.StartsWith("F4-")) return "G.Skill";
            if (u.StartsWith("KF5") || u.StartsWith("KF4") || u.StartsWith("KVR") || u.StartsWith("HX4")) return "Kingston";
            if (u.StartsWith("AX5") || u.StartsWith("AX4") || u.StartsWith("AD5") || u.StartsWith("AD4")) return "ADATA XPG";
            if (u.StartsWith("CT") || u.StartsWith("CP") || u.StartsWith("BL")) return "Crucial";
            if (u.StartsWith("FF") || u.StartsWith("FL") || u.StartsWith("TF") || u.StartsWith("TL")) return "TeamGroup";
            if (u.StartsWith("PV")) return "Patriot Viper";
            if (u.StartsWith("LD5") || u.StartsWith("LD4")) return "Lexar";
            if (u.StartsWith("M378") || u.StartsWith("M471") || u.StartsWith("M323")) return "Samsung";
            if (u.StartsWith("HMCG") || u.StartsWith("HMA")) return "SK Hynix";
            if (u.StartsWith("MTC") || u.StartsWith("MTA")) return "Micron";
            return "";
        }

        private static string Str(object o) { return o != null ? o.ToString().Trim() : ""; }
        private static int Int(object o) { try { return o != null ? Convert.ToInt32(o) : 0; } catch { return 0; } }
    }
}
