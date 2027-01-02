using System;
using System.Collections.Generic;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using HidSharp;
using Microsoft.Win32.SafeHandles;

namespace SistemMonitoru
{
    internal static class UniversalBatteryScanner
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVINFO_DATA { public uint cbSize; public Guid ClassGuid; public uint DevInst; public IntPtr Reserved; }

        [StructLayout(LayoutKind.Sequential)]
        private struct DEVPROPKEY { public Guid fmtid; public uint pid; }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevsW(IntPtr classGuid, string enumerator, IntPtr hwndParent, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInfo(IntPtr devInfoSet, uint memberIndex, ref SP_DEVINFO_DATA devInfoData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDevicePropertyW(IntPtr devInfoSet, ref SP_DEVINFO_DATA devInfoData, ref DEVPROPKEY propKey, out uint propType, byte[] propBuffer, uint propBufferSize, out uint requiredSize, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr devInfoSet);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern uint CM_Get_Parent(out uint pdnDevInst, uint dnDevInst, uint ulFlags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern uint CM_Get_DevNode_PropertyW(uint dnDevInst, ref DEVPROPKEY propertyKey, out uint propertyType, byte[] propertyBuffer, ref uint propertyBufferSize, uint ulFlags);

        [DllImport("hid.dll", CharSet = CharSet.Unicode)]
        private static extern bool HidD_GetProductString(IntPtr hidDeviceObject, StringBuilder buffer, uint bufferLength);

        [DllImport("hid.dll", CharSet = CharSet.Unicode)]
        private static extern bool HidD_GetManufacturerString(IntPtr hidDeviceObject, StringBuilder buffer, uint bufferLength);

        [DllImport("hid.dll", CharSet = CharSet.Unicode)]
        private static extern bool HidD_GetSerialNumberString(IntPtr hidDeviceObject, StringBuilder buffer, uint bufferLength);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Get_Device_IDW(uint dnDevInst, StringBuilder buffer, int bufferLen, uint ulFlags);

        private static readonly DEVPROPKEY DEVPKEY_NAME = new DEVPROPKEY { fmtid = new Guid("B725F130-47EF-101A-A5F1-02608C9EEBAC"), pid = 10 };
        private static readonly DEVPROPKEY DEVPKEY_FRIENDLY = new DEVPROPKEY { fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), pid = 14 };
        private static readonly DEVPROPKEY DEVPKEY_BUSDESC = new DEVPROPKEY { fmtid = new Guid("540B947E-8B40-45BC-A8A2-6A0B894CBDA2"), pid = 4 };
        private static readonly DEVPROPKEY DEVPKEY_BATTERY = new DEVPROPKEY { fmtid = new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), pid = 2 };
        private static readonly DEVPROPKEY DEVPKEY_CONNECTED = new DEVPROPKEY { fmtid = new Guid("83DA6326-97A6-4088-9453-A1923F573B29"), pid = 15 };

        private static bool? _hasSystemBattery = null;
        // ZERO guessed VID brand tables — every device is named strictly from its real hardware USB/HID/BT descriptor!

        public static List<BatteryEntry> ScanAll(out int compxHz, out string compxName)
        {
            compxHz = 0;
            compxName = "";
            List<BatteryEntry> results = new List<BatteryEntry>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1. Laptop / UPS Batteries (Win32_Battery — skip WMI query on desktop after 1st check!)
            if (_hasSystemBattery != false)
            {
                bool foundSysBat = false;
                try
                {
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, EstimatedChargeRemaining, BatteryStatus FROM Win32_Battery"))
                    {
                        foreach (ManagementObject b in s.Get())
                        {
                            if (b["EstimatedChargeRemaining"] == null) continue;
                            foundSysBat = true;
                            string nm = b["Name"] != null ? b["Name"].ToString().Trim() : "Laptop Pili";
                            int pct = Math.Max(0, Math.Min(100, Convert.ToInt32(b["EstimatedChargeRemaining"])));
                            bool chg = b["BatteryStatus"] != null && (Convert.ToInt32(b["BatteryStatus"]) == 2 || Convert.ToInt32(b["BatteryStatus"]) == 6);
                            results.Add(new BatteryEntry { Name = nm, Type = "Laptop / Sistem", Online = true, Percent = pct, Charging = chg });
                            seen.Add(nm);
                        }
                    }
                }
                catch { }
                _hasSystemBattery = foundSysBat;
            }

            // 2. HyperX 2.4GHz Wireless Headsets (VID 03F0 / 0951 — with 30s cache & sleep memory)
            BatteryEntry hx = ReadHyperX();
            if (hx != null) { results.Add(hx); seen.Add(hx.Name); }

            // 3. Compx 2.4GHz Gaming Mice Family (VID 3554/373B/25A7/248A — GamePower/ATK/VXE/Attack Shark — 60s RF-safe cache!)
            BatteryEntry cx = ReadCompxMouse(out compxHz, out compxName);
            if (cx != null) { results.Add(cx); seen.Add(cx.Name); }

            // 4. Logitech Lightspeed / Bolt / Unifying Wireless Battery (HID++ 2.0, VID 046D)
            try { ScanLogitechHidPlusPlusBatteries(results, seen); } catch { }

            // 5. Standard USB HID Battery Usage Page (0x0084/0x0085) — Keychron, Aula, Akko, Epomaker, NuPhy, Gamepads
            try { ScanStandardHidBatteryUsage(results, seen); } catch { }

            // 6. Universal Windows Bluetooth (Classic + BLE) & PnP Battery Devices (DEVPKEY_Device_BatteryLevel)
            ScanBluetoothAndPnpBatteries(results, seen);

            // 7. Single-Pass HidSharp Scan for ALL Connected Keyboards, Mice & Wireless Dongles + Single Audio Endpoint Pass
            ScanAllConnectedPeripheralsFast(results, seen);

            return results;
        }

        private static string ReadPropStr(IntPtr hSet, ref SP_DEVINFO_DATA did, DEVPROPKEY key, byte[] buf)
        {
            uint pt, req;
            if (SetupDiGetDevicePropertyW(hSet, ref did, ref key, out pt, buf, (uint)buf.Length, out req, 0) && req >= 2)
                return Encoding.Unicode.GetString(buf, 0, (int)req).TrimEnd('\0').Trim();
            return "";
        }

        private static string ReadCmPropStr(uint devInst, DEVPROPKEY key, byte[] buf)
        {
            uint pt, sz = (uint)buf.Length;
            if (CM_Get_DevNode_PropertyW(devInst, ref key, out pt, buf, ref sz, 0) == 0 && sz >= 2)
                return Encoding.Unicode.GetString(buf, 0, (int)sz).TrimEnd('\0').Trim();
            return "";
        }

        private static string ResolveRealBtName(IntPtr hSet, ref SP_DEVINFO_DATA did, byte[] nBuf)
        {
            string name = CleanBtName(ReadPropStr(hSet, ref did, DEVPKEY_FRIENDLY, nBuf));
            if (string.IsNullOrEmpty(name)) name = CleanBtName(ReadPropStr(hSet, ref did, DEVPKEY_NAME, nBuf));
            if (string.IsNullOrEmpty(name)) name = CleanBtName(ReadPropStr(hSet, ref did, DEVPKEY_BUSDESC, nBuf));

            string low = name.ToLowerInvariant();
            bool isGeneric = string.IsNullOrEmpty(name) || low.Contains("microsoft bluetooth") || low.Contains("hands-free") || low.Contains("generic") || low.Contains("battery service") || low.Contains("bluetooth le");
            if (isGeneric)
            {
                uint parent;
                if (CM_Get_Parent(out parent, did.DevInst, 0) == 0 && parent != 0)
                {
                    string pName = CleanBtName(ReadCmPropStr(parent, DEVPKEY_FRIENDLY, nBuf));
                    if (string.IsNullOrEmpty(pName)) pName = CleanBtName(ReadCmPropStr(parent, DEVPKEY_NAME, nBuf));
                    if (string.IsNullOrEmpty(pName)) pName = CleanCmOrParent(parent, nBuf);
                    if (!string.IsNullOrEmpty(pName) && !pName.ToLowerInvariant().Contains("enumerator"))
                        return pName;
                }
            }
            return name;
        }

        private static string CleanCmOrParent(uint devInst, byte[] nBuf)
        {
            uint gp;
            if (CM_Get_Parent(out gp, devInst, 0) == 0 && gp != 0)
            {
                string n = CleanBtName(ReadCmPropStr(gp, DEVPKEY_FRIENDLY, nBuf));
                if (string.IsNullOrEmpty(n)) n = CleanBtName(ReadCmPropStr(gp, DEVPKEY_NAME, nBuf));
                return n;
            }
            return "";
        }

        private static DateTime _lastLogiPollUtc = DateTime.MinValue;
        private static readonly List<BatteryEntry> _cachedLogiBatts = new List<BatteryEntry>();

        private static void ScanLogitechHidPlusPlusBatteries(List<BatteryEntry> results, HashSet<string> seen)
        {
            if (_cachedLogiBatts.Count > 0 && (DateTime.UtcNow - _lastLogiPollUtc).TotalSeconds < 45.0)
            {
                foreach (var b in _cachedLogiBatts)
                {
                    if (!IsAlreadySeenFuzzy(seen, b.Name)) { results.Add(b); seen.Add(b.Name); }
                }
                return;
            }
            _lastLogiPollUtc = DateTime.UtcNow;
            _cachedLogiBatts.Clear();

            var devices = DeviceList.Local.GetHidDevices(0x046D);
            HashSet<int> checkedPids = new HashSet<int>();
            foreach (HidDevice dev in devices)
            {
                try
                {
                    if (dev.GetMaxOutputReportLength() < 7 || dev.GetMaxInputReportLength() < 7) continue;
                    string pathLow = (dev.DevicePath ?? "").ToLowerInvariant();
                    if (!pathLow.Contains("col02") && !pathLow.Contains("col03") && !pathLow.Contains("mi_02")) continue;
                    if (checkedPids.Contains(dev.ProductID)) continue;

                    HidStream stream;
                    if (!dev.TryOpen(out stream)) continue;
                    using (stream)
                    {
                        stream.ReadTimeout = 180;
                        stream.WriteTimeout = 180;
                        int outLen = dev.GetMaxOutputReportLength();
                        if (outLen != 7 && outLen != 20) continue;

                        string prod = "";
                        try { prod = dev.GetProductName(); } catch { }
                        if (string.IsNullOrEmpty(prod)) prod = "Logitech Kablosuz Cihaz";

                        // Try HID++ 2.0 Root (0x0000) -> GetFeatureIndex for Unified Battery (0x1004) or Battery Status (0x1000)
                        byte[] featureIds = { 0x04, 0x00 }; // 0x1004, 0x1000
                        byte[] devIndices = { 0xFF, 0x01 };
                        bool foundForPid = false;
                        foreach (byte dIdx in devIndices)
                        {
                            foreach (byte fLo in featureIds)
                            {
                                byte[] req = new byte[outLen];
                                req[0] = (byte)(outLen == 20 ? 0x11 : 0x10);
                                req[1] = dIdx;
                                req[2] = 0x00; // IRoot
                                req[3] = 0x0A; // GetFeature + swId=0xA
                                req[4] = 0x10;
                                req[5] = fLo;
                                stream.Write(req);

                                byte[] resp = new byte[dev.GetMaxInputReportLength()];
                                int n = stream.Read(resp, 0, resp.Length);
                                if (n >= 7 && resp[1] == dIdx && resp[4] > 0)
                                {
                                    byte featIdx = resp[4];
                                    // Query GetStatus (func 0 for 0x1000, func 1 for 0x1004)
                                    byte[] q = new byte[outLen];
                                    q[0] = req[0];
                                    q[1] = dIdx;
                                    q[2] = featIdx;
                                    q[3] = (byte)(fLo == 0x04 ? 0x1A : 0x0A);
                                    stream.Write(q);

                                    byte[] br = new byte[dev.GetMaxInputReportLength()];
                                    int bn = stream.Read(br, 0, br.Length);
                                    if (bn >= 7 && br[2] == featIdx)
                                    {
                                        int pct = br[4];
                                        if (pct > 0 && pct <= 100)
                                        {
                                            bool chg = (fLo == 0x04) ? (br[6] == 1 || br[6] == 2) : (br[6] == 1 || br[6] == 2);
                                            BatteryEntry entry = new BatteryEntry
                                            {
                                                Name = prod.Trim(),
                                                Type = chg ? "Logitech Lightspeed (Şarjda)" : "Logitech Lightspeed / HID++",
                                                Online = true,
                                                Percent = pct,
                                                Charging = chg
                                            };
                                            _cachedLogiBatts.Add(entry);
                                            if (!IsAlreadySeenFuzzy(seen, entry.Name)) { results.Add(entry); seen.Add(entry.Name); }
                                            checkedPids.Add(dev.ProductID);
                                            foundForPid = true;
                                            break;
                                        }
                                    }
                                }
                            }
                            if (foundForPid) break;
                        }
                    }
                }
                catch { }
            }
        }

        private static void ScanStandardHidBatteryUsage(List<BatteryEntry> results, HashSet<string> seen)
        {
            foreach (HidDevice dev in DeviceList.Local.GetHidDevices())
            {
                try
                {
                    if (dev.VendorID == 0x03F0 || dev.VendorID == 0x3554 || dev.VendorID == 0x046D) continue;
                    var desc = dev.GetReportDescriptor();
                    bool hasBatteryUsage = false;
                    foreach (var di in desc.DeviceItems)
                    {
                        foreach (uint u in di.Usages.GetAllValues())
                        {
                            uint page = (u >> 16) & 0xFFFF;
                            if (page == 0x0084 || page == 0x0085) { hasBatteryUsage = true; break; }
                        }
                        if (hasBatteryUsage) break;
                    }
                    if (!hasBatteryUsage) continue;

                    string prod = "";
                    try { prod = dev.GetProductName(); } catch { }
                    if (string.IsNullOrEmpty(prod)) continue;
                    prod = prod.Trim().Replace("_", " ");
                    if (IsAlreadySeenFuzzy(seen, prod)) continue;

                    HidStream st;
                    if (!dev.TryOpen(out st)) continue;
                    using (st)
                    {
                        foreach (var rpt in desc.FeatureReports)
                        {
                            try
                            {
                                byte[] buf = new byte[rpt.Length + 1];
                                buf[0] = rpt.ReportID;
                                st.GetFeature(buf);
                                for (int i = 1; i < buf.Length; i++)
                                {
                                    if (buf[i] >= 1 && buf[i] <= 100)
                                    {
                                        seen.Add(prod);
                                        results.Add(new BatteryEntry { Name = prod, Type = "USB HID Pil Raporu", Online = true, Percent = buf[i] });
                                        break;
                                    }
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
        }

        private static void ScanBluetoothAndPnpBatteries(List<BatteryEntry> results, HashSet<string> seen)
        {
            const uint DIGCF_PRESENT = 0x02;
            const uint DIGCF_ALLCLASSES = 0x04;

            IntPtr hSet = SetupDiGetClassDevsW(IntPtr.Zero, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_ALLCLASSES);
            if (hSet != IntPtr.Zero && hSet != new IntPtr(-1))
            {
                try
                {
                    SP_DEVINFO_DATA did = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVINFO_DATA)) };
                    byte[] bBuf = new byte[16];
                    byte[] nBuf = new byte[512];
                    for (uint i = 0; SetupDiEnumDeviceInfo(hSet, i, ref did); i++)
                    {
                        uint pType, req;
                        DEVPROPKEY kBat = DEVPKEY_BATTERY;
                        if (!SetupDiGetDevicePropertyW(hSet, ref did, ref kBat, out pType, bBuf, (uint)bBuf.Length, out req, 0))
                            continue;
                        int pct = bBuf[0];
                        if (pct <= 0 || pct > 100) continue;

                        string name = ResolveRealBtName(hSet, ref did, nBuf);
                        if (string.IsNullOrEmpty(name)) name = "Bluetooth Cihaz";
                        if (IsAlreadySeenFuzzy(seen, name)) continue;
                        string mac = ExtractBtMacFromDevInst(did.DevInst);
                        seen.Add(name);
                        results.Add(new BatteryEntry { Name = name, Type = "Bluetooth (Canlı Pil %)", MacAddress = mac, Online = true, Percent = pct });
                    }
                }
                catch { }
                finally { SetupDiDestroyDeviceInfoList(hSet); }
            }

            string[] btEnums = { "BTHENUM", "BTHLE" };
            foreach (string en in btEnums)
            {
                IntPtr bSet = SetupDiGetClassDevsW(IntPtr.Zero, en, IntPtr.Zero, DIGCF_PRESENT | DIGCF_ALLCLASSES);
                if (bSet == IntPtr.Zero || bSet == new IntPtr(-1)) continue;
                try
                {
                    SP_DEVINFO_DATA did = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVINFO_DATA)) };
                    byte[] cBuf = new byte[8];
                    byte[] nBuf = new byte[512];
                    for (uint i = 0; SetupDiEnumDeviceInfo(bSet, i, ref did); i++)
                    {
                        uint pt, req;
                        DEVPROPKEY kCon = DEVPKEY_CONNECTED;
                        bool isConn = SetupDiGetDevicePropertyW(bSet, ref did, ref kCon, out pt, cBuf, (uint)cBuf.Length, out req, 0) && cBuf[0] != 0;
                        if (!isConn) continue;

                        string name = ReadPropStr(bSet, ref did, DEVPKEY_FRIENDLY, nBuf);
                        if (string.IsNullOrEmpty(name)) name = ReadPropStr(bSet, ref did, DEVPKEY_NAME, nBuf);
                        name = CleanBtName(name);
                        if (string.IsNullOrEmpty(name) || name.Length < 3) continue;
                        string low = name.ToLowerInvariant();
                        if (low.Contains("bluetooth") || low.Contains("avrcp") || low.Contains("service") || low.Contains("gatt") || low.Contains("enumerator") || low.Contains("transport") || low.Contains("hid"))
                            continue;
                        if (IsAlreadySeenFuzzy(seen, name)) continue;
                        string mac = ExtractBtMacFromDevInst(did.DevInst);
                        seen.Add(name);
                        results.Add(new BatteryEntry { Name = name, Type = "Bluetooth (Bağlı)", MacAddress = mac, Online = true, Percent = -1 });
                    }
                }
                catch { }
                finally { SetupDiDestroyDeviceInfoList(bSet); }
            }
        }

        private static bool IsAlreadySeenFuzzy(HashSet<string> seen, string candidate)
        {
            if (seen.Contains(candidate)) return true;
            string low = candidate.ToLowerInvariant();
            foreach (string s in seen)
            {
                string sl = s.ToLowerInvariant();
                if (sl.Length >= 4 && low.Length >= 4 && (sl.Contains(low) || low.Contains(sl))) return true;
            }
            return false;
        }

        // Single-Pass Fast HidSharp + Audio Endpoint Scanner (NO duplicate scans, NEVER drops generic USB keyboards/mice!)
        private static void ScanAllConnectedPeripheralsFast(List<BatteryEntry> results, HashSet<string> seen)
        {
            HashSet<string> checkedVidPid = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (HidDevice dev in DeviceList.Local.GetHidDevices())
                {
                    try
                    {
                        if (dev.VendorID == 0 || dev.ProductID == 0) continue;
                        string vp = string.Format("{0:X4}:{1:X4}", dev.VendorID, dev.ProductID);
                        if (checkedVidPid.Contains(vp)) continue;

                        string prod = "";
                        string mfg = "";
                        string sn = "";
                        try { prod = (dev.GetProductName() ?? "").Trim(); } catch { }
                        try { mfg = (dev.GetManufacturer() ?? "").Trim(); } catch { }
                        try { sn = (dev.GetSerialNumber() ?? "").Trim(); } catch { }

                        string low = (prod + " " + mfg).ToLowerInvariant();
                        // Skip internal motherboard RGB/EC/hub controllers only — NEVER skip real keyboards or mice!
                        if (low.Contains("mystic light") || low.Contains("aura led") || low.Contains("ite device") || low.Contains("usb hub") || low.Contains("system controller") || low.Contains("converted portable") || low.Contains("amd ") || low.Contains("intel "))
                            continue;

                        // Determine if it is a keyboard/mouse/headset/gamepad via HID Usage or real descriptor
                        bool isKb = low.Contains("keyboard") || low.Contains("klavye") || low.Contains("he80") || low.Contains("tirus");
                        bool isMs = low.Contains("mouse") || low.Contains("fare") || low.Contains("flow pro");
                        bool isHs = low.Contains("headset") || low.Contains("headphone") || low.Contains("audio") || low.Contains("kulaklık") || low.Contains("cloud") || low.Contains("mic");
                        bool isGp = low.Contains("gamepad") || low.Contains("controller") || low.Contains("joystick");
                        bool isWireless = low.Contains("wireless") || low.Contains("dongle") || low.Contains("receiver") || low.Contains("2.4g");

                        if (!isKb && !isMs && !isHs && !isGp && !isWireless)
                        {
                            try
                            {
                                var desc = dev.GetReportDescriptor();
                                foreach (var di in desc.DeviceItems)
                                {
                                    foreach (uint u in di.Usages.GetAllValues())
                                    {
                                        if (u == 0x00010006) isKb = true;
                                        else if (u == 0x00010002) isMs = true;
                                        else if (u == 0x00010005 || u == 0x00010004) isGp = true;
                                    }
                                }
                            }
                            catch { }
                        }

                        if (!isKb && !isMs && !isHs && !isGp && !isWireless) continue;
                        checkedVidPid.Add(vp);

                        string cleanProd = prod.Replace("_2.4G", " (2.4GHz)").Replace("_", " ").Trim();
                        string cleanMfg = (!string.IsNullOrEmpty(mfg) && !mfg.ToLowerInvariant().Contains("standard")) ? mfg : "";

                        // Strictly use REAL hardware product name — NEVER guess or prepend an unrelated brand!
                        string dispName = cleanProd;
                        if (string.IsNullOrEmpty(dispName) || dispName.Equals("usb keyboard", StringComparison.OrdinalIgnoreCase) || dispName.Equals("usb mouse", StringComparison.OrdinalIgnoreCase))
                        {
                            string baseLabel = isKb ? "USB Klavye" : (isMs ? "USB Mouse" : (isGp ? "Oyun Kolu" : "USB Aygıt"));
                            dispName = !string.IsNullOrEmpty(cleanMfg) ? (cleanMfg + " " + (string.IsNullOrEmpty(cleanProd) ? baseLabel : cleanProd)) : (string.IsNullOrEmpty(cleanProd) ? (baseLabel + " (" + vp + ")") : cleanProd);
                        }

                        if (IsAlreadySeenFuzzy(seen, dispName)) continue;

                        string cat = isHs ? (isWireless ? "2.4GHz Kulaklık (Bağlı)" : "USB Kulaklık / Ses (Bağlı)")
                            : (isGp ? "Oyun Kolu / Gamepad (Bağlı)"
                            : (isKb ? (isWireless ? "Kablosuz Klavye (Bağlı)" : "Kablolu USB Klavye (Bağlı)")
                            : (isMs ? (isWireless ? "Kablosuz Mouse (Bağlı)" : "Kablolu USB Mouse (Bağlı)")
                            : "2.4GHz Kablosuz USB Aygıt (Bağlı)")));

                        seen.Add(dispName);
                        results.Add(new BatteryEntry { Name = dispName, Type = cat, Manufacturer = cleanMfg, SerialNumber = sn, VidPid = "VID:" + vp.Replace(":", " PID:"), Online = true, Percent = -1 });
                    }
                    catch { }
                }
            }
            catch { }

            // Single Audio Endpoint pass for active headsets/speakers
            try
            {
                List<AudioEndpointInfo> eps = AudioControl.GetEndpoints(false);
                foreach (var ep in eps)
                {
                    string low = ep.Name.ToLowerInvariant();
                    if (low.Contains("nvidia high definition") || low.Contains("amd high definition") || low.Contains("displayport") || low.Contains("hdmi") || low.Contains("dummy output") || low.Contains("voicemod") || low.Contains("vb-audio") || low.Contains("steam streaming"))
                        continue;
                    if (IsAlreadySeenFuzzy(seen, ep.Name)) continue;
                    seen.Add(ep.Name);
                    bool isHeadset = low.Contains("headset") || low.Contains("headphone") || low.Contains("kulaklık") || low.Contains("cloud") || low.Contains("aula") || low.Contains("fuxi") || low.Contains("havit") || low.Contains("razer") || low.Contains("blackshark") || low.Contains("hyperx") || low.Contains("steelseries") || low.Contains("logitech") || low.Contains("corsair");
                    bool is24g = low.Contains("2.4g") || low.Contains("wireless") || low.Contains("dongle") || low.Contains("fuxi") || low.Contains("aula");
                    string audioCat = is24g
                        ? "2.4GHz Kulaklık (Bağlı • Ses/EQ hazır)"
                        : (isHeadset ? "Kulaklık (Bağlı • Ses/EQ hazır)" : "Hoparlör / Ses Çıkışı (Bağlı)");
                    results.Add(new BatteryEntry { Name = ep.Name, Type = audioCat, Online = true, Percent = -1 });
                }
            }
            catch { }
        }

        private static string CleanBtName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            return name.Replace(" Hands-Free AG Audio", "").Replace(" Hands-Free", "").Replace(" Stereo", "").Replace(" Avrcp Transport", "").Trim();
        }

        private static string GetHidProductName(IntPtr handle, string fallback)
        {
            try
            {
                StringBuilder sb = new StringBuilder(128);
                if (HidD_GetProductString(handle, sb, 256))
                {
                    string s = sb.ToString().Trim().Replace("_2.4G", " (2.4GHz)").Replace("_", " ").Trim();
                    if (s.Length > 1) return s;
                }
            }
            catch { }
            return fallback;
        }

        private static string GetHidMfgString(IntPtr handle)
        {
            try { StringBuilder sb = new StringBuilder(128); if (HidD_GetManufacturerString(handle, sb, 256)) return sb.ToString().Trim(); } catch { }
            return "";
        }

        private static string GetHidSerialString(IntPtr handle)
        {
            try { StringBuilder sb = new StringBuilder(128); if (HidD_GetSerialNumberString(handle, sb, 256)) return sb.ToString().Trim(); } catch { }
            return "";
        }

        private static string ExtractVidPidFromPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string u = path.ToUpperInvariant();
            int iv = u.IndexOf("VID_"), ip = u.IndexOf("PID_");
            if (iv >= 0 && iv + 8 <= u.Length && ip >= 0 && ip + 8 <= u.Length)
                return "VID:" + u.Substring(iv + 4, 4) + " PID:" + u.Substring(ip + 4, 4);
            return "";
        }

        private static string ExtractBtMacFromDevInst(uint devInst)
        {
            try
            {
                StringBuilder sb = new StringBuilder(260);
                if (CM_Get_Device_IDW(devInst, sb, sb.Capacity, 0) == 0)
                {
                    string id = sb.ToString().ToUpperInvariant();
                    int idx = id.IndexOf("DEV_");
                    if (idx >= 0 && idx + 16 <= id.Length)
                    {
                        string hex = id.Substring(idx + 4, 12);
                        bool ok = true;
                        for (int i = 0; i < 12; i++) { char c = hex[i]; if (!((c >= '0' && c <= '9') || (c >= 'A' && c <= 'F'))) { ok = false; break; } }
                        if (ok) return string.Format("{0}:{1}:{2}:{3}:{4}:{5}", hex.Substring(0, 2), hex.Substring(2, 2), hex.Substring(4, 2), hex.Substring(6, 2), hex.Substring(8, 2), hex.Substring(10, 2));
                    }
                }
            }
            catch { }
            return "";
        }

        private static DateTime _lastHyperXPollUtc = DateTime.MinValue;
        private static BatteryEntry _lastGoodHyperX = null;

        private static BatteryEntry ReadHyperX()
        {
            string path = Native.FindHidPath("vid_03f0", "pid_0995", "col02");
            if (string.IsNullOrEmpty(path)) path = Native.FindHidPath("vid_03f0", "pid_0795", "col02");
            if (string.IsNullOrEmpty(path)) path = Native.FindHidPath("vid_03f0", "mi_03", "col02");
            if (string.IsNullOrEmpty(path)) { _lastGoodHyperX = null; return null; }

            if (_lastGoodHyperX != null && (DateTime.UtcNow - _lastHyperXPollUtc).TotalSeconds < 30.0)
                return _lastGoodHyperX;
            _lastHyperXPollUtc = DateTime.UtcNow;

            bool wiredUsbCharging = !string.IsNullOrEmpty(Native.FindHidPath("vid_03f0", "pid_0795", ""));
            BatteryEntry d = new BatteryEntry { Name = "HyperX Wireless", Type = wiredUsbCharging ? "USB Şarjda (Kulaklık)" : "2.4GHz Dongle (Kulaklık)" };
            try
            {
                using (SafeFileHandle h = Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero))
                {
                    if (!h.IsInvalid)
                    {
                        d.Name = GetHidProductName(h.DangerousGetHandle(), "HyperX Wireless");
                        d.Manufacturer = GetHidMfgString(h.DangerousGetHandle());
                        d.SerialNumber = GetHidSerialString(h.DangerousGetHandle());
                        d.VidPid = ExtractVidPidFromPath(path);
                        using (FileStream fs = new FileStream(h, FileAccess.ReadWrite, 62, true))
                        {
                            byte[] pkt = new byte[62]; pkt[0] = 0x66; pkt[1] = 0x89;
                            fs.Write(pkt, 0, 62);
                            byte[] resp = new byte[62];
                            IAsyncResult ar = fs.BeginRead(resp, 0, 62, null, null);
                            if (ar.AsyncWaitHandle.WaitOne(400))
                            {
                                fs.EndRead(ar);
                                if (resp[0] == 0x66 && resp[1] == 0x89 && resp[4] > 0 && resp[4] <= 100)
                                {
                                    d.Online = true; d.Percent = resp[4]; d.Mv = (resp[2] << 8) | resp[3];
                                    if (wiredUsbCharging || (d.Mv >= 4120 && d.Percent < 99) || d.Mv >= 4190)
                                    {
                                        d.Charging = true;
                                        d.Type = "USB Şarjda (Kulaklık)";
                                    }
                                    _lastGoodHyperX = d;
                                    return d;
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            // If headset is sleeping/off but USB dongle is plugged in, show last known battery or "Dongle Takılı (Uyku)"
            if (_lastGoodHyperX != null) return _lastGoodHyperX;
            d.Online = true;
            d.Percent = -1;
            d.Type = "2.4GHz Dongle Takılı (Kulaklık Uyku/Kapalı)";
            return d;
        }

        private static DateTime _lastCompxPollUtc = DateTime.MinValue;
        private static BatteryEntry _lastGoodCompx = null;
        private static int _cachedCompxHz = 0;
        private static string _cachedCompxName = "";

        private static BatteryEntry ReadCompxMouse(out int hzOut, out string detectedName)
        {
            hzOut = _cachedCompxHz;
            detectedName = _cachedCompxName;

            // Only throttle when we ALREADY have a good reading (60s RF-safe cache for 8000 Hz dongles!)
            if (_lastGoodCompx != null && _lastGoodCompx.Online && _lastGoodCompx.Percent > 0 && (DateTime.UtcNow - _lastCompxPollUtc).TotalSeconds < 60.0)
                return _lastGoodCompx;

            // Support ALL Compx / ATK / VXE / VGN / NK / Attack Shark / Darmoshark / GamePower 2.4GHz VIDs
            string[] compxVids = { "vid_3554", "vid_373b", "vid_25a7", "vid_248a" };
            List<string> paths = new List<string>();
            foreach (string vid in compxVids)
            {
                var found = Native.FindAllHidPaths(vid, "col05");
                if (found.Count == 0) found = Native.FindAllHidPaths(vid, "col04");
                paths.AddRange(found);
            }
            if (paths.Count == 0) { _lastGoodCompx = null; return null; }

            _lastCompxPollUtc = DateTime.UtcNow;
            paths.Sort((a, b) => string.CompareOrdinal(b, a));
            BatteryEntry best = new BatteryEntry { Name = "2.4GHz Gaming Mouse", Type = "2.4GHz Dongle" };

            foreach (string path in paths)
            {
                try
                {
                    using (SafeFileHandle h = Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero))
                    {
                        if (h.IsInvalid) continue;
                        string prod = GetHidProductName(h.DangerousGetHandle(), "2.4GHz Gaming Mouse");
                        if (string.IsNullOrEmpty(detectedName)) detectedName = prod;
                        best.Name = prod;
                        best.Manufacturer = GetHidMfgString(h.DangerousGetHandle());
                        best.SerialNumber = GetHidSerialString(h.DangerousGetHandle());
                        best.VidPid = ExtractVidPidFromPath(path);

                        using (FileStream fs = new FileStream(h, FileAccess.ReadWrite, 17, true))
                        {
                            byte[] pkt = new byte[17]; pkt[0] = 0x08; pkt[1] = 0x04;
                            int sum = 0; for (int i = 0; i <= 15; i++) sum += pkt[i];
                            pkt[16] = (byte)((0x55 - sum) & 0xFF);
                            fs.Write(pkt, 0, 17);
                            byte[] resp = new byte[17];
                            IAsyncResult ar = fs.BeginRead(resp, 0, 17, null, null);
                            if (ar.AsyncWaitHandle.WaitOne(400))
                            {
                                fs.EndRead(ar);
                                if (resp[0] == 0x08 && resp[1] == 0x04 && resp[6] > 0 && resp[6] <= 100)
                                {
                                    best.Online = true;
                                    best.Percent = resp[6];
                                    bool isWired = path.ToLowerInvariant().Contains("pid_fb36");
                                    best.Charging = (resp[7] != 0) || (isWired && resp[6] < 100);
                                    best.Mv = (resp[8] << 8) | resp[9];
                                    best.Type = best.Charging ? "USB Şarjda" : "2.4GHz Dongle";
                                    detectedName = prod;
                                }
                            }
                            byte[] p2 = new byte[17]; p2[0] = 0x08; p2[1] = 0x08; p2[4] = 0x00; p2[5] = 0x02;
                            int s2 = 0; for (int i = 0; i <= 15; i++) s2 += p2[i];
                            p2[16] = (byte)((0x55 - s2) & 0xFF);
                            fs.Write(p2, 0, 17);
                            byte[] r2 = new byte[17];
                            IAsyncResult ar2 = fs.BeginRead(r2, 0, 17, null, null);
                            if (ar2.AsyncWaitHandle.WaitOne(400))
                            {
                                fs.EndRead(ar2);
                                if (r2[0] == 0x08 && r2[1] == 0x08)
                                {
                                    byte pr = r2[6];
                                    if (pr == 0x40) hzOut = 8000; else if (pr == 0x20) hzOut = 4000;
                                    else if (pr == 0x10) hzOut = 2000; else if (pr == 0x01) hzOut = 1000;
                                    else if (pr == 0x02) hzOut = 500; else if (pr == 0x04) hzOut = 250; else if (pr == 0x08) hzOut = 125;
                                }
                            }
                        }
                    }
                }
                catch { }
                if (best.Online)
                {
                    _lastGoodCompx = best;
                    _cachedCompxHz = hzOut;
                    _cachedCompxName = detectedName;
                    return best;
                }
            }

            // Mouse is sleeping or busy — retain last known good battery % instead of flashing "Kapalı / Bağlı değil"!
            if (_lastGoodCompx != null) return _lastGoodCompx;
            best.Online = true;
            best.Percent = -1;
            best.Type = "2.4GHz Dongle Takılı (Fare Uyku Modunda — hareket ettir)";
            return best;
        }
    }
}
