using System;
using System.Collections.Generic;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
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

        private static readonly DEVPROPKEY DEVPKEY_NAME = new DEVPROPKEY { fmtid = new Guid("B725F130-47EF-101A-A5F1-02608C9EEBAC"), pid = 10 };
        private static readonly DEVPROPKEY DEVPKEY_FRIENDLY = new DEVPROPKEY { fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), pid = 14 };
        private static readonly DEVPROPKEY DEVPKEY_BUSDESC = new DEVPROPKEY { fmtid = new Guid("540B947E-8B40-45BC-A8A2-6A0B894CBDA2"), pid = 4 };
        private static readonly DEVPROPKEY DEVPKEY_BATTERY = new DEVPROPKEY { fmtid = new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), pid = 2 };
        private static readonly DEVPROPKEY DEVPKEY_CONNECTED = new DEVPROPKEY { fmtid = new Guid("83DA6326-97A6-4088-9453-A1923F573B29"), pid = 15 };

        public static List<BatteryEntry> ScanAll(out int compxHz, out string compxName)
        {
            compxHz = 0;
            compxName = "";
            List<BatteryEntry> results = new List<BatteryEntry>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1. Laptop / UPS Batteries (Win32_Battery)
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, EstimatedChargeRemaining, BatteryStatus FROM Win32_Battery"))
                {
                    foreach (ManagementObject b in s.Get())
                    {
                        if (b["EstimatedChargeRemaining"] == null) continue;
                        string nm = b["Name"] != null ? b["Name"].ToString().Trim() : "Laptop Pili";
                        int pct = Math.Max(0, Math.Min(100, Convert.ToInt32(b["EstimatedChargeRemaining"])));
                        bool chg = b["BatteryStatus"] != null && (Convert.ToInt32(b["BatteryStatus"]) == 2 || Convert.ToInt32(b["BatteryStatus"]) == 6);
                        results.Add(new BatteryEntry { Name = nm, Type = "Laptop / Sistem", Online = true, Percent = pct, Charging = chg });
                        seen.Add(nm);
                    }
                }
            }
            catch { }

            // 2. HyperX 2.4GHz Wireless Headsets (VID 03F0 / 0951)
            BatteryEntry hx = ReadHyperX();
            if (hx != null) { results.Add(hx); seen.Add(hx.Name); }

            // 3. Compx 2.4GHz Gaming Mice Family (VID 3554 — GamePower / ATK / VXE / Attack Shark / Darmoshark / Zaopin)
            BatteryEntry cx = ReadCompxMouse(out compxHz, out compxName);
            if (cx != null) { results.Add(cx); seen.Add(cx.Name); }

            // 4. Universal Windows Bluetooth (Classic + BLE) & PnP Battery Devices
            ScanBluetoothAndPnpBatteries(results, seen);

            // 5. Universal 2.4GHz Wireless Dongles & USB Audio Headsets
            ScanUniversalWirelessAndAudioDongles(results, seen);

            // 6. ALL Connected USB/Wireless Mice, Keyboards & Headsets (so EVERY brand/model is recognized and shown!)
            ScanAllConnectedPeripherals(results, seen);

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
                // Walk up to parent Bluetooth device node to get real headset name (e.g. "Havit Fuxi-H3", "AirPods", "JBL")!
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

        private static void ScanBluetoothAndPnpBatteries(List<BatteryEntry> results, HashSet<string> seen)
        {
            const uint DIGCF_PRESENT = 0x02;
            const uint DIGCF_ALLCLASSES = 0x04;

            // Pass A: ANY PnP device exposing DEVPKEY_Device_BatteryLevel (Bluetooth HFP/BLE headsets like Havit Fuxi-H3, mice, keyboards, gamepads)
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
                        if (seen.Contains(name)) continue;
                        seen.Add(name);
                        results.Add(new BatteryEntry { Name = name, Type = "Bluetooth (Pil Raporlu)", Online = true, Percent = pct });
                    }
                }
                catch { }
                finally { SetupDiDestroyDeviceInfoList(hSet); }
            }

            // Pass B: Connected Bluetooth devices that don't report battery %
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
                        if (seen.Contains(name)) continue;
                        seen.Add(name);
                        results.Add(new BatteryEntry { Name = name, Type = "Bluetooth (Bağlı)", Online = true, Percent = -1 });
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
                if (sl.Contains(low) || low.Contains(sl)) return true;
            }
            return false;
        }

        private static void ScanUniversalWirelessAndAudioDongles(List<BatteryEntry> results, HashSet<string> seen)
        {
            // 1) Scan ALL USB HID devices whose product name indicates a wireless dongle/headset/brand (Aula, Havit, Logitech, Razer, SteelSeries, Corsair, ASUS, etc.)
            List<string> allHid = Native.FindAllHidPaths("", "");
            HashSet<string> checkedVidPid = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in allHid)
            {
                try
                {
                    string pl = path.ToLowerInvariant();
                    if (!pl.Contains("vid_")) continue;
                    // Skip already handled HyperX (03f0:0995) and Compx (3554)
                    if (pl.Contains("vid_03f0&pid_0995") || pl.Contains("vid_3554")) continue;

                    int vi = pl.IndexOf("vid_");
                    string vp = (vi >= 0 && vi + 17 <= pl.Length) ? pl.Substring(vi, 17) : pl;
                    if (checkedVidPid.Contains(vp)) continue;

                    using (SafeFileHandle h = Native.CreateFile(path, 0, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero))
                    {
                        if (h.IsInvalid) continue;
                        string prod = GetHidProductName(h.DangerousGetHandle(), "");
                        if (string.IsNullOrEmpty(prod) || prod.Length < 3) continue;
                        checkedVidPid.Add(vp);

                        string low = prod.ToLowerInvariant();
                        bool isWireless = low.Contains("wireless") || low.Contains("dongle") || low.Contains("receiver")
                            || low.Contains("2.4g") || low.Contains("lightspeed") || low.Contains("slipstream")
                            || low.Contains("hyperspeed") || low.Contains("aula") || low.Contains("headset")
                            || low.Contains("gaming audio") || low.Contains("earphone") || low.Contains("kulaklık");
                        if (isWireless && !IsAlreadySeenFuzzy(seen, prod))
                        {
                            seen.Add(prod);
                            string devType = (low.Contains("headset") || low.Contains("audio") || low.Contains("aula"))
                                ? "2.4GHz / USB Kulaklık (Ses sekmesinden ayarla)"
                                : "2.4GHz Kablosuz Dongle";
                            results.Add(new BatteryEntry { Name = prod, Type = devType, Online = true, Percent = -1 });
                        }
                    }
                }
                catch { }
            }

            // 2) Also check ALL active Audio Playback devices (USB/2.4GHz/3.5mm Headsets & Speakers — catches Razer BlackShark, Havit Fuxi H3, Aula, Realtek Headphones, etc.!)
            try
            {
                List<AudioEndpointInfo> eps = AudioControl.GetEndpoints(false);
                foreach (var ep in eps)
                {
                    string low = ep.Name.ToLowerInvariant();
                    if (low.Contains("nvidia high definition") || low.Contains("amd high definition") || low.Contains("displayport") || low.Contains("hdmi") || low.Contains("dummy output") || low.Contains("voicemod") || low.Contains("vb-audio") || low.Contains("steam streaming"))
                        continue;
                    if (IsAlreadySeenFuzzy(seen, ep.Name)) continue;

                    bool isHeadset = low.Contains("headset") || low.Contains("headphone") || low.Contains("kulaklık")
                        || low.Contains("aula") || low.Contains("fuxi") || low.Contains("havit") || low.Contains("razer")
                        || low.Contains("blackshark") || low.Contains("thx") || low.Contains("hyperx")
                        || low.Contains("steelseries") || low.Contains("logitech") || low.Contains("corsair") || low.Contains("jbl");
                    bool is24g = low.Contains("2.4g") || low.Contains("wireless") || low.Contains("dongle") || low.Contains("fuxi") || low.Contains("aula");

                    seen.Add(ep.Name);
                    string devType = is24g
                        ? "2.4GHz Kulaklık (Pil % için BT modunu kullan • Ses/EQ hazır)"
                        : (isHeadset ? "Kulaklık / Ses (Bağlı • Ses & EQ hazır)" : "Hoparlör / Ses Çıkışı (Bağlı)");
                    results.Add(new BatteryEntry
                    {
                        Name = ep.Name,
                        Type = devType,
                        Online = true,
                        Percent = -1
                    });
                }
            }
            catch { }
        }

        private static void ScanAllConnectedPeripherals(List<BatteryEntry> results, HashSet<string> seen)
        {
            // 1) Scan ALL USB HID devices that have a real manufacturer/product string (Keyboards, Mice, Headsets, Controllers)
            List<string> allHid = Native.FindAllHidPaths("", "");
            HashSet<string> checkedVidPid = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in allHid)
            {
                try
                {
                    string pl = path.ToLowerInvariant();
                    if (!pl.Contains("vid_")) continue;
                    int vi = pl.IndexOf("vid_");
                    string vp = (vi >= 0 && vi + 17 <= pl.Length) ? pl.Substring(vi, 17) : pl;
                    if (checkedVidPid.Contains(vp)) continue;

                    using (SafeFileHandle h = Native.CreateFile(path, 0, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero))
                    {
                        if (h.IsInvalid) continue;
                        string prod = GetHidProductName(h.DangerousGetHandle(), "");
                        if (string.IsNullOrEmpty(prod) || prod.Length < 3) continue;
                        checkedVidPid.Add(vp);

                        string low = prod.ToLowerInvariant();
                        // Skip internal motherboard/laptop RGB/EC controllers & generic unnamed HID placeholders
                        if (low.Contains("mystic light") || low.Contains("aura led") || low.Contains("ite device") || low.Contains("usb hub") || low.Contains("hid-compliant") || low.Contains("system controller") || low.Contains("vendor-defined") || low == "usb keyboard" || low == "usb mouse" || low == "usb gaming mouse" || low == "gaming mouse" || low == "usb optical mouse")
                            continue;
                        if (IsAlreadySeenFuzzy(seen, prod)) continue;

                        string cat = "Bağlı Aygıt (USB / HID)";
                        if (low.Contains("keyboard") || low.Contains("klavye") || low.Contains("he80") || low.Contains("tirus") || low.Contains("wooting") || low.Contains("keychron") || low.Contains("akko") || low.Contains("apex") || low.Contains("huntsman") || low.Contains("blackwidow") || low.Contains("k70") || low.Contains("k100") || low.Contains("alloy") || low.Contains("f75") || low.Contains("f99"))
                            cat = "Klavye (Bağlı)";
                        else if (low.Contains("mouse") || low.Contains("fare") || low.Contains("superlight") || low.Contains("deathadder") || low.Contains("viper") || low.Contains("basilisk") || low.Contains("aerox") || low.Contains("rival") || low.Contains("flow pro") || low.Contains("model o") || low.Contains("pulsefire") || low.Contains("g502") || low.Contains("g305") || low.Contains("g pro"))
                            cat = "Mouse (Bağlı)";
                        else if (low.Contains("headset") || low.Contains("headphone") || low.Contains("audio") || low.Contains("kulaklık") || low.Contains("cloud") || low.Contains("arctis") || low.Contains("kraken") || low.Contains("blackshark") || low.Contains("barracuda") || low.Contains("virtuoso") || low.Contains("hs80") || low.Contains("quantum") || low.Contains("mic"))
                            cat = "Kulaklık / Ses (Bağlı)";

                        seen.Add(prod);
                        results.Add(new BatteryEntry { Name = prod, Type = cat, Online = true, Percent = -1 });
                    }
                }
                catch { }
            }

            // 2) Also include ALL active Audio Playback headsets/speakers (except raw HDMI/DP monitors)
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
                    string audioCat = (low.Contains("headset") || low.Contains("headphone") || low.Contains("kulaklık") || low.Contains("cloud") || low.Contains("aula"))
                        ? "Kulaklık (Bağlı)"
                        : "Hoparlör / Ses Çıkışı (Bağlı)";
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

        private static BatteryEntry ReadHyperX()
        {
            string path = Native.FindHidPath("vid_03f0", "pid_0995", "col02");
            if (string.IsNullOrEmpty(path)) path = Native.FindHidPath("vid_03f0", "pid_0795", "col02");
            if (string.IsNullOrEmpty(path)) path = Native.FindHidPath("vid_03f0", "mi_03", "col02");
            if (string.IsNullOrEmpty(path)) return null;

            bool wiredUsbCharging = !string.IsNullOrEmpty(Native.FindHidPath("vid_03f0", "pid_0795", ""));
            BatteryEntry d = new BatteryEntry { Name = "HyperX Wireless", Type = wiredUsbCharging ? "USB Şarjda (Kulaklık)" : "2.4GHz Dongle (Kulaklık)" };
            try
            {
                using (SafeFileHandle h = Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero))
                {
                    if (h.IsInvalid) return d;
                    d.Name = GetHidProductName(h.DangerousGetHandle(), "HyperX Wireless");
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
                            }
                        }
                    }
                }
            }
            catch { }
            return d;
        }

        private static DateTime _lastCompxPollUtc = DateTime.MinValue;
        private static BatteryEntry _cachedCompxEntry = null;
        private static int _cachedCompxHz = 0;
        private static string _cachedCompxName = "";

        private static BatteryEntry ReadCompxMouse(out int hzOut, out string detectedName)
        {
            // Throttle Compx 8K dongle HID queries to at most once every 60s (prevents RF polling interference on 8000 Hz wireless dongles!)
            if (_cachedCompxEntry != null && (DateTime.UtcNow - _lastCompxPollUtc).TotalSeconds < 60.0)
            {
                hzOut = _cachedCompxHz;
                detectedName = _cachedCompxName;
                return _cachedCompxEntry;
            }
            _lastCompxPollUtc = DateTime.UtcNow;
            hzOut = 0;
            detectedName = "";
            // Support ALL Compx / ATK / VXE / VGN / NK / Attack Shark / Darmoshark / GamePower 2.4GHz VIDs
            string[] compxVids = { "vid_3554", "vid_373b", "vid_25a7", "vid_248a" };
            List<string> paths = new List<string>();
            foreach (string vid in compxVids)
            {
                var found = Native.FindAllHidPaths(vid, "col05");
                if (found.Count == 0) found = Native.FindAllHidPaths(vid, "col04");
                paths.AddRange(found);
            }
            if (paths.Count == 0) return null;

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
                if (best.Online) return best;
            }
            _cachedCompxEntry = best;
            _cachedCompxHz = hzOut;
            _cachedCompxName = detectedName;
            return best;
        }
    }
}
