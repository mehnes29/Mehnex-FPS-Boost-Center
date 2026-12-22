using System;
using System.Collections.Generic;
using System.Text;
using RAMSPDToolkit.I2CSMBus;
using RAMSPDToolkit.SPD;
using RAMSPDToolkit.SPD.Interop.Shared;
using RAMSPDToolkit.Windows.Driver;
using RAMSPDToolkit.Windows.Driver.Implementations;

namespace SistemMonitoru
{
    internal class RamSpdModuleInfo
    {
        public int SlotIndex;
        public byte SmbusAddr;
        public string DdrType = "DDR";
        public double CapacityGb = 0;
        public string ModuleBrand = "";
        public string PartNumber = "";
        public string DramMaker = "Bilinmiyor";
        public string DieType = "";
        public string DieDensity = "";
        public string Organization = ""; // e.g. 1Rx8
        public string SteppingHex = "";
        public string Profiles = "";     // XMP 3.0 / AMD EXPO / XMP 2.0
        public string MfgDate = "";
        public string SummaryLine = "";
    }

    internal static class RamSpdScanner
    {
        private static readonly object _scanLock = new object();
        private static List<RamSpdModuleInfo> _cached = null;
        private static DateTime _lastScan = DateTime.MinValue;

        public static List<RamSpdModuleInfo> ScanModules(bool forceRefresh)
        {
            lock (_scanLock)
            {
                if (!forceRefresh && _cached != null && (DateTime.Now - _lastScan).TotalSeconds < 60)
                    return _cached;

                List<RamSpdModuleInfo> list = new List<RamSpdModuleInfo>();
                try
                {
                    try { DriverManager.LoadDriver(); } catch { }

                    if (SMBusManager.RegisteredSMBuses == null || SMBusManager.RegisteredSMBuses.Count == 0)
                    {
                        try { SMBusManager.DetectSMBuses(); } catch { }
                    }

                    var buses = SMBusManager.RegisteredSMBuses;
                    if (buses != null)
                    {
                        int idx = 1;
                        HashSet<string> seen = new HashSet<string>();
                        foreach (var bus in buses)
                        {
                            if (bus == null) continue;
                            for (byte addr = 0x50; addr <= 0x57; addr++)
                            {
                                try
                                {
                                    SPDDetector det = new SPDDetector(bus, addr, SPDMemoryType.SPD_RESERVED);
                                    if (!det.IsValid || det.Accessor == null) continue;

                                    SPDAccessor acc = det.Accessor;
                                    string key = addr.ToString("X2") + ":" + (acc.ModulePartNumber() ?? "");
                                    if (seen.Contains(key)) continue;
                                    seen.Add(key);

                                    RamSpdModuleInfo m = ParseAccessor(acc, det.SPDMemoryType, addr, idx++);
                                    if (m != null) list.Add(m);
                                }
                                catch { }
                            }
                            if (list.Count > 0) break;
                        }
                    }
                }
                catch { }

                _cached = list;
                _lastScan = DateTime.Now;
                return list;
            }
        }

        private static RamSpdModuleInfo ParseAccessor(SPDAccessor acc, SPDMemoryType mtype, byte addr, int slotIdx)
        {
            RamSpdModuleInfo info = new RamSpdModuleInfo
            {
                SlotIndex = slotIdx,
                SmbusAddr = addr,
                ModuleBrand = CleanStr(acc.GetModuleManufacturerString()),
                PartNumber = CleanStr(acc.ModulePartNumber()),
                DramMaker = NormalizeDramMaker(CleanStr(acc.GetDRAMManufacturerString()), acc.DRAMManufacturerContinuationCode(), acc.DRAMManufacturerIDCode())
            };

            bool isDdr5 = (mtype == SPDMemoryType.SPD_DDR5_SDRAM || mtype == SPDMemoryType.SPD_LPDDR5_SDRAM);
            bool isDdr4 = (mtype == SPDMemoryType.SPD_DDR4_SDRAM || mtype == SPDMemoryType.SPD_DDR4E_SDRAM);
            info.DdrType = isDdr5 ? "DDR5" : (isDdr4 ? "DDR4" : (mtype == SPDMemoryType.SPD_DDR3_SDRAM ? "DDR3" : "DDR"));

            float cap = acc.GetCapacity();
            // RAMSPDToolkit returns capacity in GB (e.g. 16, 32) or MB if > 256
            info.CapacityGb = cap > 256 ? Math.Round(cap / 1024.0, 0) : Math.Round(cap, 0);

            DateTime? dt = acc.ModuleManufacturingDate();
            if (dt.HasValue && dt.Value.Year >= 2015 && dt.Value.Year <= 2035)
                info.MfgDate = dt.Value.ToString("MM/yyyy");

            int dieDensityGb = 0;
            byte stepping = 0xFF;
            int ranks = 1;
            int ioWidth = 8;
            List<string> profs = new List<string>();

            if (isDdr5)
            {
                byte b4 = SafeAt(acc, 4);
                int densCode = b4 & 0x1F;
                if (densCode == 1) dieDensityGb = 4;
                else if (densCode == 2) dieDensityGb = 8;
                else if (densCode == 3) dieDensityGb = 12;
                else if (densCode == 4) dieDensityGb = 16;
                else if (densCode == 5) dieDensityGb = 24;
                else if (densCode == 6) dieDensityGb = 32;
                else if (densCode == 7) dieDensityGb = 48;
                else if (densCode == 8) dieDensityGb = 64;

                byte b6 = SafeAt(acc, 6);
                int wCode = (b6 >> 5) & 0x07;
                ioWidth = wCode == 0 ? 4 : (wCode == 1 ? 8 : (wCode == 2 ? 16 : 8));

                byte b234 = SafeAt(acc, 234);
                ranks = ((b234 >> 3) & 0x07) + 1;
                if (ranks < 1 || ranks > 4) ranks = 1;

                stepping = SafeAt(acc, 552);

                // Check XMP 3.0 (bytes 640..641 = 0x0C, 0x4A) and AMD EXPO (bytes 832..835 = 'E','X','P','O')
                if (SafeAt(acc, 640) == 0x0C && SafeAt(acc, 641) == 0x4A) profs.Add("XMP 3.0");
                if (SafeAt(acc, 832) == 0x45 && SafeAt(acc, 833) == 0x58 && SafeAt(acc, 834) == 0x50 && SafeAt(acc, 835) == 0x4F) profs.Add("AMD EXPO");
            }
            else if (isDdr4)
            {
                byte b4 = SafeAt(acc, 4);
                int densCode = b4 & 0x0F;
                if (densCode == 3) dieDensityGb = 2;
                else if (densCode == 4) dieDensityGb = 4;
                else if (densCode == 5) dieDensityGb = 8;
                else if (densCode == 6) dieDensityGb = 16;
                else if (densCode == 7) dieDensityGb = 32;

                byte b12 = SafeAt(acc, 12);
                ranks = ((b12 >> 3) & 0x07) + 1;
                int wBits = b12 & 0x07;
                ioWidth = 4 << Math.Min(3, wBits);

                stepping = SafeAt(acc, 352);
                if (SafeAt(acc, 384) == 0x0C && SafeAt(acc, 385) == 0x4A) profs.Add("XMP 2.0");
            }

            info.DieDensity = dieDensityGb > 0 ? (dieDensityGb + "Gb") : "";
            info.Organization = ranks + "Rx" + ioWidth;
            info.SteppingHex = "0x" + stepping.ToString("X2");
            info.Profiles = profs.Count > 0 ? string.Join(" + ", profs.ToArray()) : "JEDEC";
            info.DieType = IdentifyDie(info.DdrType, info.DramMaker, dieDensityGb, stepping, info.PartNumber, acc);

            // Clean human-readable Turkish summary line
            StringBuilder sb = new StringBuilder();
            sb.Append(info.DramMaker);
            if (!string.IsNullOrEmpty(info.DieType)) sb.Append(" ").Append(info.DieType);
            if (!string.IsNullOrEmpty(info.Organization)) sb.Append(" (").Append(info.Organization).Append(")");
            if (!string.IsNullOrEmpty(info.Profiles)) sb.Append(" • ").Append(info.Profiles);
            info.SummaryLine = sb.ToString();
            return info;
        }

        private static byte SafeAt(SPDAccessor acc, ushort index)
        {
            try { return acc.At(index); } catch { return 0xFF; }
        }

        private static string NormalizeDramMaker(string raw, byte contCode, byte idCode)
        {
            string u = (raw ?? "").ToUpperInvariant();
            if (u.Contains("HYNIX") || (contCode == 0x00 && idCode == 0xAD)) return "SK Hynix";
            if (u.Contains("SAMSUNG") || (contCode == 0x00 && idCode == 0xCE)) return "Samsung";
            if (u.Contains("MICRON") || (contCode == 0x00 && idCode == 0x2C)) return "Micron";
            if (u.Contains("NANYA") || (contCode == 0x03 && idCode == 0x0B)) return "Nanya";
            if (u.Contains("CHANGXIN") || u.Contains("CXMT") || (contCode == 0x09 && idCode == 0x19)) return "CXMT";
            if (u.Contains("WINBOND")) return "Winbond";
            if (u.Contains("SPECTEK")) return "SpecTek (Micron)";
            if (u.Contains("KINGSTON")) return "Kingston";
            return string.IsNullOrEmpty(raw) ? "Bilinmiyor" : raw;
        }

        private static string IdentifyDie(string ddr, string maker, int densityGb, byte stepping, string partNo, SPDAccessor acc)
        {
            string mUp = (maker ?? "").ToUpperInvariant();
            string pUp = (partNo ?? "").ToUpperInvariant();
            string densPrefix = densityGb > 0 ? (densityGb + "Gb ") : "";

            // Read ASCII stepping char if printable (some vendors encode 'A'=0x41, 'B'=0x42, 'C'=0x43, 'M'=0x4D, 'E'=0x45)
            char stepChar = (stepping >= 0x41 && stepping <= 0x5A) ? (char)stepping : '\0';

            // Read ManufacturerSpecificData as ASCII hint (some kits encode rev/die)
            StringBuilder msdTxt = new StringBuilder();
            try
            {
                for (ushort i = 0; i < 16; i++)
                {
                    byte b = acc.ManufacturerSpecificData(i);
                    if (b >= 32 && b <= 126) msdTxt.Append((char)b);
                }
            }
            catch { }
            string msd = msdTxt.ToString().ToUpperInvariant();

            if (ddr == "DDR5")
            {
                if (mUp.Contains("HYNIX"))
                {
                    if (densityGb == 24) return "24Gb M-Die";
                    if (densityGb == 32) return "32Gb A-Die";
                    if (stepChar == 'A' || stepping == 0x01 || msd.Contains("A-DIE") || pUp.Contains("6400") || pUp.Contains("6600") || pUp.Contains("6800") || pUp.Contains("7000") || pUp.Contains("7200") || pUp.Contains("7600") || pUp.Contains("8000"))
                        return densPrefix + "A-Die";
                    if (stepChar == 'M' || stepping == 0x00 || msd.Contains("M-DIE"))
                        return densPrefix + "M-Die";
                    if (stepChar == 'B' || stepping == 0x02)
                        return densPrefix + "B-Die";
                    return densPrefix + "A/M-Die (Rev 0x" + stepping.ToString("X2") + ")";
                }
                if (mUp.Contains("SAMSUNG"))
                {
                    if (densityGb == 24) return "24Gb M-Die";
                    if (stepChar == 'B' || stepping == 0x00 || stepping == 0x01 || stepping == 0xFF)
                        return densPrefix + "B-Die";
                    if (stepChar == 'C' || stepping == 0x02) return densPrefix + "C-Die";
                    if (stepChar == 'D' || stepping == 0x03) return densPrefix + "D-Die";
                    if (stepChar == 'M') return densPrefix + "M-Die";
                    return densPrefix + "B-Die (Rev 0x" + stepping.ToString("X2") + ")";
                }
                if (mUp.Contains("MICRON"))
                {
                    if (stepChar == 'A' || stepping == 0x00 || stepping == 0xFF) return densPrefix + "Rev.A (A-Die)";
                    if (stepChar == 'B' || stepping == 0x01) return densPrefix + "Rev.B (B-Die)";
                    if (stepChar == 'E' || stepping == 0x04) return densPrefix + "Rev.E (E-Die)";
                    if (stepChar == 'G') return densPrefix + "Rev.G";
                    return densPrefix + "Rev.A/B (0x" + stepping.ToString("X2") + ")";
                }
                if (mUp.Contains("NANYA")) return densPrefix + "Nanya Die";
                if (mUp.Contains("CXMT")) return densPrefix + "CXMT Die";
            }
            else if (ddr == "DDR4")
            {
                if (mUp.Contains("SAMSUNG"))
                {
                    if (stepChar == 'B') return densPrefix + "B-Die";
                    if (stepChar == 'C') return densPrefix + "C-Die";
                    if (stepChar == 'D') return densPrefix + "D-Die";
                    if (stepChar == 'E') return densPrefix + "E-Die";
                    return densPrefix + "B/C-Die (Rev 0x" + stepping.ToString("X2") + ")";
                }
                if (mUp.Contains("HYNIX"))
                {
                    if (stepChar == 'C') return densPrefix + "CJR (C-Die)";
                    if (stepChar == 'D') return densPrefix + "DJR (D-Die)";
                    if (stepChar == 'M') return densPrefix + "MJR / MFR (M-Die)";
                    if (stepChar == 'A') return densPrefix + "AFR (A-Die)";
                    return densPrefix + "CJR/DJR (Rev 0x" + stepping.ToString("X2") + ")";
                }
                if (mUp.Contains("MICRON"))
                {
                    if (stepChar == 'E' || densityGb == 8) return densPrefix + "Rev.E (E-Die)";
                    if (stepChar == 'B' || densityGb == 16) return densPrefix + "Rev.B (B-Die)";
                    return densPrefix + "Rev.E/B (0x" + stepping.ToString("X2") + ")";
                }
            }
            return (densPrefix + (stepChar != '\0' ? (stepChar + "-Die") : "")).Trim();
        }

        public static string GetShortChipSummary()
        {
            var mods = ScanModules(false);
            if (mods == null || mods.Count == 0) return "";
            var first = mods[0];
            string brand = !string.IsNullOrEmpty(first.ModuleBrand) ? (first.ModuleBrand + " • ") : "";
            return brand + first.SummaryLine;
        }

        private static string CleanStr(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\0", "").Trim();
        }
    }
}
