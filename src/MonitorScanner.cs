using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;

namespace SistemMonitoru
{
    internal class MonitorDisplayInfo
    {
        public string Name;
        public string DeviceName;
        public string PnpId;
        public int Width;
        public int Height;
        public int RefreshHz;
        public int BitsPerPixel;
        public bool IsPrimary;
        public bool IsPortrait;
    }

    internal static class MonitorScanner
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields;
            public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool EnumDisplayDevices(string lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool EnumDisplaySettingsEx(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode, uint dwFlags);

        private const int DISPLAY_DEVICE_ATTACHED_TO_DESKTOP = 0x1;
        private const int DISPLAY_DEVICE_PRIMARY_DEVICE = 0x4;
        private const int ENUM_CURRENT_SETTINGS = -1;

        // Extract canonical PnP Monitor Code (e.g. "GBT2743" from "MONITOR\GBT2743\{...}" or "DISPLAY\GBT2743\5&...")
        private static string ExtractMonitorCode(string idStr)
        {
            if (string.IsNullOrEmpty(idStr)) return "";
            string[] parts = idStr.Split('\\');
            if (parts.Length >= 2) return parts[1].Trim().ToUpperInvariant();
            return idStr.Trim().ToUpperInvariant();
        }

        private static string ExpandEdidVendor(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            switch (code.Trim().ToUpperInvariant())
            {
                case "GBT": return "Gigabyte";
                case "AUS": case "ACI": case "ASU": return "ASUS";
                case "GSM": case "LGD": return "LG";
                case "SAM": return "Samsung";
                case "DEL": return "Dell";
                case "BNQ": return "BenQ";
                case "ACR": return "Acer";
                case "PHL": return "Philips";
                case "VSC": return "ViewSonic";
                case "LEN": return "Lenovo";
                case "HWP": case "HPN": return "HP";
                case "MSI": return "MSI";
                case "AOC": return "AOC";
                case "SNY": return "Sony";
                case "IVM": return "iiyama";
                default: return code.Trim();
            }
        }

        // Map PnP Monitor Code -> Real Friendly Brand + Model from WMI EDID (WmiMonitorID)
        private static Dictionary<string, string> ReadWmiMonitorMap()
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\WMI", "SELECT InstanceName, UserFriendlyName, ManufacturerName FROM WmiMonitorID"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        string inst = o["InstanceName"] != null ? o["InstanceName"].ToString() : "";
                        string code = ExtractMonitorCode(inst);
                        if (string.IsNullOrEmpty(code)) continue;

                        string rawMfg = DecodeUshortArray(o["ManufacturerName"] as ushort[]);
                        string mfg = ExpandEdidVendor(rawMfg);
                        string prod = DecodeUshortArray(o["UserFriendlyName"] as ushort[]);
                        string full = (string.IsNullOrEmpty(prod) ? mfg : (prod.StartsWith(mfg, StringComparison.OrdinalIgnoreCase) ? prod : (mfg + " " + prod))).Trim();
                        if (!string.IsNullOrEmpty(full) && !map.ContainsKey(code))
                            map[code] = full;
                    }
                }
            }
            catch { }
            return map;
        }

        private static string DecodeUshortArray(ushort[] arr)
        {
            if (arr == null) return "";
            StringBuilder sb = new StringBuilder();
            foreach (ushort c in arr)
            {
                if (c == 0) break;
                if (c >= 32 && c < 127) sb.Append((char)c);
            }
            return sb.ToString().Trim();
        }

        public static List<MonitorDisplayInfo> ScanMonitors()
        {
            List<MonitorDisplayInfo> list = new List<MonitorDisplayInfo>();
            Dictionary<string, string> wmiMap = ReadWmiMonitorMap();

            try
            {
                DISPLAY_DEVICE dd = new DISPLAY_DEVICE();
                dd.cb = Marshal.SizeOf(dd);
                for (uint i = 0; EnumDisplayDevices(null, i, ref dd, 0); i++)
                {
                    if ((dd.StateFlags & DISPLAY_DEVICE_ATTACHED_TO_DESKTOP) == 0)
                    {
                        dd.cb = Marshal.SizeOf(dd);
                        continue;
                    }

                    DEVMODE dm = new DEVMODE();
                    dm.dmSize = (short)Marshal.SizeOf(dm);
                    if (EnumDisplaySettingsEx(dd.DeviceName, ENUM_CURRENT_SETTINGS, ref dm, 0))
                    {
                        string monName = "";
                        string pnpCode = "";

                        DISPLAY_DEVICE mon = new DISPLAY_DEVICE();
                        mon.cb = Marshal.SizeOf(mon);
                        if (EnumDisplayDevices(dd.DeviceName, 0, ref mon, 0))
                        {
                            pnpCode = ExtractMonitorCode(mon.DeviceID);
                            if (!string.IsNullOrEmpty(pnpCode) && wmiMap.ContainsKey(pnpCode))
                                monName = wmiMap[pnpCode];
                            else if (!string.IsNullOrEmpty(mon.DeviceString))
                                monName = mon.DeviceString.Trim();
                        }
                        if (string.IsNullOrEmpty(monName)) monName = "Monitör #" + (list.Count + 1);

                        list.Add(new MonitorDisplayInfo
                        {
                            Name = monName,
                            DeviceName = dd.DeviceName,
                            PnpId = pnpCode,
                            Width = dm.dmPelsWidth,
                            Height = dm.dmPelsHeight,
                            RefreshHz = dm.dmDisplayFrequency,
                            BitsPerPixel = dm.dmBitsPerPel,
                            IsPrimary = (dd.StateFlags & DISPLAY_DEVICE_PRIMARY_DEVICE) != 0,
                            IsPortrait = dm.dmPelsHeight > dm.dmPelsWidth
                        });
                    }
                    dd.cb = Marshal.SizeOf(dd);
                }
            }
            catch { }

            // Sort Primary monitor first!
            list.Sort((a, b) => b.IsPrimary.CompareTo(a.IsPrimary));
            return list;
        }
    }
}
