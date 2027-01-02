using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32.SafeHandles;
using WinForms = System.Windows.Forms;
using MediaColor = System.Windows.Media.Color;
using MediaBrush = System.Windows.Media.SolidColorBrush;
using MediaBrushes = System.Windows.Media.Brushes;

namespace SistemMonitoru
{
    #region Native HID & Memory
    internal static class Native
    {
        public const uint GENERIC_READ = 0x80000000;
        public const uint GENERIC_WRITE = 0x40000000;
        public const uint FILE_SHARE_READ = 0x00000001;
        public const uint FILE_SHARE_WRITE = 0x00000002;
        public const uint OPEN_EXISTING = 3;
        public const uint FILE_FLAG_OVERLAPPED = 0x40000000;

        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid InterfaceClassGuid; public int Flags; public IntPtr Reserved; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct SP_DEVICE_INTERFACE_DETAIL_DATA { public int cbSize; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 512)] public string DevicePath; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MEMORYSTATUSEX
        {
            public uint dwLength, dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }

        [DllImport("hid.dll")] public static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_SetFeature(IntPtr hDevice, byte[] lpReportBuffer, int ReportBufferLength);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_GetFeature(IntPtr hDevice, byte[] lpReportBuffer, int ReportBufferLength);
        [DllImport("setupapi.dll", CharSet = CharSet.Auto)] public static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr hw, int f);
        [DllImport("setupapi.dll", CharSet = CharSet.Auto)] public static extern bool SetupDiEnumDeviceInterfaces(IntPtr d, IntPtr dd, ref Guid g, int i, ref SP_DEVICE_INTERFACE_DATA ifd);
        [DllImport("setupapi.dll", CharSet = CharSet.Auto)] public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr d, ref SP_DEVICE_INTERFACE_DATA ifd, ref SP_DEVICE_INTERFACE_DETAIL_DATA det, int sz, out int req, IntPtr dd);
        [DllImport("setupapi.dll", CharSet = CharSet.Auto)] public static extern bool SetupDiDestroyDeviceInfoList(IntPtr d);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)] public static extern SafeFileHandle CreateFile(string fn, uint acc, uint shr, IntPtr sa, uint cd, uint fl, IntPtr t);
        [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool DestroyIcon(IntPtr hIcon);
        [DllImport("dwmapi.dll", PreserveSig = true)] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        public const int WM_HOTKEY = 0x0312;
        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;

        // Foreground-only Raw Input (WM_INPUT, dwFlags=0 -> standard game input API, zero hooks!)
        public const int WM_INPUT = 0x00FF;
        public const uint RID_INPUT = 0x10000003;
        public const uint RIM_TYPEMOUSE = 0;
        public const uint RIM_TYPEKEYBOARD = 1;

        [StructLayout(LayoutKind.Sequential)]
        public struct RAWINPUTDEVICE { public ushort usUsagePage, usUsage; public uint dwFlags; public IntPtr hwndTarget; }

        [StructLayout(LayoutKind.Sequential)]
        public struct RAWINPUTHEADER { public uint dwType, dwSize; public IntPtr hDevice, wParam; }

        [StructLayout(LayoutKind.Sequential)]
        public struct RAWMOUSE { public ushort usFlags; public uint ulButtons; public uint ulRawButtons; public int lLastX, lLastY; public uint ulExtraInformation; }

        [StructLayout(LayoutKind.Sequential)]
        public struct RAWKEYBOARD { public ushort MakeCode, Flags, Reserved, VKey; public uint Message, ExtraInformation; }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] pRawInputDevices, uint uiNumDevices, uint cbSize);

        [DllImport("user32.dll")]
        public static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, IntPtr pData, ref uint pcbSize, uint cbSizeHeader);

        public static string FindHidPath(string m1, string m2, string m3)
        {
            List<string> all = FindAllHidPaths(m1, m2);
            foreach (string p in all)
                if (string.IsNullOrEmpty(m3) || p.ToLowerInvariant().Contains(m3)) return p;
            return null;
        }

        public static List<string> FindAllHidPaths(string m1, string m2)
        {
            List<string> list = new List<string>();
            Guid g; HidD_GetHidGuid(out g);
            IntPtr di = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);
            if (di == IntPtr.Zero || di == new IntPtr(-1)) return list;
            try
            {
                int idx = 0; SP_DEVICE_INTERFACE_DATA ifd = new SP_DEVICE_INTERFACE_DATA(); ifd.cbSize = Marshal.SizeOf(ifd);
                while (SetupDiEnumDeviceInterfaces(di, IntPtr.Zero, ref g, idx++, ref ifd))
                {
                    SP_DEVICE_INTERFACE_DETAIL_DATA det = new SP_DEVICE_INTERFACE_DETAIL_DATA();
                    det.cbSize = (IntPtr.Size == 8) ? 8 : (4 + Marshal.SystemDefaultCharSize);
                    int req;
                    if (SetupDiGetDeviceInterfaceDetail(di, ref ifd, ref det, Marshal.SizeOf(det), out req, IntPtr.Zero))
                    {
                        string p = det.DevicePath.ToLowerInvariant();
                        if ((string.IsNullOrEmpty(m1) || p.Contains(m1)) && (string.IsNullOrEmpty(m2) || p.Contains(m2)))
                            list.Add(det.DevicePath);
                    }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(di); }
            return list;
        }
    }
    #endregion

    #region Unified LibreHardwareMonitor v0.9.6 + Wireless Battery Engine
    internal class TempEntry { public string Name; public double Temp; }
    internal class FanEntry { public string Id, Name; public double Rpm; public double Pct; public IControl Control; }
    internal class BatteryEntry { public string Name, Type, Manufacturer, SerialNumber, MacAddress, VidPid; public bool Online, Charging; public int Percent, Mv; }

    internal class Snapshot
    {
        public string CpuName = "İşlemci", GpuName = "Ekran Kartı", MoboName = "Anakart";
        public double CpuTemp = -1, CpuLoad = 0, CpuClockMhz = 0, CpuPower = 0;
        public List<string> CpuCoreClocks = new List<string>();
        public double GpuTemp = 0, GpuHotSpot = -1, GpuMemTemp = -1, GpuLoad = 0, GpuClockMhz = 0, GpuMemClockMhz = 0, GpuVramUsedMb = 0, GpuVramTotalMb = 0, GpuPower = 0;
        public bool HasDiscreteGpu = false;
        public double RamUsed = 0, RamTotal = 16;
        public List<double> RamTemps = new List<double>();
        public int HwKbHz = 0, HwMsHz = 0;
        public bool HasSuperIo = false;
        public string SensorSource = "PawnIO / LibreHardwareMonitor";
        public List<TempEntry> MoboTemps = new List<TempEntry>();
        public List<TempEntry> DiskTemps = new List<TempEntry>();
        public List<FanEntry> Fans = new List<FanEntry>();
        public List<BatteryEntry> Batteries = new List<BatteryEntry>();
        public List<MonitorDisplayInfo> Monitors = new List<MonitorDisplayInfo>();
    }

    internal class HardwareEngine
    {
        private Computer Comp;
        private readonly object LockObj = new object();
        private readonly object FanStateLock = new object();
        private readonly Dictionary<string, IControl> ControlMap = new Dictionary<string, IControl>();
        private readonly Dictionary<string, float> LockedFanTargets = new Dictionary<string, float>();
        private readonly Dictionary<string, int> FanWriteVersion = new Dictionary<string, int>();
        private List<TempEntry> CachedDiskTemps = new List<TempEntry>();
        private int TickCount = 0;
        private List<BatteryEntry> CachedBatts = new List<BatteryEntry>();
        private List<MonitorDisplayInfo> CachedMonitors = new List<MonitorDisplayInfo>();
        private int CachedKbHz = 0, CachedMsHz = 0;
        private int MissingSensorStreak = 0;
        private int ReopenAttempts = 0;
        private DateTime LastReopenUtc = DateTime.MinValue;
        private PerformanceCounter CpuPerfFallback;
        private string CachedRegistryCpuName = "";
        private int NvSmiTick = 0;

        public HardwareEngine()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", false))
                    if (k != null && k.GetValue("ProcessorNameString") != null)
                        CachedRegistryCpuName = k.GetValue("ProcessorNameString").ToString().Trim();
            }
            catch { }
            try
            {
                CpuPerfFallback = new PerformanceCounter("Processor", "% Processor Time", "_Total");
                CpuPerfFallback.NextValue();
            }
            catch { CpuPerfFallback = null; }
            OpenComputerInternal();
        }

        private void OpenComputerInternal()
        {
            try { if (Comp != null) Comp.Close(); } catch { }
            ControlMap.Clear();
            Comp = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMotherboardEnabled = true,
                IsMemoryEnabled = true,
                IsStorageEnabled = true,
                IsControllerEnabled = true
            };
            try { Comp.Open(); } catch { }
        }

        public void TriggerBootRetryIfNeeded()
        {
            lock (LockObj)
            {
                ReopenAttempts = 0;
                MissingSensorStreak = 2;
                LastReopenUtc = DateTime.MinValue;
            }
        }

        public void Close()
        {
            lock (LockObj)
            {
                try
                {
                    Dictionary<string, float> toRestore;
                    lock (FanStateLock) { toRestore = new Dictionary<string, float>(LockedFanTargets); LockedFanTargets.Clear(); }
                    // Only restore fans the user actually modified during this session (never touch untouched BIOS fans!)
                    foreach (var kv in toRestore)
                    {
                        IControl ctrl;
                        if (ControlMap.TryGetValue(kv.Key, out ctrl) && ctrl != null)
                        {
                            try { ctrl.SetDefault(); } catch { }
                        }
                    }
                    Comp.Close();
                }
                catch { }
            }
        }

        public bool TryGetLockedTarget(string id, out float pct)
        {
            lock (FanStateLock)
            {
                return LockedFanTargets.TryGetValue(id, out pct);
            }
        }

        public void SetFanPercentAsync(string id, float pct)
        {
            float v = Math.Max(0f, Math.Min(100f, pct));
            int myVer;
            lock (FanStateLock)
            {
                float existing;
                if (LockedFanTargets.TryGetValue(id, out existing) && Math.Abs(existing - v) < 0.5f)
                    return; // Already targeting this exact % — don't re-send SetSoftware() or NCT6687D resets ramp!
                LockedFanTargets[id] = v;
                int cur; FanWriteVersion.TryGetValue(id, out cur);
                myVer = cur + 1;
                FanWriteVersion[id] = myVer;
            }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                lock (LockObj)
                {
                    lock (FanStateLock)
                    {
                        int latest;
                        if (!FanWriteVersion.TryGetValue(id, out latest) || latest != myVer) return;
                    }
                    IControl ctrl;
                    if (ControlMap.TryGetValue(id, out ctrl) && ctrl != null)
                    {
                        try { ctrl.SetSoftware(v); } catch { }
                    }
                }
            });
        }

        public void SetFanAuto(string id)
        {
            int myVer;
            lock (FanStateLock)
            {
                LockedFanTargets.Remove(id);
                int cur; FanWriteVersion.TryGetValue(id, out cur);
                myVer = cur + 1;
                FanWriteVersion[id] = myVer;
            }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                lock (LockObj)
                {
                    lock (FanStateLock)
                    {
                        int latest;
                        if (!FanWriteVersion.TryGetValue(id, out latest) || latest != myVer) return;
                    }
                    IControl ctrl;
                    if (ControlMap.TryGetValue(id, out ctrl) && ctrl != null)
                    {
                        try { ctrl.SetDefault(); } catch { }
                    }
                }
            });
        }

        public void SetAllFansAuto()
        {
            lock (FanStateLock) { LockedFanTargets.Clear(); FanWriteVersion.Clear(); }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                lock (LockObj)
                {
                    foreach (var kv in ControlMap) { try { kv.Value.SetDefault(); } catch { } }
                }
            });
        }

        public void SetAllFansPercent(float pct)
        {
            float v = Math.Max(0f, Math.Min(100f, pct));
            ThreadPool.QueueUserWorkItem(_ =>
            {
                lock (LockObj)
                {
                    foreach (var kv in ControlMap)
                    {
                        bool same;
                        lock (FanStateLock)
                        {
                            float existing;
                            same = LockedFanTargets.TryGetValue(kv.Key, out existing) && Math.Abs(existing - v) < 0.5f;
                            if (!same) LockedFanTargets[kv.Key] = v;
                        }
                        if (!same) { try { kv.Value.SetSoftware(v); } catch { } }
                    }
                }
            });
        }

        public Snapshot Sample(bool forceBatts)
        {
            Snapshot s = new Snapshot();
            lock (LockObj)
            {
                // RAM via GlobalMemoryStatusEx
                try
                {
                    Native.MEMORYSTATUSEX mem = new Native.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(Native.MEMORYSTATUSEX)) };
                    if (Native.GlobalMemoryStatusEx(ref mem))
                    {
                        s.RamTotal = Math.Round(mem.ullTotalPhys / 1073741824.0, 1);
                        s.RamUsed = Math.Round((mem.ullTotalPhys - mem.ullAvailPhys) / 1073741824.0, 1);
                    }
                }
                catch { }

                Dictionary<string, double> rpmMap = new Dictionary<string, double>();
                Dictionary<string, string> rpmNameMap = new Dictionary<string, string>();
                Dictionary<string, ISensor> ctrlSensors = new Dictionary<string, ISensor>();

                // Pre-detect discrete GPU BEFORE processing sensors so iGPU (e.g. AMD Radeon(TM) Graphics on Ryzen) NEVER pollutes dGPU values!
                foreach (IHardware hwCheck in Comp.Hardware)
                {
                    if (IsGpuHardware(hwCheck) && !IsIntegratedGpu(hwCheck))
                    {
                        s.HasDiscreteGpu = true;
                        break;
                    }
                }

                bool refreshSlowStorage = forceBatts || CachedDiskTemps.Count == 0 || (TickCount % 6 == 0);
                foreach (IHardware hw in Comp.Hardware)
                {
                    // SATA/NVMe SMART queries take 150-300ms each; refresh them every ~6 ticks so CPU/GPU/Fans update in <15ms (ZERO lag!)
                    if (hw.HardwareType == HardwareType.Storage && !refreshSlowStorage) continue;
                    try { hw.Update(); } catch { continue; }
                    ProcessHardware(hw, s, rpmMap, rpmNameMap, ctrlSensors);
                    foreach (IHardware sub in hw.SubHardware)
                    {
                        try { sub.Update(); } catch { continue; }
                        if (hw.HardwareType == HardwareType.Motherboard) s.HasSuperIo = true;
                        ProcessHardware(sub, s, rpmMap, rpmNameMap, ctrlSensors);
                    }
                }
                if (refreshSlowStorage)
                {
                    if (s.DiskTemps.Count == 0) ReadWmiDiskTempsFallback(s.DiskTemps);
                    CachedDiskTemps = new List<TempEntry>(s.DiskTemps);
                }
                else
                {
                    s.DiskTemps = new List<TempEntry>(CachedDiskTemps);
                }

                // Universal WMI Fallback if LibreHardwareMonitor couldn't read CPU temp
                if (s.CpuTemp < 0) s.CpuTemp = ReadWmiCpuTempFallback();

                // Universal CPU Name & Load fallback (guarantees NO user on ANY PC ever sees "0% • İşlemci"!)
                if ((string.IsNullOrEmpty(s.CpuName) || s.CpuName == "İşlemci") && !string.IsNullOrEmpty(CachedRegistryCpuName))
                    s.CpuName = CachedRegistryCpuName;
                if (s.CpuLoad <= 0 && CpuPerfFallback != null)
                {
                    try { double lv = Math.Round(CpuPerfFallback.NextValue(), 1); if (lv >= 0 && lv <= 100) s.CpuLoad = lv; } catch { }
                }

                // Universal NVIDIA nvidia-smi fallback (guarantees RTX 20/30/40/50 GPU readings work even if LHM driver misses a new GPU!)
                if (s.GpuTemp <= 0 && s.GpuLoad <= 0 && (++NvSmiTick % 3 == 1))
                {
                    TryReadNvidiaSmiFallback(s);
                }

                // Auto-healing boot sensor recovery: if Windows auto-started the app before PawnIO / GPU / SuperIO drivers finished loading,
                // automatically reopen LibreHardwareMonitor so CPU/GPU/RAM/Fan readings NEVER stay stuck at --° / 0° / 0W!
                bool coreMissing = (s.CpuTemp <= 0 && s.GpuTemp <= 0)
                    || (s.CpuTemp <= 0 && (string.IsNullOrEmpty(s.CpuName) || s.CpuName == "İşlemci"))
                    || (!s.HasSuperIo && s.Fans.Count == 0 && ReopenAttempts < 4);
                if (coreMissing)
                {
                    MissingSensorStreak++;
                    if (MissingSensorStreak >= 2 && ReopenAttempts < 8 && (DateTime.UtcNow - LastReopenUtc).TotalSeconds >= 6.0)
                    {
                        ReopenAttempts++;
                        LastReopenUtc = DateTime.UtcNow;
                        MissingSensorStreak = 0;
                        OpenComputerInternal();
                        // Re-read immediately on fresh handles
                        foreach (IHardware hw in Comp.Hardware)
                        {
                            if (hw.HardwareType == HardwareType.Storage) continue;
                            try { hw.Update(); } catch { continue; }
                            ProcessHardware(hw, s, rpmMap, rpmNameMap, ctrlSensors);
                            foreach (IHardware sub in hw.SubHardware)
                            {
                                try { sub.Update(); } catch { continue; }
                                if (hw.HardwareType == HardwareType.Motherboard) s.HasSuperIo = true;
                                ProcessHardware(sub, s, rpmMap, rpmNameMap, ctrlSensors);
                            }
                        }
                        if (s.CpuTemp < 0) s.CpuTemp = ReadWmiCpuTempFallback();
                    }
                }
                else
                {
                    MissingSensorStreak = 0;
                }

                // Optional HWiNFO64 Shared Memory Sync (if HWiNFO64 is running with Shared Memory enabled, pull exact calibrated values!)
                var hwReadings = HwInfoReader.ReadAll();
                if (hwReadings.Count > 0)
                {
                    s.SensorSource = "HWiNFO64 Shared Memory ✓ (" + hwReadings.Count + " sensör)";
                    foreach (var r in hwReadings)
                    {
                        string rl = r.Label.ToLowerInvariant();
                        if (r.Type == 1 && r.Value > 5 && r.Value < 125) // Temp
                        {
                            if (rl.Contains("cpu (tctl/tdie)") || rl.Contains("cpu package")) s.CpuTemp = Math.Round(r.Value, 1);
                            else if (rl == "gpu temperature") s.GpuTemp = Math.Round(r.Value, 1);
                            else if (rl.Contains("gpu hot spot")) s.GpuHotSpot = Math.Round(r.Value, 1);
                            else if (rl.Contains("gpu memory junction")) s.GpuMemTemp = Math.Round(r.Value, 1);
                        }
                        else if (r.Type == 5 && r.Value > 0 && (rl == "cpu package power" || rl == "cpu package" || rl.Contains("cpu package power"))) s.CpuPower = Math.Round(r.Value, 1);
                        else if (r.Type == 5 && r.Value > 0 && (rl == "gpu power" || rl == "gpu package power" || rl.Contains("gpu total power") || (rl.Contains("gpu power") && !rl.Contains("rail") && !rl.Contains("limit") && s.GpuPower <= 0))) s.GpuPower = Math.Round(r.Value, 1);
                    }
                }
                else
                {
                    s.SensorSource = s.HasSuperIo ? "PawnIO / LibreHardwareMonitor ✓" : "Windows / GPU Sensörleri (HWiNFO64 veya PawnIO bekleniyor)";
                }

                // Pair Fan Controls to Fan RPMs by (HardwareIdentifier + Sensor.Index) so ASUS/Gigabyte/MSI/ASRock/Laptops ALL get working sliders!
                HashSet<string> addedKeys = new HashSet<string>();
                int spinningCtrlCount = 0;
                foreach (var kv in ctrlSensors)
                {
                    double rpm = rpmMap.ContainsKey(kv.Key) ? rpmMap[kv.Key] : -1;
                    if (rpm > 0 || kv.Key.ToLowerInvariant().Contains("gpu")) spinningCtrlCount++;
                }

                foreach (var kv in ctrlSensors)
                {
                    string key = kv.Key;
                    ISensor cs = kv.Value;
                    string id = cs.Identifier.ToString();
                    if (cs.Control != null) ControlMap[id] = cs.Control;

                    // GPU fans only: maintain manual lock if driver drifts >= 3%.
                    // Motherboard SuperIO fans (NCT6687D): NEVER re-send SetSoftware() in poll loop (re-sending resets hardware ramp to 0% and causes exhaust fan start-stop!).
                    bool isGpu = key.ToLowerInvariant().Contains("gpu");
                    float targetPct;
                    bool isLocked;
                    lock (FanStateLock) { isLocked = LockedFanTargets.TryGetValue(id, out targetPct); }
                    double curPctVal = cs.Value.HasValue ? cs.Value.Value : -1;
                    if (isGpu && cs.Control != null && isLocked && curPctVal >= 0 && Math.Abs(curPctVal - targetPct) >= 3.0)
                    {
                        try { cs.Control.SetSoftware(targetPct); } catch { }
                    }

                    double rpm = rpmMap.ContainsKey(key) ? rpmMap[key] : -1;
                    string dispName = rpmNameMap.ContainsKey(key) ? rpmNameMap[key] : cs.Name;
                    string dnLow = dispName.ToLowerInvariant();
                    bool isPrimaryHeader = dnLow.Contains("cpu") || dnLow.Contains("system fan #1") || dnLow.Contains("system fan #2") || dnLow.Contains("chassis") || dnLow.Contains("sys_fan1") || dnLow.Contains("sys_fan2");
                    // Always show spinning fans, GPUs, and primary CPU/System #1-#2 headers (so exhaust fan is NEVER hidden even while ramping up from 0 RPM!)
                    if (!isGpu && !isPrimaryHeader && rpm <= 0 && spinningCtrlCount > 0 && !ShowAllFanChannels) continue;
                    s.Fans.Add(new FanEntry
                    {
                        Id = id, Name = dispName,
                        Rpm = rpm > 0 ? Math.Round(rpm, 0) : 0,
                        Pct = cs.Value.HasValue ? Math.Round(cs.Value.Value, 0) : 0,
                        Control = cs.Control
                    });
                    addedKeys.Add(key);
                }
                foreach (var kv in rpmMap)
                {
                    if (!addedKeys.Contains(kv.Key) && kv.Value > 0)
                    {
                        string nm = rpmNameMap.ContainsKey(kv.Key) ? rpmNameMap[kv.Key] : kv.Key;
                        s.Fans.Add(new FanEntry { Id = kv.Key, Name = nm, Rpm = Math.Round(kv.Value, 0), Pct = -1, Control = null });
                    }
                }
            }

            if (forceBatts || CachedBatts.Count == 0 || (++TickCount % 30 == 0))
            {
                int msHz; string msName;
                CachedBatts = UniversalBatteryScanner.ScanAll(out msHz, out msName);
                if (forceBatts || CachedMonitors.Count == 0 || (TickCount % 60 == 0))
                    CachedMonitors = MonitorScanner.ScanMonitors();
                if (msHz > 0) CachedMsHz = msHz;
                if (forceBatts || CachedKbHz == 0)
                {
                    int kbHz = ReadTirusHz();
                    if (kbHz > 0) CachedKbHz = kbHz;
                }
            }
            s.Batteries = CachedBatts;
            s.Monitors = CachedMonitors;
            s.HwKbHz = CachedKbHz;
            s.HwMsHz = CachedMsHz;
            return s;
        }

        public volatile bool ShowAllFanChannels = false;

        private static double ReadWmiCpuTempFallback()
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        if (o["CurrentTemperature"] == null) continue;
                        double c = (Convert.ToDouble(o["CurrentTemperature"]) - 2732.0) / 10.0;
                        if (c > 10 && c < 120) return Math.Round(c, 1);
                    }
                }
            }
            catch { }
            return -1;
        }

        private static void TryReadNvidiaSmiFallback(Snapshot s)
        {
            try
            {
                string smi = @"C:\Windows\System32\nvidia-smi.exe";
                if (!File.Exists(smi)) smi = @"C:\Program Files\NVIDIA Corporation\NVSMI\nvidia-smi.exe";
                if (!File.Exists(smi)) return;
                ProcessStartInfo psi = new ProcessStartInfo(smi, "--query-gpu=name,temperature.gpu,utilization.gpu,power.draw,memory.used,memory.total --format=csv,noheader,nounits")
                { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return;
                    string line = p.StandardOutput.ReadLine();
                    p.WaitForExit(1500);
                    if (string.IsNullOrEmpty(line)) return;
                    string[] parts = line.Split(',');
                    if (parts.Length >= 6)
                    {
                        if (string.IsNullOrEmpty(s.GpuName) || s.GpuName == "Ekran Kartı") s.GpuName = parts[0].Trim();
                        double v;
                        if (double.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out v) && v > 0) s.GpuTemp = Math.Round(v, 1);
                        if (double.TryParse(parts[2].Trim(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out v) && v >= 0) s.GpuLoad = Math.Round(v, 1);
                        if (double.TryParse(parts[3].Trim(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out v) && v > 0) s.GpuPower = Math.Round(v, 1);
                        if (double.TryParse(parts[4].Trim(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out v) && v > 0) s.GpuVramUsedMb = Math.Round(v, 0);
                        if (double.TryParse(parts[5].Trim(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out v) && v > 0) s.GpuVramTotalMb = Math.Round(v, 0);
                    }
                }
            }
            catch { }
        }

        private static void ReadWmiDiskTempsFallback(List<TempEntry> list)
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"ROOT\Microsoft\Windows\Storage", "SELECT FriendlyName, ObjectId FROM MSFT_PhysicalDisk"))
                {
                    foreach (ManagementObject disk in s.Get())
                    {
                        string name = disk["FriendlyName"] != null ? disk["FriendlyName"].ToString().Trim() : "SSD / Disk";
                        try
                        {
                            foreach (ManagementObject rel in disk.GetRelated("MSFT_StorageReliabilityCounter"))
                            {
                                if (rel["Temperature"] != null)
                                {
                                    double t = Convert.ToDouble(rel["Temperature"]);
                                    if (t > 5 && t < 110)
                                    {
                                        string sn = name.Length > 28 ? name.Substring(0, 28) : name;
                                        list.Add(new TempEntry { Name = sn, Temp = Math.Round(t, 0) });
                                        break;
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private static bool IsGpuHardware(IHardware hw)
        {
            return hw.HardwareType == HardwareType.GpuNvidia || hw.HardwareType == HardwareType.GpuAmd || hw.HardwareType == HardwareType.GpuIntel;
        }

        private static bool IsIntegratedGpu(IHardware hw)
        {
            if (!IsGpuHardware(hw)) return false;
            string n = (hw.Name ?? "").ToLowerInvariant();
            if (n.Contains("radeon(tm) graphics") || n == "amd radeon graphics") return true;
            if (n.Contains("uhd graphics") || n.Contains("hd graphics") || n.Contains("iris") || n.Contains("intel(r) graphics")) return true;
            if (hw.HardwareType == HardwareType.GpuAmd && n.Contains("radeon") && !n.Contains("rx ") && !n.Contains("pro ") && !n.Contains("xt") && !n.Contains("r9") && !n.Contains("r7") && !n.Contains("vega 56") && !n.Contains("vega 64") && !n.Contains("vii") && !n.Contains("w6") && !n.Contains("w7"))
                return true;
            return false;
        }

        private void ProcessHardware(IHardware hw, Snapshot s, Dictionary<string, double> rpmMap, Dictionary<string, string> rpmNameMap, Dictionary<string, ISensor> ctrlSensors)
        {
            if (hw.HardwareType == HardwareType.Cpu && !string.IsNullOrEmpty(hw.Name)) s.CpuName = hw.Name;
            if (hw.HardwareType == HardwareType.Motherboard && !string.IsNullOrEmpty(hw.Name)) s.MoboName = hw.Name;

            bool isGpu = IsGpuHardware(hw);
            bool isIntegrated = IsIntegratedGpu(hw);
            bool useThisGpu = isGpu && (!isIntegrated || !s.HasDiscreteGpu);
            if (isGpu && !isIntegrated) { s.HasDiscreteGpu = true; s.GpuName = hw.Name; }
            else if (useThisGpu && s.GpuName == "Ekran Kartı") s.GpuName = hw.Name;

            int gpuPowerPriority = -1;
            int gpuVramUsedPriority = -1;
            int gpuVramTotalPriority = -1;

            double bestDiskTemp = -1;
            bool bestDiskPreferred = false;
            string hwKeyPrefix = hw.Identifier.ToString() + ":";

            foreach (ISensor sen in hw.Sensors)
            {
                if (!sen.Value.HasValue) continue;
                double v = sen.Value.Value;
                string nLow = sen.Name.ToLowerInvariant();

                if (hw.HardwareType == HardwareType.Cpu)
                {
                    if (sen.SensorType == SensorType.Temperature && v > 0 && v < 130)
                    {
                        if (nLow.Contains("tctl") || nLow.Contains("package") || nLow.Contains("core average") || nLow.Contains("core max") || s.CpuTemp < 0)
                            s.CpuTemp = Math.Round(v, 1);
                    }
                    else if (sen.SensorType == SensorType.Load && (nLow.Contains("total") || s.CpuLoad <= 0))
                        s.CpuLoad = Math.Round(v, 1);
                    else if (sen.SensorType == SensorType.Clock && v > 500 && v < 9000 && !nLow.Contains("bus"))
                    {
                        if (v > s.CpuClockMhz) s.CpuClockMhz = Math.Round(v, 0);
                        if (nLow.Contains("core #") && !nLow.Contains("effective") && s.CpuCoreClocks.Count < 16)
                        {
                            int hashIdx = sen.Name.IndexOf('#');
                            string cLabel = hashIdx >= 0 ? ("C" + sen.Name.Substring(hashIdx + 1).Trim()) : sen.Name;
                            s.CpuCoreClocks.Add(cLabel + ":" + (v / 1000.0).ToString("0.00") + "G");
                        }
                    }
                    else if (sen.SensorType == SensorType.Power && v > 1 && (nLow.Contains("package") || s.CpuPower <= 0))
                        s.CpuPower = Math.Round(v, 1);
                }
                else if (useThisGpu)
                {
                    string fKey = "gpu:" + hwKeyPrefix + sen.Index;
                    if (sen.SensorType == SensorType.Temperature)
                    {
                        if (nLow.Contains("core") || (s.GpuTemp <= 0 && !nLow.Contains("hot") && !nLow.Contains("mem"))) s.GpuTemp = Math.Round(v, 1);
                        else if (nLow.Contains("hot spot")) s.GpuHotSpot = Math.Round(v, 1);
                        else if (nLow.Contains("memory")) s.GpuMemTemp = Math.Round(v, 1);
                    }
                    else if (sen.SensorType == SensorType.Load && nLow.Contains("core")) s.GpuLoad = Math.Round(v, 0);
                    else if (sen.SensorType == SensorType.Clock && nLow.Contains("core") && v > 100) s.GpuClockMhz = Math.Round(v, 0);
                    else if (sen.SensorType == SensorType.Clock && nLow.Contains("memory") && v > 100) s.GpuMemClockMhz = Math.Round(v, 0);
                    else if (sen.SensorType == SensorType.SmallData && nLow.Contains("memory used") && !nLow.Contains("shared") && v > 0)
                    {
                        int prio = (nLow == "gpu memory used") ? 2 : 1;
                        if (prio > gpuVramUsedPriority) { gpuVramUsedPriority = prio; s.GpuVramUsedMb = Math.Round(v, 0); }
                    }
                    else if (sen.SensorType == SensorType.SmallData && nLow.Contains("memory total") && !nLow.Contains("shared") && v > 0)
                    {
                        int prio = (nLow == "gpu memory total") ? 2 : 1;
                        if (prio > gpuVramTotalPriority) { gpuVramTotalPriority = prio; s.GpuVramTotalMb = Math.Round(v, 0); }
                    }
                    else if (sen.SensorType == SensorType.Power && v > 0)
                    {
                        int prio = 0;
                        if (nLow.Contains("package") || nLow.Contains("total") || nLow == "gpu ppt" || nLow == "gpu tdp") prio = 3;
                        else if (nLow.Contains("board")) prio = 2;
                        else if (nLow == "gpu power" || nLow.Contains("core")) prio = 1;
                        if (prio > gpuPowerPriority || (prio == gpuPowerPriority && v > s.GpuPower))
                        {
                            gpuPowerPriority = prio;
                            s.GpuPower = Math.Round(v, 1);
                        }
                    }
                    else if (sen.SensorType == SensorType.Fan) { rpmMap[fKey] = v; rpmNameMap[fKey] = sen.Name; }
                    else if (sen.SensorType == SensorType.Control) ctrlSensors[fKey] = sen;
                }
                else if (hw.HardwareType == HardwareType.Motherboard || hw.HardwareType == HardwareType.SuperIO || hw.HardwareType == HardwareType.EmbeddedController || hw.HardwareType == HardwareType.Cooler)
                {
                    string fKey = hwKeyPrefix + sen.Index;
                    if (sen.SensorType == SensorType.Temperature && v > 5 && v < 120 && s.MoboTemps.Count < 8)
                        s.MoboTemps.Add(new TempEntry { Name = sen.Name, Temp = Math.Round(v, 1) });
                    else if (sen.SensorType == SensorType.Fan) { rpmMap[fKey] = v; rpmNameMap[fKey] = sen.Name; }
                    else if (sen.SensorType == SensorType.Control) ctrlSensors[fKey] = sen;
                }
                else if (hw.HardwareType == HardwareType.Memory)
                {
                    if (sen.SensorType == SensorType.Temperature && v > 5 && v < 105 && !nLow.Contains("limit") && !nLow.Contains("critical") && !nLow.Contains("high") && !nLow.Contains("low"))
                        s.RamTemps.Add(Math.Round(v, 1));
                }
                else if (hw.HardwareType == HardwareType.Storage)
                {
                    if (sen.SensorType == SensorType.Temperature && v > 5 && v < 115)
                    {
                        bool pref = (nLow == "temperature" || nLow.Contains("composite") || nLow.Contains("drive"));
                        if (bestDiskTemp < 0 || (pref && !bestDiskPreferred))
                        {
                            bestDiskTemp = Math.Round(v, 0);
                            bestDiskPreferred = pref;
                        }
                    }
                }
            }

            if (hw.HardwareType == HardwareType.Storage && bestDiskTemp > 0)
            {
                string shortName = hw.Name.Length > 28 ? hw.Name.Substring(0, 28) : hw.Name;
                s.DiskTemps.Add(new TempEntry { Name = shortName, Temp = bestDiskTemp });
            }
        }

        private static BatteryEntry ReadHyperX()
        {
            BatteryEntry d = new BatteryEntry { Name = "HyperX Cloud II Core", Type = "Kulaklık" };
            string path = Native.FindHidPath("vid_03f0", "pid_0995", "col02");
            if (string.IsNullOrEmpty(path)) return d;
            try
            {
                using (SafeFileHandle h = Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero))
                {
                    if (h.IsInvalid) return d;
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
                            { d.Online = true; d.Percent = resp[4]; d.Mv = (resp[2] << 8) | resp[3]; }
                        }
                    }
                }
            }
            catch { }
            return d;
        }

        private static int ReadTirusHz()
        {
            string path = Native.FindHidPath("vid_3151", "pid_5029", "mi_02");
            if (string.IsNullOrEmpty(path)) return 0;
            try
            {
                using (SafeFileHandle h = Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero))
                {
                    if (h.IsInvalid) return 0;
                    byte[] req = new byte[65]; req[1] = 0x83; req[8] = (byte)(0xFF - 0x83);
                    if (!Native.HidD_SetFeature(h.DangerousGetHandle(), req, 65)) return 0;
                    for (int i = 0; i < 4; i++)
                    {
                        Thread.Sleep(20);
                        byte[] resp = new byte[65];
                        if (Native.HidD_GetFeature(h.DangerousGetHandle(), resp, 65) && resp[1] == 0x83)
                        {
                            int[] map = new int[] { 8000, 4000, 2000, 1000, 500, 250, 125 };
                            return (resp[2] < map.Length) ? map[resp[2]] : 1000;
                        }
                    }
                }
            }
            catch { }
            return 0;
        }
    }
    #endregion

    #region Ultra-Minimal Compact Frameless WPF Popup + Single Tray Icon
    internal class MinimalWindow : Window
    {
        private readonly HardwareEngine Engine = new HardwareEngine();
        private WinForms.NotifyIcon Tray;
        private WinForms.ToolStripMenuItem MiSummary, MiBatts;
        private IntPtr LastHicon = IntPtr.Zero;
        private volatile bool Running = true;
        private int ActiveTab = 0;
        private bool UserDraggingSlider = false;
        private bool UpdatingFanSliders = false;

        private const int TotalPageCount = 24;
        private Button[] TabBtns = new Button[24];
        private StackPanel[] TabPages = new StackPanel[24];
        private Border[] TabIndicators = new Border[24];
        private readonly Dictionary<int, FrameworkElement> SidebarRowMap = new Dictionary<int, FrameworkElement>();
        private readonly List<TextBlock> SidebarSectionHeaders = new List<TextBlock>();
        private TextBox TxtSidebarSearch;
        private ColumnDefinition SidebarColDef;
        private Border PageIconBadge, HeaderDivider, PageGuideBanner;
        private TextBlock LblPageIcon, LblPageGuide;
        private static readonly string[] PageIcons = {
            "🌡", "🌀", "🖥", "⌨", "🖱", "🎧", "🔧", "🚀", "📊", "🧰",
            "🌐", "🧠", "🎬", "🎮", "⚡", "🧬", "🎨", "🔥", "🚦", "📖", "🐛", "⚙", "🎞", "🏆"
        };
        private static readonly string[] ShortPageNames = {
            "Isı & Sensörler", "Fan Kontrolü", "Tüm Cihazlar",
            "Klavye & RGB", "Mouse & Tepki", "Kulaklık & Ses",
            "Sürücüler", "Oyun & Ping", "Donanım Özeti",
            "Günlük Araçlar", "Ağ & Disk", "RAM Temizleyici",
            "Ekran Kaydı & SS", "FPS Göstergesi",
            "Hızlandırma", "BIOS & Temizlik", "Tema & Görünüm",
            "CPU & GPU Pro", "Uygulama Sınırla", "Windows Kısayolları", "Hata Bildir", "Ayarlar",
            "Frame Gen", "Pro FPS Kasası"
        };
        private static readonly string[] SidebarSectionTitles = {
            "GENEL", "OYUN & PERFORMANS", "ÇEVRE BİRİMLERİ", "ARAÇLAR & SİSTEM"
        };
        private static readonly int[][] SidebarSectionPages = {
            new[] { 14, 23, 22, 0, 1, 8 },
            new[] { 13, 7, 17, 11, 18 },
            new[] { 2, 3, 4, 5 },
            new[] { 15, 6, 9, 10, 12, 19, 16, 21, 20 }
        };

        // UI Studio Customization State
        private string CustomAccentOverride = "";
        private double UiWindowOpacity = 100;
        private double UiCardRadius = 12;
        private int UiCardDensity = 1; // 0=Kompakt, 1=Normal, 2=Ferah
        private bool UiShowTopAccent = true;
        private bool UiRgbEdgeEnabled = true;
        private int UiRgbEdgeMode = 0; // 0=Rainbow Flow, 1=Cyber Dual, 2=Breathing, 3=Fire, 4=Aurora, 5=Static Accent
        private double UiRgbEdgeThickness = 1.8;
        private int UiRgbEdgeSpeed = 5;
        private double UiRgbEdgeOpacity = 88;
        private double RgbEdgeAngle = 0;
        private Border RgbEdgeBorder;
        private DispatcherTimer RgbEdgeTimer;
        private bool RawInputRegistered = false;
        private long LastRawMouseTick = 0, LastRawKbTick = 0;
        private long LastBgMouseMoveTick = 0;
        private long LastDeviceChangeTick = 0;
        private readonly List<Action> OnUsbHardwareChangedCallbacks = new List<Action>();
        private StackPanel PanelSpecsHost;
        private TextBlock LblSensorSrcBanner;
        private bool SpecsLoadedOnce = false;

        // 16 Real Full-App Themes (12 Dark + 4 Light) + Custom User Theme Builder!
        private int CurrentThemeIdx = 0;
        private static readonly string[] ThemeNames = {
            "🌙 Obsidian Studio", "🌙 Crimson ROG", "🌙 Emerald Matrix", "🌙 Violet Nebula", "🌙 Amber Carbon",
            "🌙 Nordic Frost", "🌙 Sakura Night", "☀️ Aydınlık (Clean Light)", "☀️ Sıcak Krem (Warm)", "☀️ Buz Beyazı (Mint)",
            "🌙 Saf Siyah (OLED)", "🌙 Cyber Tokyo", "🌙 Deep Ocean", "🌙 Forest Moss", "🌙 Dracula Pro", "☀️ Lavanta Aydınlık"
        };
        private static readonly bool[] ThemeIsLight = {
            false, false, false, false, false, false, false, true, true, true,
            false, false, false, false, false, true
        };
        private static readonly string[] ThemeShellBgs = {
            "#FF090C12", "#FF100A0D", "#FF08120F", "#FF0E0A18", "#FF120F0A",
            "#FF0E1520", "#FF160B14", "#FFF3F6FB", "#FFFBF7F0", "#FFF0FBF8",
            "#FF000000", "#FF0D0816", "#FF06101C", "#FF0A140E", "#FF191A26", "#FFF5F3FF"
        };
        private static readonly string[] ThemeSideBgs = {
            "#FF0D111A", "#FF0A0608", "#FF050D0A", "#FF090612", "#FF0C0A06",
            "#FF0A1019", "#FF10070E", "#FFE7EDF6", "#FFF2EAE0", "#FFE2F4EF",
            "#FF050507", "#FF080410", "#FF040B14", "#FF070F0A", "#FF13141E", "#FFEBE6FF"
        };
        private static readonly string[] ThemeCardBgs = {
            "#FF121825", "#FF1A1015", "#FF0E1C17", "#FF171126", "#FF1C1710",
            "#FF152030", "#FF20111D", "#FFFFFFFF", "#FFFFFFFF", "#FFFFFFFF",
            "#FF0C0D12", "#FF160E24", "#FF0C1A2B", "#FF112118", "#FF212233", "#FFFFFFFF"
        };
        private static readonly string[] ThemeCardBorders = {
            "#FF1E293B", "#FF381C26", "#FF19382C", "#FF2E1F47", "#FF3B2E1B",
            "#FF263852", "#FF421F3B", "#FFD5DFEE", "#FFE5D8C7", "#FFC5E6DC",
            "#FF1C1F2B", "#FF361D54", "#FF173352", "#FF1E3B2B", "#FF343752", "#FFDDD6FE"
        };
        private static readonly string[] ThemeAccents = {
            "#38BDF8", "#FF3B5C", "#10E88A", "#A855F7", "#F59E0B",
            "#38BDF8", "#F472B6", "#0284C7", "#D97706", "#059669",
            "#00F0FF", "#FF2EC4", "#0EA5E9", "#22C55E", "#BD93F9", "#7C3AED"
        };
        private static readonly string[] ThemeSecondaries = {
            "#FF2A6D", "#FF8A00", "#00B4D8", "#EC4899", "#EF4444",
            "#818CF8", "#FB7185", "#6366F1", "#EA580C", "#0D9488",
            "#7C3AED", "#00E5FF", "#38BDF8", "#84CC16", "#FF79C6", "#EC4899"
        };
        private static readonly string[] ThemeActiveBgs = {
            "#132238", "#2B1420", "#102822", "#221536", "#2A2012",
            "#162840", "#2E1528", "#DCEEFF", "#FDE8CD", "#D1FAE5",
            "#111D29", "#2D1236", "#0E253D", "#122B1C", "#2A2B45", "#EDE9FE"
        };
        private bool UseCustomTheme = false;
        private string CustShellBg = "#0B0E17", CustSideBg = "#080B12", CustCardBg = "#111624", CustBorderBg = "#1E2840";
        private bool CustIsLight = false;
        private Border TopAccentStrip, ShellBorder, SidebarBorder, MiniTelemetryCard, ThemeFooterBox;
        private readonly List<Border> AllCardBorders = new List<Border>();
        private ComboBox CmbThemeSelector, CmbLangSelector;
        private TextBlock LblBrandTitle, LblBrandSlogan, LblQuickToast, LblSearchHint, LblThemeHeader, LblLangHeader;
        private int SloganIdx = 0;
        private DispatcherTimer SloganTimer;
        private static readonly string[] EpicSlogans = {
            "Windows'un zincirlerini kır. Donanımının gerçek gücüne hükmet.",
            "Break free from Windows bloat. Unleash your hardware's true power.",
            "Hantallığı sil. Saf hız, sıfır gecikme, tam kontrol.",
            "Erase the bloat. Pure speed, zero lag, total control.",
            "Windows seni yavaşlatmasın — makineni uykudan uyandır.",
            "Don't let Windows slow you down — awaken your machine.",
            "Arka plan gürültüsünü sustur. Sadece saf performans kalsın.",
            "Silence the background noise. Only pure performance remains.",
            "Hantallıktan kurtul. Sisteme hükmet.",
            "Ditch the sluggishness. Command your system."
        };
        private Button BtnQuickAwake, BtnQuickTopmost;
        private Border[] ThemeDots = new Border[5];

        // Live CPU/GPU Sparklines
        private Canvas CpuSparkCanvas, GpuSparkCanvas, NetSparkCanvas;
        private readonly Queue<double> CpuTempHistory = new Queue<double>();
        private readonly Queue<double> GpuTempHistory = new Queue<double>();
        private readonly Queue<double> NetDownHistory = new Queue<double>();

        // Tab 9 (Daily Tools)
        private TextBlock LblAwakeStatus, LblShutdownStatus, LblColorResult, LblDailyActionLog;
        private Border ColorPreviewBox;
        private TextBox TxtShutdownMins, TxtQuickNotes;
        private StackPanel PanelClipboard;
        private bool ClipboardPaused = false;
        private string LastClipText = "";
        private readonly List<string> ClipboardHistory = new List<string>();
        private DispatcherTimer UtilityTimer;

        // Tab 10 (Network, Processes & Disk)
        private TextBlock LblNetDown, LblNetUp, LblNetMeta, LblNetActionLog;
        private StackPanel PanelTopProcs, PanelDiskDrives, PanelLargeFiles;
        private ComboBox CmbLargeFileDrive;
        private bool DiskTabLoadedOnce = false;
        private int InsightTickCounter = 0;

        // In-Game FPS HUD Overlay, Auto RAM Optimizer & Per-Device Universal RGB
        private Snapshot LastSnapshot = null;
        private FpsOverlayWindow HudWin;
        private readonly HudConfig HudCfg = new HudConfig();
        private Button BtnQuickHud, BtnHudToggleMain, BtnQuickUpdate;
        private UpdateCheckResult LastUpdateInfo = null;
        private volatile bool AutoRamEnabled = false;
        private int AutoRamTickCounter = 0;
        private TextBlock LblAutoRamStatus, LblUltraPerfStatus;
        private StackPanel PanelRgbDevices;
        private ComboBox CmbRgbTarget;
        private List<OpenRgbDeviceInfo> DiscoveredRgbDevices = new List<OpenRgbDeviceInfo>();
        private bool RgbDevicesScannedOnce = false;

        // Tab 11 (RAM Engine & App Resource Limiter)
        private TextBlock LblRamHeroUsed, LblRamHeroAvail, LblRamHeroCache, LblRamHeroCommit, LblRamEngineLog, LblLimiterLog;
        private ProgressBar BarRamEngine;
        private volatile bool SmartStandbyEnabled = false;
        private int SmartStandbyThresholdMb = 4096;
        private int SmartStandbyCooldown = 0;
        private ComboBox CmbLimitApp;
        private List<RunningAppItem> LimitAppItems = new List<RunningAppItem>();
        private StackPanel PanelActiveLimits;
        private bool LimiterLoadedOnce = false;

        // Tab 12 (Screen Recorder, SS, Instant Replay & Windows Shortcuts)
        private TextBlock LblRecStatus, LblReplayStatus, LblHotkeyStatus;
        private Button BtnLiveRecToggle, BtnReplayToggle;
        private ComboBox CmbRecFps, CmbReplayMins, CmbHkSs, CmbHkRec, CmbHkReplay;
        private TextBox TxtShortcutSearch;
        private StackPanel PanelShortcutsList;
        private string ShortcutCatFilter = "Tümü";
        private int HkSsIdx = 0, HkRecIdx = 0, HkReplayIdx = 0, HkHudIdx = 0;
        private Button BtnHudStudioToggle, BtnHudStudioLock;
        private readonly Dictionary<string, CheckBox> HudCheckBoxes = new Dictionary<string, CheckBox>();

        // Tab 14 (BOOST Center Hero Dashboard) & Tab 15 (Format, BIOS & Deep Cleaner)
        private bool BoostIsLaptop = false;
        private int BoostProfileIdx = 1; // 0=Dengeli, 1=Yarış, 2=Ultra Max
        private bool BoostMasterActive = false;
        private TextBlock LblBoostDialMain, LblBoostDialSub, LblBoostFooter;
        private Border BoostDialRing;
        private TextBlock LblGaugeCpuPct, LblGaugeCpuMeta, LblGaugeRamPct, LblGaugeRamMeta, LblGaugeGpuPct, LblGaugeGpuMeta;
        private System.Windows.Shapes.Path ArcCpu, ArcRam, ArcGpu;
        private StackPanel PanelBoostDiagResult;
        private TextBlock LblCleanerSize, LblCleanerLog, LblFormatLog, LblBiosLog, LblAutoGameBanner;

        // Tab 7 (FPS Boost & Oyun Tarayıcı)
        private TextBlock LblFpsStatus, LblFpsLog;
        private Button BtnFpsEnable, BtnFpsRestore, BtnScanGames;
        private CheckBox ChkAutoGameBoost, ChkOptSvc, ChkOptPower, ChkOptUnpark, ChkOptUsb, ChkOptPcie, ChkOptThrot, ChkOptHags, ChkOptTransp, ChkOptDvr, ChkOptRam, ChkOptNet, ChkOptGpuPrio, ChkOptTemp;
        private StackPanel PanelGames, PanelStartup;
        private ComboBox CmbGameEq;
        private bool GamesScannedOnce = false;
        private volatile bool AutoGameBoostEnabled = true;
        private string AutoBoostedGame = null;

        // Tab 6 (Sürücü & Donanım Tarayıcı)
        private TextBlock LblDrvSummary, LblDrvLog;
        private StackPanel PanelDrvProblems, PanelDrvUpdates, PanelDrvConnected;
        private Button BtnScanDrv, BtnWinUpdDrv, BtnInstallWinDrv;
        private List<DriverUpdateItem> PendingWinDrivers = new List<DriverUpdateItem>();

        // Audio endpoint selectors (Universal: Aula, HyperX, Bluetooth, USB, Realtek)
        private ComboBox CmbOutDev, CmbInDev;
        private List<AudioEndpointInfo> OutEndpoints = new List<AudioEndpointInfo>();
        private List<AudioEndpointInfo> InEndpoints = new List<AudioEndpointInfo>();
        private TextBlock LblHvPct, LblMvPct;
        private bool UpdatingAudioUi = false;

        // Tab 3 (RGB - 160 Verified Effects — Tirus HID + Universal OpenRGB SDK)
        private ListBox LstRgb;
        private TextBox TxtRgbSearch;
        private Slider SlRgbBright, SlRgbSpeed;
        private TextBlock LblRgbStatus, LblRgbCount;
        private string RgbCatFilter = "Tümü";
        private readonly List<RgbEffectDef> FilteredRgb = new List<RgbEffectDef>();
        private readonly List<Button> RgbCatBtns = new List<Button>();
        private RgbEffectDef ActiveRgbEffect = null;
        private bool SuppressRgbListSelection = false;

        // Tab 4 (Mouse - Flow Pro)
        private ComboBox CmbMsHz, CmbMsLod, CmbMsStage;
        private Slider SlMsDeb;
        private TextBlock LblMsDebVal, LblMsSaveMsg;
        private TextBox[] TxtDpis = new TextBox[5];
        private CheckBox ChkMsSync, ChkMsAng, ChkMsRip;

        // Tab 5 (Ses / EQ + Canlı Tepki)
        private Slider SlHeadsetVol, SlMicVol;
        private CheckBox ChkMicMute;
        private Slider[] EqSliders = new Slider[10];
        private TextBlock LblEqStatus;
        private TextBlock LblMsHz, LblMsMeta, LblKbHz, LblKbMeta, LblEventLog, LblMsCardTitle, LblKbCardTitle, LblMouseTabDevice;
        private DispatcherTimer LiveInputTimer;
        private long LastMouseTick = 0, LastClickTick = 0, LastKbTick = 0, LastKbDownTick = 0, LastKbReleaseTick = 0;
        private ushort LastKbVk = 0, LastReleasedVk = 0;
        private double CurMouseHz = 0, PeakMouseHz = 0, CurMouseMs = 0, MinMouseMs = 999, LastClickMs = 0;
        private double CurKbHz = 0, PeakKbHz = 0, LastHoldMs = 0, LastSwitchMs = 0;
        private int HwKbHz = 0, HwMsHz = 0;
        private string LastKeyName = "-", LastSwitchDesc = "-";
        private readonly Queue<long> MousePacketTicks = new Queue<long>(256);
        private readonly Queue<string> EventFeed = new Queue<string>();
        private readonly IntPtr RawInputBuf = Marshal.AllocHGlobal(128);
        private volatile bool RenderPending = false;
        private static readonly double TicksToMs = 1000.0 / Stopwatch.Frequency;

        // Tab 0 (Isı - Dynamic Hardware Names)
        private TextBlock LblCpuTitle, LblCpuVal, LblCpuMeta, LblCpuCores, LblGpuTitle, LblGpuVal, LblGpuMeta, LblRamTitle, LblRamVal, LblRamMeta, LblRamChipMeta, LblMoboTitle;
        private ProgressBar BarCpu, BarGpu, BarRam;
        private StackPanel PanelMobo, PanelDisks;

        // Tab 1 (Fanlar)
        private StackPanel PanelFans;
        private TextBlock LblSuperIoNote;
        private readonly Dictionary<string, TextBlock> FanValLabels = new Dictionary<string, TextBlock>();
        private readonly Dictionary<string, Slider> FanSliders = new Dictionary<string, Slider>();
        private string LastFanSignature = "";

        // Tab 2 (Cihazlar: Monitörler + Tüm Bağlı Cihazlar)
        private StackPanel PanelMonitors, PanelBatts;

        // Per-Tab Summary Cards (Klavye, Mouse, Kulaklık)
        private TextBlock LblKbDeviceHeader, LblKbBattVal, LblKbBattMeta, LblKbSwitchInfo;
        private ProgressBar BarKbBatt;
        private TextBlock LblMsBattVal, LblMsBattMeta;
        private ProgressBar BarMsBatt;
        private TextBlock LblHsDeviceHeader, LblHsBattVal, LblHsBattMeta;
        private ProgressBar BarHsBatt;

        private TextBlock LblPageTitle, LblPageSub, LblSideMiniStats;
        private static readonly string[] PageTitles = {
            "Isı & Sensörler", "Fan Kontrolü", "Tüm Cihazlar & Monitörler",
            "Klavye & Bölge RGB", "Mouse & Tepki Ölçer", "Kulaklık, Mikrofon & EQ",
            "Sürücü Merkezi", "Oyun & Ping Optimizasyonu", "Donanım Özeti (CPU-Z / GPU-Z)",
            "Günlük Araçlar", "Canlı Ağ & Disk", "RAM Temizleyici",
            "Ekran Kaydı, SS & 20dk Replay", "FPS Göstergesi (HUD)",
            "Hızlandırma Merkezi", "BIOS, Güvenlik & Temizlik",
            "Tema & Görünüm Stüdyosu", "Evrensel CPU & GPU Pro Performans Merkezi",
            "Uygulama Kaynak Sınırlayıcı", "Windows Kısayolları Rehberi",
            "Hata Bildir, Çökme & FPS Drop Takibi", "Uygulama Ayarları & Tercihler",
            "Frame Generation & Upscaler Merkezi",
            "Pro FPS Kasası, Anti-Cheat & Format Stüdyosu"
        };
        private static readonly string[] PageSubs = {
            "İşlemci çekirdekleri, ekran kartı VRAM/HotSpot, RAM, anakart ve disk ısıları",
            "CPU, kasa, egzoz ve GPU fanlarını gecikmesiz yönet — %30 güvenlik sınırı aktif",
            "Bağlı monitörlerin gerçek Hz/çözünürlük değerleri ve kablosuz cihaz pil durumu",
            "160 doğrulanmış efekt, %60–%105 Per-Key, Mouse/Kulaklık/Kasa/Ambilight RGB",
            "Gerçek mouse Hz/ms tepki ölçer, pil durumu ve hassas sensör ayarları",
            "Tüm kulaklık ve mikrofonlar, 24+ oyun EQ profili ve özel EQ kaydetme",
            "Eksik veya eski sürücüleri tara, Windows Update sürücülerini ve oyun paketlerini kur",
            "Oyun tarama, ping/jitter düşürme, DNS testi ve düşük gecikme ayarları",
            "İşlemci, ekran kartı, anakart, BIOS, Secure Boot, TPM 2.0 ve RAM slot detayları",
            "Ekranı uyanık tut, kapatma zamanlayıcı, akıllı pano, renk seçici ve hızlı notlar",
            "Anlık indirme/yükleme hızı, en çok RAM tüketen uygulamalar ve büyük dosya avcısı",
            "Kernel düzeyinde tek tıkla RAM boşalt, Windows bellek yönetimini hızlandır",
            "Anında ekran görüntüsü, canlı MP4 video kaydı, son 20 dk Replay ve kısayol atama",
            "Oyun içi FPS ve donanım göstergesi — 21 ayrı veri, boyut, renk ve sürükle-sabitle",
            "Tek tıkla sistem hızlandırma, canlı performans göstergeleri, sistem puanı ve lag teşhisi",
            "Secure Boot/TPM durumu, Hızlı Başlatma kilidi, derin temizleyici ve format sonrası kurulum",
            "16 hazır aydınlık/karanlık tema veya kendi özel renk temanı oluştur ve kaydet",
            "Tüm AMD Ryzen (1000–9000/X3D/AI), Intel (1–14/Core Ultra), Speed Shift EPP, Core Unpark ve Patates PC FPS Modu",
            "Chrome, Discord gibi arka plan uygulamalarına gerçek RAM, CPU, İnternet ve GPU sınırı koy",
            "90+ Windows 10/11 ve tarayıcı kısayolunu kategorilere göre hızlıca ara ve öğren",
            "Çökme ve FPS drop kayıtlarını incele, tek tıkla geliştiriciye hata veya özellik bildirimi gönder",
            "Açılışta otomatik başlatma, sistem tepsisi, sensör yenileme hızı, otomatik güncelleme, yedekleme ve sıfırlama",
            "Tek oyunculu oyunlara tek tıkla OptiScaler, FSR3 ve MFG (version.dll) kurulumu — Anti-Cheat ban kalkanı aktif",
            "MSI Mode, Dynamic Tick, Siyah Ekran 4101/153, Windows Update GPU Engeli, FACEIT/Valorant 4'lü Kontrol, Bloatware Silici ve Format Paketleri"
        };
        private static readonly string[] PageGuides = {
            "💡 Burada ne görürsün? İşlemci, ekran kartı, RAM ve SSD sıcaklıklarını canlı izlersin — 85°C üzeri kırmızı uyarır.",
            "💡 Nasıl kullanılır? İstediğin fanın kaydırıcısını çekip hızını sabitleyebilir veya tek tıkla Otomatik'e dönebilirsin.",
            "💡 Burada ne görürsün? Monitörünün gerçek Hz değerini ve kablosuz fare/kulaklık pil yüzdesini tek ekranda görürsün.",
            "💡 Nasıl kullanılır? 160 efektten birini seç veya aşağıdan tuşlara tıklayarak kendi klavye renk düzenini boya.",
            "💡 Nasıl kullanılır? Fareni bu pencerede hızlıca hareket ettirerek gerçek 1000–8000 Hz değerini canlı test edebilirsin.",
            "💡 Nasıl kullanılır? Oynadığın oyunun EQ profilini seç (ayak sesleri netleşir) ve mikrofon dip sesini kes.",
            "💡 Nasıl kullanılır? 'Sürücüleri Tara'ya bas; eksik/hatalı aygıtları gör ve tek tıkla Windows Update'ten kur.",
            "💡 Nasıl kullanılır? Ping & Jitter optimizasyonunu aç, DNS testiyle en hızlı DNS'i bul ve oyunlara anında geç.",
            "💡 Burada ne görürsün? CPU-Z ve GPU-Z açmadan tüm donanım parçalarını ve RAM çip üreticisini görürsün.",
            "💡 Nasıl kullanılır? Kapatma zamanlayıcı kur, PC sağlık puanını onar, renk seçici veya ekran karı efektini aç.",
            "💡 Nasıl kullanılır? İnternet hızını canlı izle, en çok RAM yiyen uygulamayı gör ve diskindeki dev dosyaları temizle.",
            "💡 Nasıl kullanılır? Oyun takılmaya başladığında 'RAM Boşalt'a bas — oyun dokularına dokunmadan gereksiz belleği siler.",
            "💡 Nasıl kullanılır? Tek tıkla ekran görüntüsü al, canlı MP4 kaydet veya son 20 dakikayı Replay ile sakla.",
            "💡 Nasıl kullanılır? 'FPS Göstergesini Aç'a bas — anti-cheat ban riski olmadan oyun içinde canlı FPS & Watt izle.",
            "💡 Yeni başladıysan: Ortadaki büyük BOOST çarkına tıkla — tüm güvenli performans ayarları otomatik uygulanır ve geri alınabilir!",
            "💡 Nasıl kullanılır? Format sonrası temizlik yap, önbellekleri boşalt ve BIOS güvenlik durumunu kontrol et.",
            "💡 Nasıl kullanılır? 16 hazır temadan birini seç, pencere saydamlığını ve kenar RGB ışığını zevkine göre ayarla.",
            "💡 Nasıl kullanılır? İşlemcini otomatik tanır — Speed Shift EPP, Core Unpark veya Patates PC Modu ile FPS'i uçur.",
            "💡 Nasıl kullanılır? Oyun oynarken Chrome veya Discord'un RAM/CPU yemesini buradan sınırlayabilirsin.",
            "💡 Nasıl kullanılır? Aradığın Windows kısayolunu yazarak saniyeler içinde öğren.",
            "💡 Nasıl kullanılır? Bir sorun yaşarsan buradan tek tıkla geliştiriciye bildir — sonraki sürümde otomatik düzeltilsin.",
            "💡 Nasıl kullanılır? PC açılışında otomatik başlatma, tepsiye küçültme ve yedekleme tercihlerini yönet.",
            "💡 Önemli: Tek oyunculu oyunlarda OptiScaler ile 2X FPS alabilirsin. FiveM/Valorant için aşağıdaki 0-Ban Smooth Motion rehberini kullan!",
            "💡 En Hızlı Başlangıç: Önce 'Tüm Önerilen Pro Ayarları Uygula'ya bas — sistem yedeği otomatik alınır, tüm ayarlar %100 geri alınabilir!"
        };

        private static MediaBrush H(string hex) { return new MediaBrush((MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(hex)); }

        public MinimalWindow(bool startMinimized)
        {
            Title = "Mehnex FPS Boost Center";
            Width = 1180; Height = 780;
            MinWidth = 920; MinHeight = 620;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            Background = H("#FF090C12");
            ResizeMode = ResizeMode.CanResize;
            ShowInTaskbar = true;
            Topmost = false;
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
            try
            {
                var chrome = new System.Windows.Shell.WindowChrome
                {
                    CaptionHeight = 0,
                    CornerRadius = new CornerRadius(12),
                    GlassFrameThickness = new Thickness(0),
                    ResizeBorderThickness = new Thickness(6),
                    UseAeroCaptionButtons = false
                };
                System.Windows.Shell.WindowChrome.SetWindowChrome(this, chrome);
            }
            catch { }
            CurrentThemeIdx = DailyTools.LoadSavedThemeIndex();
            AppSettings.Load();
            Topmost = AppSettings.AlwaysOnTop;
            Localization.LoadSavedLanguage();
            LoadUiStudioPrefs();
            HudCfg.Load();

            BuildMinimalUi();
            ApplyTheme(CurrentThemeIdx, false);
            ApplyLanguage(Localization.CurrentLang, false);
            ApplyUiCustomizations(false);
            SetupTray();
            StartPollLoop();
            // Automatically create a Windows System Restore Point at most once every 24h (prevents 0x80042319 EventLog spam!)
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    if (!AppSettings.AutoRestorePoint24h) return;
                    string rpFlag = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KontrolPanel", "last_restore_point.txt");
                    if (File.Exists(rpFlag) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(rpFlag)).TotalHours < 24.0) return;
                    string rpDir = Path.GetDirectoryName(rpFlag);
                    if (!Directory.Exists(rpDir)) Directory.CreateDirectory(rpDir);
                    File.WriteAllText(rpFlag, DateTime.UtcNow.ToString("o"));
                    SystemOptimizer.CreateSystemRestorePoint("Mehnex FPS Boost Center Otomatik Güvenlik Yedeği");
                }
                catch { }
            });
            // Silent background update check (checks GitHub Releases for newer version)
            ThreadPool.QueueUserWorkItem(_ => { if (!AppSettings.AutoCheckUpdates) return; Thread.Sleep(3000); CheckAppUpdateAsync(true); });

            // Single-instance wake-up listener: double-clicking desktop shortcut ALWAYS brings hidden/tray window to front!
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    using (EventWaitHandle showEvt = new EventWaitHandle(false, EventResetMode.AutoReset, "MehnexFPSBoostCenter_ShowWindowEvent"))
                    {
                        while (true)
                        {
                            showEvt.WaitOne();
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                try
                                {
                                    Show();
                                    if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                                    Activate();
                                    Topmost = true;
                                    Topmost = AppSettings.AlwaysOnTop;
                                }
                                catch { }
                            }));
                        }
                    }
                }
                catch { }
            });

            SourceInitialized += (s, e) =>
            {
                try
                {
                    IntPtr hwnd = new WindowInteropHelper(this).Handle;
                    int pref = 2; // DWMWCP_ROUND (Windows 11 native rounded corners + drop shadow, 100% GPU accelerated!)
                    Native.DwmSetWindowAttribute(hwnd, 33, ref pref, sizeof(int));
                }
                catch { }
                RegisterForegroundRawInput();
                RegisterGlobalRecorderHotkeys();
                GlobalRawInputMonitor.EnsureStarted();
            };
            Closed += (s, e) => { try { GlobalRawInputMonitor.Stop(); } catch { } };
            Activated += (s, e) => { if (!RawInputRegistered) RegisterForegroundRawInput(); };

            // Universal WPF fallback for Mouse & Keyboard Hz (guarantees live Hz on 100% of PCs/mice/keyboards even if a driver blocks WM_INPUT!)
            PreviewMouseMove += (s, e) =>
            {
                long now = Stopwatch.GetTimestamp();
                if (LastRawMouseTick != 0 && (now - LastRawMouseTick) * TicksToMs < 250.0) return;
                RecordMousePacket(now);
            };
            PreviewKeyDown += (s, e) =>
            {
                long now = Stopwatch.GetTimestamp();
                if (LastRawKbTick != 0 && (now - LastRawKbTick) * TicksToMs < 250.0) return;
                RecordKeyEvent(now, (ushort)KeyInterop.VirtualKeyFromKey(e.Key == Key.System ? e.SystemKey : e.Key), false);
            };
            PreviewKeyUp += (s, e) =>
            {
                long now = Stopwatch.GetTimestamp();
                if (LastRawKbTick != 0 && (now - LastRawKbTick) * TicksToMs < 250.0) return;
                RecordKeyEvent(now, (ushort)KeyInterop.VirtualKeyFromKey(e.Key == Key.System ? e.SystemKey : e.Key), true);
            };

            LiveInputTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            LiveInputTimer.Tick += (s, e) =>
            {
                if (Visibility == Visibility.Visible && WindowState != WindowState.Minimized && (ActiveTab == 3 || ActiveTab == 4 || (HudWin != null && HudWin.IsVisible)))
                    RefreshReactionTab();
            };
            LiveInputTimer.Start();

            RgbEdgeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            RgbEdgeTimer.Tick += (s, e) => { if (UiRgbEdgeEnabled && Visibility == Visibility.Visible && WindowState != WindowState.Minimized) UpdateRgbEdgeFrame(); };
            RgbEdgeTimer.Start();

            SloganTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
            SloganTimer.Tick += (s, e) => { if (Visibility == Visibility.Visible && WindowState != WindowState.Minimized) RotateBrandSlogan(); };
            SloganTimer.Start();

            UtilityTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            UtilityTimer.Tick += (s, e) => OnUtilityTick();
            UtilityTimer.Start();

            if (startMinimized) Loaded += (s, e) => Hide();
        }

        private void ApplyDarkScrollBarStyle()
        {
            try
            {
                string xaml =
                    "<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" +
                    // Modern thin ScrollBar
                    "<Style TargetType='ScrollBar'>" +
                    "<Setter Property='Width' Value='6'/>" +
                    "<Setter Property='MinWidth' Value='6'/>" +
                    "<Setter Property='Background' Value='Transparent'/>" +
                    "<Setter Property='Template'><Setter.Value>" +
                    "<ControlTemplate TargetType='ScrollBar'>" +
                    "<Grid Background='{TemplateBinding Background}'>" +
                    "<Track x:Name='PART_Track' IsDirectionReversed='True'>" +
                    "<Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>" +
                    "<Border Background='#2A3654' CornerRadius='3' Margin='1'/>" +
                    "</ControlTemplate></Thumb.Template></Thumb></Track.Thumb>" +
                    "</Track></Grid></ControlTemplate></Setter.Value></Setter></Style>" +
                    // Modern Rounded ProgressBar
                    "<Style TargetType='ProgressBar'>" +
                    "<Setter Property='Template'><Setter.Value>" +
                    "<ControlTemplate TargetType='ProgressBar'>" +
                    "<Grid x:Name='PART_Track'>" +
                    "<Border Background='{TemplateBinding Background}' CornerRadius='4'/>" +
                    "<Border x:Name='PART_Indicator' HorizontalAlignment='Left' Background='{TemplateBinding Foreground}' CornerRadius='4'/>" +
                    "</Grid></ControlTemplate></Setter.Value></Setter></Style>" +
                    // Modern Rounded Dark TextBox
                    "<Style TargetType='TextBox'>" +
                    "<Setter Property='Background' Value='#0D1322'/>" +
                    "<Setter Property='Foreground' Value='#EEF4FF'/>" +
                    "<Setter Property='CaretBrush' Value='#00E5FF'/>" +
                    "<Setter Property='BorderBrush' Value='#253352'/>" +
                    "<Setter Property='BorderThickness' Value='1'/>" +
                    "<Setter Property='Padding' Value='8,5'/>" +
                    "<Setter Property='Template'><Setter.Value>" +
                    "<ControlTemplate TargetType='TextBox'>" +
                    "<Border x:Name='tbBd' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='7'>" +
                    "<ScrollViewer x:Name='PART_ContentHost' Margin='{TemplateBinding Padding}'/>" +
                    "</Border>" +
                    "<ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='tbBd' Property='BorderBrush' Value='#00E5FF'/></Trigger></ControlTemplate.Triggers>" +
                    "</ControlTemplate></Setter.Value></Setter></Style>" +
                    // Modern Rounded Dark ComboBox + ComboBoxItem (replaces ugly Win7 white box!)
                    "<Style TargetType='ComboBoxItem'>" +
                    "<Setter Property='Background' Value='#0E1525'/>" +
                    "<Setter Property='Foreground' Value='#E6EEFF'/>" +
                    "<Setter Property='Padding' Value='9,6'/>" +
                    "<Setter Property='Template'><Setter.Value>" +
                    "<ControlTemplate TargetType='ComboBoxItem'>" +
                    "<Border x:Name='cbiBd' Background='{TemplateBinding Background}' CornerRadius='5' Margin='2,1' Padding='{TemplateBinding Padding}'>" +
                    "<ContentPresenter/></Border>" +
                    "<ControlTemplate.Triggers>" +
                    "<Trigger Property='IsHighlighted' Value='True'><Setter TargetName='cbiBd' Property='Background' Value='#1D2D4D'/></Trigger>" +
                    "<Trigger Property='IsSelected' Value='True'><Setter TargetName='cbiBd' Property='Background' Value='#163352'/></Trigger>" +
                    "</ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>" +
                    "<Style TargetType='ComboBox'>" +
                    "<Setter Property='Background' Value='#141C2E'/>" +
                    "<Setter Property='Foreground' Value='#EEF4FF'/>" +
                    "<Setter Property='BorderBrush' Value='#273654'/>" +
                    "<Setter Property='BorderThickness' Value='1'/>" +
                    "<Setter Property='Padding' Value='9,4'/>" +
                    "<Setter Property='Template'><Setter.Value>" +
                    "<ControlTemplate TargetType='ComboBox'>" +
                    "<Grid>" +
                    "<ToggleButton x:Name='ToggleButton' Focusable='False' IsChecked='{Binding Path=IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}' ClickMode='Press'>" +
                    "<ToggleButton.Template><ControlTemplate TargetType='ToggleButton'>" +
                    "<Border x:Name='cbBd' Background='#141C2E' BorderBrush='#273654' BorderThickness='1' CornerRadius='7'>" +
                    "<Grid><Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='24'/></Grid.ColumnDefinitions>" +
                    "<TextBlock Grid.Column='1' Text='▾' Foreground='#8F9DB8' FontSize='11' HorizontalAlignment='Center' VerticalAlignment='Center'/>" +
                    "</Grid></Border>" +
                    "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='cbBd' Property='BorderBrush' Value='#00E5FF'/></Trigger></ControlTemplate.Triggers>" +
                    "</ControlTemplate></ToggleButton.Template></ToggleButton>" +
                    "<ContentPresenter IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' Margin='9,0,26,0' VerticalAlignment='Center' HorizontalAlignment='Left'/>" +
                    "<Popup x:Name='Popup' Placement='Bottom' IsOpen='{TemplateBinding IsDropDownOpen}' AllowsTransparency='True' Focusable='False' StaysOpen='False' PopupAnimation='Slide'>" +
                    "<Border MinWidth='{TemplateBinding ActualWidth}' MaxHeight='240' Background='#0E1525' BorderBrush='#2A3B60' BorderThickness='1' CornerRadius='8' Padding='2' Margin='0,3,0,0'>" +
                    "<ScrollViewer VerticalScrollBarVisibility='Auto'><StackPanel IsItemsHost='True'/></ScrollViewer>" +
                    "</Border></Popup></Grid></ControlTemplate></Setter.Value></Setter></Style>" +
                    // Modern Windows 11 / SignalRGB Pill Toggle Switch (replaces raw checkboxes app-wide!)
                    "<Style TargetType='CheckBox'>" +
                    "<Setter Property='Cursor' Value='Hand'/>" +
                    "<Setter Property='Template'><Setter.Value>" +
                    "<ControlTemplate TargetType='CheckBox'>" +
                    "<Border Background='Transparent' Padding='0,2'>" +
                    "<StackPanel Orientation='Horizontal' VerticalAlignment='Center'>" +
                    "<Border x:Name='chkTrack' Width='34' Height='18' CornerRadius='9' Background='#1B253B' BorderBrush='#2F3F61' BorderThickness='1' Margin='0,0,9,0' VerticalAlignment='Center'>" +
                    "<Ellipse x:Name='chkDot' Width='12' Height='12' Fill='#94A3B8' HorizontalAlignment='Left' VerticalAlignment='Center' Margin='2,0,2,0'/>" +
                    "</Border>" +
                    "<ContentPresenter VerticalAlignment='Center'/>" +
                    "</StackPanel></Border>" +
                    "<ControlTemplate.Triggers>" +
                    "<Trigger Property='IsChecked' Value='True'>" +
                    "<Setter TargetName='chkTrack' Property='Background' Value='#00D2FF'/>" +
                    "<Setter TargetName='chkTrack' Property='BorderBrush' Value='#00E5FF'/>" +
                    "<Setter TargetName='chkDot' Property='Fill' Value='#06101B'/>" +
                    "<Setter TargetName='chkDot' Property='HorizontalAlignment' Value='Right'/>" +
                    "</Trigger>" +
                    "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='chkTrack' Property='BorderBrush' Value='#38BDF8'/></Trigger>" +
                    "</ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>" +
                    // Modern Neon Slider (full 22px click hit area!)
                    "<Style TargetType='Slider'>" +
                    "<Setter Property='Cursor' Value='Hand'/>" +
                    "<Setter Property='Template'><Setter.Value>" +
                    "<ControlTemplate TargetType='Slider'>" +
                    "<Grid VerticalAlignment='Center' Height='22' Background='Transparent'>" +
                    "<Border Height='5' CornerRadius='3' Background='#1F2A44' VerticalAlignment='Center' IsHitTestVisible='False'/>" +
                    "<Track x:Name='PART_Track'>" +
                    "<Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'>" +
                    "<Grid Height='22' Background='Transparent'><Border Height='5' CornerRadius='3' Background='#00E5FF' VerticalAlignment='Center'/></Grid>" +
                    "</ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>" +
                    "<Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'>" +
                    "<Grid Height='22' Background='Transparent'/>" +
                    "</ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>" +
                    "<Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>" +
                    "<Border x:Name='thBd' Width='15' Height='15' CornerRadius='8' Background='#F4F7FF' BorderBrush='#00E5FF' BorderThickness='2'/>" +
                    "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='thBd' Property='Width' Value='17'/><Setter TargetName='thBd' Property='Height' Value='17'/><Setter TargetName='thBd' Property='CornerRadius' Value='9'/></Trigger></ControlTemplate.Triggers>" +
                    "</ControlTemplate></Thumb.Template></Thumb></Track.Thumb>" +
                    "</Track></Grid></ControlTemplate></Setter.Value></Setter></Style>" +
                    // Modern ListBoxItem
                    "<Style TargetType='ListBoxItem'>" +
                    "<Setter Property='Padding' Value='8,5'/>" +
                    "<Setter Property='Template'><Setter.Value>" +
                    "<ControlTemplate TargetType='ListBoxItem'>" +
                    "<Border x:Name='lbBd' Background='Transparent' CornerRadius='6' Padding='{TemplateBinding Padding}' Margin='2,1'>" +
                    "<ContentPresenter/></Border>" +
                    "<ControlTemplate.Triggers>" +
                    "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='lbBd' Property='Background' Value='#18233A'/></Trigger>" +
                    "<Trigger Property='IsSelected' Value='True'><Setter TargetName='lbBd' Property='Background' Value='#16314D'/></Trigger>" +
                    "</ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>" +
                    // Modern Rounded Button
                    "<Style TargetType='Button'>" +
                    "<Setter Property='Template'><Setter.Value>" +
                    "<ControlTemplate TargetType='Button'>" +
                    "<Border x:Name='bd' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='8' Padding='{TemplateBinding Padding}'>" +
                    "<ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/>" +
                    "</Border>" +
                    "<ControlTemplate.Triggers>" +
                    "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='Opacity' Value='0.88'/></Trigger>" +
                    "<Trigger Property='IsPressed' Value='True'><Setter TargetName='bd' Property='Opacity' Value='0.75'/></Trigger>" +
                    "<Trigger Property='IsEnabled' Value='False'><Setter TargetName='bd' Property='Opacity' Value='0.45'/></Trigger>" +
                    "</ControlTemplate.Triggers>" +
                    "</ControlTemplate></Setter.Value></Setter></Style></ResourceDictionary>";
                ResourceDictionary rd = (ResourceDictionary)System.Windows.Markup.XamlReader.Parse(xaml);
                Resources.MergedDictionaries.Add(rd);
            }
            catch { }
        }

        private void ApplyTheme(int idx, bool save)
        {
            if (idx < 0 || idx >= ThemeAccents.Length) idx = 0;
            CurrentThemeIdx = idx;
            if (save) DailyTools.SaveThemeIndex(idx);

            bool light = UseCustomTheme ? CustIsLight : ThemeIsLight[idx];
            string effAccent = (!string.IsNullOrEmpty(CustomAccentOverride) && CustomAccentOverride.StartsWith("#")) ? CustomAccentOverride : ThemeAccents[idx];
            MediaBrush acc = H(effAccent);
            MediaBrush shellBg = H(UseCustomTheme ? CustShellBg : ThemeShellBgs[idx]);
            MediaBrush sideBg = H(UseCustomTheme ? CustSideBg : ThemeSideBgs[idx]);
            MediaBrush cardBg = H(UseCustomTheme ? CustCardBg : ThemeCardBgs[idx]);
            MediaBrush cardBdr = H(UseCustomTheme ? CustBorderBg : ThemeCardBorders[idx]);
            MediaBrush titleFg = light ? H("#0F172A") : H("#F4F7FF");
            MediaBrush subFg = light ? H("#475569") : H("#7A8AA8");

            if (ShellBorder != null) { ShellBorder.Background = shellBg; ShellBorder.BorderBrush = cardBdr; }
            this.Background = shellBg;
            if (SidebarBorder != null) { SidebarBorder.Background = sideBg; SidebarBorder.BorderBrush = cardBdr; }
            if (MiniTelemetryCard != null) { MiniTelemetryCard.Background = cardBg; MiniTelemetryCard.BorderBrush = cardBdr; }
            if (ThemeFooterBox != null) { ThemeFooterBox.Background = cardBg; ThemeFooterBox.BorderBrush = cardBdr; }
            if (PageIconBadge != null) { PageIconBadge.Background = H(ThemeActiveBgs[idx]); PageIconBadge.BorderBrush = cardBdr; }
            if (HeaderDivider != null) HeaderDivider.Background = cardBdr;
            if (LblSideMiniStats != null) LblSideMiniStats.Foreground = light ? H("#1E293B") : H("#CBD5E1");
            if (LblPageTitle != null) LblPageTitle.Foreground = titleFg;
            if (LblPageSub != null) LblPageSub.Foreground = subFg;
            if (LblBrandTitle != null) LblBrandTitle.Foreground = acc;

            foreach (Border cb in AllCardBorders)
            {
                if (cb == null) continue;
                cb.Background = cardBg;
                cb.BorderBrush = cardBdr;
            }

            if (TopAccentStrip != null)
            {
                TopAccentStrip.Background = new System.Windows.Media.LinearGradientBrush(
                    (MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(ThemeAccents[idx]),
                    (MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(ThemeSecondaries[idx]), 0);
            }
            for (int i = 0; i < ThemeDots.Length; i++)
            {
                if (ThemeDots[i] != null)
                {
                    ThemeDots[i].BorderBrush = (i == idx) ? (light ? H("#0F172A") : MediaBrushes.White) : cardBdr;
                    ThemeDots[i].BorderThickness = new Thickness(i == idx ? 2 : 1);
                }
            }
            if (CmbThemeSelector != null && CmbThemeSelector.SelectedIndex != idx)
                CmbThemeSelector.SelectedIndex = idx;

            // Recolor text & nested inputs across the visual tree so Light & Dark themes both look crisp!
            if (ShellBorder != null) RecolorForTheme(ShellBorder, light);

            SelectTab(ActiveTab);
            if (save) ShowQuickToast("Tema: " + ThemeNames[idx]);
        }

        private static void RecolorForTheme(DependencyObject root, bool isLight)
        {
            if (root == null) return;
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                TextBlock tb = child as TextBlock;
                if (tb != null)
                {
                    SolidColorBrush sb = tb.Foreground as SolidColorBrush;
                    if (sb != null)
                    {
                        MediaColor c = sb.Color;
                        double lum = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B);
                        bool isNeutral = Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B)) < 55;
                        if (isNeutral)
                        {
                            if (isLight && lum > 155) tb.Foreground = H("#0F172A");
                            else if (isLight && lum > 110) tb.Foreground = H("#475569");
                            else if (!isLight && lum < 85) tb.Foreground = H("#EEF4FF");
                            else if (!isLight && lum >= 85 && lum < 115) tb.Foreground = H("#9AA8C4");
                        }
                    }
                }
                else
                {
                    CheckBox chk = child as CheckBox;
                    if (chk != null)
                        chk.Foreground = isLight ? H("#1E293B") : H("#DCE6FA");
                }
                RecolorForTheme(child, isLight);
            }
        }

        private bool UpdatingLangUi = false;
        private DispatcherTimer QuickToastTimer;

        private void ApplyLanguage(string langCode, bool save)
        {
            if (UpdatingLangUi) return;
            UpdatingLangUi = true;
            if (save) Localization.SaveLanguage(langCode);
            else Localization.CurrentLang = Localization.NormalizeCode(langCode);

            try
            {
                if (CmbLangSelector != null)
                {
                    int idx = Localization.GetCurrentLangIndex();
                    if (CmbLangSelector.SelectedIndex != idx) CmbLangSelector.SelectedIndex = idx;
                }
                for (int s = 0; s < SidebarSectionHeaders.Count; s++)
                    SidebarSectionHeaders[s].Text = Localization.GetSectionTitle(s);
                for (int i = 0; i < TotalPageCount; i++)
                    if (TabBtns[i] != null && i < PageIcons.Length)
                        TabBtns[i].Content = PageIcons[i] + "   " + Localization.GetShortPageName(i);

                if (LblSearchHint != null) LblSearchHint.Text = Localization.T("search");
                if (LblThemeHeader != null) LblThemeHeader.Text = Localization.T("theme_hdr");
                if (LblLangHeader != null) LblLangHeader.Text = Localization.T("lang_hdr");
                if (BtnQuickAwake != null) BtnQuickAwake.Content = Localization.T("awake");

                string[] sl = Localization.GetSlogans();
                if (LblBrandSlogan != null && sl.Length > 0)
                {
                    SloganIdx = 0;
                    LblBrandSlogan.Text = sl[0];
                }
                if (LblPageTitle != null && ActiveTab >= 0 && ActiveTab < PageTitles.Length)
                    LblPageTitle.Text = Localization.GetPageTitle(ActiveTab, PageTitles[ActiveTab]);
                if (LblPageSub != null && ActiveTab >= 0 && ActiveTab < PageSubs.Length)
                    LblPageSub.Text = Localization.GetPageSub(ActiveTab, PageSubs[ActiveTab]);

                Localization.ApplyToVisualTree(this);

                if (save)
                {
                    int li = Localization.GetCurrentLangIndex();
                    ShowQuickToast(Localization.T("lang_changed") + Localization.SupportedLanguages[li].DisplayName);
                }
            }
            catch { }
            finally { UpdatingLangUi = false; }
        }

        private void RotateBrandSlogan()
        {
            if (LblBrandSlogan == null || !IsVisible || WindowState == WindowState.Minimized) return;
            try
            {
                string[] slogans = Localization.GetSlogans();
                if (slogans == null || slogans.Length == 0) slogans = EpicSlogans;
                var fadeOut = new System.Windows.Media.Animation.DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(280));
                fadeOut.Completed += (s, e) =>
                {
                    SloganIdx = (SloganIdx + 1) % slogans.Length;
                    LblBrandSlogan.Text = slogans[SloganIdx];
                    var fadeIn = new System.Windows.Media.Animation.DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(380));
                    LblBrandSlogan.BeginAnimation(OpacityProperty, fadeIn);
                };
                LblBrandSlogan.BeginAnimation(OpacityProperty, fadeOut);
            }
            catch { }
        }

        private void ShowQuickToast(string msg)
        {
            if (LblQuickToast == null) return;
            LblQuickToast.Text = msg;
            LblQuickToast.Visibility = Visibility.Visible;
            if (QuickToastTimer == null)
            {
                QuickToastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.5) };
                QuickToastTimer.Tick += (s, e) => { QuickToastTimer.Stop(); if (LblQuickToast != null) LblQuickToast.Visibility = Visibility.Collapsed; };
            }
            QuickToastTimer.Stop();
            QuickToastTimer.Start();
        }

        private void BuildMinimalUi()
        {
            ApplyDarkScrollBarStyle();

            Border shell = new Border
            {
                Background = H("#FF0B0E17"),
                BorderBrush = H("#232D46"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(0),
                ClipToBounds = true
            };
            ShellBorder = shell;
            // DragMove is ONLY attached to the top header bar & brand area so inner clicks NEVER conflict!

            Grid layout = new Grid();
            SidebarColDef = new ColumnDefinition { Width = new GridLength(240) };
            layout.ColumnDefinitions.Add(SidebarColDef);
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // ==================== LEFT SIDEBAR ====================
            Border sidebar = new Border
            {
                Background = H("#FF0D111A"),
                BorderBrush = H("#1E293B"),
                BorderThickness = new Thickness(0, 0, 1, 0),
                CornerRadius = new CornerRadius(14, 0, 0, 14),
                Padding = new Thickness(12, 14, 10, 12)
            };
            SidebarBorder = sidebar;
            DockPanel sideDock = new DockPanel();

            // Brand + Live Mini Telemetry + Instant Menu Search at top of sidebar (draggable area!)
            StackPanel brandBox = new StackPanel { Margin = new Thickness(2, 0, 4, 8), Background = MediaBrushes.Transparent };
            brandBox.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed && !IsInteractiveControl(e.OriginalSource as DependencyObject)) { try { DragMove(); } catch { } } };
            LblBrandTitle = new TextBlock { Text = "MEHNEX FPS BOOST CENTER", FontSize = 12.0, FontWeight = FontWeights.ExtraBold, Foreground = H(ThemeAccents[CurrentThemeIdx]), TextWrapping = TextWrapping.Wrap };
            brandBox.Children.Add(LblBrandTitle);
            LblBrandSlogan = new TextBlock { Text = EpicSlogans[0], FontSize = 9.6, Foreground = H("#7DD3FC"), Margin = new Thickness(0, 2, 0, 8), TextWrapping = TextWrapping.Wrap, MinHeight = 26 };
            brandBox.Children.Add(LblBrandSlogan);
            Border miniCard = new Border { Background = H("#121825"), BorderBrush = H("#1E293B"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 8) };
            MiniTelemetryCard = miniCard;
            LblSideMiniStats = new TextBlock { Text = "CPU: --°  •  GPU: --°\nRAM: --%  •  M: --", FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = H("#CBD5E1"), LineHeight = 16 };
            miniCard.Child = LblSideMiniStats;
            brandBox.Children.Add(miniCard);

            // Instant Sidebar Menu Search (never get lost!)
            Grid searchWrap = new Grid { Margin = new Thickness(0, 0, 0, 2) };
            TxtSidebarSearch = new TextBox { Height = 28, FontSize = 11.2, Padding = new Thickness(8, 4, 8, 4), ToolTip = "Menülerde hızlı ara (örn: fan, x3d, ram, ping, tema)" };
            TextBlock searchHint = new TextBlock { Text = Localization.T("search"), FontSize = 11, Foreground = H("#64748B"), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            LblSearchHint = searchHint;
            TxtSidebarSearch.TextChanged += (s, e) =>
            {
                searchHint.Visibility = string.IsNullOrEmpty(TxtSidebarSearch.Text) ? Visibility.Visible : Visibility.Collapsed;
                FilterSidebarMenus(TxtSidebarSearch.Text);
            };
            searchWrap.Children.Add(TxtSidebarSearch);
            searchWrap.Children.Add(searchHint);
            brandBox.Children.Add(searchWrap);

            DockPanel.SetDock(brandBox, Dock.Top);
            sideDock.Children.Add(brandBox);

            // Language + Theme Picker Footer at bottom of sidebar
            Border themeBar = new Border { Background = H("#0F1523"), BorderBrush = H("#1B2438"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 7, 9, 7), Margin = new Thickness(2, 8, 2, 0) };
            ThemeFooterBox = themeBar;
            StackPanel themeSp = new StackPanel();
            LblLangHeader = new TextBlock { Text = Localization.T("lang_hdr"), FontSize = 8.6, FontWeight = FontWeights.Bold, Foreground = H("#64748B"), Margin = new Thickness(0, 0, 0, 4) };
            themeSp.Children.Add(LblLangHeader);
            CmbLangSelector = new ComboBox { Height = 25, FontSize = 10.8, Margin = new Thickness(0, 0, 0, 7) };
            foreach (LangInfo li in Localization.SupportedLanguages) CmbLangSelector.Items.Add(li.DisplayName);
            CmbLangSelector.SelectedIndex = Localization.GetCurrentLangIndex();
            CmbLangSelector.SelectionChanged += (s, e) =>
            {
                if (CmbLangSelector.SelectedIndex >= 0 && CmbLangSelector.SelectedIndex < Localization.SupportedLanguages.Length)
                {
                    string picked = Localization.SupportedLanguages[CmbLangSelector.SelectedIndex].Code;
                    if (picked != Localization.CurrentLang) ApplyLanguage(picked, true);
                }
            };
            themeSp.Children.Add(CmbLangSelector);

            LblThemeHeader = new TextBlock { Text = Localization.T("theme_hdr"), FontSize = 8.6, FontWeight = FontWeights.Bold, Foreground = H("#64748B"), Margin = new Thickness(0, 0, 0, 4) };
            themeSp.Children.Add(LblThemeHeader);
            CmbThemeSelector = new ComboBox { Height = 26, FontSize = 11, Margin = new Thickness(0, 0, 0, 6) };
            foreach (string tn in ThemeNames) CmbThemeSelector.Items.Add(tn);
            CmbThemeSelector.SelectedIndex = CurrentThemeIdx;
            CmbThemeSelector.SelectionChanged += (s, e) =>
            {
                if (CmbThemeSelector.SelectedIndex >= 0 && CmbThemeSelector.SelectedIndex != CurrentThemeIdx)
                    ApplyTheme(CmbThemeSelector.SelectedIndex, true);
            };
            themeSp.Children.Add(CmbThemeSelector);

            StackPanel dotRow = new StackPanel { Orientation = Orientation.Horizontal };
            int[] quickDotIdx = { 0, 1, 2, 7, 8 }; // Cyan, ROG Red, Emerald, Clean Light, Warm Light
            for (int t = 0; t < 5; t++)
            {
                int capIdx = quickDotIdx[t];
                Border dot = new Border
                {
                    Width = 17, Height = 17, CornerRadius = new CornerRadius(9),
                    Background = H(ThemeAccents[capIdx]), Margin = new Thickness(0, 0, 7, 0),
                    Cursor = Cursors.Hand, ToolTip = ThemeNames[capIdx]
                };
                dot.MouseLeftButtonUp += (s, e) => ApplyTheme(capIdx, true);
                ThemeDots[t] = dot;
                dotRow.Children.Add(dot);
            }
            themeSp.Children.Add(dotRow);
            themeBar.Child = themeSp;
            DockPanel.SetDock(themeBar, Dock.Bottom);
            sideDock.Children.Add(themeBar);

            // Clean 20-Item Categorized Sidebar Navigation (Every Feature Has Its Own Direct 1-Click Menu!)
            ScrollViewer navScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 3, 0) };
            StackPanel navList = new StackPanel { Margin = new Thickness(0, 2, 0, 4) };
            SidebarRowMap.Clear();
            SidebarSectionHeaders.Clear();
            for (int sec = 0; sec < SidebarSectionTitles.Length; sec++)
            {
                TextBlock secHdr = new TextBlock
                {
                    Text = SidebarSectionTitles[sec],
                    FontSize = 9.2, FontWeight = FontWeights.Bold, Foreground = H("#64748B"),
                    Margin = new Thickness(8, sec == 0 ? 2 : 10, 0, 4)
                };
                SidebarSectionHeaders.Add(secHdr);
                navList.Children.Add(secHdr);

                foreach (int pid in SidebarSectionPages[sec])
                {
                    int capPid = pid;
                    Grid gBtn = new Grid { Margin = new Thickness(0, 1, 0, 1) };
                    Border ind = new Border { Width = 3, Height = 18, CornerRadius = new CornerRadius(2), Background = MediaBrushes.Transparent, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
                    TabIndicators[capPid] = ind;
                    Button b = new Button
                    {
                        Content = PageIcons[capPid] + "   " + ShortPageNames[capPid],
                        Height = 32, Padding = new Thickness(11, 0, 8, 0),
                        HorizontalContentAlignment = HorizontalAlignment.Left,
                        BorderThickness = new Thickness(0), FontSize = 11.7, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand
                    };
                    b.Click += (s, e) => SelectTab(capPid);
                    TabBtns[capPid] = b;
                    gBtn.Children.Add(b);
                    gBtn.Children.Add(ind);
                    SidebarRowMap[capPid] = gBtn;
                    navList.Children.Add(gBtn);
                }
            }
            navScroll.Content = navList;
            sideDock.Children.Add(navScroll);
            sidebar.Child = sideDock;
            Grid.SetColumn(sidebar, 0);
            layout.Children.Add(sidebar);

            // ==================== RIGHT MAIN CONTENT ====================
            DockPanel mainArea = new DockPanel { Margin = new Thickness(18, 13, 14, 14) };

            // Top Page Banner + Quick Command Pills + Window Controls
            DockPanel header = new DockPanel { Margin = new Thickness(0, 0, 0, 12), Background = MediaBrushes.Transparent };
            header.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2) WindowState = (WindowState == WindowState.Maximized) ? WindowState.Normal : WindowState.Maximized;
                else if (!IsInteractiveControl(e.OriginalSource as DependencyObject)) { try { DragMove(); } catch { } }
            };

            StackPanel rightControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            LblQuickToast = new TextBlock
            {
                Text = "", FontSize = 10.2, FontWeight = FontWeights.SemiBold, Foreground = H("#10E88A"),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0),
                MaxWidth = 175, TextTrimming = TextTrimming.CharacterEllipsis, Visibility = Visibility.Collapsed
            };
            rightControls.Children.Add(LblQuickToast);

            BtnQuickUpdate = new Button
            {
                Content = "🔄 v" + AutoUpdater.CurrentVersion, Height = 28, Padding = new Thickness(9, 0, 9, 0), Margin = new Thickness(0, 0, 5, 0),
                Background = H("#141B2D"), Foreground = H("#9AA8C4"), BorderBrush = H("#222E4A"), BorderThickness = new Thickness(1),
                FontSize = 11, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand, ToolTip = "Yeni sürüm kontrol et ve tek tıkla güncelle"
            };
            BtnQuickUpdate.Click += (s, e) => OnUpdateButtonClicked();
            rightControls.Children.Add(BtnQuickUpdate);

            BtnQuickHud = new Button
            {
                Content = "🎮 FPS HUD", Height = 28, Padding = new Thickness(9, 0, 9, 0), Margin = new Thickness(0, 0, 5, 0),
                Background = H("#141B2D"), Foreground = H("#9AA8C4"), BorderBrush = H("#222E4A"), BorderThickness = new Thickness(1),
                FontSize = 11, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand, ToolTip = "Oyun içi canlı FPS, sıcaklık ve Hz/ms sayacını aç/kapat"
            };
            BtnQuickHud.Click += (s, e) => ToggleHudOverlay();
            rightControls.Children.Add(BtnQuickHud);

            BtnQuickAwake = new Button
            {
                Content = "☕ Uyanık", Height = 28, Padding = new Thickness(9, 0, 9, 0), Margin = new Thickness(0, 0, 5, 0),
                Background = H("#141B2D"), Foreground = H("#9AA8C4"), BorderBrush = H("#222E4A"), BorderThickness = new Thickness(1),
                FontSize = 11, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand, ToolTip = "Ekran kapanmasını ve uyku modunu engelle"
            };
            BtnQuickAwake.Click += (s, e) => ToggleKeepAwakeUi();
            rightControls.Children.Add(BtnQuickAwake);

            Button btnQuickRam = new Button
            {
                Content = "🧹 RAM", Height = 28, Padding = new Thickness(9, 0, 9, 0), Margin = new Thickness(0, 0, 5, 0),
                Background = H("#141B2D"), Foreground = H("#9AA8C4"), BorderBrush = H("#222E4A"), BorderThickness = new Thickness(1),
                FontSize = 11, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand, ToolTip = "Kullanılmayan RAM önbelleğini anında boşalt"
            };
            btnQuickRam.Click += (s, e) =>
            {
                btnQuickRam.IsEnabled = false;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = MemoryEngine.DeepPurgeRam(true, true, true);
                    Dispatcher.BeginInvoke(new Action(() => { btnQuickRam.IsEnabled = true; ShowQuickToast(res.Split('•')[0].Trim()); }));
                });
            };
            rightControls.Children.Add(btnQuickRam);

            BtnQuickTopmost = new Button
            {
                Content = "📌", Width = 28, Height = 28, Margin = new Thickness(0, 0, 8, 0),
                Background = H("#141B2D"), Foreground = H("#9AA8C4"), BorderBrush = H("#222E4A"), BorderThickness = new Thickness(1),
                FontSize = 11, Cursor = Cursors.Hand, ToolTip = "Pencereyi her zaman üstte tut (Aç/Kapat)"
            };
            BtnQuickTopmost.Click += (s, e) =>
            {
                Topmost = !Topmost;
                BtnQuickTopmost.Background = Topmost ? H(ThemeActiveBgs[CurrentThemeIdx]) : H("#141B2D");
                BtnQuickTopmost.Foreground = Topmost ? H(ThemeAccents[CurrentThemeIdx]) : H("#9AA8C4");
                ShowQuickToast(Topmost ? "Her zaman üstte: AÇIK" : "Her zaman üstte: KAPALI");
            };
            rightControls.Children.Add(BtnQuickTopmost);

            Button btnMax = new Button
            {
                Content = "□", Width = 30, Height = 28, Margin = new Thickness(0, 0, 5, 0), Background = H("#151C2E"),
                Foreground = H("#9AA8C4"), BorderThickness = new Thickness(0), FontSize = 13, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand, ToolTip = "Tam Ekran / Normal"
            };
            btnMax.Click += (s, e) => WindowState = (WindowState == WindowState.Maximized) ? WindowState.Normal : WindowState.Maximized;
            rightControls.Children.Add(btnMax);

            Button btnClose = new Button
            {
                Content = "—", Width = 30, Height = 28, Background = H("#151C2E"),
                Foreground = H("#9AA8C4"), BorderThickness = new Thickness(0), FontWeight = FontWeights.Bold, Cursor = Cursors.Hand, ToolTip = "Sistem Tepsisine Küçült"
            };
            btnClose.Click += (s, e) =>
            {
                if (AppSettings.MinimizeToTray) Hide();
                else { try { GlobalRawInputMonitor.Stop(); } catch { } Application.Current.Shutdown(); }
            };
            rightControls.Children.Add(btnClose);

            DockPanel.SetDock(rightControls, Dock.Right);
            header.Children.Add(rightControls);

            DockPanel heroTitleRow = new DockPanel();
            PageIconBadge = new Border
            {
                Width = 38, Height = 38, CornerRadius = new CornerRadius(11),
                Background = H(ThemeActiveBgs[CurrentThemeIdx]), BorderBrush = H(ThemeCardBorders[CurrentThemeIdx]),
                BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center
            };
            LblPageIcon = new TextBlock { Text = PageIcons[14], FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            PageIconBadge.Child = LblPageIcon;
            DockPanel.SetDock(PageIconBadge, Dock.Left);
            heroTitleRow.Children.Add(PageIconBadge);

            StackPanel pgTitleSp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            LblPageTitle = new TextBlock { Text = PageTitles[14], FontSize = 18, FontWeight = FontWeights.Bold, Foreground = H("#F4F7FF"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 10, 0) };
            LblPageSub = new TextBlock { Text = PageSubs[14], FontSize = 11.2, Foreground = H("#8A9AB8"), Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            pgTitleSp.Children.Add(LblPageTitle); pgTitleSp.Children.Add(LblPageSub);
            heroTitleRow.Children.Add(pgTitleSp);
            header.Children.Add(heroTitleRow);
            DockPanel.SetDock(header, Dock.Top);
            mainArea.Children.Add(header);

            HeaderDivider = new Border { Height = 1, Background = H("#1E293B"), Margin = new Thickness(0, 0, 0, 10) };
            DockPanel.SetDock(HeaderDivider, Dock.Top);
            mainArea.Children.Add(HeaderDivider);

            // Clean Plain-Turkish "What does this page do?" Guide Strip on EVERY page!
            PageGuideBanner = new Border
            {
                Background = H("#0F182A"), BorderBrush = H("#1E3252"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 0, 12)
            };
            LblPageGuide = new TextBlock { Text = PageGuides[14], FontSize = 11.2, Foreground = H("#93C5FD"), TextWrapping = TextWrapping.Wrap };
            PageGuideBanner.Child = LblPageGuide;
            DockPanel.SetDock(PageGuideBanner, Dock.Top);
            mainArea.Children.Add(PageGuideBanner);

            // Scrollable Page Host (24 Dedicated, Clean, Single-Purpose Pages!)
            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 6, 0) };
            Grid contentGrid = new Grid();
            for (int i = 0; i < TotalPageCount; i++)
            {
                TabPages[i] = new StackPanel { Visibility = (i == 14 ? Visibility.Visible : Visibility.Collapsed) };
                contentGrid.Children.Add(TabPages[i]);
            }

            BuildTempTab(TabPages[0]);
            BuildFanTab(TabPages[1]);
            BuildBattTab(TabPages[2]);
            BuildRgbTab(TabPages[3]);
            BuildMouseTab(TabPages[4]);
            BuildAudioAndReactionTab(TabPages[5]);
            BuildDriverTab(TabPages[6]);
            BuildFpsBoostTab(TabPages[7]);
            BuildSpecsTab(TabPages[8]);
            BuildDailyToolsTab(TabPages[9]);
            BuildNetworkDiskTab(TabPages[10]);
            BuildRamAndLimiterTab(TabPages[11]);
            BuildRecorderAndShortcutsTab(TabPages[12]);
            BuildHudStudioTab(TabPages[13]);
            BuildBoostCenterTab(TabPages[14]);
            BuildFormatBiosTab(TabPages[15]);
            BuildUiStudioTab(TabPages[16]);
            BuildX3dTab(TabPages[17]);
            BuildAppLimiterTab(TabPages[18]);
            BuildShortcutsTab(TabPages[19]);
            BuildBugReportTab(TabPages[20]);
            BuildSettingsTab(TabPages[21]);
            BuildFrameGenTab(TabPages[22]);
            BuildProFpsVaultTab(TabPages[23]);

            sv.Content = contentGrid;
            mainArea.Children.Add(sv);
            Grid.SetColumn(mainArea, 1);
            layout.Children.Add(mainArea);

            Grid shellOverlay = new Grid();
            shellOverlay.Children.Add(layout);
            // TopAccentStrip only shown when RGB Edge Border is OFF so rounded RGB corners stay 100% smooth & oval!
            TopAccentStrip = new Border
            {
                Height = 2.0, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
                Margin = new Thickness(16, 0, 16, 0), CornerRadius = new CornerRadius(1),
                Visibility = UiRgbEdgeEnabled ? Visibility.Collapsed : Visibility.Visible,
                Background = new System.Windows.Media.LinearGradientBrush(
                    (MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(ThemeAccents[CurrentThemeIdx]),
                    (MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(ThemeSecondaries[CurrentThemeIdx]), 0)
            };
            shellOverlay.Children.Add(TopAccentStrip);
            // Smooth rounded RGB Edge applied directly to ShellBorder so ALL 4 corners are perfectly oval!
            RgbEdgeBorder = shell;
            UpdateRgbEdgeFrame();
            TextBlock gripHint = new TextBlock
            {
                Text = "◢", FontSize = 10, Foreground = H("#4A5674"),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 4, 2), IsHitTestVisible = false
            };
            shellOverlay.Children.Add(gripHint);
            shell.Child = shellOverlay;
            Content = shell;

            SelectTab(14);
        }

        private static bool IsInteractiveControl(DependencyObject d)
        {
            while (d != null)
            {
                if (d is System.Windows.Controls.Primitives.ButtonBase ||
                    d is Slider ||
                    d is TextBox ||
                    d is ComboBox ||
                    d is ComboBoxItem ||
                    d is ListBoxItem ||
                    d is System.Windows.Controls.Primitives.ScrollBar ||
                    d is System.Windows.Controls.Primitives.Thumb)
                    return true;
                FrameworkElement fe = d as FrameworkElement;
                if (fe != null && fe.Cursor == Cursors.Hand)
                    return true;
                d = VisualTreeHelper.GetParent(d);
            }
            return false;
        }

        private bool DriverTabScannedOnce = false;

        private void FilterSidebarMenus(string query)
        {
            string q = (query ?? "").Trim().ToLowerInvariant();
            for (int sec = 0; sec < SidebarSectionPages.Length; sec++)
            {
                int visInSec = 0;
                foreach (int pid in SidebarSectionPages[sec])
                {
                    bool match = string.IsNullOrEmpty(q)
                        || ShortPageNames[pid].ToLowerInvariant().Contains(q)
                        || PageTitles[pid].ToLowerInvariant().Contains(q)
                        || PageSubs[pid].ToLowerInvariant().Contains(q);
                    FrameworkElement row;
                    if (SidebarRowMap.TryGetValue(pid, out row) && row != null)
                        row.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                    if (match) visInSec++;
                }
                if (sec < SidebarSectionHeaders.Count && SidebarSectionHeaders[sec] != null)
                    SidebarSectionHeaders[sec].Visibility = visInSec > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void SelectTab(int idx)
        {
            if (idx < 0 || idx >= TotalPageCount) idx = 14;
            ActiveTab = idx;
            string effAccHex = (!string.IsNullOrEmpty(CustomAccentOverride) && CustomAccentOverride.StartsWith("#")) ? CustomAccentOverride : ThemeAccents[CurrentThemeIdx];
            MediaBrush acc = H(effAccHex);
            MediaBrush actBg = H(ThemeActiveBgs[CurrentThemeIdx]);
            bool light = UseCustomTheme ? CustIsLight : ThemeIsLight[CurrentThemeIdx];
            MediaBrush idleFg = light ? H("#475569") : H("#94A3B8");

            for (int i = 0; i < TotalPageCount; i++)
            {
                if (TabPages[i] != null) TabPages[i].Visibility = (i == idx ? Visibility.Visible : Visibility.Collapsed);
                bool isAct = (i == idx);
                if (TabBtns[i] != null)
                {
                    TabBtns[i].Background = isAct ? actBg : MediaBrushes.Transparent;
                    TabBtns[i].Foreground = isAct ? acc : idleFg;
                    TabBtns[i].FontWeight = isAct ? FontWeights.Bold : FontWeights.SemiBold;
                }
                if (TabIndicators[i] != null)
                    TabIndicators[i].Background = isAct ? acc : MediaBrushes.Transparent;
            }

            if (LblPageIcon != null && idx < PageIcons.Length) LblPageIcon.Text = PageIcons[idx];
            if (LblPageTitle != null && idx < PageTitles.Length) LblPageTitle.Text = Localization.GetPageTitle(idx, PageTitles[idx]);
            if (LblPageSub != null && idx < PageSubs.Length) LblPageSub.Text = Localization.GetPageSub(idx, PageSubs[idx]);
            if (LblPageGuide != null && idx < PageGuides.Length) LblPageGuide.Text = PageGuides[idx];
            if (LastSnapshot != null && (idx == 0 || idx == 1 || idx == 2 || idx == 3 || idx == 4 || idx == 5 || idx == 14))
                Render(LastSnapshot);
            if (idx == 3 && !RgbDevicesScannedOnce) { RgbDevicesScannedOnce = true; ScanRgbDevicesUi(); }
            if (idx == 5) RefreshAudioEndpoints();
            if (idx == 6 && !DriverTabScannedOnce) { DriverTabScannedOnce = true; RunHardwareDriverScan(); }
            if (idx == 7 && !GamesScannedOnce) { GamesScannedOnce = true; RunGameScan(); }
            if (idx == 8 && !SpecsLoadedOnce) { SpecsLoadedOnce = true; LoadHardwareSpecsUi(); }
            if (idx == 10 && !DiskTabLoadedOnce) { DiskTabLoadedOnce = true; RefreshDrivesAndProcsUi(); }
            if (idx == 18 && !LimiterLoadedOnce) { LimiterLoadedOnce = true; RefreshLimiterAppsUi(); }
        }

        private Border MinimalRow(out StackPanel inner)
        {
            Border b = new Border { Background = H(ThemeCardBgs[CurrentThemeIdx]), BorderBrush = H(ThemeCardBorders[CurrentThemeIdx]), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(16, 13, 16, 13), Margin = new Thickness(0, 0, 0, 11) };
            AllCardBorders.Add(b);
            inner = new StackPanel();
            b.Child = inner;
            return b;
        }

        private Border MakeTransientCard(out StackPanel inner)
        {
            Border b = new Border { Background = H(ThemeCardBgs[CurrentThemeIdx]), BorderBrush = H(ThemeCardBorders[CurrentThemeIdx]), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(16, 13, 16, 13), Margin = new Thickness(0, 0, 0, 11) };
            inner = new StackPanel();
            b.Child = inner;
            return b;
        }

        private Button MakeInfoBtn(string title, string whatItDoes, string whatItChanges, string tip)
        {
            Button b = new Button
            {
                Content = "?",
                Width = 20, Height = 20,
                Margin = new Thickness(6, 0, 0, 0),
                Background = H("#1E2842"),
                Foreground = H("#00D8FF"),
                BorderThickness = new Thickness(0),
                FontSize = 11, FontWeight = FontWeights.ExtraBold,
                Cursor = Cursors.Hand,
                ToolTip = "Detaylı bilgi için tıkla",
                VerticalAlignment = VerticalAlignment.Center
            };
            b.Click += (s, e) => ShowDetailPopup(title, whatItDoes, whatItChanges, tip);
            return b;
        }

        private DockPanel MakeCheckWithInfo(CheckBox cb, string title, string whatItDoes, string whatItChanges, string tip)
        {
            DockPanel dp = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            Button bi = MakeInfoBtn(title, whatItDoes, whatItChanges, tip);
            DockPanel.SetDock(bi, Dock.Right);
            dp.Children.Add(bi);
            cb.VerticalAlignment = VerticalAlignment.Center;
            cb.Margin = new Thickness(0);
            dp.Children.Add(cb);
            return dp;
        }

        private void ShowDetailPopup(string title, string whatItDoes, string whatItChanges, string tip)
        {
            Window dlg = new Window
            {
                Title = "Detay — " + title,
                Width = 440, SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = MediaBrushes.Transparent,
                ResizeMode = ResizeMode.NoResize,
                Topmost = true,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI")
            };

            Border box = new Border
            {
                Background = H("#FC121726"), BorderBrush = H("#00D8FF"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12), Padding = new Thickness(18)
            };
            StackPanel sp = new StackPanel();
            DockPanel hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            Button bX = new Button { Content = "✕", Width = 26, Height = 24, Background = H("#1F263B"), Foreground = H("#CBD5E1"), BorderThickness = new Thickness(0), Cursor = Cursors.Hand };
            bX.Click += (s, e) => dlg.Close();
            DockPanel.SetDock(bX, Dock.Right);
            hdr.Children.Add(bX);
            hdr.Children.Add(new TextBlock { Text = "ℹ  " + title, FontSize = 14, FontWeight = FontWeights.Bold, Foreground = H("#00D8FF"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(hdr);

            sp.Children.Add(new TextBlock { Text = "NE İŞE YARAR?", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = H("#00E68A"), Margin = new Thickness(0, 0, 0, 3) });
            sp.Children.Add(new TextBlock { Text = whatItDoes, FontSize = 12, Foreground = H("#E6EEFF"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });

            sp.Children.Add(new TextBlock { Text = "SİSTEMDE NEYİ DEĞİŞTİRİR?", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = H("#FFB800"), Margin = new Thickness(0, 0, 0, 3) });
            sp.Children.Add(new TextBlock { Text = whatItChanges, FontSize = 11.5, Foreground = H("#CBD5E1"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });

            if (!string.IsNullOrEmpty(tip))
            {
                Border tipBox = new Border { Background = H("#192238"), CornerRadius = new CornerRadius(7), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 12) };
                tipBox.Child = new TextBlock { Text = "💡 " + tip, FontSize = 11, Foreground = H("#93C5FD"), TextWrapping = TextWrapping.Wrap };
                sp.Children.Add(tipBox);
            }

            Button bOk = new Button { Content = "Anladım", Height = 34, Background = H("#0095CC"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bOk.Click += (s, e) => dlg.Close();
            sp.Children.Add(bOk);

            box.Child = sp;
            dlg.Content = box;
            dlg.ShowDialog();
        }

        private void BuildTempTab(StackPanel p)
        {
            StackPanel spCpu, spGpu, spRam, spMb, spDsk;

            // CPU + GPU Side-by-Side Hero Cards!
            Grid heroGrid = new Grid { Margin = new Thickness(0, 0, 0, 0) };
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition());
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition());

            // CPU
            Border bCpu = MinimalRow(out spCpu); bCpu.Margin = new Thickness(0, 0, 5, 9);
            Grid.SetColumn(bCpu, 0); heroGrid.Children.Add(bCpu);
            DockPanel dCpu = new DockPanel();
            Button biCpu = MakeInfoBtn("İşlemci (CPU) Sensörü", "İşlemcinin anlık çekirdek sıcaklığını ve toplam kullanım yüzdesini gerçek zamanlı gösterir.", "Sadece okuma yapar (PawnIO / LibreHardwareMonitor üzerinden) — sistem ayarlarını değiştirmez.", "Oyunlarda 80°C altı idealdir; 90°C üstünde fanları %100'e çekmek önerilir.");
            DockPanel.SetDock(biCpu, Dock.Right);
            dCpu.Children.Add(biCpu);
            LblCpuVal = new TextBlock { Text = "--°C", FontSize = 20, FontWeight = FontWeights.ExtraBold, Foreground = H("#00D8FF") };
            DockPanel.SetDock(LblCpuVal, Dock.Right);
            dCpu.Children.Add(LblCpuVal);
            LblCpuTitle = new TextBlock { Text = "İşlemci (CPU)", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = H("#E6EEFF"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            dCpu.Children.Add(LblCpuTitle);
            LblCpuMeta = new TextBlock { Text = "Yük: --%  •  Saat: -- MHz  •  Güç: --W", FontSize = 11, Foreground = H("#8F9DB8"), Margin = new Thickness(0, 4, 0, 6) };
            BarCpu = new ProgressBar { Height = 5, Maximum = 100, Background = H("#1C2438"), Foreground = H("#00E5FF"), BorderThickness = new Thickness(0) };
            Border cpuSparkWrap = new Border { Background = H("#0A0E18"), BorderBrush = H("#192236"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7), Height = 46, Margin = new Thickness(0, 8, 0, 0), ClipToBounds = true };
            CpuSparkCanvas = new Canvas { Background = MediaBrushes.Transparent };
            cpuSparkWrap.Child = CpuSparkCanvas;
            LblCpuCores = new TextBlock { Text = "", FontSize = 9.8, Foreground = H("#6E82A4"), Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
            spCpu.Children.Add(dCpu); spCpu.Children.Add(LblCpuMeta); spCpu.Children.Add(BarCpu); spCpu.Children.Add(cpuSparkWrap); spCpu.Children.Add(LblCpuCores);

            // GPU
            Border bGpu = MinimalRow(out spGpu); bGpu.Margin = new Thickness(5, 0, 0, 9);
            Grid.SetColumn(bGpu, 1); heroGrid.Children.Add(bGpu);
            DockPanel dGpu = new DockPanel();
            Button biGpu = MakeInfoBtn("Ekran Kartı (GPU) Sensörü", "Ekran kartının ana çekirdek ısısını, en sıcak noktasını (HotSpot), VRAM belleğini ve anlık watt tüketimini gösterir.", "Sadece okuma yapar — overclock veya voltaj değişikliği yapmaz.", "HotSpot genelde çekirdek ısısından 10-15°C yüksek olur, bu normaldir.");
            DockPanel.SetDock(biGpu, Dock.Right);
            dGpu.Children.Add(biGpu);
            LblGpuVal = new TextBlock { Text = "--°C", FontSize = 20, FontWeight = FontWeights.ExtraBold, Foreground = H("#00E68A") };
            DockPanel.SetDock(LblGpuVal, Dock.Right);
            dGpu.Children.Add(LblGpuVal);
            LblGpuTitle = new TextBlock { Text = "Ekran Kartı (GPU)", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = H("#E6EEFF"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            dGpu.Children.Add(LblGpuTitle);
            LblGpuMeta = new TextBlock { Text = "HotSpot: -- • VRAM: -- • Güç: --W", FontSize = 11, Foreground = H("#8F9DB8"), Margin = new Thickness(0, 4, 0, 6) };
            BarGpu = new ProgressBar { Height = 5, Maximum = 100, Background = H("#1C2438"), Foreground = H("#10E88A"), BorderThickness = new Thickness(0) };
            Border gpuSparkWrap = new Border { Background = H("#0A0E18"), BorderBrush = H("#192236"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7), Height = 46, Margin = new Thickness(0, 8, 0, 0), ClipToBounds = true };
            GpuSparkCanvas = new Canvas { Background = MediaBrushes.Transparent };
            gpuSparkWrap.Child = GpuSparkCanvas;
            spGpu.Children.Add(dGpu); spGpu.Children.Add(LblGpuMeta); spGpu.Children.Add(BarGpu); spGpu.Children.Add(gpuSparkWrap);

            p.Children.Add(heroGrid);

            // RAM
            p.Children.Add(MinimalRow(out spRam));
            DockPanel dRam = new DockPanel();
            Button biRam = MakeInfoBtn("Bellek (RAM) Sensörü", "Kullanılan RAM miktarını ve (modüllerde SPD ısı çipi varsa) her bir RAM çubuğunun sıcaklığını gösterir.", "Sadece okuma yapar. DDR5 RAM'lerde genelde ısı sensörü bulunur, bazı DDR4/laptop RAM'lerde fiziksel ısı sensörü yoktur.", "RAM kullanımı %85 üstündeyse FPS/Ping sekmesindeki RAM Temizleme özelliğini kullanabilirsin.");
            DockPanel.SetDock(biRam, Dock.Right);
            dRam.Children.Add(biRam);
            LblRamVal = new TextBlock { Text = "--°C", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = H("#C48BFF") };
            DockPanel.SetDock(LblRamVal, Dock.Right);
            dRam.Children.Add(LblRamVal);
            LblRamTitle = new TextBlock { Text = "Bellek (RAM)", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = H("#E6EEFF"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 10, 0) };
            dRam.Children.Add(LblRamTitle);
            LblRamMeta = new TextBlock { Text = "Kullanım: --%", FontSize = 11, Foreground = H("#8F9DB8"), Margin = new Thickness(0, 2, 0, 6) };
            BarRam = new ProgressBar { Height = 4, Maximum = 100, Background = H("#232A3E"), Foreground = H("#C48BFF"), BorderThickness = new Thickness(0) };
            LblRamChipMeta = new TextBlock { Text = "🧬 Çip & Die (SPD): Detaylar için 'Donanım Özeti' sekmesine tıkla", FontSize = 10.5, Foreground = H("#7DD3FC"), Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
            spRam.Children.Add(dRam); spRam.Children.Add(LblRamMeta); spRam.Children.Add(BarRam); spRam.Children.Add(LblRamChipMeta);

            // Anakart
            p.Children.Add(MinimalRow(out spMb));
            LblMoboTitle = new TextBlock { Text = "Anakart", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = H("#8F9DB8"), Margin = new Thickness(0, 0, 0, 6) };
            spMb.Children.Add(LblMoboTitle);
            PanelMobo = new StackPanel();
            spMb.Children.Add(PanelMobo);

            // Disks
            p.Children.Add(MinimalRow(out spDsk));
            spDsk.Children.Add(new TextBlock { Text = "Diskler  (NVMe / SSD)", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = H("#8F9DB8"), Margin = new Thickness(0, 0, 0, 6) });
            PanelDisks = new StackPanel();
            spDsk.Children.Add(PanelDisks);
        }

        private void BuildFanTab(StackPanel p)
        {
            DockPanel topRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            Button btnAllAuto = new Button
            {
                Content = "Tümü Oto", Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(6, 0, 0, 0),
                Background = H("#1F263B"), Foreground = H("#00D8FF"), BorderThickness = new Thickness(0), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand
            };
            btnAllAuto.Click += (s, e) => { Engine.SetAllFansAuto(); ShowQuickToast("Tüm fanlar Oto (BIOS) modunda"); };
            Button btnAll100 = new Button
            {
                Content = "Tümü %100", Padding = new Thickness(9, 5, 9, 5),
                Background = H("#8F1830"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand
            };
            btnAll100.Click += (s, e) =>
            {
                ThreadPool.QueueUserWorkItem(_ => Engine.SetAllFansPercent(100f));
                UpdatingFanSliders = true;
                foreach (var kv in FanSliders) kv.Value.Value = 100;
                UpdatingFanSliders = false;
                ShowQuickToast("Tüm fanlar %100'e kilitlendi 🔒");
            };
            DockPanel.SetDock(btnAllAuto, Dock.Right);
            DockPanel.SetDock(btnAll100, Dock.Right);
            Button biFan = MakeInfoBtn("Fan Kontrolü & 500ms Kilit", "İşlemci, kasa ve ekran kartı fanlarının hızını %25-%100 arasında anlık ayarlamanı sağlar.", "Anakart SuperIO / GPU PWM kontrolcüsüne hedef yüzde yazar ve her 500ms'de bir tazeleyerek MSI Center gibi uygulamaların hızı düşürmesini engeller.", "'Oto' veya 'Tümü Oto' dediğinde kontrolü anında anakart BIOS'una geri verir. Güvenlik için manuel alt sınır %25'tir.");
            DockPanel.SetDock(biFan, Dock.Right);
            topRow.Children.Add(biFan);
            topRow.Children.Add(btnAllAuto);
            topRow.Children.Add(btnAll100);
            topRow.Children.Add(new TextBlock { Text = "Aktif Fanlar (BIOS Oto — İstediğini Ayarla)", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = H("#8F9DB8"), VerticalAlignment = VerticalAlignment.Center });
            p.Children.Add(topRow);

            CheckBox chkAllFans = new CheckBox { Content = "Tüm PWM/Anakart Fan Kanallarını Göster (0 RPM dahil)", IsChecked = false, Foreground = H("#9AA8C4"), FontSize = 11, Margin = new Thickness(2, 0, 0, 8) };
            chkAllFans.Click += (s, e) => { Engine.ShowAllFanChannels = chkAllFans.IsChecked == true; LastFanSignature = ""; };
            p.Children.Add(chkAllFans);

            PanelFans = new StackPanel();
            p.Children.Add(PanelFans);

            LblSuperIoNote = new TextBlock
            {
                Text = "Not: Kasa ve işlemci fan kontrolü için resmi imzalı PawnIO sürücüsünün kurulu ve çalışıyor olması gerekir (Mehnex FPS Boost Center Kurulum otomatik kurar).",
                FontSize = 11, Foreground = H("#7A88A8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 8, 4, 0)
            };
            p.Children.Add(LblSuperIoNote);

            // MSI Center Fan Integration & Accelerator (auto-shown ONLY on PCs with MSI Center services installed!)
            try
            {
                bool hasMsi = false;
                string[] msiSvcs = { "MSI_Center_Service", "MSI_Case_Service" };
                foreach (string sn in msiSvcs)
                {
                    try { using (var sc = new System.ServiceProcess.ServiceController(sn)) { var st = sc.Status; hasMsi = true; } } catch { }
                }
                if (hasMsi)
                {
                    StackPanel spMsi;
                    Border msiCard = MinimalRow(out spMsi);
                    spMsi.Children.Add(new TextBlock { Text = "⚡ MSI Center Fan Entegrasyonu & Hızlandırıcı", FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = H("#FFB800"), Margin = new Thickness(0, 0, 0, 4) });
                    TextBlock lblMsiSt = new TextBlock { Text = "MSI Center ve Mehnex FPS Boost Center aynı anda SuperIO çipine yazarsa egzoz/kasa fanı dur-kalk yapabilir. Tek tıkla çakışmasız moda geç veya MSI Center'ı hızlandır.", FontSize = 10.8, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
                    spMsi.Children.Add(lblMsiSt);

                    WrapPanel msiBtns = new WrapPanel();
                    Button bStopMsi = new Button { Content = "⚡ Çakışmasız Mod (MSI Fan Servisini Durdur)", Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#3B2B14"), Foreground = H("#FFB800"), BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
                    bStopMsi.Click += (snd, ev) =>
                    {
                        bStopMsi.IsEnabled = false;
                        ThreadPool.QueueUserWorkItem(_ =>
                        {
                            int stopped = 0;
                            foreach (string sn in msiSvcs)
                            {
                                try
                                {
                                    using (var sc = new System.ServiceProcess.ServiceController(sn))
                                    {
                                        if (sc.Status == System.ServiceProcess.ServiceControllerStatus.Running)
                                        {
                                            sc.Stop();
                                            sc.WaitForStatus(System.ServiceProcess.ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(5));
                                            stopped++;
                                        }
                                    }
                                }
                                catch { }
                            }
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                bStopMsi.IsEnabled = true;
                                lblMsiSt.Text = "✓ Çakışmasız Mod aktif (" + stopped + " MSI fan servisi durduruldu) — Artık tüm fanları sıfır çakışmayla Mehnex FPS Boost Center yönetir!";
                                lblMsiSt.Foreground = H("#10E88A");
                                ShowQuickToast("MSI Fan Çakışması Kesildi ✓");
                            }));
                        });
                    };

                    Button bStartMsi = new Button { Content = "▶ MSI Center Fan Moduna Geç", Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#1A2338"), Foreground = H("#00E5FF"), BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
                    bStartMsi.Click += (snd, ev) =>
                    {
                        Engine.SetAllFansAuto();
                        ThreadPool.QueueUserWorkItem(_ =>
                        {
                            foreach (string sn in msiSvcs)
                            {
                                try
                                {
                                    using (var sc = new System.ServiceProcess.ServiceController(sn))
                                    {
                                        if (sc.Status == System.ServiceProcess.ServiceControllerStatus.Stopped)
                                            sc.Start();
                                    }
                                }
                                catch { }
                            }
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                lblMsiSt.Text = "✓ Mehnex FPS Boost Center fanları Oto'ya alındı ve MSI Center servisleri başlatıldı.";
                                lblMsiSt.Foreground = H("#00E5FF");
                                ShowQuickToast("MSI Center Fan Modu Aktif ✓");
                            }));
                        });
                    };

                    Button bBoostMsi = new Button { Content = "🚀 MSI Center'ı Hızlandır", Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 0, 4), Background = H("#0082B3"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
                    bBoostMsi.Click += (snd, ev) =>
                    {
                        bBoostMsi.IsEnabled = false;
                        ThreadPool.QueueUserWorkItem(_ =>
                        {
                            int cleaned = 0;
                            // Stop heavy bloatware MSI sub-services (keep core fan/RGB intact)
                            string[] bloat = { "MSI_VoiceControl_Service", "MSI_Companion_Service", "MSI_LiveUpdate_Service", "MSI_ActiveX_Service" };
                            foreach (string bs in bloat)
                            {
                                try
                                {
                                    using (var sc = new System.ServiceProcess.ServiceController(bs))
                                    {
                                        if (sc.Status == System.ServiceProcess.ServiceControllerStatus.Running) { sc.Stop(); cleaned++; }
                                    }
                                }
                                catch { }
                            }
                            // Boost MSI Center UI / CentralServer priority & clear temp cache
                            foreach (var pr in Process.GetProcesses())
                            {
                                try
                                {
                                    string pn = pr.ProcessName.ToLowerInvariant();
                                    if (pn.Contains("msi.centralserver") || pn.Contains("msicenter"))
                                    {
                                        pr.PriorityClass = ProcessPriorityClass.AboveNormal;
                                        cleaned++;
                                    }
                                }
                                catch { }
                                finally { try { pr.Dispose(); } catch { } }
                            }
                            string logDir = @"C:\ProgramData\MSI\MSI Center\Log";
                            if (Directory.Exists(logDir))
                            {
                                foreach (string f in Directory.GetFiles(logDir)) { try { File.Delete(f); cleaned++; } catch { } }
                            }
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                bBoostMsi.IsEnabled = true;
                                lblMsiSt.Text = "🚀 MSI Center hızlandırıldı (gereksiz modüller durduruldu, log önbelleği temizlendi, öncelik yükseltildi • " + cleaned + " işlem) ✓";
                                lblMsiSt.Foreground = H("#10E88A");
                                ShowQuickToast("MSI Center Hızlandırıldı 🚀");
                            }));
                        });
                    };

                    msiBtns.Children.Add(bStopMsi); msiBtns.Children.Add(bStartMsi); msiBtns.Children.Add(bBoostMsi);
                    spMsi.Children.Add(msiBtns);
                    p.Children.Add(msiCard);
                }
            }
            catch { }

            // Universal Laptop & Locked-EC Fan / Thermal Control Hub (ASUS, Lenovo, HP, MSI, Acer, Dell, Monster/Clevo, Gigabyte + ACPI Fallback)
            try
            {
                StackPanel spLap;
                Border lapCard = MinimalRow(out spLap);
                TextBlock lblLapTitle = new TextBlock { Text = "💻 Evrensel Laptop & Anakart Fan / Termal Kontrol Merkezi", FontSize = 12.8, FontWeight = FontWeights.Bold, Foreground = H("#00E5FF"), Margin = new Thickness(0, 0, 0, 4) };
                spLap.Children.Add(lblLapTitle);

                TextBlock lblLapMeta = new TextBlock { Text = "Platform taranıyor (ASUS / Lenovo / HP / MSI / Acer / Dell / Monster / ACPI)...", FontSize = 10.8, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
                spLap.Children.Add(lblLapMeta);

                WrapPanel lapModes = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
                string[] modeLabels = { "❄️ Sessiz (Quiet)", "⚖️ Dengeli (Oto)", "🚀 Performans", "🌪️ Turbo / Maks Fan" };
                string[] modeBgs = { "#162A3A", "#1E293B", "#2D1F3D", "#4A1828" };
                string[] modeFgs = { "#38BDF8", "#E2E8F0", "#C084FC", "#FF6B8B" };

                TextBlock lblLapStatus = new TextBlock { Text = "Aktif Termal Mod: " + LaptopFanEngine.ActiveThermalMode, FontSize = 10.8, FontWeight = FontWeights.SemiBold, Foreground = H("#10E88A"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };

                for (int mi = 0; mi < 4; mi++)
                {
                    int capMode = mi;
                    Button bm = new Button
                    {
                        Content = modeLabels[mi], Padding = new Thickness(11, 6, 11, 6), Margin = new Thickness(0, 0, 6, 5),
                        Background = H(modeBgs[mi]), Foreground = H(modeFgs[mi]), BorderThickness = new Thickness(0),
                        FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand
                    };
                    bm.Click += (snd, ev) =>
                    {
                        bm.IsEnabled = false;
                        lblLapStatus.Text = "⏳ Termal ve fan profili uygulanıyor...";
                        lblLapStatus.Foreground = H("#FFB800");
                        ThreadPool.QueueUserWorkItem(_ =>
                        {
                            string res = LaptopFanEngine.ApplyThermalAndFanMode(capMode);
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                bm.IsEnabled = true;
                                lblLapStatus.Text = res;
                                lblLapStatus.Foreground = H("#10E88A");
                                ShowQuickToast(modeLabels[capMode] + " ✓");
                            }));
                        });
                    };
                    lapModes.Children.Add(bm);
                }
                spLap.Children.Add(lapModes);

                // Direct Manual Laptop Fan Speed Slider (0-100% + Oto — drives NBFC / Acer / Monster / Clevo / HP / ASUS / Lenovo WMI!)
                DockPanel lapSlRow = new DockPanel { Margin = new Thickness(0, 2, 0, 8) };
                TextBlock lblLapSlVal = new TextBlock { Text = "Oto", FontSize = 11.2, FontWeight = FontWeights.Bold, Foreground = H("#00E5FF"), Width = 44, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                Button bLapAuto = new Button { Content = "Oto", Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(6, 0, 0, 0), Background = H("#1E293B"), Foreground = H("#E2E8F0"), BorderThickness = new Thickness(0), FontSize = 10.2, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
                Slider slLapFan = new Slider { Minimum = 25, Maximum = 100, Value = 60, TickFrequency = 5, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
                DockPanel.SetDock(bLapAuto, Dock.Right);
                DockPanel.SetDock(lblLapSlVal, Dock.Right);
                lapSlRow.Children.Add(bLapAuto);
                lapSlRow.Children.Add(lblLapSlVal);
                lapSlRow.Children.Add(new TextBlock { Text = "Manuel Fan Hızı:", FontSize = 10.8, Foreground = H("#CBD5E1"), VerticalAlignment = VerticalAlignment.Center });
                lapSlRow.Children.Add(slLapFan);
                spLap.Children.Add(lapSlRow);

                slLapFan.PreviewMouseLeftButtonUp += (snd, ev) =>
                {
                    int pct = (int)Math.Round(slLapFan.Value);
                    lblLapSlVal.Text = "%" + pct;
                    lblLapStatus.Text = "⏳ Laptop fan hızı %" + pct + " yapılıyor...";
                    lblLapStatus.Foreground = H("#FFB800");
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        string res = LaptopFanEngine.SetManualFanPercent(pct);
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            lblLapStatus.Text = res;
                            lblLapStatus.Foreground = H("#10E88A");
                            ShowQuickToast("Laptop Fan %" + pct + " ✓");
                        }));
                    });
                };
                bLapAuto.Click += (snd, ev) =>
                {
                    lblLapSlVal.Text = "Oto";
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        string res = LaptopFanEngine.SetManualFanPercent(-1);
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            lblLapStatus.Text = res;
                            lblLapStatus.Foreground = H("#10E88A");
                            ShowQuickToast("Laptop Fan Oto ✓");
                        }));
                    });
                };

                spLap.Children.Add(lblLapStatus);

                TextBlock lblAcpiZones = new TextBlock { Text = "", FontSize = 10.5, Foreground = H("#94A3B8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
                spLap.Children.Add(lblAcpiZones);

                WrapPanel lapTools = new WrapPanel();
                Button bBridge = new Button
                {
                    Content = "🔧 Marka Açık Kaynak Laptop Fan Köprüsü Kur (İzinli)", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 4),
                    Background = H("#132A24"), Foreground = H("#10E88A"), BorderThickness = new Thickness(0), FontSize = 10.6, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand
                };
                bBridge.Click += (snd, ev) =>
                {
                    LaptopPlatformInfo pi = LaptopFanEngine.DetectPlatform();
                    if (MessageBox.Show(pi.RecommendedBridgeName + "\n\nBu açık kaynaklı fan köprüsü resmi kaynağından kurulsun/açılsın mı?", "Laptop Fan Köprüsü İzni", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    {
                        string r = LaptopFanEngine.InstallRecommendedBridge();
                        lblLapStatus.Text = r;
                        ShowQuickToast("Fan Köprüsü Başlatıldı ✓");
                    }
                };
                Button bNbfc = new Button
                {
                    Content = "🌀 NBFC-Revived (200+ Laptop EC Profili)", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 4),
                    Background = H("#1A2338"), Foreground = H("#7DD3FC"), BorderThickness = new Thickness(0), FontSize = 10.6, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand
                };
                bNbfc.Click += (snd, ev) =>
                {
                    if (MessageBox.Show("NBFC-Revived (200+ Laptop EC Fan Profili) resmi GitHub sayfası açılsın mı?", "NBFC İzni", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    {
                        try { Process.Start(new ProcessStartInfo("https://github.com/hirschmann/nbfc/releases") { UseShellExecute = true }); } catch { }
                    }
                };
                lapTools.Children.Add(bBridge);
                lapTools.Children.Add(bNbfc);
                spLap.Children.Add(lapTools);
                p.Children.Add(lapCard);

                // Async detect platform, WMI fan RPMs & ACPI zones so UI opens in 0ms
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    LaptopPlatformInfo pi = LaptopFanEngine.DetectPlatform();
                    List<string> zones = LaptopFanEngine.ReadAcpiThermalZones();
                    List<string> wmiRpms = LaptopFanEngine.ReadLaptopFanTelemetry();
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        string kind = pi.IsLaptop ? "Laptop" : "Masaüstü / Anakart";
                        lblLapMeta.Text = string.Format("Algılanan Sistem: {0} {1} ({2})  •  Fan Motoru: {3}", pi.Manufacturer, pi.Model, kind, pi.DetectedWmiBackend);
                        bBridge.Content = "🔧 " + pi.RecommendedBridgeName;
                        List<string> infoParts = new List<string>();
                        if (wmiRpms.Count > 0) infoParts.Add("🌀 " + string.Join("  •  ", wmiRpms.ToArray()));
                        if (zones.Count > 0) infoParts.Add("🌡 " + string.Join("  •  ", zones.ToArray()));
                        if (infoParts.Count > 0) lblAcpiZones.Text = string.Join("\n", infoParts.ToArray());
                    }));
                });
            }
            catch { }
        }

        private void BuildBattTab(StackPanel p)
        {
            // 1) Monitors / Displays Section (Brand/Model, Resolution px, Refresh Rate Hz, Color Depth)
            DockPanel mh = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button bDisp = new Button { Content = "Ekran / Hz Ayarları", Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(6, 0, 0, 0), Background = H("#1F2A44"), Foreground = H("#00D8FF"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            bDisp.Click += (s, e) => { try { Process.Start("ms-settings:display"); } catch { } };
            Button biMon = MakeInfoBtn("Bağlı Monitörler & Ekran Bilgisi", "Bilgisayara bağlı tüm monitörlerin gerçek marka/modelini, piksel çözünürlüğünü (örn. 2560×1440), yenileme hızını (Hz) ve renk derinliğini (bit) anlık gösterir.", "Windows EnumDisplaySettings ve WmiMonitorID üzerinden okuma yapar.", "Monitörün 144/165/240 Hz destekliyorsa ama 60 Hz gözüküyorsa sağdaki 'Ekran / Hz Ayarları' butonundan yükseltebilirsin.");
            DockPanel.SetDock(biMon, Dock.Right);
            DockPanel.SetDock(bDisp, Dock.Right);
            mh.Children.Add(biMon);
            mh.Children.Add(bDisp);
            mh.Children.Add(new TextBlock { Text = "🖥 Bağlı Monitörler (Çözünürlük & Hz)", FontSize = 12, FontWeight = FontWeights.Bold, Foreground = H("#00D8FF"), VerticalAlignment = VerticalAlignment.Center });
            p.Children.Add(mh);

            PanelMonitors = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            p.Children.Add(PanelMonitors);

            // 2) Connected Peripherals, Batteries & Response Rates
            DockPanel bh = new DockPanel { Margin = new Thickness(0, 2, 0, 6) };
            Button biBat = MakeInfoBtn("Tüm Bağlı Cihazlar, Pil & Tepki", "Laptop pili, Bluetooth cihazlar, 2.4GHz kablosuz dongle'lar ve takılı tüm klavye, mouse, kulaklıkları tek listede gösterir.", "USB HID ve Windows Bluetooth pil raporunu okur; şarja takıldığında tahmini tam dolum süresini, pilde ise kalan kullanım süresini hesaplar.", "Klavye, Mouse ve Kulaklık için detaylı ayarlara kendi sekmelerinden ulaşabilirsin.");
            DockPanel.SetDock(biBat, Dock.Right);
            bh.Children.Add(biBat);
            bh.Children.Add(new TextBlock { Text = "🔋 Bağlı Klavye, Mouse, Kulaklık & Piller", FontSize = 12, FontWeight = FontWeights.Bold, Foreground = H("#00E68A"), VerticalAlignment = VerticalAlignment.Center });
            p.Children.Add(bh);

            PanelBatts = new StackPanel();
            p.Children.Add(PanelBatts);

            // 3) Universal Brand & Ecosystem Auto-Detector (45+ Hardware/Peripheral/GPU Brands + OCCT/Afterburner/OpenRGB/G-Helper)
            try
            {
                StackPanel spEco;
                Border ecoCard = MinimalRow(out spEco);
                DockPanel ecoHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
                Button btnRescanEco = new Button { Content = "🔄 Donanım & Marka Tara", Padding = new Thickness(10, 4, 10, 4), Background = H("#1A2338"), Foreground = H("#00E5FF"), BorderThickness = new Thickness(0), FontSize = 10.6, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
                DockPanel.SetDock(btnRescanEco, Dock.Right);
                ecoHdr.Children.Add(btnRescanEco);
                ecoHdr.Children.Add(new TextBlock { Text = "🌐 Evrensel Marka, Çevre Birimi & GPU Ekosistem Köprüsü (45+ Marka)", FontSize = 12.8, FontWeight = FontWeights.Bold, Foreground = H("#00E5FF"), VerticalAlignment = VerticalAlignment.Center });
                spEco.Children.Add(ecoHdr);

                spEco.Children.Add(new TextBlock
                {
                    Text = "Takılı tüm klavye, mouse, kulaklık, ekran kartı ve laptop markalarını (Logitech G, Razer, SteelSeries, HyperX, Corsair, ASUS, MSI, Gigabyte, GALAX, ATK, GamePower, Havit, Rampage, Wooting, Keychron...) USB VID/PID ile otomatik algılar; gereksiz 3-4 ayrı sürücü yerine açık kaynak köprülerle tek yerden yönetmeni sağlar.",
                    FontSize = 10.6, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
                });

                StackPanel ecoDetectedList = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
                spEco.Children.Add(ecoDetectedList);

                spEco.Children.Add(new TextBlock { Text = "🧩 Resmi Ekosistem & Overclock / Test Araçları (Tek Tıkla İzinli Entegrasyon)", FontSize = 11.8, FontWeight = FontWeights.Bold, Foreground = H("#C084FC"), Margin = new Thickness(0, 2, 0, 6) });
                StackPanel ecoToolsList = new StackPanel();
                spEco.Children.Add(ecoToolsList);
                p.Children.Add(ecoCard);

                Action loadEco = () =>
                {
                    ecoDetectedList.Children.Clear();
                    ecoDetectedList.Children.Add(new TextBlock { Text = "⏳ Takılı tüm USB / HID / PCI cihaz markaları taranıyor...", FontSize = 11, Foreground = H("#7A88A8") });
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        List<DetectedBrandDevice> devs = UniversalEcosystemHub.ScanAllConnectedBrandDevices();
                        List<EcosystemToolEntry> tools = UniversalEcosystemHub.GetEcosystemIntegrations();
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            ecoDetectedList.Children.Clear();
                            if (devs.Count == 0)
                            {
                                ecoDetectedList.Children.Add(new TextBlock { Text = "Özel marka USB cihazı algılanmadı — standart Windows HID sürücüleri aktif.", FontSize = 11, Foreground = H("#7A88A8") });
                            }
                            foreach (DetectedBrandDevice d in devs)
                            {
                                DetectedBrandDevice cap = d;
                                Border rowB = new Border { Background = H("#0E1422"), BorderBrush = H("#1E293B"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 5) };
                                DockPanel dp = new DockPanel();
                                Button bAct = new Button
                                {
                                    Content = string.IsNullOrEmpty(cap.WingetId) ? "🌐 Resmi Sürücü" : "⬇ İzinli Kur",
                                    Padding = new Thickness(9, 4, 9, 4), Background = H("#1A2338"), Foreground = H("#7DD3FC"),
                                    BorderThickness = new Thickness(0), FontSize = 10.2, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center
                                };
                                bAct.Click += (s2, e2) =>
                                {
                                    if (MessageBox.Show(cap.Brand + " (" + cap.NativeSuiteName + ") resmi kaynağından kurulsun/açılsın mı?", "Sürücü İzni", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                                    {
                                        UniversalEcosystemHub.InstallOrOpenTool(cap.NativeSuiteName, cap.WingetId, cap.OfficialUrl);
                                        ShowQuickToast(cap.Brand + " açıldı ✓");
                                    }
                                };
                                DockPanel.SetDock(bAct, Dock.Right);
                                dp.Children.Add(bAct);

                                StackPanel infoSp = new StackPanel();
                                string st = cap.IsNativeRunning ? " • 🟢 Sürücü Aktif" : " • ⚡ Mehnex Köprü Hazır";
                                infoSp.Children.Add(new TextBlock { Text = "[" + cap.Category + "] " + cap.Brand + " — " + cap.DeviceName, FontSize = 11.2, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), TextTrimming = TextTrimming.CharacterEllipsis });
                                infoSp.Children.Add(new TextBlock { Text = cap.VidPid + "  •  Köprü: " + cap.OpenBridgeName + "  •  Marka Yazılımı: " + cap.NativeSuiteName + st, FontSize = 10, Foreground = H("#8F9DB8"), TextTrimming = TextTrimming.CharacterEllipsis });
                                dp.Children.Add(infoSp);
                                rowB.Child = dp;
                                ecoDetectedList.Children.Add(rowB);
                            }

                            ecoToolsList.Children.Clear();
                            foreach (EcosystemToolEntry t in tools)
                            {
                                EcosystemToolEntry capT = t;
                                Border rowT = new Border { Background = H("#0E1422"), BorderBrush = H("#1E293B"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 4) };
                                DockPanel dpT = new DockPanel();
                                Button bInst = new Button
                                {
                                    Content = capT.IsInstalledOrRunning ? "🟢 Aktif / Aç" : (string.IsNullOrEmpty(capT.WingetId) ? "🌐 İndir" : "⬇ Tek Tık Kur"),
                                    Padding = new Thickness(9, 4, 9, 4),
                                    Background = capT.IsInstalledOrRunning ? H("#132A24") : H("#1F2937"),
                                    Foreground = capT.IsInstalledOrRunning ? H("#10E88A") : H("#38BDF8"),
                                    BorderThickness = new Thickness(0), FontSize = 10.2, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center
                                };
                                bInst.Click += (s2, e2) =>
                                {
                                    if (MessageBox.Show(capT.Name + "\n\n" + capT.Description + "\n\nResmi kaynağından kurulsun/açılsın mı?", "Ekosistem Kurulum İzni", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                                    {
                                        string r = UniversalEcosystemHub.InstallOrOpenTool(capT.Name, capT.WingetId, capT.DownloadUrl);
                                        ShowQuickToast(r);
                                    }
                                };
                                DockPanel.SetDock(bInst, Dock.Right);
                                dpT.Children.Add(bInst);

                                StackPanel spT = new StackPanel();
                                spT.Children.Add(new TextBlock { Text = "[" + capT.Category + "] " + capT.Name, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = H("#E2E8F0") });
                                spT.Children.Add(new TextBlock { Text = capT.Description, FontSize = 9.9, Foreground = H("#94A3B8"), TextWrapping = TextWrapping.Wrap });
                                dpT.Children.Add(spT);
                                rowT.Child = dpT;
                                ecoToolsList.Children.Add(rowT);
                            }
                        }));
                    });
                };

                btnRescanEco.Click += (s2, e2) => loadEco();
                OnUsbHardwareChangedCallbacks.Add(loadEco);
                loadEco();
            }
            catch { }
        }

        private void BuildDedicatedRgbCard(StackPanel p, string category, string title, string accentHex)
        {
            StackPanel sp;
            p.Children.Add(MinimalRow(out sp));
            DockPanel hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 7) };
            Button bWin11Rgb = new Button { Content = "💡 Win11 Dinamik RGB", Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(5, 0, 0, 0), Background = H("#1B2844"), Foreground = H("#38BDF8"), BorderThickness = new Thickness(0), FontSize = 10.2, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand, ToolTip = "Windows 11 yerleşik sürücüsüz RGB ayarlarını aç" };
            bWin11Rgb.Click += (s, e) => { try { Process.Start("ms-settings:personalization-lighting"); } catch { } };
            Button bOpenRgb = new Button { Content = "📥 OpenRGB Başlat", Padding = new Thickness(8, 3, 8, 3), Background = H("#102822"), Foreground = H("#10E88A"), BorderThickness = new Thickness(0), FontSize = 10.2, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand, ToolTip = "Tüm marka (Razer, Logitech, Corsair, ASUS, MSI, SteelSeries, HyperX) RGB cihazları için OpenRGB SDK" };
            DockPanel.SetDock(bWin11Rgb, Dock.Right);
            DockPanel.SetDock(bOpenRgb, Dock.Right);
            hdr.Children.Add(bWin11Rgb); hdr.Children.Add(bOpenRgb);
            hdr.Children.Add(new TextBlock { Text = title, FontSize = 12.8, FontWeight = FontWeights.Bold, Foreground = H(accentHex), VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(hdr);

            TextBlock lblSt = new TextBlock { Text = "Tüm markalarla uyumlu (OpenRGB SDK + Doğrudan HID) — Bir efekt veya renk seç.", FontSize = 10.5, Foreground = H("#8F9DB8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 7) };
            bOpenRgb.Click += (s, e) =>
            {
                bOpenRgb.IsEnabled = false; lblSt.Text = "OpenRGB başlatılıyor / taranıyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = OpenRgbSdkClient.DownloadAndStartOpenRgb();
                    Dispatcher.BeginInvoke(new Action(() => { bOpenRgb.IsEnabled = true; lblSt.Text = res; ScanRgbDevicesUi(); }));
                });
            };

            Slider slBr = new Slider { Minimum = 15, Maximum = 100, Value = 100, Width = 110, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Parlaklık" };

            // 6 Live Animation / Off Buttons
            WrapPanel animRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 7) };
            string[] modes = { "🌈 Gökkuşağı Akış", "🌊 Nefes Alan", "⚡ Siber Dalga", "🔥 Alev", "❄️ Buz & Aurora", "⬛ LED Kapat" };
            string[] keys  = { "Gökkuşağı Akış", "Nefes Alan", "Siber Dalga", "Alev", "Buz & Aurora", "Kapat" };
            for (int i = 0; i < modes.Length; i++)
            {
                string capKey = keys[i];
                Button mb = new Button { Content = modes[i], Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 5, 4), Background = capKey == "Kapat" ? H("#2A1B2E") : H("#162035"), Foreground = capKey == "Kapat" ? H("#FF6B81") : H("#E6EEFF"), BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
                mb.Click += (s, e) =>
                {
                    int br = (int)slBr.Value;
                    lblSt.Text = category + " → " + capKey + " uygulanıyor...";
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        string res = OpenRgbSdkClient.ApplyCategoryEffect(category, capKey, 0, 229, 255, br, 3);
                        Dispatcher.BeginInvoke(new Action(() => { lblSt.Text = res; ShowQuickToast(category + " RGB ✓"); }));
                    });
                };
                animRow.Children.Add(mb);
            }
            sp.Children.Add(animRow);

            // 9 Quick Solid Color Swatches + Brightness Slider
            DockPanel colRow = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            StackPanel brWrap = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            brWrap.Children.Add(new TextBlock { Text = "Parlaklık: ", FontSize = 10.5, Foreground = H("#8F9DB8"), VerticalAlignment = VerticalAlignment.Center });
            brWrap.Children.Add(slBr);
            DockPanel.SetDock(brWrap, Dock.Right);
            colRow.Children.Add(brWrap);

            WrapPanel dots = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            string[] swatchHex = {
                "#FF1E42", "#FF5A5F", "#FF7A00", "#FFB800", "#FFE600", "#84CC16",
                "#10E88A", "#00F5D4", "#00E5FF", "#38BDF8", "#3B82F6", "#6366F1",
                "#A855F7", "#EC4899", "#FF2EC4", "#FFFFFF"
            };
            foreach (string hex in swatchHex)
            {
                MediaColor mc = (MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(hex);
                byte cr = mc.R, cg = mc.G, cb = mc.B;
                Border sw = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = H(hex), BorderBrush = H("#334155"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 5, 4), Cursor = Cursors.Hand, ToolTip = hex };
                sw.MouseLeftButtonUp += (s, e) =>
                {
                    int br = (int)slBr.Value;
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        string res = OpenRgbSdkClient.ApplyCategoryEffect(category, "Sabit", cr, cg, cb, br, 3);
                        Dispatcher.BeginInvoke(new Action(() => { lblSt.Text = res; ShowQuickToast(category + " Renk ✓"); }));
                    });
                };
                dots.Children.Add(sw);
            }
            colRow.Children.Add(dots);
            sp.Children.Add(colRow);
            sp.Children.Add(lblSt);
        }

        private void BuildAutoAdaptiveBrandBar(StackPanel p, string targetCategory, string fallbackTitle)
        {
            try
            {
                StackPanel spBr;
                Border brCard = MinimalRow(out spBr);
                DockPanel dp = new DockPanel();
                Button bSuite = new Button
                {
                    Content = "🔌 Marka Sürücüsü", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(8, 0, 0, 0),
                    Background = H("#1A2338"), Foreground = H("#7DD3FC"), BorderThickness = new Thickness(0),
                    FontSize = 10.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(bSuite, Dock.Right);
                dp.Children.Add(bSuite);

                StackPanel spTxt = new StackPanel();
                TextBlock lblT = new TextBlock { Text = fallbackTitle, FontSize = 12, FontWeight = FontWeights.Bold, Foreground = H("#00E5FF"), TextTrimming = TextTrimming.CharacterEllipsis };
                TextBlock lblM = new TextBlock { Text = "Takılı USB donanım taranıyor (Plug & Play aktif)...", FontSize = 10.2, Foreground = H("#9AA8C4"), TextTrimming = TextTrimming.CharacterEllipsis };
                spTxt.Children.Add(lblT);
                spTxt.Children.Add(lblM);
                dp.Children.Add(spTxt);
                spBr.Children.Add(dp);
                p.Children.Add(brCard);

                DetectedBrandDevice currentDev = null;
                bSuite.Click += (s, e) =>
                {
                    if (currentDev == null)
                    {
                        SelectTab(2);
                        return;
                    }
                    if (MessageBox.Show(currentDev.Brand + " (" + currentDev.NativeSuiteName + ") resmi kaynağından açılsın / kurulsun mu?", "Marka Sürücü İzni", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    {
                        UniversalEcosystemHub.InstallOrOpenTool(currentDev.NativeSuiteName, currentDev.WingetId, currentDev.OfficialUrl);
                        ShowQuickToast(currentDev.Brand + " açıldı ✓");
                    }
                };

                Action refreshBar = () =>
                {
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        List<DetectedBrandDevice> all = UniversalEcosystemHub.ScanAllConnectedBrandDevices();
                        DetectedBrandDevice match = UniversalEcosystemHub.FindPrimaryByCategory(all, targetCategory);
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            currentDev = match;
                            if (match != null)
                            {
                                lblT.Text = "⚡ " + match.DeviceName;
                                try { lblT.Foreground = H(match.AccentHex); } catch { }
                                List<string> metaParts = new List<string>();
                                if (!string.IsNullOrEmpty(match.Manufacturer)) metaParts.Add("Üretici: " + match.Manufacturer);
                                if (!string.IsNullOrEmpty(match.SerialNumber)) metaParts.Add("Seri No: " + match.SerialNumber);
                                if (!string.IsNullOrEmpty(match.MacAddress)) metaParts.Add("MAC: " + match.MacAddress);
                                if (!string.IsNullOrEmpty(match.VidPid)) metaParts.Add(match.VidPid);
                                lblM.Text = string.Join("  •  ", metaParts.ToArray());
                                bSuite.Content = !string.IsNullOrEmpty(match.NativeSuiteName) ? ("🌐 " + match.NativeSuiteName) : "🌐 Cihazlar";
                            }
                            else
                            {
                                lblT.Text = fallbackTitle;
                                lblM.Text = "Bağlı " + targetCategory.ToLowerInvariant() + " takıldığında gerçek model, üretici ve seri numarası burada görünür.";
                                bSuite.Content = "🔍 Cihazları Gör";
                            }
                        }));
                    });
                };

                OnUsbHardwareChangedCallbacks.Add(refreshBar);
                refreshBar();
            }
            catch { }
        }

        private void BuildRgbTab(StackPanel p)
        {
            // 0) Plug & Play Auto-Adaptive Keyboard Brand Card
            BuildAutoAdaptiveBrandBar(p, "Klavye", "⌨ Marka Klavye & Sürücü Köprüsü");

            // 1) Compact Keyboard Summary + Live Raw Input Reaction + Hardware Speed Card
            StackPanel spKbTop;
            p.Children.Add(MinimalRow(out spKbTop));
            DockPanel kbHdr = new DockPanel();
            Button biKbInfo = MakeInfoBtn("Klavye Özeti & Canlı Tepki", "Takılı klavyenin gerçek marka/modelini, kablosuzsa pil yüzdesini, donanım polling hızını ve tuşa basma/geçiş (ms) tepki süresini canlı ölçer.", "Ön planda standart Windows Raw Input (WM_INPUT) kullanır — hiçbir hook veya keylogger içermez.", "A ve D tuşlarına hızlıca basarak counter-strafe geçiş süreni (ms) canlı görebilirsin.");
            DockPanel.SetDock(biKbInfo, Dock.Right);
            LblKbBattVal = new TextBlock { Text = "USB", FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = H("#00E68A"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            DockPanel.SetDock(LblKbBattVal, Dock.Right);
            kbHdr.Children.Add(biKbInfo);
            kbHdr.Children.Add(LblKbBattVal);
            LblKbDeviceHeader = new TextBlock { Text = "⌨ Klavye: Algılanıyor...", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#E6EEFF"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            kbHdr.Children.Add(LblKbDeviceHeader);
            spKbTop.Children.Add(kbHdr);
            LblKbBattMeta = new TextBlock { Text = "Bağlantı: USB / Kablosuz • Çip Tepkisi: --", FontSize = 10.8, Foreground = H("#9AA8C4"), Margin = new Thickness(0, 3, 0, 2) };
            LblKbSwitchInfo = new TextBlock { Text = "Switch: " + TirusRgbLibrary.DetectSwitchAndChipInfo(""), FontSize = 10.8, FontWeight = FontWeights.SemiBold, Foreground = H("#00D8FF"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
            spKbTop.Children.Add(LblKbBattMeta);
            spKbTop.Children.Add(LblKbSwitchInfo);
            BarKbBatt = new ProgressBar { Height = 4, Maximum = 100, Value = 100, Background = H("#232A3E"), Foreground = H("#00E68A"), BorderThickness = new Thickness(0), Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 6) };
            spKbTop.Children.Add(BarKbBatt);

            // Live Keyboard Reaction Strip inside same card (cleaner, zero clutter!)
            Border kbLiveStrip = new Border { Background = H("#0B1120"), BorderBrush = H("#1D2A44"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 2, 0, 8) };
            StackPanel spKbLiveIn = new StackPanel();
            DockPanel dKb = new DockPanel();
            Button btnKbReset = new Button { Content = "Sıfırla", Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(8, 0, 0, 0), Background = H("#1F263B"), Foreground = H("#00D8FF"), BorderThickness = new Thickness(0), FontSize = 10.2, Cursor = Cursors.Hand };
            btnKbReset.Click += (s, e) => { CurKbHz = 0; PeakKbHz = 0; LastHoldMs = 0; LastSwitchMs = 0; LastKeyName = "-"; LastSwitchDesc = "-"; RefreshReactionTab(); };
            DockPanel.SetDock(btnKbReset, Dock.Right);
            LblKbHz = new TextBlock { Text = "0 Hz", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = H("#FF335C"), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(LblKbHz, Dock.Right);
            dKb.Children.Add(btnKbReset);
            dKb.Children.Add(LblKbHz);
            LblKbCardTitle = new TextBlock { Text = "Canlı Klavye Tepkime Ölçer (Tuşlara Bas)", FontSize = 11.6, FontWeight = FontWeights.SemiBold, Foreground = H("#E6EEFF"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            dKb.Children.Add(LblKbCardTitle);
            LblKbMeta = new TextBlock { Text = "Son Tuş: - • Basılı Kalma: -- ms • Geçiş: -", FontSize = 10.6, Foreground = H("#9AA8C4"), Margin = new Thickness(0, 2, 0, 0) };
            spKbLiveIn.Children.Add(dKb); spKbLiveIn.Children.Add(LblKbMeta);
            kbLiveStrip.Child = spKbLiveIn;
            spKbTop.Children.Add(kbLiveStrip);

            // Hardware Polling Rate + Universal Windows Keyboard Speed (clean 2-col row)
            ComboBox cmbKbHz = new ComboBox { ItemsSource = new string[] { "8000 Hz", "4000 Hz", "2000 Hz", "1000 Hz", "500 Hz", "250 Hz", "125 Hz" }, SelectedIndex = 0, Height = 26, Width = 128 };
            if (TirusRgbLibrary.HasTirusHardware())
            {
                DockPanel hzRow = new DockPanel { Margin = new Thickness(0, 0, 0, 7) };
                Button bWebDrv = new Button { Content = "🌐 Web-Driver (RT / SOCD)", Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(6, 0, 0, 0), Background = H("#1F2A44"), Foreground = H("#00D8FF"), BorderThickness = new Thickness(0), FontSize = 10.4, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
                bWebDrv.Click += (s, e) => { try { Process.Start("https://iotdriver.qmk.top/"); } catch { } };
                DockPanel.SetDock(bWebDrv, Dock.Right);
                DockPanel.SetDock(cmbKbHz, Dock.Right);
                hzRow.Children.Add(bWebDrv);
                hzRow.Children.Add(cmbKbHz);
                hzRow.Children.Add(new TextBlock { Text = "⚡ Donanım Polling Rate:", FontSize = 11.2, FontWeight = FontWeights.SemiBold, Foreground = H("#CBD5E1"), VerticalAlignment = VerticalAlignment.Center });
                spKbTop.Children.Add(hzRow);
            }

            Grid kwg = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            kwg.ColumnDefinitions.Add(new ColumnDefinition()); kwg.ColumnDefinitions.Add(new ColumnDefinition());
            StackPanel kw1 = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            int curKDel = UniversalKeyboardControl.GetRepeatDelay();
            TextBlock tbKDel = new TextBlock { Text = "Tekrar Gecikmesi: " + curKDel + (curKDel == 0 ? " (En Hızlı)" : ""), FontSize = 10.5, Foreground = H("#CBD5E1") };
            Slider slKDel = new Slider { Minimum = 0, Maximum = 3, Value = curKDel, TickFrequency = 1, IsSnapToTickEnabled = true };
            slKDel.ValueChanged += (s, e) => { int v = (int)slKDel.Value; tbKDel.Text = "Tekrar Gecikmesi: " + v + (v == 0 ? " (En Hızlı)" : ""); UniversalKeyboardControl.SetRepeatDelay(v); };
            kw1.Children.Add(tbKDel); kw1.Children.Add(slKDel); Grid.SetColumn(kw1, 0);

            StackPanel kw2 = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
            int curKSpd = UniversalKeyboardControl.GetRepeatSpeed();
            TextBlock tbKSpd = new TextBlock { Text = "Tekrar Hızı: " + curKSpd + " / 31", FontSize = 10.5, Foreground = H("#CBD5E1") };
            Slider slKSpd = new Slider { Minimum = 0, Maximum = 31, Value = curKSpd, TickFrequency = 1, IsSnapToTickEnabled = true };
            slKSpd.ValueChanged += (s, e) => { int v = (int)slKSpd.Value; tbKSpd.Text = "Tekrar Hızı: " + v + " / 31"; UniversalKeyboardControl.SetRepeatSpeed(v); };
            kw2.Children.Add(tbKSpd); kw2.Children.Add(slKSpd); Grid.SetColumn(kw2, 1);
            kwg.Children.Add(kw1); kwg.Children.Add(kw2);
            spKbTop.Children.Add(kwg);

            DockPanel kbSaveRow = new DockPanel();
            TextBlock lblKbSaveMsg = new TextBlock { Text = "", FontSize = 10.5, Foreground = H("#00E68A"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            Button bSaveKb = new Button { Content = "Klavye Hız Ayarlarını Uygula", Padding = new Thickness(12, 5, 12, 5), Background = H("#0095CC"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bSaveKb.Click += (s, e) =>
            {
                UniversalKeyboardControl.SetRepeatDelay((int)slKDel.Value);
                UniversalKeyboardControl.SetRepeatSpeed((int)slKSpd.Value);
                if (TirusRgbLibrary.HasTirusHardware())
                {
                    int hz = int.Parse(cmbKbHz.SelectedItem.ToString().Split(' ')[0]);
                    bool okHz = TirusRgbLibrary.SetTirusPollingRate(hz);
                    lblKbSaveMsg.Text = okHz ? ("✓ Donanım Polling Rate (" + hz + " Hz) ve Windows hızı uygulandı!") : "✓ Windows klavye hızı uygulandı.";
                }
                else lblKbSaveMsg.Text = "✓ Windows klavye tekrar hızı uygulandı!";
            };
            DockPanel.SetDock(bSaveKb, Dock.Left);
            kbSaveRow.Children.Add(bSaveKb); kbSaveRow.Children.Add(lblKbSaveMsg);
            spKbTop.Children.Add(kbSaveRow);

            // =========================================================================
            // 2) FLAGSHIP 160-EFFECT KEYBOARD & SYSTEM RGB STUDIO (Single Clean Card!)
            // =========================================================================
            StackPanel spRgbStudio;
            p.Children.Add(MinimalRow(out spRgbStudio));

            DockPanel rgbTopHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button bWin11Rgb = new Button { Content = "💡 Win11 RGB", Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(5, 0, 0, 0), Background = H("#1B2844"), Foreground = H("#38BDF8"), BorderThickness = new Thickness(0), FontSize = 10.2, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand, ToolTip = "Windows 11 yerleşik Dinamik Aydınlatma ayarları" };
            bWin11Rgb.Click += (s, e) => { try { Process.Start("ms-settings:personalization-lighting"); } catch { } };
            Button btnInstOrgb = new Button { Content = "📥 OpenRGB Kur & Bağla", Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(5, 0, 0, 0), Background = H("#102822"), Foreground = H("#10E88A"), BorderThickness = new Thickness(0), FontSize = 10.2, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnInstOrgb.Click += (s, e) =>
            {
                btnInstOrgb.IsEnabled = false;
                LblRgbStatus.Text = "⏳ OpenRGB 1.1 indiriliyor ve SDK sunucusu başlatılıyor (1500+ marka)...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = OpenRgbSdkClient.DownloadAndStartOpenRgb();
                    Dispatcher.BeginInvoke(new Action(() => { btnInstOrgb.IsEnabled = true; LblRgbStatus.Text = res; ScanRgbDevicesUi(); ShowQuickToast("OpenRGB SDK Hazır ✓"); }));
                });
            };
            Button btnScanRgb = new Button { Content = "🔍 Cihazları Tara", Padding = new Thickness(9, 4, 9, 4), Background = H("#1F2A44"), Foreground = H("#00E5FF"), BorderThickness = new Thickness(0), FontSize = 10.2, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            btnScanRgb.Click += (s, e) => ScanRgbDevicesUi();
            Button biRgb = MakeInfoBtn("Evrensel RGB Stüdyosu (" + TirusRgbLibrary.All.Count + " Efekt)", "28 donanım animasyonu, 28 oyun profili, 44 neon & gradyan, 24 anime & takım, 20 tek renk stüdyo paleti ve 16 canlı müzik EQ efekti sunar.", "Rongyuan/Tirus klavyelerde doğrudan donanıma yazar; diğer tüm marka klavye/mouse/kulaklık/RAM/fanlarda OpenRGB SDK (127.0.0.1:6742) üzerinden canlı çalışır.", "Her efektin yanındaki renk çubuğu gerçek çıkış renklerini gösterir. Parlaklık ve Hız kaydırıcıları anlık uygulanır.");
            DockPanel.SetDock(biRgb, Dock.Right);
            DockPanel.SetDock(bWin11Rgb, Dock.Right);
            DockPanel.SetDock(btnInstOrgb, Dock.Right);
            DockPanel.SetDock(btnScanRgb, Dock.Right);
            rgbTopHdr.Children.Add(biRgb);
            rgbTopHdr.Children.Add(bWin11Rgb);
            rgbTopHdr.Children.Add(btnInstOrgb);
            rgbTopHdr.Children.Add(btnScanRgb);
            rgbTopHdr.Children.Add(new TextBlock { Text = "🌈 Klavye & Sistem RGB Efekt Stüdyosu (" + TirusRgbLibrary.All.Count + " Efekt)", FontSize = 13.2, FontWeight = FontWeights.Bold, Foreground = H("#00E5FF"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            spRgbStudio.Children.Add(rgbTopHdr);

            DockPanel targetRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            CmbRgbTarget = new ComboBox { Width = 270, Height = 26 };
            CmbRgbTarget.Items.Add("Tüm RGB Cihazlar (Senkronize)");
            CmbRgbTarget.SelectedIndex = 0;
            DockPanel.SetDock(CmbRgbTarget, Dock.Right);
            targetRow.Children.Add(CmbRgbTarget);
            LblRgbStatus = new TextBlock
            {
                Text = TirusRgbLibrary.HasTirusHardware() ? "Motor: Doğrudan Donanım (Tirus / Rongyuan) + OpenRGB SDK" : "Motor: Evrensel OpenRGB SDK (Tüm Markalar)",
                FontSize = 10.8, Foreground = H("#10E88A"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 10, 0)
            };
            targetRow.Children.Add(LblRgbStatus);
            spRgbStudio.Children.Add(targetRow);

            // Category Filter Pills with Active Highlight
            WrapPanel cats = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            RgbCatBtns.Clear();
            string[] cNames = { "Tümü", "Animasyon", "Oyun", "Neon & Gradyan", "Anime & Takım", "Tek Renk", "Müzik EQ" };
            Action updateCatPillStyles = () =>
            {
                for (int ci = 0; ci < RgbCatBtns.Count && ci < cNames.Length; ci++)
                {
                    bool act = (cNames[ci] == RgbCatFilter);
                    RgbCatBtns[ci].Background = act ? H("#00D2FF") : H("#162035");
                    RgbCatBtns[ci].Foreground = act ? H("#06101B") : H("#CBD5E1");
                }
            };
            foreach (string cn in cNames)
            {
                string cat = cn;
                int catCnt = 0;
                if (cn == "Tümü") catCnt = TirusRgbLibrary.All.Count;
                else { foreach (var x in TirusRgbLibrary.All) if (x.Category == cn) catCnt++; }
                Button b = new Button
                {
                    Content = cn + " (" + catCnt + ")", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 5, 5),
                    Background = H("#162035"), Foreground = H("#CBD5E1"), BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand
                };
                b.Click += (s, e) => { RgbCatFilter = cat; updateCatPillStyles(); RefreshRgbList(); };
                RgbCatBtns.Add(b);
                cats.Children.Add(b);
            }
            updateCatPillStyles();
            spRgbStudio.Children.Add(cats);

            // Search Bar + Live Counter Badge
            DockPanel searchBar = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            LblRgbCount = new TextBlock { Text = TirusRgbLibrary.All.Count + " / " + TirusRgbLibrary.All.Count + " efekt", FontSize = 10.6, FontWeight = FontWeights.SemiBold, Foreground = H("#7DD3FC"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            DockPanel.SetDock(LblRgbCount, Dock.Right);
            searchBar.Children.Add(LblRgbCount);
            TxtRgbSearch = new TextBox
            {
                Height = 28, Padding = new Thickness(9, 4, 9, 4),
                Background = H("#0E1525"), Foreground = MediaBrushes.White, BorderBrush = H("#263554"), CaretBrush = MediaBrushes.White,
                ToolTip = "Efekt, oyun veya renk adı ara (ör: valorant, pembe, aurora, beyaz, nefes)"
            };
            TxtRgbSearch.TextChanged += (s, e) => RefreshRgbList();
            searchBar.Children.Add(TxtRgbSearch);
            spRgbStudio.Children.Add(searchBar);

            // Rich Visual Effect ListBox with Color Swatch Previews!
            LstRgb = new ListBox
            {
                Height = 270, Background = H("#0B101D"), Foreground = H("#E6EEFF"), BorderBrush = H("#22304D"), BorderThickness = new Thickness(1),
                FontSize = 11.6, Margin = new Thickness(0, 0, 0, 8)
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(LstRgb, ScrollBarVisibility.Disabled);

            Border descBox = new Border { Background = H("#0E1628"), BorderBrush = H("#1E2D4B"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 8) };
            TextBlock lblRgbDesc = new TextBlock
            {
                Text = "Listeden bir efekt seç — renk paleti ve detaylı açıklaması burada görünür, klavyene anında uygulanır.",
                FontSize = 11, Foreground = H("#7DD3FC"), TextWrapping = TextWrapping.Wrap
            };
            descBox.Child = lblRgbDesc;

            Action<RgbEffectDef> applySelectedEffect = (ef) =>
            {
                if (ef == null) return;
                ActiveRgbEffect = ef;
                lblRgbDesc.Text = string.Format("✨ {0}  [{1}]  —  {2}", ef.Name, ef.Category, string.IsNullOrEmpty(ef.Description) ? "Doğrulanmış donanım efekti." : ef.Description);
                int br = SlRgbBright != null ? (int)SlRgbBright.Value : 4;
                int sp = SlRgbSpeed != null ? (int)SlRgbSpeed.Value : 3;
                int selTgt = CmbRgbTarget != null ? CmbRgbTarget.SelectedIndex : 0;
                OpenRgbDeviceInfo chosenDev = (selTgt > 0 && selTgt - 1 < DiscoveredRgbDevices.Count) ? DiscoveredRgbDevices[selTgt - 1] : null;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string msg;
                    if (chosenDev != null && !chosenDev.IsDirectTirus)
                        msg = OpenRgbSdkClient.ApplyEffect(ef, br, sp, chosenDev.Index);
                    else
                    {
                        msg = TirusRgbLibrary.Apply(ef, br, sp);
                        if (selTgt == 0 && TirusRgbLibrary.HasTirusHardware() && OpenRgbSdkClient.IsServerUp())
                            OpenRgbSdkClient.ApplyEffect(ef, br, sp, -1);
                    }
                    if (!string.IsNullOrEmpty(msg))
                        Dispatcher.BeginInvoke(new Action(() => LblRgbStatus.Text = msg));
                });
            };

            LstRgb.SelectionChanged += (s, e) =>
            {
                if (SuppressRgbListSelection) return;
                int idx = LstRgb.SelectedIndex;
                if (idx >= 0 && idx < FilteredRgb.Count) applySelectedEffect(FilteredRgb[idx]);
            };
            spRgbStudio.Children.Add(LstRgb);
            spRgbStudio.Children.Add(descBox);

            // Brightness & Speed Sliders RIGHT HERE (live re-apply active effect!)
            Grid slGrid = new Grid();
            slGrid.ColumnDefinitions.Add(new ColumnDefinition()); slGrid.ColumnDefinitions.Add(new ColumnDefinition());
            StackPanel s1 = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
            TextBlock tbBrVal = new TextBlock { Text = "Parlaklık: %100 (4/4)", FontSize = 10.8, FontWeight = FontWeights.SemiBold, Foreground = H("#CBD5E1") };
            SlRgbBright = new Slider { Minimum = 0, Maximum = 4, Value = 4, TickFrequency = 1, IsSnapToTickEnabled = true };
            SlRgbBright.ValueChanged += (s, e) =>
            {
                int v = (int)SlRgbBright.Value;
                tbBrVal.Text = "Parlaklık: %" + (v * 25) + " (" + v + "/4)";
                if (ActiveRgbEffect != null) applySelectedEffect(ActiveRgbEffect);
            };
            s1.Children.Add(tbBrVal); s1.Children.Add(SlRgbBright);
            Grid.SetColumn(s1, 0);

            StackPanel s2 = new StackPanel { Margin = new Thickness(10, 0, 0, 0) };
            TextBlock tbSpVal = new TextBlock { Text = "Animasyon Hızı: 4 / 4", FontSize = 10.8, FontWeight = FontWeights.SemiBold, Foreground = H("#CBD5E1") };
            SlRgbSpeed = new Slider { Minimum = 0, Maximum = 4, Value = 4, TickFrequency = 1, IsSnapToTickEnabled = true };
            SlRgbSpeed.ValueChanged += (s, e) =>
            {
                int v = (int)SlRgbSpeed.Value;
                tbSpVal.Text = "Animasyon Hızı: " + v + " / 4";
                if (ActiveRgbEffect != null && ActiveRgbEffect.Category == "Animasyon") applySelectedEffect(ActiveRgbEffect);
            };
            s2.Children.Add(tbSpVal); s2.Children.Add(SlRgbSpeed);
            Grid.SetColumn(s2, 1);

            slGrid.Children.Add(s1); slGrid.Children.Add(s2);
            spRgbStudio.Children.Add(slGrid);

            // =========================================================================
            // 3) UNIVERSAL PER-KEY KEYBOARD RGB DESIGNER (%60 – %105 + 20-Color Palette!)
            // =========================================================================
            StackPanel spPerKey;
            p.Children.Add(MinimalRow(out spPerKey));
            DockPanel pkHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            ComboBox cmbKbLayout = new ComboBox { Height = 26, Width = 235, FontSize = 10.8 };
            foreach (var ld in UniversalKeyboardLayouts.All) cmbKbLayout.Items.Add(ld.Name);
            DockPanel.SetDock(cmbKbLayout, Dock.Right);
            pkHdr.Children.Add(cmbKbLayout);
            pkHdr.Children.Add(new TextBlock { Text = "🎨 Evrensel Tuş-Tuş (Per-Key) Klavye RGB Editörü (%60 – %105)", FontSize = 12.6, FontWeight = FontWeights.Bold, Foreground = H("#00E5FF"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0) });
            spPerKey.Children.Add(pkHdr);
            spPerKey.Children.Add(new TextBlock { Text = "Klavye boyutunu otomatik algılar. 20 renkten fırçanı seç, tuşlara tıkla ve tek tıkla klavyene gönder!", FontSize = 10.5, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });

            byte[,] perKeyColors = new byte[120, 3];
            for (int ki = 0; ki < 120; ki++) { perKeyColors[ki, 0] = 255; perKeyColors[ki, 1] = 255; perKeyColors[ki, 2] = 255; }
            byte[] brushRgb = new byte[] { 255, 0, 40 };
            int activeLayoutKeyCount = 83;
            List<Button> keyBtnList = new List<Button>();
            List<string> keyLblList = new List<string>();

            WrapPanel paletteBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            string[,] pal = {
                { "Kırmızı", "#FF0028", "255", "0", "40" },
                { "Mercan", "#FF5A5F", "255", "90", "95" },
                { "Turuncu", "#FF6B00", "255", "107", "0" },
                { "Altın", "#FFB800", "255", "184", "0" },
                { "Sarı", "#FFE600", "255", "230", "0" },
                { "Lime", "#84CC16", "132", "204", "22" },
                { "Yeşil", "#00FF55", "0", "255", "85" },
                { "Zümrüt", "#10E88A", "16", "232", "138" },
                { "Nane", "#00F5D4", "0", "245", "212" },
                { "Turkuaz", "#00E5FF", "0", "229", "255" },
                { "Gök Mavisi", "#38BDF8", "56", "189", "248" },
                { "Mavi", "#2563EB", "37", "99", "235" },
                { "İndigo", "#6366F1", "99", "102", "241" },
                { "Mor", "#A855F7", "168", "85", "247" },
                { "Lavanta", "#C084FC", "192", "132", "252" },
                { "Pembe", "#FF3CA8", "255", "60", "168" },
                { "Fuşya", "#F43F5E", "244", "63", "94" },
                { "Sıcak Beyaz", "#FFE1B0", "255", "225", "176" },
                { "Beyaz", "#FFFFFF", "255", "255", "255" },
                { "Kapalı", "#1A2030", "0", "0", "0" }
            };
            TextBlock lblBrush = new TextBlock { Text = "Fırça: Kırmızı", FontSize = 10.8, FontWeight = FontWeights.Bold, Foreground = H("#FF0028"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 4) };
            paletteBar.Children.Add(lblBrush);
            for (int pi = 0; pi < pal.GetLength(0); pi++)
            {
                string pName = pal[pi, 0], pHex = pal[pi, 1];
                byte pr = byte.Parse(pal[pi, 2]), pg = byte.Parse(pal[pi, 3]), pb = byte.Parse(pal[pi, 4]);
                Button cb = new Button
                {
                    Content = "", Width = 20, Height = 20, Margin = new Thickness(0, 0, 4, 4),
                    Background = H(pHex), BorderBrush = H("#334155"), BorderThickness = new Thickness(1), Cursor = Cursors.Hand, ToolTip = pName
                };
                cb.Click += (snd, ev) =>
                {
                    brushRgb[0] = pr; brushRgb[1] = pg; brushRgb[2] = pb;
                    lblBrush.Text = "Fırça: " + pName;
                    lblBrush.Foreground = H(pHex == "#1A2030" ? "#94A3B8" : pHex);
                };
                paletteBar.Children.Add(cb);
            }
            spPerKey.Children.Add(paletteBar);

            ScrollViewer kbScroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(0, 0, 0, 8) };
            StackPanel kbGrid = new StackPanel();
            kbScroll.Content = kbGrid;
            spPerKey.Children.Add(kbScroll);

            Action<int> renderKbLayout = (layIdx) =>
            {
                if (layIdx < 0 || layIdx >= UniversalKeyboardLayouts.All.Length) layIdx = 3;
                KeyboardLayoutDef def = UniversalKeyboardLayouts.All[layIdx];
                kbGrid.Children.Clear();
                keyBtnList.Clear();
                keyLblList.Clear();
                int kIdx = 0;
                for (int rIdx = 0; rIdx < def.Rows.Length; rIdx++)
                {
                    StackPanel rowP = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 3) };
                    for (int cIdx = 0; cIdx < def.Rows[rIdx].Length && kIdx < 120; cIdx++)
                    {
                        int capKey = kIdx++;
                        string kLbl = def.Rows[rIdx][cIdx];
                        double w = kLbl == "SPACE" ? 116 : (kLbl == "ENT" || kLbl == "SHF" || kLbl == "RSH" || kLbl == "BS" ? 40 : 25);
                        byte r0 = perKeyColors[capKey, 0], g0 = perKeyColors[capKey, 1], b0 = perKeyColors[capKey, 2];
                        int lum0 = (r0 * 299 + g0 * 587 + b0 * 114) / 1000;
                        Button kb = new Button
                        {
                            Content = kLbl, Width = w, Height = 22, Margin = new Thickness(0, 0, 2, 0), Padding = new Thickness(0),
                            Background = new MediaBrush(MediaColor.FromRgb(r0, g0, b0)), Foreground = lum0 > 130 ? H("#0B0F1A") : MediaBrushes.White,
                            BorderBrush = H("#334155"), BorderThickness = new Thickness(1), FontSize = 8.2, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand
                        };
                        kb.Click += (snd, ev) =>
                        {
                            perKeyColors[capKey, 0] = brushRgb[0];
                            perKeyColors[capKey, 1] = brushRgb[1];
                            perKeyColors[capKey, 2] = brushRgb[2];
                            kb.Background = new MediaBrush(MediaColor.FromRgb(brushRgb[0], brushRgb[1], brushRgb[2]));
                            int lum = (brushRgb[0] * 299 + brushRgb[1] * 587 + brushRgb[2] * 114) / 1000;
                            kb.Foreground = lum > 130 ? H("#0B0F1A") : MediaBrushes.White;
                        };
                        keyBtnList.Add(kb);
                        keyLblList.Add(kLbl);
                        rowP.Children.Add(kb);
                    }
                    kbGrid.Children.Add(rowP);
                }
                activeLayoutKeyCount = kIdx;
            };

            cmbKbLayout.SelectionChanged += (snd, ev) => { if (cmbKbLayout.SelectedIndex >= 0) renderKbLayout(cmbKbLayout.SelectedIndex); };
            int initLay = UniversalKeyboardLayouts.AutoDetectLayoutIndex("", 0);
            cmbKbLayout.SelectedIndex = initLay;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    OpenRgbSdkClient.TryStartOpenRgbServer();
                    int detectedLeds = 0;
                    string detectedKbName = "";
                    var orDevs = OpenRgbSdkClient.ListAllDevices();
                    foreach (var d in orDevs)
                    {
                        if (d.Category == "Klavye") { detectedKbName = d.Name; if (!d.IsDirectTirus) detectedLeds = d.LedCount; break; }
                    }
                    if (string.IsNullOrEmpty(detectedKbName))
                    {
                        var eco = UniversalEcosystemHub.ScanAllConnectedBrandDevices();
                        foreach (var e in eco) { if (e.Category == "Klavye") { detectedKbName = e.DeviceName; break; } }
                    }
                    int autoIdx = UniversalKeyboardLayouts.AutoDetectLayoutIndex(detectedKbName, detectedLeds);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (cmbKbLayout.SelectedIndex != autoIdx) cmbKbLayout.SelectedIndex = autoIdx;
                    }));
                }
                catch { }
            });

            Action<Func<string, bool>> paintByFilter = (match) =>
            {
                int lum = (brushRgb[0] * 299 + brushRgb[1] * 587 + brushRgb[2] * 114) / 1000;
                for (int i = 0; i < keyBtnList.Count; i++)
                {
                    if (!match(keyLblList[i])) continue;
                    perKeyColors[i, 0] = brushRgb[0]; perKeyColors[i, 1] = brushRgb[1]; perKeyColors[i, 2] = brushRgb[2];
                    keyBtnList[i].Background = new MediaBrush(MediaColor.FromRgb(brushRgb[0], brushRgb[1], brushRgb[2]));
                    keyBtnList[i].Foreground = lum > 130 ? H("#0B0F1A") : MediaBrushes.White;
                }
            };

            WrapPanel pkActions = new WrapPanel();
            Button bPkAll = new Button { Content = "Tümünü Boya", Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 5, 4), Background = H("#1F2A44"), Foreground = H("#E2E8F0"), BorderThickness = new Thickness(0), FontSize = 10.4, Cursor = Cursors.Hand };
            bPkAll.Click += (snd, ev) => paintByFilter(k => true);
            Button bPkWasd = new Button { Content = "WASD + ESC", Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 5, 4), Background = H("#1F2A44"), Foreground = H("#FF6B8B"), BorderThickness = new Thickness(0), FontSize = 10.4, Cursor = Cursors.Hand };
            bPkWasd.Click += (snd, ev) => paintByFilter(k => k == "ESC" || k == "W" || k == "A" || k == "S" || k == "D");
            Button bPkArr = new Button { Content = "Ok Tuşları", Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 5, 4), Background = H("#1F2A44"), Foreground = H("#38BDF8"), BorderThickness = new Thickness(0), FontSize = 10.4, Cursor = Cursors.Hand };
            bPkArr.Click += (snd, ev) => paintByFilter(k => k == "↑" || k == "↓" || k == "←" || k == "→");
            Button bPkF = new Button { Content = "F-Tuşları", Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 5, 4), Background = H("#1F2A44"), Foreground = H("#C084FC"), BorderThickness = new Thickness(0), FontSize = 10.4, Cursor = Cursors.Hand };
            bPkF.Click += (snd, ev) => paintByFilter(k => k.StartsWith("F") && k.Length >= 2 && char.IsDigit(k[1]));
            Button bPkNum = new Button { Content = "Numpad", Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 5, 4), Background = H("#1F2A44"), Foreground = H("#FACC15"), BorderThickness = new Thickness(0), FontSize = 10.4, Cursor = Cursors.Hand };
            bPkNum.Click += (snd, ev) => paintByFilter(k => k.StartsWith("N") && k.Length >= 2);
            Button bPkSend = new Button { Content = "🚀 Klavyeye Gönder (Per-Key)", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 5, 4), Background = H("#10B981"), Foreground = H("#04120C"), BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bPkSend.Click += (snd, ev) =>
            {
                int br = SlRgbBright != null ? (int)SlRgbBright.Value : 4;
                int kc = activeLayoutKeyCount;
                int selTgt = CmbRgbTarget != null ? CmbRgbTarget.SelectedIndex : 0;
                OpenRgbDeviceInfo chosenDev = (selTgt > 0 && selTgt - 1 < DiscoveredRgbDevices.Count) ? DiscoveredRgbDevices[selTgt - 1] : null;
                int tgtIdx = (chosenDev != null && !chosenDev.IsDirectTirus) ? chosenDev.Index : -1;
                byte[,] copy = (byte[,])perKeyColors.Clone();
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = TirusRgbLibrary.ApplyCustomPerKeyMap(copy, kc, br, tgtIdx);
                    Dispatcher.BeginInvoke(new Action(() => { LblRgbStatus.Text = res; ShowQuickToast("Tuş-Tuş RGB Gönderildi ✓"); }));
                });
            };
            pkActions.Children.Add(bPkAll);
            pkActions.Children.Add(bPkWasd);
            pkActions.Children.Add(bPkArr);
            pkActions.Children.Add(bPkF);
            pkActions.Children.Add(bPkNum);
            pkActions.Children.Add(bPkSend);
            spPerKey.Children.Add(pkActions);

            // =========================================================================
            // 4) MULTI-DEVICE VISUAL ZONE RGB STUDIO & LIVE AMBILIGHT + PER-DEVICE LIST
            // =========================================================================
            StackPanel spMultiZone;
            p.Children.Add(MinimalRow(out spMultiZone));
            spMultiZone.Children.Add(new TextBlock { Text = "Tüm Donanımlar Bölge RGB & Monitör Arkası Ambilight Stüdyosu", FontSize = 12.8, FontWeight = FontWeights.Bold, Foreground = H("#E6EEFF"), Margin = new Thickness(0, 0, 0, 3) });
            spMultiZone.Children.Add(new TextBlock { Text = "Mouse, Kulaklık, Kasa Fanları / RAM / Anakart ve Monitör Arkası LED şeritlerinin her bölgesine ayrı renk ata veya canlı ekran Ambilight'ı başlat.", FontSize = 10.5, Foreground = H("#8F9DB8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });

            string[] mzCats = { "Mouse", "Kulaklık", "Kasa & Fan", "Monitör Arkası" };
            string[][] mzZones = new string[][] {
                new[] { "Tekerlek (Scroll)", "Mouse Logo", "Sol Kenar Şerit", "Sağ Kenar Şerit", "Alt Çerçeve", "DPI LED" },
                new[] { "Sol Kulak Kapağı", "Sağ Kulak Kapağı", "Sol Logo / Halka", "Sağ Logo / Halka", "Mikrofon LED" },
                new[] { "Ön Fan #1", "Ön Fan #2", "Ön Fan #3", "Üst Fan #1", "Üst Fan #2", "Egzoz Fan", "RAM Slot 1-2", "RAM Slot 3-4", "Anakart / GPU" },
                new[] { "Monitör Üst Kenar", "Monitör Sağ Kenar", "Monitör Alt Kenar", "Monitör Sol Kenar" }
            };

            WrapPanel mzTabs = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            Button[] mzTabBtns = new Button[4];
            int activeMzCat = 0;
            byte[,] mzColors = new byte[12, 3];
            for (int zi = 0; zi < 12; zi++) { mzColors[zi, 0] = 0; mzColors[zi, 1] = 229; mzColors[zi, 2] = 255; }

            WrapPanel mzZoneGrid = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            TextBlock lblMzStat = new TextBlock { Text = "Bölgeye tıkla (yukarıdaki fırça rengini uygular), ardından 'Bölgeleri Gönder'e bas.", FontSize = 10.5, Foreground = H("#7DD3FC"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };

            Action<int> renderMzZones = (catIdx) =>
            {
                activeMzCat = catIdx;
                for (int ti = 0; ti < 4; ti++)
                {
                    if (mzTabBtns[ti] == null) continue;
                    mzTabBtns[ti].Background = (ti == catIdx) ? H("#00D2FF") : H("#162035");
                    mzTabBtns[ti].Foreground = (ti == catIdx) ? H("#06101B") : H("#CBD5E1");
                }
                mzZoneGrid.Children.Clear();
                string[] zNames = mzZones[catIdx];
                for (int zi = 0; zi < zNames.Length; zi++)
                {
                    int capZ = zi;
                    byte r0 = mzColors[capZ, 0], g0 = mzColors[capZ, 1], b0 = mzColors[capZ, 2];
                    int lum0 = (r0 * 299 + g0 * 587 + b0 * 114) / 1000;
                    Button zb = new Button
                    {
                        Content = zNames[zi], Padding = new Thickness(11, 6, 11, 6), Margin = new Thickness(0, 0, 6, 6),
                        Background = new MediaBrush(MediaColor.FromRgb(r0, g0, b0)), Foreground = lum0 > 130 ? H("#06101B") : MediaBrushes.White,
                        BorderBrush = H("#334155"), BorderThickness = new Thickness(1), FontSize = 10.4, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand
                    };
                    zb.Click += (snd, ev) =>
                    {
                        mzColors[capZ, 0] = brushRgb[0]; mzColors[capZ, 1] = brushRgb[1]; mzColors[capZ, 2] = brushRgb[2];
                        zb.Background = new MediaBrush(MediaColor.FromRgb(brushRgb[0], brushRgb[1], brushRgb[2]));
                        int lum = (brushRgb[0] * 299 + brushRgb[1] * 587 + brushRgb[2] * 114) / 1000;
                        zb.Foreground = lum > 130 ? H("#06101B") : MediaBrushes.White;
                    };
                    mzZoneGrid.Children.Add(zb);
                }
            };

            for (int ti = 0; ti < 4; ti++)
            {
                int capT = ti;
                Button tb = new Button { Content = mzCats[ti], Padding = new Thickness(11, 5, 11, 5), Margin = new Thickness(0, 0, 6, 4), BorderThickness = new Thickness(0), FontSize = 10.6, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
                tb.Click += (snd, ev) => renderMzZones(capT);
                mzTabBtns[ti] = tb;
                mzTabs.Children.Add(tb);
            }
            spMultiZone.Children.Add(mzTabs);
            spMultiZone.Children.Add(mzZoneGrid);
            renderMzZones(0);

            WrapPanel mzActions = new WrapPanel();
            Button bMzPaintAll = new Button { Content = "Tüm Bölgeleri Fırçayla Boya", Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#1F2A44"), Foreground = H("#E2E8F0"), BorderThickness = new Thickness(0), FontSize = 10.4, Cursor = Cursors.Hand };
            bMzPaintAll.Click += (snd, ev) =>
            {
                for (int zi = 0; zi < 12; zi++) { mzColors[zi, 0] = brushRgb[0]; mzColors[zi, 1] = brushRgb[1]; mzColors[zi, 2] = brushRgb[2]; }
                renderMzZones(activeMzCat);
            };
            Button bMzSend = new Button { Content = "Bölgeleri Cihaza Gönder (OpenRGB)", Padding = new Thickness(11, 5, 11, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#10B981"), Foreground = H("#04120C"), BorderThickness = new Thickness(0), FontSize = 10.6, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bMzSend.Click += (snd, ev) =>
            {
                string cat = mzCats[activeMzCat];
                int zc = mzZones[activeMzCat].Length;
                int brPct = SlRgbBright != null ? Math.Max(20, (int)SlRgbBright.Value * 25) : 100;
                byte[,] copy = (byte[,])mzColors.Clone();
                lblMzStat.Text = cat + " bölgeleri OpenRGB SDK üzerinden gönderiliyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = OpenRgbSdkClient.ApplyZoneColors(cat, copy, zc, brPct);
                    Dispatcher.BeginInvoke(new Action(() => { lblMzStat.Text = res; ShowQuickToast(cat + " RGB ✓"); }));
                });
            };
            Button bAmbiStart = new Button { Content = "Canlı Ekran Ambilight Başlat", Padding = new Thickness(11, 5, 11, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#6D28D9"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 10.6, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bAmbiStart.Click += (snd, ev) =>
            {
                int brPct = SlRgbBright != null ? Math.Max(25, (int)SlRgbBright.Value * 25) : 100;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = OpenRgbSdkClient.StartAmbilight(brPct);
                    Dispatcher.BeginInvoke(new Action(() => { lblMzStat.Text = res; ShowQuickToast("Canlı Ambilight ✓"); }));
                });
            };
            Button bAmbiStop = new Button { Content = "Ambilight Durdur", Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#2A1B2E"), Foreground = H("#FF6B81"), BorderThickness = new Thickness(0), FontSize = 10.4, Cursor = Cursors.Hand };
            bAmbiStop.Click += (snd, ev) => { OpenRgbSdkClient.StopAmbilight(); lblMzStat.Text = "Canlı Ambilight durduruldu."; };

            mzActions.Children.Add(bMzPaintAll);
            mzActions.Children.Add(bMzSend);
            mzActions.Children.Add(bAmbiStart);
            mzActions.Children.Add(bAmbiStop);
            spMultiZone.Children.Add(mzActions);
            spMultiZone.Children.Add(lblMzStat);

            // Connected RGB Devices Per-Device Quick Control
            StackPanel spRgbDevs;
            p.Children.Add(MinimalRow(out spRgbDevs));
            spRgbDevs.Children.Add(new TextBlock { Text = "Bağlı RGB Cihazlar (Tek Tek Hızlı Renk & Parlaklık)", FontSize = 12.2, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), Margin = new Thickness(0, 0, 0, 6) });
            PanelRgbDevices = new StackPanel();
            PanelRgbDevices.Children.Add(new TextBlock { Text = "RGB cihazları taranıyor...", FontSize = 11, Foreground = H("#7A8AA8") });
            spRgbDevs.Children.Add(PanelRgbDevices);

            RefreshRgbList();
        }

        private void RefreshRgbList()
        {
            if (LstRgb == null) return;
            SuppressRgbListSelection = true;
            try
            {
                string q = (TxtRgbSearch != null ? TxtRgbSearch.Text : "").Trim().ToLowerInvariant();
                FilteredRgb.Clear();
                LstRgb.Items.Clear();
                foreach (var ef in TirusRgbLibrary.All)
                {
                    if (RgbCatFilter != "Tümü" && ef.Category != RgbCatFilter) continue;
                    if (q.Length > 0 && !ef.Name.ToLowerInvariant().Contains(q) && !ef.Description.ToLowerInvariant().Contains(q) && !ef.Category.ToLowerInvariant().Contains(q)) continue;
                    FilteredRgb.Add(ef);

                    // Rich visual row with 3-color live gradient swatch + effect name + category tag!
                    DockPanel row = new DockPanel { LastChildFill = true };
                    Border swatch = new Border
                    {
                        Width = 42, Height = 14, CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 0, 10, 0),
                        BorderBrush = H("#334155"), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center
                    };
                    var lgb = new System.Windows.Media.LinearGradientBrush { StartPoint = new System.Windows.Point(0, 0.5), EndPoint = new System.Windows.Point(1, 0.5) };
                    lgb.GradientStops.Add(new System.Windows.Media.GradientStop(MediaColor.FromRgb(ef.R1, ef.G1, ef.B1), 0.0));
                    lgb.GradientStops.Add(new System.Windows.Media.GradientStop(MediaColor.FromRgb(ef.R2, ef.G2, ef.B2), 0.5));
                    lgb.GradientStops.Add(new System.Windows.Media.GradientStop(MediaColor.FromRgb(ef.R3, ef.G3, ef.B3), 1.0));
                    swatch.Background = lgb;
                    DockPanel.SetDock(swatch, Dock.Left);

                    Border catBadge = new Border
                    {
                        Background = H("#16233A"), CornerRadius = new CornerRadius(5), Padding = new Thickness(7, 2, 7, 2),
                        Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center
                    };
                    catBadge.Child = new TextBlock { Text = ef.Category, FontSize = 9.5, FontWeight = FontWeights.SemiBold, Foreground = H("#7DD3FC") };
                    DockPanel.SetDock(catBadge, Dock.Right);

                    row.Children.Add(swatch);
                    row.Children.Add(catBadge);
                    row.Children.Add(new TextBlock
                    {
                        Text = ef.Name, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = H("#E6EEFF"),
                        TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
                    });
                    LstRgb.Items.Add(row);
                }
                if (LblRgbCount != null)
                    LblRgbCount.Text = FilteredRgb.Count + " / " + TirusRgbLibrary.All.Count + " efekt";
            }
            finally { SuppressRgbListSelection = false; }
        }

        private void BuildMouseTab(StackPanel p)
        {
            StackPanel spMsTop, spMsLive, spUni, sp1, sp2, sp3;

            // 0) Plug & Play Auto-Adaptive Mouse Brand Card
            BuildAutoAdaptiveBrandBar(p, "Mouse", "🖱 Marka Mouse & Sürücü Köprüsü");
            // 1) Mouse Summary & Battery Card
            p.Children.Add(MinimalRow(out spMsTop));
            DockPanel msTopHdr = new DockPanel();
            Button biMsTop = MakeInfoBtn("Mouse Özeti, Şarj & Tepki", "Bağlı farenin marka/modelini, kablosuzsa canlı pil yüzdesini, voltajını, tahmini şarj/kullanım süresini ve anlık tepki hızını (Hz/ms) gösterir.", "Compx/Bluetooth/USB HID üzerinden pil verisini ve ön planda Raw Input (WM_INPUT) ile gerçek tepki hızını ölçer.", "Mouse'u bu sekmede hızlıca daire çizerek oynattığında gerçek Polling Rate (Hz) ve tepki süresi (ms) canlı ölçülür.");
            DockPanel.SetDock(biMsTop, Dock.Right);
            LblMsBattVal = new TextBlock { Text = "Bağlı", FontSize = 15, FontWeight = FontWeights.Bold, Foreground = H("#00E68A"), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(LblMsBattVal, Dock.Right);
            msTopHdr.Children.Add(biMsTop);
            msTopHdr.Children.Add(LblMsBattVal);
            LblMouseTabDevice = new TextBlock { Text = "🖱 Mouse: Algılanıyor...", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#E6EEFF"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0) };
            msTopHdr.Children.Add(LblMouseTabDevice);
            spMsTop.Children.Add(msTopHdr);
            LblMsBattMeta = new TextBlock { Text = "Bağlantı taranıyor...", FontSize = 11, Foreground = H("#9AA8C4"), Margin = new Thickness(0, 3, 0, 5) };
            spMsTop.Children.Add(LblMsBattMeta);
            BarMsBatt = new ProgressBar { Height = 5, Maximum = 100, Value = 100, Background = H("#232A3E"), Foreground = H("#00E68A"), BorderThickness = new Thickness(0), Visibility = Visibility.Collapsed };
            spMsTop.Children.Add(BarMsBatt);

            // 2) Live Mouse Reaction Tester (Raw Input)
            p.Children.Add(MinimalRow(out spMsLive));
            DockPanel dMs = new DockPanel();
            Button btnMsReset = new Button { Content = "Sıfırla", Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(6, 0, 0, 0), Background = H("#1F263B"), Foreground = H("#00D8FF"), BorderThickness = new Thickness(0), FontSize = 10.5, Cursor = Cursors.Hand };
            btnMsReset.Click += (s, e) => { CurMouseHz = 0; PeakMouseHz = 0; CurMouseMs = 0; MinMouseMs = 999; LastClickMs = 0; MousePacketTicks.Clear(); EventFeed.Clear(); RefreshReactionTab(); };
            DockPanel.SetDock(btnMsReset, Dock.Right);
            LblMsHz = new TextBlock { Text = "0 Hz", FontSize = 17, FontWeight = FontWeights.Bold, Foreground = H("#00D8FF"), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(LblMsHz, Dock.Right);
            dMs.Children.Add(btnMsReset);
            dMs.Children.Add(LblMsHz);
            LblMsCardTitle = new TextBlock { Text = "Canlı Mouse Tepki Ölçer (Fareyi Oynat)", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = H("#E6EEFF"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            dMs.Children.Add(LblMsCardTitle);
            LblMsMeta = new TextBlock { Text = "Anlık: -- ms • Zirve: -- Hz • En Hızlı: -- ms", FontSize = 11, Foreground = H("#9AA8C4"), Margin = new Thickness(0, 3, 0, 4) };
            LblEventLog = new TextBlock { Text = "Fareyi oynat veya tıkla...", FontFamily = new System.Windows.Media.FontFamily("Consolas"), FontSize = 10, Foreground = H("#00E68A"), TextWrapping = TextWrapping.Wrap };
            spMsLive.Children.Add(dMs); spMsLive.Children.Add(LblMsMeta); spMsLive.Children.Add(LblEventLog);

            // 3) Universal Windows Mouse Settings
            p.Children.Add(MinimalRow(out spUni));
            DockPanel msHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button biMsWin = MakeInfoBtn("Evrensel Windows Mouse Ayarları", "Tüm marka farelerde Windows işaretçi hızını (1-20) ve Fare İvmesini (Enhance Pointer Precision) doğrudan kontrol eder.", "Windows SystemParametersInfo (SPI_SETMOUSESPEED / SPI_SETMOUSE) ayarını anlık günceller ve kalıcı kaydeder.", "FPS oyunlarında kas hafızası için Hız = 10/20 (1:1 saf) ve Fare İvmesi = KAPALI önerilir.");
            DockPanel.SetDock(biMsWin, Dock.Right);
            msHdr.Children.Add(biMsWin);
            msHdr.Children.Add(new TextBlock { Text = "Evrensel Windows Mouse Ayarları (Tüm Markalar)", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = H("#00E68A"), VerticalAlignment = VerticalAlignment.Center });
            spUni.Children.Add(msHdr);
            DockPanel dSpd = new DockPanel();
            int curSpd = UniversalMouseControl.GetPointerSpeed();
            TextBlock tbSpd = new TextBlock { Text = curSpd + " / 20", Foreground = H("#00D8FF"), FontWeight = FontWeights.Bold, FontSize = 11.5 };
            DockPanel.SetDock(tbSpd, Dock.Right);
            dSpd.Children.Add(tbSpd); dSpd.Children.Add(new TextBlock { Text = "İşaretçi Hızı (10 = 1:1 Saf):", FontSize = 11.5, Foreground = H("#CBD5E1") });
            spUni.Children.Add(dSpd);
            Slider slWinSpd = new Slider { Minimum = 1, Maximum = 20, Value = curSpd, TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(0, 2, 0, 6) };
            slWinSpd.ValueChanged += (s, e) => { int v = (int)slWinSpd.Value; tbSpd.Text = v + " / 20"; UniversalMouseControl.SetPointerSpeed(v); };
            spUni.Children.Add(slWinSpd);
            CheckBox chkPrec = new CheckBox { Content = "Fare İvmesi / İşaretçi Hassasiyetini Artır (FPS için KAPALI önerilir)", IsChecked = UniversalMouseControl.GetEnhancePrecision(), Foreground = H("#E6EEFF"), FontSize = 11.5, Margin = new Thickness(0, 0, 0, 8) };
            chkPrec.Click += (s, e) => UniversalMouseControl.SetEnhancePrecision(chkPrec.IsChecked == true);
            spUni.Children.Add(chkPrec);

            // Extra Universal Mouse Controls: Wheel Speed, Double-Click Speed, Left-Handed, 1-Click FPS Pro Preset!
            Grid mwg = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            mwg.ColumnDefinitions.Add(new ColumnDefinition()); mwg.ColumnDefinitions.Add(new ColumnDefinition());
            StackPanel mw1 = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            int curWh = UniversalMouseControl.GetWheelLines();
            TextBlock tbWh = new TextBlock { Text = "Tekerlek Kaydırma: " + curWh + " satır", FontSize = 10.5, Foreground = H("#CBD5E1") };
            Slider slWh = new Slider { Minimum = 1, Maximum = 12, Value = curWh, TickFrequency = 1, IsSnapToTickEnabled = true };
            slWh.ValueChanged += (s, e) => { int v = (int)slWh.Value; tbWh.Text = "Tekerlek Kaydırma: " + v + " satır"; UniversalMouseControl.SetWheelLines(v); };
            mw1.Children.Add(tbWh); mw1.Children.Add(slWh); Grid.SetColumn(mw1, 0);

            StackPanel mw2 = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
            int curDbl = UniversalMouseControl.GetDoubleClickMs();
            TextBlock tbDbl = new TextBlock { Text = "Çift Tıklama Süresi: " + curDbl + " ms", FontSize = 10.5, Foreground = H("#CBD5E1") };
            Slider slDbl = new Slider { Minimum = 200, Maximum = 900, Value = curDbl, TickFrequency = 50, IsSnapToTickEnabled = true };
            slDbl.ValueChanged += (s, e) => { int v = (int)slDbl.Value; tbDbl.Text = "Çift Tıklama Süresi: " + v + " ms"; UniversalMouseControl.SetDoubleClickMs(v); };
            mw2.Children.Add(tbDbl); mw2.Children.Add(slDbl); Grid.SetColumn(mw2, 1);
            mwg.Children.Add(mw1); mwg.Children.Add(mw2);
            spUni.Children.Add(mwg);

            DockPanel msProRow = new DockPanel();
            Button bFpsMouse = new Button { Content = "🏆 FPS Pro Mouse Ayarı (10/20 + İvme Kapalı + 0ms)", Padding = new Thickness(10, 5, 10, 5), Background = H("#2B1842"), Foreground = H("#D8B4FE"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bFpsMouse.Click += (s, e) =>
            {
                slWinSpd.Value = 10; UniversalMouseControl.SetPointerSpeed(10);
                chkPrec.IsChecked = false; UniversalMouseControl.SetEnhancePrecision(false);
                if (SlMsDeb != null) SlMsDeb.Value = 0;
                if (CmbMsLod != null) CmbMsLod.SelectedIndex = 0;
                if (ChkMsSync != null) ChkMsSync.IsChecked = true;
                if (ChkMsAng != null) ChkMsAng.IsChecked = false;
                if (LblMsSaveMsg != null) LblMsSaveMsg.Text = "✓ FPS Pro Mouse profili hazır — alttan 'Kaydet'e basarak fareye yazabilirsin!";
            };
            CheckBox chkLeftHand = new CheckBox { Content = "Solak Modu (Sol/Sağ Değiştir)", IsChecked = false, Foreground = H("#9AA8C4"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            chkLeftHand.Click += (s, e) => UniversalMouseControl.SetLeftHanded(chkLeftHand.IsChecked == true);
            DockPanel.SetDock(bFpsMouse, Dock.Left);
            msProRow.Children.Add(bFpsMouse); msProRow.Children.Add(chkLeftHand);
            spUni.Children.Add(msProRow);

            bool hasCompxMouse = FlowProWriter.HasCompxHardware();
            if (!hasCompxMouse)
            {
                StackPanel spNote;
                p.Children.Add(MinimalRow(out spNote));
                spNote.Children.Add(new TextBlock
                {
                    Text = "ℹ Bu mouse 8000 Hz / Compx donanım yazmayı desteklemiyor — standart donanım hızında çalışır. Üstteki canlı Hz/ms ölçer ve Windows ayarları aktiftir.",
                    FontSize = 11.5, Foreground = H("#8F9DB8"), TextWrapping = TextWrapping.Wrap
                });
            }

            Border bMsHw1 = MinimalRow(out sp1); bMsHw1.Visibility = hasCompxMouse ? Visibility.Visible : Visibility.Collapsed; p.Children.Add(bMsHw1);
            DockPanel msHwHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            Button biMsHw = MakeInfoBtn("Compx 8K Mouse Donanım Ayarları", "Polling Rate (125–8000 Hz), LOD (kaldırma mesafesi), Debounce (tıklama gecikmesi), 5 kademe DPI ve sensör filtrelerini doğrudan farenin belleğine yazar.", "USB HID üzerinden Compx çipli farelerin (GamePower, ATK, VXE, Attack Shark vb.) dahili flash belleğini kalıcı olarak günceller.", "Motion Sync = AÇIK, Angle Snapping = KAPALI, Debounce = 0-2 ms FPS oyunları için en iyi tepkiyi verir.");
            DockPanel.SetDock(biMsHw, Dock.Right);
            msHwHdr.Children.Add(biMsHw);
            msHwHdr.Children.Add(new TextBlock { Text = "Compx 8K Mouse Donanım (GamePower / ATK / VXE / Attack Shark)", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = H("#00D8FF"), VerticalAlignment = VerticalAlignment.Center });
            sp1.Children.Add(msHwHdr);

            Grid g1 = new Grid();
            g1.ColumnDefinitions.Add(new ColumnDefinition()); g1.ColumnDefinitions.Add(new ColumnDefinition());
            StackPanel cHz = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
            cHz.Children.Add(new TextBlock { Text = "Polling Rate", FontSize = 11, Foreground = H("#8F9DB8"), Margin = new Thickness(0, 0, 0, 4) });
            CmbMsHz = new ComboBox { ItemsSource = new string[] { "8000 Hz", "4000 Hz", "2000 Hz", "1000 Hz", "500 Hz", "250 Hz", "125 Hz" }, SelectedIndex = 3 };
            cHz.Children.Add(CmbMsHz); Grid.SetColumn(cHz, 0);

            StackPanel cLod = new StackPanel { Margin = new Thickness(6, 0, 0, 0) };
            cLod.Children.Add(new TextBlock { Text = "LOD (Kaldırma)", FontSize = 11, Foreground = H("#8F9DB8"), Margin = new Thickness(0, 0, 0, 4) });
            CmbMsLod = new ComboBox { ItemsSource = new string[] { "1 mm (FPS)", "2 mm (Standart)" }, SelectedIndex = 0 };
            cLod.Children.Add(CmbMsLod); Grid.SetColumn(cLod, 1);
            g1.Children.Add(cHz); g1.Children.Add(cLod);
            sp1.Children.Add(g1);

            DockPanel dDeb = new DockPanel { Margin = new Thickness(0, 10, 0, 2) };
            LblMsDebVal = new TextBlock { Text = "0 ms", Foreground = H("#00D8FF"), FontWeight = FontWeights.Bold, FontSize = 12 };
            DockPanel.SetDock(LblMsDebVal, Dock.Right);
            dDeb.Children.Add(LblMsDebVal);
            dDeb.Children.Add(new TextBlock { Text = "Tepki / Debounce Süresi (0–15 ms):", FontSize = 11.5, Foreground = H("#8F9DB8") });
            sp1.Children.Add(dDeb);
            SlMsDeb = new Slider { Minimum = 0, Maximum = 15, Value = 0, TickFrequency = 1, IsSnapToTickEnabled = true };
            SlMsDeb.ValueChanged += (s, e) => LblMsDebVal.Text = ((int)SlMsDeb.Value) + " ms";
            sp1.Children.Add(SlMsDeb);

            // DPI Stages
            Border bMsHw2 = MinimalRow(out sp2); bMsHw2.Visibility = hasCompxMouse ? Visibility.Visible : Visibility.Collapsed; p.Children.Add(bMsHw2);
            DockPanel dSt = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            CmbMsStage = new ComboBox { Width = 110, ItemsSource = new string[] { "Kademe 1", "Kademe 2", "Kademe 3", "Kademe 4", "Kademe 5" }, SelectedIndex = 0 };
            DockPanel.SetDock(CmbMsStage, Dock.Right);
            dSt.Children.Add(CmbMsStage);
            dSt.Children.Add(new TextBlock { Text = "5 Kademe Özel DPI (50 katları)", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = H("#E6EEFF"), VerticalAlignment = VerticalAlignment.Center });
            sp2.Children.Add(dSt);

            Grid gd = new Grid();
            int[] defDpis = { 800, 1600, 3200, 6400, 10000 };
            for (int i = 0; i < 5; i++)
            {
                gd.ColumnDefinitions.Add(new ColumnDefinition());
                StackPanel ds = new StackPanel { Margin = new Thickness(2, 0, 2, 0) };
                ds.Children.Add(new TextBlock { Text = "DPI " + (i + 1), FontSize = 10, Foreground = H("#8F9DB8"), HorizontalAlignment = HorizontalAlignment.Center });
                TxtDpis[i] = new TextBox { Text = defDpis[i].ToString(), Height = 26, TextAlignment = TextAlignment.Center, Background = H("#101420"), Foreground = MediaBrushes.White, BorderBrush = H("#26304A") };
                ds.Children.Add(TxtDpis[i]);
                Grid.SetColumn(ds, i); gd.Children.Add(ds);
            }
            sp2.Children.Add(gd);

            // Sensor switches + Save
            Border bMsHw3 = MinimalRow(out sp3); bMsHw3.Visibility = hasCompxMouse ? Visibility.Visible : Visibility.Collapsed; p.Children.Add(bMsHw3);
            ChkMsSync = new CheckBox { Content = "Motion Sync (Sensör Senkronizasyonu)", IsChecked = true, Foreground = H("#E6EEFF"), Margin = new Thickness(0, 0, 0, 6) };
            ChkMsAng  = new CheckBox { Content = "Angle Snapping (Düz Çizgi)", IsChecked = false, Foreground = H("#E6EEFF"), Margin = new Thickness(0, 0, 0, 6) };
            ChkMsRip  = new CheckBox { Content = "Ripple Control (Yüksek DPI Filtre)", IsChecked = false, Foreground = H("#E6EEFF"), Margin = new Thickness(0, 0, 0, 10) };
            sp3.Children.Add(ChkMsSync); sp3.Children.Add(ChkMsAng); sp3.Children.Add(ChkMsRip);

            Button btnSaveMs = new Button
            {
                Content = "Mouse Donanım Ayarlarını Kaydet (Kalıcı)", Height = 34, Background = H("#0095CC"), Foreground = MediaBrushes.White,
                BorderThickness = new Thickness(0), FontWeight = FontWeights.Bold, Cursor = Cursors.Hand
            };
            LblMsSaveMsg = new TextBlock { Text = "", FontSize = 11, Foreground = H("#00E68A"), Margin = new Thickness(0, 6, 0, 0) };
            btnSaveMs.Click += (s, e) =>
            {
                int hz = int.Parse(CmbMsHz.SelectedItem.ToString().Split(' ')[0]);
                int lod = CmbMsLod.SelectedIndex == 1 ? 2 : 1;
                int deb = (int)SlMsDeb.Value;
                int st = Math.Max(0, CmbMsStage.SelectedIndex);
                int[] dpis = new int[5];
                for (int i = 0; i < 5; i++) { int v; dpis[i] = int.TryParse(TxtDpis[i].Text, out v) ? v : 1600; }
                bool ok = FlowProWriter.SaveSettings(hz, st, dpis, lod, deb, ChkMsSync.IsChecked == true, ChkMsAng.IsChecked == true, ChkMsRip.IsChecked == true);
                LblMsSaveMsg.Text = ok ? ("Kaydedildi! (" + hz + " Hz • " + deb + " ms • " + lod + " mm)") : "Compx 8K Mouse bağlı değil (üstteki Windows ayarları geçerlidir).";
            };
            sp3.Children.Add(btnSaveMs); sp3.Children.Add(LblMsSaveMsg);

            // Dedicated Mouse-Only RGB Control (Works on Razer, Logitech, SteelSeries, Corsair, HyperX, Glorious, ASUS, ATK, etc.)
            BuildDedicatedRgbCard(p, "Mouse", "🖱 Mouse Özel RGB Efektleri (Tüm Markalar)", "#38BDF8");
        }

        private void BuildAudioAndReactionTab(StackPanel p)
        {
            // 0) Headset Summary & Battery Card (Brand/Model, Battery %, Charging/Runtime ETA)
            StackPanel spHsTop, spAud, spEq;
            p.Children.Add(MinimalRow(out spHsTop));
            DockPanel hsHdr = new DockPanel();
            LblHsBattVal = new TextBlock { Text = "Bağlı", FontSize = 15, FontWeight = FontWeights.Bold, Foreground = H("#00E68A"), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(LblHsBattVal, Dock.Right);
            hsHdr.Children.Add(LblHsBattVal);
            LblHsDeviceHeader = new TextBlock { Text = "🎧 Kulaklık: Algılanıyor...", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#E6EEFF"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0) };
            hsHdr.Children.Add(LblHsDeviceHeader);
            spHsTop.Children.Add(hsHdr);
            LblHsBattMeta = new TextBlock { Text = "Bağlı ses aygıtı taranıyor...", FontSize = 11, Foreground = H("#9AA8C4"), Margin = new Thickness(0, 3, 0, 5) };
            spHsTop.Children.Add(LblHsBattMeta);
            BarHsBatt = new ProgressBar { Height = 5, Maximum = 100, Value = 100, Background = H("#232A3E"), Foreground = H("#00E68A"), BorderThickness = new Thickness(0), Visibility = Visibility.Collapsed };
            spHsTop.Children.Add(BarHsBatt);

            // 0.5) Dedicated Brand Headset Driver & Spatial Audio Hub (HyperX NGENUITY / DTS HPX v2 / SteelSeries / Logitech / Razer / Corsair)
            try
            {
                StackPanel spHsBrand;
                Border hsBrandCard = MinimalRow(out spHsBrand);
                TextBlock lblHsBrandTitle = new TextBlock { Text = "⚡ Marka Kulaklık & Sürücü Kontrol Merkezi (NGENUITY / DTS / Sonar / G HUB)", FontSize = 12.2, FontWeight = FontWeights.Bold, Foreground = H("#FF4D79"), Margin = new Thickness(0, 0, 0, 4) };
                TextBlock lblHsBrandMeta = new TextBlock { Text = "Takılı kulaklık markası ve DTS/Uzamsal Ses sürücüsü taranıyor...", FontSize = 10.6, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
                spHsBrand.Children.Add(lblHsBrandTitle);
                spHsBrand.Children.Add(lblHsBrandMeta);

                WrapPanel hsBrandBtns = new WrapPanel();
                Button bLaunchSuite = new Button { Content = "🚀 Marka Yazılımını Aç / Kur", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#4A1828"), Foreground = H("#FF6B8B"), BorderThickness = new Thickness(0), FontSize = 10.6, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
                Button bSpatial = new Button { Content = "🔊 DTS Headphone:X / 7.1 Uzamsal Ses", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#162A3A"), Foreground = H("#38BDF8"), BorderThickness = new Thickness(0), FontSize = 10.6, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
                Button bSidetone = new Button { Content = "🎙️ Mikrofon İzleme (Sidetone / Özellikler)", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#1E293B"), Foreground = H("#E2E8F0"), BorderThickness = new Thickness(0), FontSize = 10.6, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };

                bSpatial.Click += (s, e) => { try { Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute = true }); } catch { } };
                bSidetone.Click += (s, e) => { try { Process.Start(new ProcessStartInfo("control.exe", "mmsys.cpl,,1") { UseShellExecute = true }); } catch { } };

                string detectedBrandSuite = "HyperX NGENUITY";
                string detectedBrandWinget = "9P1TBXR6QDCX";
                string detectedBrandUrl = "ms-windows-store://pdp/?ProductId=9P1TBXR6QDCX";
                bool isHyperX = false;

                bLaunchSuite.Click += (s, e) =>
                {
                    if (isHyperX)
                    {
                        // Try launching installed HyperX NGENUITY UWP app first; if not installed, open Microsoft Store page
                        try
                        {
                            Process.Start(new ProcessStartInfo("explorer.exe", @"shell:AppsFolder\33C30B79.NGENUITY_9313250670428!App") { UseShellExecute = true });
                            ShowQuickToast("HyperX NGENUITY başlatıldı ✓");
                            return;
                        }
                        catch { }
                    }
                    if (MessageBox.Show(detectedBrandSuite + " resmi kaynağından açılsın / kurulsun mu?", "Kulaklık Sürücü İzni", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    {
                        UniversalEcosystemHub.InstallOrOpenTool(detectedBrandSuite, detectedBrandWinget, detectedBrandUrl);
                        ShowQuickToast(detectedBrandSuite + " açıldı ✓");
                    }
                };

                hsBrandBtns.Children.Add(bLaunchSuite);
                hsBrandBtns.Children.Add(bSpatial);
                hsBrandBtns.Children.Add(bSidetone);
                spHsBrand.Children.Add(hsBrandBtns);
                p.Children.Add(hsBrandCard);

                ThreadPool.QueueUserWorkItem(_ =>
                {
                    List<DetectedBrandDevice> all = UniversalEcosystemHub.ScanAllConnectedBrandDevices();
                    DetectedBrandDevice hs = null;
                    foreach (DetectedBrandDevice d in all)
                    {
                        if (d.Category == "Kulaklık / Ses" || d.Brand.IndexOf("HyperX", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            hs = d;
                            if (d.Brand.IndexOf("HyperX", StringComparison.OrdinalIgnoreCase) >= 0) break;
                        }
                    }
                    bool hasDts = false;
                    try
                    {
                        using (var srch = new System.Management.ManagementObjectSearcher("SELECT Name FROM Win32_PnPEntity WHERE Name LIKE '%DTS%'"))
                        {
                            foreach (var o in srch.Get()) { hasDts = true; break; }
                        }
                    }
                    catch { }

                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (hs != null)
                        {
                            detectedBrandSuite = hs.NativeSuiteName;
                            detectedBrandWinget = hs.WingetId;
                            detectedBrandUrl = hs.OfficialUrl;
                            isHyperX = hs.Brand.IndexOf("HyperX", StringComparison.OrdinalIgnoreCase) >= 0;
                            lblHsBrandTitle.Text = "⚡ " + hs.Brand + " — " + hs.DeviceName + " Kontrol Merkezi";
                            lblHsBrandMeta.Text = hs.VidPid + "  •  Yazılım: " + hs.NativeSuiteName + (hasDts ? "  •  🟢 DTS Headphone:X v2 APO Algılandı" : "") + "  •  Mehnex 10-Bant EQ Aktif";
                            bLaunchSuite.Content = "🚀 " + hs.NativeSuiteName + (hs.IsNativeRunning ? " (Aktif — Aç)" : " Aç / Kur");
                        }
                        else
                        {
                            lblHsBrandMeta.Text = "Standart USB / 3.5mm / Bluetooth kulaklık aktif" + (hasDts ? " • 🟢 DTS APO Algılandı" : "") + " — Aşağıdan 10-Bant canlı EQ ve ses kontrolünü doğrudan kullanabilirsin.";
                        }
                    }));
                });
            }
            catch { }

            // 1) Universal Headset (Aula / HyperX / Bluetooth / USB) Volume + Mic + Equalizer APO
            p.Children.Add(MinimalRow(out spAud));
            DockPanel audHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            Button bRefAud = new Button { Content = "Cihazları Yenile", Padding = new Thickness(8, 3, 8, 3), Background = H("#232B42"), Foreground = H("#00D8FF"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            bRefAud.Click += (s, e) => RefreshAudioEndpoints();
            DockPanel.SetDock(bRefAud, Dock.Right);
            Button biAud = MakeInfoBtn("Kulaklık, Mikrofon & 24+ Oyun EQ", "Takılı tüm USB, 2.4GHz dongle ve Bluetooth kulaklık/mikrofonları algılar; ses seviyesi, susturma ve 10-bant EQ profillerini yönetir.", "Windows Core Audio (IAudioEndpointVolume) üzerinden seçili cihazın sesini değiştirir ve 10-bant EQ değerlerini Equalizer APO'ya canlı yazar.", "EQ'nun kulaklığında anında etki etmesi için bir kez 'APO Cihaz Seç' butonuna basıp kulaklığını işaretlemen yeterlidir.");
            DockPanel.SetDock(biAud, Dock.Right);
            audHdr.Children.Add(biAud);
            audHdr.Children.Add(bRefAud);
            audHdr.Children.Add(new TextBlock { Text = "Bağlı Kulaklık, Mikrofon & Ses Kontrolü", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = H("#00D8FF"), VerticalAlignment = VerticalAlignment.Center });
            spAud.Children.Add(audHdr);

            spAud.Children.Add(new TextBlock { Text = "Kulaklık / Ses Çıkışı (Dongle, USB, Bluetooth):", FontSize = 10.5, Foreground = H("#8F9DB8"), Margin = new Thickness(0, 0, 0, 3) });
            CmbOutDev = new ComboBox { Margin = new Thickness(0, 0, 0, 6), Height = 26 };
            CmbOutDev.SelectionChanged += (s, e) => SyncAudioSlidersFromSelection();
            spAud.Children.Add(CmbOutDev);

            DockPanel dHv = new DockPanel();
            LblHvPct = new TextBlock { Text = "%" + AudioControl.GetVolume(false), Foreground = H("#00E68A"), FontWeight = FontWeights.Bold, FontSize = 11.5 };
            DockPanel.SetDock(LblHvPct, Dock.Right);
            dHv.Children.Add(LblHvPct); dHv.Children.Add(new TextBlock { Text = "Seçili Kulaklık Sesi:", FontSize = 11.5, Foreground = H("#CBD5E1") });
            spAud.Children.Add(dHv);
            SlHeadsetVol = new Slider { Minimum = 0, Maximum = 100, Value = AudioControl.GetVolume(false), Margin = new Thickness(0, 2, 0, 8) };
            SlHeadsetVol.ValueChanged += (s, e) =>
            {
                if (UpdatingAudioUi) return;
                int v = (int)SlHeadsetVol.Value;
                LblHvPct.Text = "%" + v;
                AudioControl.SetVolume(false, v, SelectedOutId());
            };
            spAud.Children.Add(SlHeadsetVol);

            spAud.Children.Add(new TextBlock { Text = "Mikrofon / Ses Girişi:", FontSize = 10.5, Foreground = H("#8F9DB8"), Margin = new Thickness(0, 0, 0, 3) });
            CmbInDev = new ComboBox { Margin = new Thickness(0, 0, 0, 6), Height = 26 };
            CmbInDev.SelectionChanged += (s, e) => SyncAudioSlidersFromSelection();
            spAud.Children.Add(CmbInDev);

            DockPanel dMv = new DockPanel();
            LblMvPct = new TextBlock { Text = "%" + AudioControl.GetVolume(true), Foreground = H("#FFB800"), FontWeight = FontWeights.Bold, FontSize = 11.5 };
            DockPanel.SetDock(LblMvPct, Dock.Right);
            dMv.Children.Add(LblMvPct); dMv.Children.Add(new TextBlock { Text = "Seçili Mikrofon Sesi:", FontSize = 11.5, Foreground = H("#CBD5E1") });
            spAud.Children.Add(dMv);
            SlMicVol = new Slider { Minimum = 0, Maximum = 100, Value = AudioControl.GetVolume(true), Margin = new Thickness(0, 2, 0, 6) };
            SlMicVol.ValueChanged += (s, e) =>
            {
                if (UpdatingAudioUi) return;
                int v = (int)SlMicVol.Value;
                LblMvPct.Text = "%" + v;
                AudioControl.SetVolume(true, v, SelectedInId());
            };
            spAud.Children.Add(SlMicVol);

            ChkMicMute = new CheckBox { Content = "Seçili Mikrofonu Sustur (Mute)", IsChecked = AudioControl.GetMute(true), Foreground = H("#FF335C"), Margin = new Thickness(0, 0, 0, 8) };
            ChkMicMute.Click += (s, e) => AudioControl.SetMute(true, ChkMicMute.IsChecked == true, SelectedInId());
            spAud.Children.Add(ChkMicMute);

            WrapPanel wpApp = new WrapPanel();
            Button bApo = new Button { Content = "APO Cihaz Seç (EQ Aktifleştir)", Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#1A3A3A"), Foreground = H("#00E68A"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            bApo.Click += (s, e) =>
            {
                string cfg = @"C:\Program Files\EqualizerAPO\Configurator.exe";
                if (File.Exists(cfg)) { try { Process.Start(cfg); } catch { } }
                else { LblEqStatus.Text = "Equalizer APO kurulu değil — Sürücü sekmesinden veya Mehnex_FPS_Boost_Center_Setup.exe ile kurabilirsin."; }
            };
            Button bDts = new Button { Content = "DTS Sound Unbound", Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#242D45"), Foreground = H("#00D8FF"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            bDts.Click += (s, e) => { try { Process.Start("explorer.exe", @"shell:AppsFolder\DTSInc.DTSSoundUnbound_t5j2fzbtdg37r!App"); } catch { } };
            Button bSnd = new Button { Content = "Windows Ses / Uzamsal", Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 0, 4), Background = H("#242D45"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            bSnd.Click += (s, e) => { try { Process.Start("ms-settings:sound"); } catch { } };
            wpApp.Children.Add(bApo); wpApp.Children.Add(bDts); wpApp.Children.Add(bSnd);
            spAud.Children.Add(wpApp);
            RefreshAudioEndpoints();

            // 2) Universal 10-Band EQ + Live Equalizer APO Status + 24+ Game-Specific EQ Profiles
            p.Children.Add(MinimalRow(out spEq));
            bool hasApo = Directory.Exists(@"C:\Program Files\EqualizerAPO\config");
            DockPanel eqHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            if (!hasApo)
            {
                Button bInstApo = new Button { Content = "Equalizer APO Kur (İzinle)", Padding = new Thickness(8, 3, 8, 3), Background = H("#3B2B14"), Foreground = H("#FFB800"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
                bInstApo.Click += (s, e) =>
                {
                    if (MessageBox.Show("Canlı 10-bant EQ için resmi Equalizer APO kurulsun mu?", "Kurulum İzni", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                    bInstApo.IsEnabled = false; bInstApo.Content = "Kuruluyor...";
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        string st = DriverScanner.InstallOrUpgradeViaWinget("jthedering.EqualizerAPO", line => Dispatcher.BeginInvoke(new Action(() => LblEqStatus.Text = line)));
                        Dispatcher.BeginInvoke(new Action(() => { bInstApo.Content = st; LblEqStatus.Text = "Equalizer APO: " + st + " (Ardından 'APO Cihaz Seç'ten kulaklığını işaretle)"; }));
                    });
                };
                DockPanel.SetDock(bInstApo, Dock.Right);
                eqHdr.Children.Add(bInstApo);
            }
            else
            {
                TextBlock tbApoOk = new TextBlock { Text = "Equalizer APO ✓", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = H("#00E68A"), VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(tbApoOk, Dock.Right);
                eqHdr.Children.Add(tbApoOk);
            }
            eqHdr.Children.Add(new TextBlock { Text = "Oyunlara Özel 10-Bant Evrensel Ses EQ Profilleri", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = H("#E6EEFF"), VerticalAlignment = VerticalAlignment.Center });
            spEq.Children.Add(eqHdr);

            var eqPresets = AudioControl.GetGameEqPresets();
            CmbGameEq = new ComboBox { Height = 26, Margin = new Thickness(0, 0, 0, 6) };
            foreach (var kv in eqPresets) CmbGameEq.Items.Add(kv.Key);
            CmbGameEq.SelectedIndex = 0;
            CmbGameEq.SelectionChanged += (s, e) =>
            {
                string key = CmbGameEq.SelectedItem as string;
                if (string.IsNullOrEmpty(key)) return;
                ApplyNamedEqPreset(key);
            };
            spEq.Children.Add(CmbGameEq);

            WrapPanel wpEq = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            Action<string, string> addQuickEq = (lbl, presetKey) =>
            {
                Button b = new Button { Content = lbl, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 5, 4), Background = H("#1F263B"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 10.5, Cursor = Cursors.Hand };
                b.Click += (s, e) => { CmbGameEq.SelectedItem = presetKey; ApplyNamedEqPreset(presetKey); };
                wpEq.Children.Add(b);
            };
            addQuickEq("VALORANT",   "VALORANT (Ayak Sesi & Netlik)");
            addQuickEq("CS2",        "CS2 (Step & Flash Netliği)");
            addQuickEq("PUBG",       "PUBG / Battle Royale (Uzak Step)");
            addQuickEq("Bass Boost", "Müzik — Bass Boost");
            addQuickEq("Düz (0 dB)", "Düz (0 dB — Referans)");
            spEq.Children.Add(wpEq);

            Grid geq = new Grid { Height = 108 };
            string[] bands = { "31", "62", "125", "250", "500", "1k", "2k", "4k", "8k", "16k" };
            for (int i = 0; i < 10; i++)
            {
                geq.ColumnDefinitions.Add(new ColumnDefinition());
                DockPanel col = new DockPanel();
                TextBlock fl = new TextBlock { Text = bands[i], FontSize = 9, Foreground = H("#8F9DB8"), HorizontalAlignment = HorizontalAlignment.Center };
                DockPanel.SetDock(fl, Dock.Bottom);
                col.Children.Add(fl);
                EqSliders[i] = new Slider { Orientation = Orientation.Vertical, Minimum = -12, Maximum = 12, Value = 0, HorizontalAlignment = HorizontalAlignment.Center };
                EqSliders[i].PreviewMouseLeftButtonUp += (s, e) =>
                {
                    double[] g = new double[10]; for (int k = 0; k < 10; k++) g[k] = EqSliders[k].Value;
                    LblEqStatus.Text = AudioControl.SaveEq10Band(g);
                };
                col.Children.Add(EqSliders[i]);
                Grid.SetColumn(col, i); geq.Children.Add(col);
            }
            spEq.Children.Add(geq);

            // Custom User EQ Profile Save / Delete Bar
            DockPanel custEqRow = new DockPanel { Margin = new Thickness(0, 8, 0, 4) };
            Button bDelEq = new Button { Content = "Sil", Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(5, 0, 0, 0), Background = H("#4A1826"), Foreground = H("#FF7A93"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            Button bSaveEq = new Button { Content = "Profili Kaydet", Padding = new Thickness(9, 3, 9, 3), Margin = new Thickness(6, 0, 0, 0), Background = H("#0095CC"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            TextBox txtCustomEq = new TextBox { Height = 24, Padding = new Thickness(6, 2, 6, 2), Background = H("#101420"), Foreground = MediaBrushes.White, BorderBrush = H("#26304A"), CaretBrush = MediaBrushes.White, Text = "Benim Özel EQ" };
            bSaveEq.Click += (s, e) =>
            {
                string nm = txtCustomEq.Text.Trim();
                if (string.IsNullOrEmpty(nm)) { LblEqStatus.Text = "Önce bir profil adı yaz!"; return; }
                double[] g = new double[10]; for (int k = 0; k < 10; k++) g[k] = EqSliders[k].Value;
                AudioControl.SaveCustomEqProfile(nm, g);
                string savedKey = "★ " + nm.Replace("=", "-").Replace("★", "").Trim();
                CmbGameEq.Items.Clear();
                foreach (var kv in AudioControl.GetGameEqPresets()) CmbGameEq.Items.Add(kv.Key);
                CmbGameEq.SelectedItem = savedKey;
                LblEqStatus.Text = savedKey + " kaydedildi ✓ → " + AudioControl.SaveEq10Band(g);
            };
            bDelEq.Click += (s, e) =>
            {
                string sel = CmbGameEq.SelectedItem as string;
                if (string.IsNullOrEmpty(sel) || !sel.StartsWith("★")) { LblEqStatus.Text = "Sadece kendi kaydettiğin (★) profilleri silebilirsin."; return; }
                if (AudioControl.DeleteCustomEqProfile(sel))
                {
                    CmbGameEq.Items.Clear();
                    foreach (var kv in AudioControl.GetGameEqPresets()) CmbGameEq.Items.Add(kv.Key);
                    CmbGameEq.SelectedIndex = 0;
                    LblEqStatus.Text = sel + " silindi ✓";
                }
            };
            DockPanel.SetDock(bDelEq, Dock.Right);
            DockPanel.SetDock(bSaveEq, Dock.Right);
            custEqRow.Children.Add(bDelEq);
            custEqRow.Children.Add(bSaveEq);
            custEqRow.Children.Add(txtCustomEq);
            spEq.Children.Add(custEqRow);

            LblEqStatus = new TextBlock { Text = "", FontSize = 10.5, Foreground = H("#00E68A"), Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
            spEq.Children.Add(LblEqStatus);

            // Dedicated 10-Band Microphone EQ Studio (Yayıncı, CS2/Valorant Net İletişim, Gürültü Filtresi, Radyo)
            StackPanel spMicEq;
            p.Children.Add(MinimalRow(out spMicEq));
            spMicEq.Children.Add(new TextBlock { Text = "🎙️ 10-Bant Mikrofon EQ & Stüdyo Ses İşleme", FontSize = 12.6, FontWeight = FontWeights.Bold, Foreground = H("#38BDF8"), Margin = new Thickness(0, 0, 0, 4) });
            spMicEq.Children.Add(new TextBlock { Text = "Mikrofonunun dip sesini/fan uğultusunu kes, sesini yayıncı kalitesinde net ve tok hale getir (Equalizer APO Stage: capture ile canlı çalışır).", FontSize = 10.5, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });

            var micPresets = AudioControl.GetMicEqPresets();
            ComboBox cmbMicPreset = new ComboBox { Height = 26, FontSize = 11.2, Margin = new Thickness(0, 0, 0, 8) };
            foreach (var kv in micPresets) cmbMicPreset.Items.Add(kv.Key);
            cmbMicPreset.SelectedIndex = 0;
            spMicEq.Children.Add(cmbMicPreset);

            Slider[] micSliders = new Slider[10];
            string[] micBandLbls = { "31", "62", "125", "250", "500", "1K", "2K", "4K", "8K", "16K" };
            Grid micGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            for (int i = 0; i < 10; i++)
            {
                micGrid.ColumnDefinitions.Add(new ColumnDefinition());
                StackPanel col = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                TextBlock vLbl = new TextBlock { Text = "0", FontSize = 9.5, Foreground = H("#38BDF8"), HorizontalAlignment = HorizontalAlignment.Center };
                Slider sl = new Slider
                {
                    Orientation = Orientation.Vertical, Height = 85, Minimum = -12, Maximum = 12, Value = 0,
                    TickFrequency = 1, IsSnapToTickEnabled = true, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 3)
                };
                sl.ValueChanged += (snd, ev) => { vLbl.Text = (sl.Value > 0 ? "+" : "") + Math.Round(sl.Value).ToString(); };
                micSliders[i] = sl;
                col.Children.Add(vLbl);
                col.Children.Add(sl);
                col.Children.Add(new TextBlock { Text = micBandLbls[i], FontSize = 9.2, Foreground = H("#8F9DB8"), HorizontalAlignment = HorizontalAlignment.Center });
                Grid.SetColumn(col, i);
                micGrid.Children.Add(col);
            }
            spMicEq.Children.Add(micGrid);

            DockPanel micPreRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            TextBlock lblMicPreVal = new TextBlock { Text = "0 dB", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = H("#10E88A"), Width = 44, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Slider slMicPre = new Slider { Minimum = -6, Maximum = 12, Value = 0, TickFrequency = 1, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
            slMicPre.ValueChanged += (snd, ev) => { lblMicPreVal.Text = (slMicPre.Value > 0 ? "+" : "") + Math.Round(slMicPre.Value) + " dB"; };
            DockPanel.SetDock(lblMicPreVal, Dock.Right);
            micPreRow.Children.Add(lblMicPreVal);
            micPreRow.Children.Add(new TextBlock { Text = "Mikrofon Kazanç (Preamp):", FontSize = 10.8, Foreground = H("#CBD5E1"), VerticalAlignment = VerticalAlignment.Center });
            micPreRow.Children.Add(slMicPre);
            spMicEq.Children.Add(micPreRow);

            TextBlock lblMicEqStat = new TextBlock { Text = "", FontSize = 10.5, Foreground = H("#10E88A"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
            Action applyMicEqNow = () =>
            {
                double[] g = new double[10];
                for (int i = 0; i < 10; i++) g[i] = micSliders[i].Value;
                lblMicEqStat.Text = AudioControl.SaveMicEq10Band(g, slMicPre.Value);
            };
            cmbMicPreset.SelectionChanged += (snd, ev) =>
            {
                string key = cmbMicPreset.SelectedItem as string;
                double[] vals;
                if (!string.IsNullOrEmpty(key) && micPresets.TryGetValue(key, out vals))
                {
                    for (int i = 0; i < 10; i++) micSliders[i].Value = vals[i];
                    applyMicEqNow();
                }
            };
            WrapPanel micEqBtns = new WrapPanel();
            Button bApplyMicEq = new Button { Content = "🎙️ Mikrofon EQ Uygula", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#0284C7"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bApplyMicEq.Click += (snd, ev) => { applyMicEqNow(); ShowQuickToast("Mikrofon EQ Uygulandı ✓"); };
            Button bResetMicEq = new Button { Content = "Sıfırla (0 dB)", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#1E293B"), Foreground = H("#E2E8F0"), BorderThickness = new Thickness(0), FontSize = 10.5, Cursor = Cursors.Hand };
            bResetMicEq.Click += (snd, ev) => { for (int i = 0; i < 10; i++) micSliders[i].Value = 0; slMicPre.Value = 0; applyMicEqNow(); };
            micEqBtns.Children.Add(bApplyMicEq);
            micEqBtns.Children.Add(bResetMicEq);
            spMicEq.Children.Add(micEqBtns);
            spMicEq.Children.Add(lblMicEqStat);

            // Dedicated Headset-Only RGB Control (Works on HyperX, Razer, Corsair, SteelSeries, Logitech, ASUS ROG, etc.)
            BuildDedicatedRgbCard(p, "Kulaklık", "🎧 Kulaklık Özel RGB Efektleri (Tüm Markalar)", "#A855F7");
        }

        private void ApplyNamedEqPreset(string presetKey)
        {
            var presets = AudioControl.GetGameEqPresets();
            double[] vals;
            if (!presets.TryGetValue(presetKey, out vals) || EqSliders[0] == null) return;
            for (int i = 0; i < 10; i++) EqSliders[i].Value = vals[i];
            if (LblEqStatus != null) LblEqStatus.Text = presetKey + " → " + AudioControl.SaveEq10Band(vals);
        }

        private string SelectedOutId()
        {
            if (CmbOutDev == null || CmbOutDev.SelectedIndex < 0 || CmbOutDev.SelectedIndex >= OutEndpoints.Count) return null;
            return OutEndpoints[CmbOutDev.SelectedIndex].Id;
        }

        private string SelectedInId()
        {
            if (CmbInDev == null || CmbInDev.SelectedIndex < 0 || CmbInDev.SelectedIndex >= InEndpoints.Count) return null;
            return InEndpoints[CmbInDev.SelectedIndex].Id;
        }

        private void RefreshAudioEndpoints()
        {
            if (CmbOutDev == null || CmbInDev == null) return;
            UpdatingAudioUi = true;
            try
            {
                OutEndpoints = AudioControl.GetEndpoints(false);
                InEndpoints = AudioControl.GetEndpoints(true);
                CmbOutDev.Items.Clear();
                int defOut = 0;
                for (int i = 0; i < OutEndpoints.Count; i++) { CmbOutDev.Items.Add(OutEndpoints[i].ToString()); if (OutEndpoints[i].IsDefault) defOut = i; }
                if (OutEndpoints.Count > 0) CmbOutDev.SelectedIndex = defOut;

                CmbInDev.Items.Clear();
                int defIn = 0;
                for (int i = 0; i < InEndpoints.Count; i++) { CmbInDev.Items.Add(InEndpoints[i].ToString()); if (InEndpoints[i].IsDefault) defIn = i; }
                if (InEndpoints.Count > 0) CmbInDev.SelectedIndex = defIn;
            }
            catch { }
            finally { UpdatingAudioUi = false; }
            SyncAudioSlidersFromSelection();
        }

        private void SyncAudioSlidersFromSelection()
        {
            if (SlHeadsetVol == null || SlMicVol == null) return;
            UpdatingAudioUi = true;
            try
            {
                int hv = AudioControl.GetVolume(false, SelectedOutId());
                int mv = AudioControl.GetVolume(true, SelectedInId());
                SlHeadsetVol.Value = hv; LblHvPct.Text = "%" + hv;
                SlMicVol.Value = mv; LblMvPct.Text = "%" + mv;
                ChkMicMute.IsChecked = AudioControl.GetMute(true, SelectedInId());
            }
            catch { }
            finally { UpdatingAudioUi = false; }
        }

        private void BuildDriverTab(StackPanel p)
        {
            StackPanel spTop, spProb, spUpd, spDev;
            p.Children.Add(MinimalRow(out spTop));
            DockPanel drvHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            Button biDrv = MakeInfoBtn("Evrensel Donanım & Sürücü Tarayıcı", "Bilgisayardaki tüm PCI, USB, ses, ağ, Bluetooth ve takılı aygıtları tarar; eksik/hatalı (Kod 28 vb.) ve eski sürücüleri tespit eder.", "Windows Update resmi imzalı sürücü kataloğu (Microsoft.Update.Session) ve pnputil üzerinden güvenli sürücü güncellemesi yapar; sadece gerçekten takılı markaların yazılımlarını önerir.", "Hiçbir üçüncü parti bilinmeyen kaynaktan sürücü indirmez — yalnızca resmi Microsoft ve marka kaynaklarını kullanır.");
            DockPanel.SetDock(biDrv, Dock.Right);
            drvHdr.Children.Add(biDrv);
            drvHdr.Children.Add(new TextBlock { Text = "Evrensel Donanım & Sürücü Tarayıcı", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#00D8FF"), VerticalAlignment = VerticalAlignment.Center });
            spTop.Children.Add(drvHdr);
            LblDrvSummary = new TextBlock { Text = "Bilgisayardaki tüm donanımları, takılı kulaklık/mouse/klavye aygıtlarını ve eksik sürücüleri taramak için butona bas.", FontSize = 11, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            spTop.Children.Add(LblDrvSummary);

            WrapPanel btns = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            BtnScanDrv = new Button { Content = "1. Tüm Aygıtları Tara", Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 6, 4), Background = H("#0095CC"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            BtnScanDrv.Click += (s, e) => RunHardwareDriverScan();

            BtnWinUpdDrv = new Button { Content = "2. Eksik Sürücü Ara (Win Update)", Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 6, 4), Background = H("#242D45"), Foreground = H("#00E68A"), BorderThickness = new Thickness(0), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            BtnWinUpdDrv.Click += (s, e) => RunWindowsUpdateDriverSearch();

            BtnInstallWinDrv = new Button { Content = "Bulunanları Kur", Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 4), Background = H("#FF2A6D"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand, Visibility = Visibility.Collapsed };
            BtnInstallWinDrv.Click += (s, e) => RunInstallPendingWinDrivers();

            Button bOptUpd = new Button { Content = "İsteğe Bağlı Sürücüler (Win)", Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(0, 0, 6, 4), Background = H("#1F2A44"), Foreground = H("#CBD5E1"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            bOptUpd.Click += (s, e) => { try { Process.Start("ms-settings:windowsupdate-optionalupdates"); } catch { try { Process.Start("ms-settings:windowsupdate"); } catch { } } };

            Button bBackupDrv = new Button { Content = "💾 Sürücü Yedeği Al", Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(0, 0, 0, 4), Background = H("#1A3A3A"), Foreground = H("#00E68A"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            bBackupDrv.Click += (s, e) =>
            {
                bBackupDrv.IsEnabled = false;
                LblDrvLog.Text = "Tüm kurulu sürücüler C:\\KontrolPanel_DriverBackup klasörüne yedekleniyor (15-30 sn)...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = SystemOptimizer.BackupAllDrivers();
                    Dispatcher.BeginInvoke(new Action(() => { LblDrvLog.Text = res; bBackupDrv.IsEnabled = true; }));
                });
            };

            btns.Children.Add(BtnScanDrv); btns.Children.Add(BtnWinUpdDrv); btns.Children.Add(BtnInstallWinDrv); btns.Children.Add(bOptUpd); btns.Children.Add(bBackupDrv);
            spTop.Children.Add(btns);

            LblDrvLog = new TextBlock { Text = "", FontFamily = new System.Windows.Media.FontFamily("Consolas"), FontSize = 10.5, Foreground = H("#00E68A"), TextWrapping = TextWrapping.Wrap };
            spTop.Children.Add(LblDrvLog);

            p.Children.Add(MinimalRow(out spProb));
            spProb.Children.Add(new TextBlock { Text = "Eksik / Hatalı Sürücüler & Güncellemeler", FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = H("#FF5E7E"), Margin = new Thickness(0, 0, 0, 6) });
            PanelDrvProblems = new StackPanel();
            PanelDrvProblems.Children.Add(new TextBlock { Text = "Henüz tarama yapılmadı.", FontSize = 11, Foreground = H("#6B7794") });
            spProb.Children.Add(PanelDrvProblems);

            p.Children.Add(MinimalRow(out spUpd));
            spUpd.Children.Add(new TextBlock { Text = "Algılanan Marka Sürücü & Yardımcı Yazılımları", FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = H("#00E68A"), Margin = new Thickness(0, 0, 0, 6) });
            PanelDrvUpdates = new StackPanel();
            PanelDrvUpdates.Children.Add(new TextBlock { Text = "Tarama sonrası donanımına uygun yazılımlar burada listelenir.", FontSize = 11, Foreground = H("#6B7794") });
            spUpd.Children.Add(PanelDrvUpdates);

            p.Children.Add(MinimalRow(out spDev));
            spDev.Children.Add(new TextBlock { Text = "Algılanan Donanımlar & Takılı Aygıtlar", FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = H("#CBD5E1"), Margin = new Thickness(0, 0, 0, 6) });
            PanelDrvConnected = new StackPanel();
            spDev.Children.Add(PanelDrvConnected);
        }

        private void RunHardwareDriverScan()
        {
            BtnScanDrv.IsEnabled = false;
            LblDrvLog.Text = "Tüm PCI, USB, Ses, Ağ, Bluetooth ve HID aygıtları taranıyor...";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                FullDriverReport rep = DriverScanner.ScanHardwareAndDrivers();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    BtnScanDrv.IsEnabled = true;
                    LblDrvSummary.Text = string.Format("Toplam {0} aygıt tarandı  •  {1} eksik/hatalı  •  {2} eski sürücü (3+ yıl)  •  {3} ana aygıt algılandı.",
                        rep.TotalScanned, rep.ProblemDevices.Count, rep.OutdatedCount, rep.ConnectedDevices.Count);
                    LblDrvLog.Text = "Tarama tamamlandı ✓";

                    PanelDrvProblems.Children.Clear();
                    if (rep.ProblemDevices.Count == 0)
                        PanelDrvProblems.Children.Add(new TextBlock { Text = "✓ Eksik veya hatalı (sarı ünlemli) sürücü yok!", FontSize = 11.5, Foreground = H("#00E68A") });
                    else
                    {
                        foreach (var pd in rep.ProblemDevices)
                            AddKeyVal(PanelDrvProblems, pd.Name, pd.StatusText, H("#FF335C"));
                    }

                    PanelDrvUpdates.Children.Clear();
                    foreach (var app in rep.RecommendedApps)
                    {
                        var item = app;
                        DockPanel row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
                        Button bInst = new Button { Content = "Kur / Güncelle", Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(8, 0, 0, 0), Background = H("#1F2A44"), Foreground = H("#00D8FF"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
                        bInst.Click += (snd, ev) =>
                        {
                            if (MessageBox.Show(item.Title + " resmi kaynağından indirilip kurulsun mu?", "Kurulum İzni — Mehnex FPS Boost Center", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                            bInst.IsEnabled = false; bInst.Content = "Kuruluyor...";
                            LblDrvLog.Text = item.Title + " indiriliyor ve kuruluyor...";
                            ThreadPool.QueueUserWorkItem(__ =>
                            {
                                string status = DriverScanner.InstallOrUpgradeViaWinget(item.WingetId, line => Dispatcher.BeginInvoke(new Action(() => LblDrvLog.Text = line)));
                                Dispatcher.BeginInvoke(new Action(() =>
                                {
                                    bInst.Content = status;
                                    bInst.IsEnabled = !status.Contains("✓");
                                    LblDrvLog.Text = item.Title + " → " + status;
                                }));
                            });
                        };
                        DockPanel.SetDock(bInst, Dock.Right);
                        row.Children.Add(bInst);
                        StackPanel info = new StackPanel();
                        info.Children.Add(new TextBlock { Text = item.Title, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = H("#E6EEFF"), TextTrimming = TextTrimming.CharacterEllipsis });
                        info.Children.Add(new TextBlock { Text = item.Description, FontSize = 10, Foreground = H("#8F9DB8"), TextTrimming = TextTrimming.CharacterEllipsis });
                        row.Children.Add(info);
                        PanelDrvUpdates.Children.Add(row);
                    }

                    PanelDrvConnected.Children.Clear();
                    foreach (var cd in rep.ConnectedDevices)
                    {
                        if (cd.IsOld)
                        {
                            var oldDev = cd;
                            DockPanel row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
                            Button bUpd = new Button { Content = "Güncelle", Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(8, 0, 0, 0), Background = H("#3B2B14"), Foreground = H("#FFB800"), BorderThickness = new Thickness(0), FontSize = 10, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
                            bUpd.Click += (snd, ev) => { LblDrvLog.Text = oldDev.Name + " için Windows Update sürücü araması başlatılıyor..."; RunWindowsUpdateDriverSearch(); };
                            DockPanel.SetDock(bUpd, Dock.Right);
                            row.Children.Add(bUpd);
                            TextBlock tv = new TextBlock { Text = "Eski (" + cd.DriverDate + ")", FontSize = 10.5, Foreground = H("#FFB800"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
                            DockPanel.SetDock(tv, Dock.Right);
                            row.Children.Add(tv);
                            row.Children.Add(new TextBlock { Text = cd.Name, FontSize = 11, Foreground = H("#CBD5E1"), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
                            PanelDrvConnected.Children.Add(row);
                        }
                        else
                        {
                            string right = (cd.DriverVersion != "-" ? ("v" + cd.DriverVersion + " • ") : "") + cd.StatusText;
                            AddKeyVal(PanelDrvConnected, cd.Name, right, H("#00E68A"));
                        }
                    }
                }));
            });
        }

        private void RunWindowsUpdateDriverSearch()
        {
            BtnWinUpdDrv.IsEnabled = false;
            BtnInstallWinDrv.Visibility = Visibility.Collapsed;
            LblDrvLog.Text = "Microsoft Windows Update üzerinden eksik/güncel sürücüler aranıyor (15-30 sn sürebilir)...";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var found = DriverScanner.SearchWindowsDriverUpdates(msg => Dispatcher.BeginInvoke(new Action(() => LblDrvLog.Text = msg)));
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    BtnWinUpdDrv.IsEnabled = true;
                    PendingWinDrivers = found;
                    if (found.Count == 0)
                    {
                        LblDrvLog.Text = "✓ Microsoft Windows Update'te bekleyen eksik/güncel sürücü yok — sistemin güncel!";
                    }
                    else
                    {
                        LblDrvLog.Text = found.Count + " adet resmi imzalı sürücü güncellemesi bulundu! Tek tek veya toplu kurabilirsin.";
                        BtnInstallWinDrv.Content = "Tümünü Kur (" + found.Count + ")";
                        BtnInstallWinDrv.Visibility = Visibility.Visible;
                        PanelDrvProblems.Children.Clear();
                        foreach (var u in found)
                        {
                            var singleItem = u;
                            DockPanel row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
                            Button bOne = new Button { Content = "Tekil Kur", Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(8, 0, 0, 0), Background = H("#1F2A44"), Foreground = H("#00E68A"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
                            bOne.Click += (snd, ev) =>
                            {
                                bOne.IsEnabled = false; bOne.Content = "Kuruluyor...";
                                ThreadPool.QueueUserWorkItem(__ =>
                                {
                                    string msg = DriverScanner.InstallWindowsDriverUpdates(new List<DriverUpdateItem> { singleItem }, line => Dispatcher.BeginInvoke(new Action(() => LblDrvLog.Text = line)));
                                    Dispatcher.BeginInvoke(new Action(() => { bOne.Content = "Kuruldu ✓"; LblDrvLog.Text = msg; }));
                                });
                            };
                            DockPanel.SetDock(bOne, Dock.Right);
                            row.Children.Add(bOne);
                            row.Children.Add(new TextBlock { Text = u.Title, FontSize = 11.5, Foreground = H("#E6EEFF"), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
                            PanelDrvProblems.Children.Add(row);
                        }
                    }
                }));
            });
        }

        private void RunInstallPendingWinDrivers()
        {
            BtnInstallWinDrv.IsEnabled = false;
            var list = new List<DriverUpdateItem>(PendingWinDrivers);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string msg = DriverScanner.InstallWindowsDriverUpdates(list, line => Dispatcher.BeginInvoke(new Action(() => LblDrvLog.Text = line)));
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    LblDrvLog.Text = msg;
                    BtnInstallWinDrv.IsEnabled = true;
                    BtnInstallWinDrv.Visibility = Visibility.Collapsed;
                }));
            });
        }

        private void BuildFpsBoostTab(StackPanel p)
        {
            StackPanel spPing, spCtrl, spGames;

            // 1) Detailed Ping & Low-Latency Network Suite (with individual checkboxes + ? detail buttons!)
            p.Children.Add(MinimalRow(out spPing));
            DockPanel pingHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button biPingAll = MakeInfoBtn("Detaylı Ping & Gecikme Menüsü", "Oyun içi ping dalgalanmasını (jitter), paket bekletmesini ve ani lag spike'larını azaltmak için Windows ağ yığınını optimize eder.", "Seçili seçeneklere göre Nagle algoritması, TCP RSS/ECN, Multimedia Ağ Kısıtlaması ve DNS önbelleğini ayarlar. Tüm değişiklikler 'Ağı Sıfırla' ile tek tıkla geri alınır.", "Her ayarın yanındaki '?' butonuna basarak tam olarak neyi değiştirdiğini görebilirsin.");
            DockPanel.SetDock(biPingAll, Dock.Right);
            pingHdr.Children.Add(biPingAll);
            pingHdr.Children.Add(new TextBlock { Text = "Detaylı Ping & Düşük Gecikme Optimizasyonu", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#00D8FF"), VerticalAlignment = VerticalAlignment.Center });
            spPing.Children.Add(pingHdr);

            CheckBox chkPNagle = new CheckBox { Content = "Nagle Algoritmasını Kapat (TcpAckFrequency=1, TCPNoDelay=1)", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 11 };
            CheckBox chkPThrot = new CheckBox { Content = "Windows Ağ Kısıtlamasını Kaldır (NetworkThrottling & SystemResp=0)", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 11 };
            CheckBox chkPTcp   = new CheckBox { Content = "TCP RSS (Çok Çekirdekli Ağ) AÇ + ECN & Timestamps KAPAT", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 11 };
            CheckBox chkPHeur  = new CheckBox { Content = "TCP Heuristics KAPAT + Auto-Tuning Oyun Modu", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 11 };
            CheckBox chkPNic   = new CheckBox { Content = "Ağ Adaptörü Güç Tasarrufunu Kapat (Paket Kaybı / Lag Spike Önler)", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 11 };
            CheckBox chkPNicHw = new CheckBox { Content = "NIC Donanım Gecikmesini Kapat (InterruptModeration=0, EEE=0, LSO=0)", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 11 };
            CheckBox chkPQos   = new CheckBox { Content = "Oyun QoS Önceliği (DSCP 46 — Modemde En Yüksek Oyun Önceliği)", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 11 };
            CheckBox chkPMtu   = new CheckBox { Content = "Optimal MTU Bul & Uygula (Paket Parçalanmasını 0'a İndir)", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 11 };
            CheckBox chkPBw    = new CheckBox { Content = "Arka Plan Update / P2P Bant Genişliğini Kes (DoSvc / BITS)", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 11 };
            CheckBox chkPDns   = new CheckBox { Content = "DNS Önbelleğini Temizle (ipconfig /flushdns)", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 11 };

            spPing.Children.Add(MakeCheckWithInfo(chkPNagle, "Nagle Algoritmasını Kapat", "Windows normalde küçük oyun paketlerini biriktirip toplu gönderir; bu da 15–40 ms ekstra gecikme yaratır. Nagle kapatıldığında her paket anında gönderilir.", "Aktif Ethernet/Wi-Fi adaptörünün kayıt defterine TcpAckFrequency=1 ve TCPNoDelay=1 yazar.", "Online FPS (Valorant, CS2, PUBG, LoL) oyunlarında tepki süresini doğrudan iyileştirir. 'Ağı Sıfırla' ile geri alınır."));
            spPing.Children.Add(MakeCheckWithInfo(chkPThrot, "Windows Ağ Kısıtlamasını Kaldır", "Windows arka planda ses/medya çalarken (Discord, Spotify vb.) ağ paketlerini saniyede 10 paketle sınırlar.", "Multimedia\\SystemProfile altında NetworkThrottlingIndex=0xFFFFFFFF ve SystemResponsiveness=0 olarak ayarlar.", "Discord veya müzik açıkken oyun oynayanlar için ping dalgalanmasını (jitter) belirgin şekilde düşürür."));
            spPing.Children.Add(MakeCheckWithInfo(chkPTcp, "TCP RSS AÇ + ECN & Timestamps KAPAT", "Ağ trafiğini tek işlemci çekirdeği yerine tüm çekirdeklere dağıtır (RSS) ve bazı modem/router'larda takılma yapan ECN/Timestamp başlıklarını kapatır.", "netsh int tcp set global rss=enabled, ecncapability=disabled, timestamps=disabled komutlarını uygular.", "Yüksek hızlı internet ve çok çekirdekli işlemcilerde paket işleme gecikmesini azaltır."));
            spPing.Children.Add(MakeCheckWithInfo(chkPHeur, "TCP Heuristics KAPAT + Auto-Tuning", "Windows'un TCP pencere boyutunu kafasına göre kısıtlamasını (heuristics) kapatır ve kararlı oyun moduna alır.", "netsh int tcp set heuristics disabled ve autotuninglevel=normal komutlarını uygular.", "Özellikle yoğun akşam saatlerinde ping dalgalanmasını stabilize eder."));
            spPing.Children.Add(MakeCheckWithInfo(chkPNic, "Ağ Adaptörü Güç Tasarrufunu Kapat", "Wi-Fi ve Ethernet kartının enerji tasarrufu için uyku moduna geçip anlık paket kaybı (packet loss) ve 150ms ping fırlaması yapmasını engeller.", "Windows Güç Planında Kablosuz/Ağ Adaptörü Güç Tasarrufunu Maksimum Performans (0) yapar.", "Özellikle dizüstü bilgisayarlarda ve Wi-Fi kullananlarda ani ping sıçramalarını bitirir."));
            spPing.Children.Add(MakeCheckWithInfo(chkPNicHw, "NIC Donanım Gecikmesini Kapat (Interrupt Moderation / EEE / LSO)", "Ethernet/Wi-Fi çipinin gelen paketleri biriktirmesini (Interrupt Moderation), uyku moduna girmesini (EEE) ve büyük paket birleştirmesini (LSO) doğrudan sürücü seviyesinde kapatır.", "Fiziksel ağ kartının Registry sınıfında *InterruptModeration=0, *EEE=0, *FlowControl=0, *LsoV2IPv4/6=0 ayarlar.", "Gerçek donanım seviyesinde en etkili ping ve jitter düşürücüdür. 'Ağı Sıfırla' ile geri alınır."));
            spPing.Children.Add(MakeCheckWithInfo(chkPQos, "Oyun QoS Önceliği (DSCP 46 — Expedited Forwarding)", "Valorant, CS2, LoL, PUBG, Fortnite, GTA V, Apex, Warzone ve Zula paketlerini DSCP 46 (en yüksek gerçek zamanlı öncelik) ile etiketler.", "Windows QoS Policy (HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\QoS) altına 11 oyun için DSCP=46 kuralı ekler.", "Evde başka biri video izlerken veya indirme yaparken oyun paketlerinin modemde öne geçmesini sağlar."));
            spPing.Children.Add(MakeCheckWithInfo(chkPMtu, "Optimal MTU Bul & Uygula", "İnternet hattının (Türk Telekom PPPoE 1492, Fiber 1500 vb.) paketleri bölmeden geçirdiği en yüksek MTU boyutunu canlı testle bulup uygular.", "DontFragment ICMP testi ile ideal MTU'yu hesaplar ve netsh ipv4 subinterface mtu olarak kaydeder.", "Paket parçalanması (fragmentation) kaynaklı gizli lag ve hit-reg sorunlarını önler."));
            spPing.Children.Add(MakeCheckWithInfo(chkPBw, "Arka Plan Update / P2P Bant Genişliğini Kes", "Oyun sırasında Windows Update'in gizlice dosya indirmesini veya başka bilgisayarlara güncelleme yüklemesini (Delivery Optimization) durdurur.", "DoSvc, BITS ve wuauserv servislerini geçici olarak durdurur.", "Oyun ortasında aniden 200-500 ms'ye fırlayan ping patlamalarını önler. 'Normal Moda Dön' ile geri açılır."));
            spPing.Children.Add(MakeCheckWithInfo(chkPDns, "DNS Önbelleğini Temizle", "Eski veya yavaş kalmış sunucu yönlendirmelerini temizleyerek oyun sunucularına en güncel rotadan bağlanmanı sağlar.", "ipconfig /flushdns çalıştırır — sisteme hiçbir kalıcı değişiklik yapmaz.", "DNS değiştirdikten hemen sonra çalıştırılması önerilir."));

            TextBlock lblPingBox = new TextBlock { Text = "Ping/Jitter ölçmek, hız testi yapmak veya seçili ping ayarlarını uygulamak için butonları kullan.", FontFamily = new System.Windows.Media.FontFamily("Consolas"), FontSize = 10.5, Foreground = H("#00E68A"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };

            WrapPanel wpPing = new WrapPanel { Margin = new Thickness(0, 4, 0, 6) };
            Button bOptPing = new Button { Content = "⚡ Seçili Ping Ayarlarını Uygula", Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 6, 4), Background = H("#0095CC"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bOptPing.Click += (s, e) =>
            {
                var po = new PingOptions { DisableNagle = chkPNagle.IsChecked == true, RemoveNetThrottling = chkPThrot.IsChecked == true, TcpRssAndNoEcn = chkPTcp.IsChecked == true, TcpHeuristics = chkPHeur.IsChecked == true, DisableNicPowerSave = chkPNic.IsChecked == true, NicHardwareLowLatency = chkPNicHw.IsChecked == true, GameQosDscp46 = chkPQos.IsChecked == true, OptimizeMtu = chkPMtu.IsChecked == true, StopUpdateBandwidth = chkPBw.IsChecked == true, FlushDns = chkPDns.IsChecked == true };
                bOptPing.IsEnabled = false; lblPingBox.Text = "Seçili ping optimizasyonları uygulanıyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string r = FpsBooster.OptimizePingNow(po);
                    string m = FpsBooster.MeasureLivePing();
                    Dispatcher.BeginInvoke(new Action(() => { lblPingBox.Text = r + "\n\n" + m; bOptPing.IsEnabled = true; }));
                });
            };
            Button bResetPing = new Button { Content = "↺ Ağı Sıfırla", Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(0, 0, 6, 4), Background = H("#232B42"), Foreground = H("#CBD5E1"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            bResetPing.Click += (s, e) =>
            {
                bResetPing.IsEnabled = false;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string r = FpsBooster.RestorePingDefaults();
                    Dispatcher.BeginInvoke(new Action(() => { lblPingBox.Text = r; bResetPing.IsEnabled = true; }));
                });
            };
            Button bTestPing = new Button { Content = "📡 Ping / Jitter", Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(0, 0, 6, 4), Background = H("#1F2A44"), Foreground = H("#FFB800"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            bTestPing.Click += (s, e) =>
            {
                bTestPing.IsEnabled = false; lblPingBox.Text = "4 sunucuya canlı ping ve jitter ölçülüyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string m = FpsBooster.MeasureLivePing();
                    Dispatcher.BeginInvoke(new Action(() => { lblPingBox.Text = m; bTestPing.IsEnabled = true; }));
                });
            };
            Button bSpeedTest = new Button { Content = "🚀 Hız Testi", Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(0, 0, 0, 4), Background = H("#1A3A3A"), Foreground = H("#00E68A"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bSpeedTest.Click += (s, e) =>
            {
                bSpeedTest.IsEnabled = false; lblPingBox.Text = "Hız testi başlatılıyor (Cloudflare)...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = FpsBooster.RunSpeedTest(prog => Dispatcher.BeginInvoke(new Action(() => lblPingBox.Text = prog)));
                    Dispatcher.BeginInvoke(new Action(() => { lblPingBox.Text = res; bSpeedTest.IsEnabled = true; }));
                });
            };
            wpPing.Children.Add(bOptPing); wpPing.Children.Add(bResetPing); wpPing.Children.Add(bTestPing); wpPing.Children.Add(bSpeedTest);
            spPing.Children.Add(wpPing);

            WrapPanel wpDns = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            Action<string, string> addDnsBtn = (lbl, mode) =>
            {
                Button b = new Button { Content = lbl, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 5, 4), Background = H("#232B42"), Foreground = H("#E6EEFF"), BorderThickness = new Thickness(0), FontSize = 10.5, Cursor = Cursors.Hand };
                b.Click += (s, e) =>
                {
                    lblPingBox.Text = "DNS uygulanıyor...";
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        string res = FpsBooster.ApplyGamingDns(mode);
                        Dispatcher.BeginInvoke(new Action(() => lblPingBox.Text = res));
                    });
                };
                wpDns.Children.Add(b);
            };
            Button bAutoDns = new Button { Content = "🏆 En Hızlı DNS'i Bul & Uygula", Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(0, 0, 5, 4), Background = H("#2B1842"), Foreground = H("#D8B4FE"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bAutoDns.Click += (s, e) =>
            {
                bAutoDns.IsEnabled = false; lblPingBox.Text = "5 farklı DNS sunucusu test ediliyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = SystemOptimizer.BenchmarkAndApplyFastestDns(msg => Dispatcher.BeginInvoke(new Action(() => lblPingBox.Text = msg)));
                    Dispatcher.BeginInvoke(new Action(() => { lblPingBox.Text = res; bAutoDns.IsEnabled = true; }));
                });
            };
            wpDns.Children.Add(bAutoDns);
            addDnsBtn("Cloudflare (1.1.1.1)", "cloudflare");
            addDnsBtn("Google (8.8.8.8)", "google");
            addDnsBtn("Quad9 (9.9.9.9)", "quad9");
            addDnsBtn("Otomatik (ISP)", "dhcp");
            wpDns.Children.Add(MakeInfoBtn("Hızlı Oyun DNS'i", "İnternet servis sağlayıcının yavaş DNS sunucusu yerine dünyanın en hızlı DNS sunucularına (Cloudflare 1.1.1.1 veya Google 8.8.8.8) geçer.", "Aktif Ethernet/Wi-Fi adaptörünün IPv4 DNS adresini netsh ile değiştirir ve önbelleği temizler.", "'DNS: Otomatik (ISP)' butonuna basarak istediğin an eski haline dönebilirsin."));
            spPing.Children.Add(wpDns);
            spPing.Children.Add(lblPingBox);

            // 1.5) In-Game FPS HUD Overlay + Ultra Performance & Auto RAM Optimizer
            Grid proTopGrid = new Grid();
            proTopGrid.ColumnDefinitions.Add(new ColumnDefinition());
            proTopGrid.ColumnDefinitions.Add(new ColumnDefinition());

            // Left: Quick FPS HUD Launch Card (opens full FPS HUD Studio tab!)
            StackPanel spHud;
            Border bHud = MinimalRow(out spHud); bHud.Margin = new Thickness(0, 0, 5, 10);
            Grid.SetColumn(bHud, 0); proTopGrid.Children.Add(bHud);
            DockPanel hudHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button biHud = MakeInfoBtn("Oyun İçi FPS Göstergesi", "Sol menüdeki '🎮 FPS Göstergesi' sekmesinden 21 ayrı veriyi tek tek açıp kapatabilir, boyutunu (%60-%200), fontunu, rengini, şeffaflığını ayarlayabilir ve sürükleyip sabitleyebilirsin.", "Anti-cheat sistemlerine enjekte olmaz (%100 harici güvenli Windows göstergesi).", "Detaylı tüm HUD ayarları için '🎨 HUD Ayarlarını Aç' butonuna tıkla.");
            DockPanel.SetDock(biHud, Dock.Right); hudHdr.Children.Add(biHud);
            hudHdr.Children.Add(new TextBlock { Text = "🎮 Oyun İçi FPS Göstergesi (HUD)", FontSize = 12.8, FontWeight = FontWeights.Bold, Foreground = H("#00E5FF") });
            spHud.Children.Add(hudHdr);
            spHud.Children.Add(new TextBlock { Text = "21 ayrı veri, canlı Frametime grafiği, boyut/font/renk/şeffaflık ve sürükle-sabitle kontrolü.", FontSize = 11, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });

            WrapPanel hudTopBtns = new WrapPanel();
            BtnHudToggleMain = new Button { Content = "▶ FPS HUD Aç", Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 6, 4), Background = H("#0082B3"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11.2, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            BtnHudToggleMain.Click += (s, e) => ToggleHudOverlay();
            Button btnOpenHudStudio = new Button { Content = "🎨 HUD Ayarlarını Aç (21 Veri)", Padding = new Thickness(11, 7, 11, 7), Margin = new Thickness(0, 0, 0, 4), Background = H("#1B2844"), Foreground = H("#00E5FF"), BorderThickness = new Thickness(0), FontSize = 11.2, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnOpenHudStudio.Click += (s, e) => SelectTab(13);
            hudTopBtns.Children.Add(BtnHudToggleMain); hudTopBtns.Children.Add(btnOpenHudStudio);
            spHud.Children.Add(hudTopBtns);

            // Right: Ultra Performance + Auto RAM Optimizer
            StackPanel spUltra;
            Border bUltra = MinimalRow(out spUltra); bUltra.Margin = new Thickness(5, 0, 0, 10);
            Grid.SetColumn(bUltra, 1); proTopGrid.Children.Add(bUltra);
            DockPanel ultHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button biUlt = MakeInfoBtn("Ultra Performans & Otomatik RAM Düşürücü", "Windows CPU zamanlayıcısını oyun odaklı (0x26) yapar, MMCSS Games önceliğini zirveye çeker, SysMain RAM şişmesini durdurur ve her 30 sn'de arka plan RAM'ini otomatik temizler.", "Win32PrioritySeparation=0x26, MMCSS SystemResponsiveness=0, Games GPU Priority=8, DisablePagingExecutive=1 uygular. 'Varsayılana Dön' ile tek tıkla geri alınır.", "Oyunlarda %1 Low FPS düşüşlerini (anlık drop/stutter) azaltır ve RAM kullanımını düşük tutar.");
            DockPanel.SetDock(biUlt, Dock.Right); ultHdr.Children.Add(biUlt);
            ultHdr.Children.Add(new TextBlock { Text = "⚡ Ultra Performans & Oto RAM Düşürücü", FontSize = 12.8, FontWeight = FontWeights.Bold, Foreground = H("#10E88A") });
            spUltra.Children.Add(ultHdr);

            CheckBox chkAutoRam = new CheckBox { Content = "Otomatik RAM Düşürücü (Her 30 sn arka plan RAM'ini boşalt)", Foreground = H("#EEF4FF"), FontSize = 11.2, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) };
            chkAutoRam.Click += (s, e) =>
            {
                AutoRamEnabled = chkAutoRam.IsChecked == true;
                AutoRamTickCounter = 0;
                LblAutoRamStatus.Text = AutoRamEnabled ? "AKTİF — Her 30 sn'de RAM otomatik düşürülüyor ✓" : "Kapalı";
                if (AutoRamEnabled)
                    ThreadPool.QueueUserWorkItem(_ => { string r = FpsBooster.CleanRam(); Dispatcher.BeginInvoke(new Action(() => { LblAutoRamStatus.Text = r; ShowQuickToast(r); })); });
            };
            spUltra.Children.Add(chkAutoRam);
            LblAutoRamStatus = new TextBlock { Text = "Kapalı — Açıldığında RAM kullanımını otomatik düşük tutar", FontSize = 10.5, Foreground = H("#8F9DB8"), Margin = new Thickness(0, 0, 0, 8) };
            spUltra.Children.Add(LblAutoRamStatus);

            WrapPanel ultBtns = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            Button btnUltraApply = new Button { Content = "🔥 Ultra Performans Uygula", Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 6, 4), Background = H("#00B870"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnUltraApply.Click += (s, e) =>
            {
                btnUltraApply.IsEnabled = false; LblUltraPerfStatus.Text = "Ultra performans uygulanıyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = FpsBooster.ApplyUltraPerformanceTweaks();
                    Dispatcher.BeginInvoke(new Action(() => { btnUltraApply.IsEnabled = true; LblUltraPerfStatus.Text = res; ShowQuickToast("Ultra Performans Aktif ⚡"); }));
                });
            };
            Button btnUltraReset = new Button { Content = "Varsayılana Dön", Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(0, 0, 0, 4), Background = H("#232B42"), Foreground = H("#CBD5E1"), BorderThickness = new Thickness(0), FontSize = 11, Cursor = Cursors.Hand };
            btnUltraReset.Click += (s, e) =>
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = FpsBooster.RestoreUltraPerformanceTweaks();
                    Dispatcher.BeginInvoke(new Action(() => { LblUltraPerfStatus.Text = res; }));
                });
            };
            ultBtns.Children.Add(btnUltraApply); ultBtns.Children.Add(btnUltraReset);
            spUltra.Children.Add(ultBtns);
            LblUltraPerfStatus = new TextBlock { Text = "", FontSize = 10.5, Foreground = H("#7DD3FC"), TextWrapping = TextWrapping.Wrap };
            spUltra.Children.Add(LblUltraPerfStatus);

            p.Children.Add(proTopGrid);

            // 2) FPS Boost & Background Service Optimizer
            p.Children.Add(MinimalRow(out spCtrl));
            DockPanel hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            LblFpsStatus = new TextBlock { Text = "NORMAL MOD", FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = H("#8F9DB8"), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(LblFpsStatus, Dock.Right);
            hdr.Children.Add(LblFpsStatus);
            hdr.Children.Add(new TextBlock { Text = "FPS Boost & Takılma Önleyici", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#00E68A") });
            spCtrl.Children.Add(hdr);

            spCtrl.Children.Add(new TextBlock
            {
                Text = "Oyun sırasında takılma yapan arka plan servislerini (SysMain, İndeksleme, Telemetri, Update İndirme) güvenle durdurur, Yüksek Performans + Oyun Modu'nu açar ve RAM'i temizler. İstediğin an tek tıkla eski haline dönersin.",
                FontSize = 10.5, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10)
            });

            WrapPanel btnRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            BtnFpsEnable = new Button
            {
                Content = "⚡ FPS Boost Aç (Servisleri Kapat)", Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 8, 4),
                Background = H("#00B870"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand
            };
            BtnFpsEnable.Click += (s, e) => ActivateFpsBoost();

            BtnFpsRestore = new Button
            {
                Content = "↺ Normal Moda Dön (Servisleri Aç)", Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 0, 4),
                Background = H("#232B42"), Foreground = H("#00D8FF"), BorderThickness = new Thickness(0), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand
            };
            BtnFpsRestore.Click += (s, e) => RestoreFpsBoost();

            Button btnPingTest = new Button
            {
                Content = "📡 Ping Ölç", Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(8, 0, 0, 4),
                Background = H("#1F2A44"), Foreground = H("#FFB800"), BorderThickness = new Thickness(0), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand
            };
            btnPingTest.Click += (s, e) =>
            {
                btnPingTest.IsEnabled = false;
                LblFpsLog.Text = "Canlı ping ve jitter ölçülüyor (1.1.1.1)...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = FpsBooster.MeasureLivePing();
                    Dispatcher.BeginInvoke(new Action(() => { LblFpsLog.Text = res; btnPingTest.IsEnabled = true; }));
                });
            };

            btnRow.Children.Add(BtnFpsEnable);
            btnRow.Children.Add(BtnFpsRestore);
            btnRow.Children.Add(btnPingTest);
            spCtrl.Children.Add(btnRow);

            // 1-Click Pro Optimization Presets Bar
            WrapPanel wpPresets = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            Button bPreEsports = new Button { Content = "🏆 Esports Max (Tam Performans)", Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#2B1842"), Foreground = H("#D8B4FE"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bPreEsports.Click += (s, e) =>
            {
                ChkOptSvc.IsChecked = true; ChkOptPower.IsChecked = true; ChkOptUnpark.IsChecked = true;
                ChkOptThrot.IsChecked = true; ChkOptHags.IsChecked = true; ChkOptTransp.IsChecked = true;
                ChkOptDvr.IsChecked = true; ChkOptRam.IsChecked = true; ChkOptNet.IsChecked = true; ChkOptGpuPrio.IsChecked = true;
                ActivateFpsBoost();
            };
            Button bPreBal = new Button { Content = "⚖ Dengeli Oyun", Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#1F2A44"), Foreground = H("#00D8FF"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            bPreBal.Click += (s, e) =>
            {
                ChkOptSvc.IsChecked = true; ChkOptPower.IsChecked = false; ChkOptUnpark.IsChecked = true;
                ChkOptThrot.IsChecked = true; ChkOptHags.IsChecked = true; ChkOptTransp.IsChecked = false;
                ChkOptDvr.IsChecked = true; ChkOptRam.IsChecked = true; ChkOptNet.IsChecked = true; ChkOptGpuPrio.IsChecked = true;
                ActivateFpsBoost();
            };
            Button bUltPwr = new Button { Content = "🔥 Nihai Performans Planı", Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#4A1826"), Foreground = H("#FF7A93"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bUltPwr.Click += (s, e) =>
            {
                LblFpsLog.Text = "Windows Nihai Performans (Ultimate Performance) planı açılıyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string r = SystemOptimizer.ActivateUltimatePerformance();
                    Dispatcher.BeginInvoke(new Action(() => LblFpsLog.Text = r));
                });
            };
            Button bDeepClean = new Button { Content = "🧹 Derin Temizlik (Temp + GPU Cache)", Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 0, 4), Background = H("#1A3A3A"), Foreground = H("#00E68A"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bDeepClean.Click += (s, e) =>
            {
                bDeepClean.IsEnabled = false; LblFpsLog.Text = "Temp, Windows Temp ve NVIDIA/AMD DirectX Shader önbellekleri temizleniyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string r = SystemOptimizer.CleanSystemAndShaderCaches();
                    Dispatcher.BeginInvoke(new Action(() => { LblFpsLog.Text = r; bDeepClean.IsEnabled = true; }));
                });
            };
            Button bLowLat = new Button { Content = "⚡ Minimum Gecikme (Ekran/İşlem/Timer)", Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#0D3B4C"), Foreground = H("#00E5FF"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bLowLat.Click += (s, e) =>
            {
                string r = SystemOptimizer.EnableUltraLowLatency();
                LblFpsLog.Text = r;
                LblFpsStatus.Text = string.Format("⚡ MİNİMUM GECİKME AKTİF ({0:0.000} ms)", SystemOptimizer.GetCurrentTimerMs());
                LblFpsStatus.Foreground = H("#00E5FF");
            };
            Button bResetLat = new Button { Content = "↺ Gecikme Sıfırla", Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 4, 4), Background = H("#232B42"), Foreground = H("#CBD5E1"), BorderThickness = new Thickness(0), FontSize = 10.5, Cursor = Cursors.Hand };
            bResetLat.Click += (s, e) => { LblFpsLog.Text = SystemOptimizer.RestoreDefaultLatency(); };
            Button biLat = MakeInfoBtn("Ultra Düşük Gecikme (0.5ms Timer + Ekran & İşlem)", "Windows'un 15.6 ms olan sistem zamanlayıcısını canlı olarak 0.50 ms'ye düşürür; ekran MPO katman gecikmesini kapatır ve ön plandaki oyuna maksimum CPU/Giriş önceliği verir.", "• NtSetTimerResolution(0.50 ms) — işlem & kare zamanlama gecikmesini düşürür\n• Win32PrioritySeparation=0x26 — aktif oyuna en yüksek CPU önceliği\n• DWM OverlayTestMode=5 — ekran MPO gecikme ve takılmalarını kapatır\n• Mouse/Klavye DataQueueSize=32 — daha hızlı giriş kuyruğu", "Kapatmak için '↺ Gecikme Sıfırla' butonuna basman yeterli — tüm ayarlar %100 geri alınır.");
            Button bRestorePt = new Button { Content = "🛡 Geri Yükleme Noktası Oluştur", Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 0, 4), Background = H("#1A2E44"), Foreground = H("#7DD3FC"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bRestorePt.Click += (s, e) =>
            {
                bRestorePt.IsEnabled = false;
                LblFpsLog.Text = "Windows Sistem Geri Yükleme Noktası oluşturuluyor (10-20 sn)...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string r = SystemOptimizer.CreateSystemRestorePoint("Mehnex FPS Boost Center Manuel Güvenlik Yedeği");
                    Dispatcher.BeginInvoke(new Action(() => { LblFpsLog.Text = r; bRestorePt.IsEnabled = true; }));
                });
            };
            wpPresets.Children.Add(bPreEsports); wpPresets.Children.Add(bPreBal); wpPresets.Children.Add(bLowLat); wpPresets.Children.Add(bResetLat); wpPresets.Children.Add(biLat); wpPresets.Children.Add(bUltPwr); wpPresets.Children.Add(bDeepClean); wpPresets.Children.Add(bRestorePt);
            spCtrl.Children.Add(wpPresets);

            ChkOptSvc     = new CheckBox { Content = "Gereksiz Arka Plan Servislerini Durdur (SysMain, Arama, Telemetri)", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 11 };
            ChkOptPower   = new CheckBox { Content = "Yüksek Performans Güç Planı (CPU frekans düşmesi kapalı)", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 11 };
            ChkOptUnpark  = new CheckBox { Content = "CPU Çekirdek Park Etmeyi Kapat (Core Unparking — 0 Takılma)", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 11 };
            ChkOptUsb     = new CheckBox { Content = "USB Seçici Askıya Almayı Kapat (Mouse/Klavye/Dongle Donma Önler)", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 11 };
            ChkOptPcie    = new CheckBox { Content = "PCIe Güç Tasarrufu (ASPM) KAPAT (GPU & NVMe Tam Hızda Kilitli)", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 11 };
            ChkOptThrot   = new CheckBox { Content = "CPU Güç Kısıtlamasını (Power Throttling) Kapat", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 11 };
            ChkOptHags    = new CheckBox { Content = "GPU Donanım Hızlandırmalı Zamanlama (HAGS) AÇ", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 11 };
            ChkOptTransp  = new CheckBox { Content = "Windows Şeffaflık Efektlerini Kapat (DWM GPU Tasarrufu)", IsChecked = false, Foreground = H("#CBD5E1"), FontSize = 11 };
            ChkOptDvr     = new CheckBox { Content = "Windows Oyun Modu AÇIK + Arka Plan DVR Kaydı KAPALI", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 11 };
            ChkOptRam     = new CheckBox { Content = "Boşta Bekleyen RAM & Önbellek Temizle", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 11 };
            ChkOptNet     = new CheckBox { Content = "Ağ Gecikmesi / Ping Kısıtlamasını Kaldır (Nagle + TCP)", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 11 };
            ChkOptGpuPrio = new CheckBox { Content = "GPU & CPU Oyun Zamanlayıcı Önceliği: YÜKSEK (1% Low FPS)", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 11 };
            ChkOptTemp    = new CheckBox { Content = "Geçici Dosyaları (%TEMP%) Temizle", IsChecked = false, Foreground = H("#CBD5E1"), FontSize = 11 };

            spCtrl.Children.Add(MakeCheckWithInfo(ChkOptSvc, "Arka Plan Servislerini Durdur", "Oyun sırasında anlık disk/CPU kullanımını %100'e fırlatıp takılma yapan SysMain, Windows Arama, Telemetri ve Update servislerini durdurur.", "Yalnızca güvenli arka plan servislerini geçici olarak durdurur (antivirüs, ses, ağ ve çekirdek servislere asla dokunmaz).", "'Normal Moda Dön' deyince veya uygulamadan çıkınca durdurulan tüm servisler otomatik geri açılır."));
            spCtrl.Children.Add(MakeCheckWithInfo(ChkOptPower, "Yüksek Performans Güç Planı", "İşlemcinin güç tasarrufu için hızını düşürmesini engeller.", "Windows Güç Planını Yüksek Performans'a geçirir ve eski plan GUID'ini yedekler.", "Normal Moda dönüldüğünde eski güç planına otomatik geri döner."));
            spCtrl.Children.Add(MakeCheckWithInfo(ChkOptUnpark, "CPU Çekirdek Park Etmeyi Kapat (Core Unparking)", "Windows enerji tasarrufu için bazı işlemci çekirdeklerini uykuya (park) alır; oyun yükü bindiğinde uyanırken mikro takılma (stutter) olur. Bu ayar tüm çekirdekleri sürekli hazır tutar.", "powercfg CPMINCORES değerini %100 yapar (Normal Modda %10'a döner).", "Çok çekirdekli Ryzen / Intel işlemcilerde ani FPS düşüşlerini (1% low) belirgin şekilde azaltır."));
            spCtrl.Children.Add(MakeCheckWithInfo(ChkOptUsb, "USB Seçici Askıya Almayı Kapat", "Windows'un güç tasarrufu için USB portlarını anlık uykuya almasını kapatır; 8000 Hz mouse/klavye ve 2.4GHz dongle'larda anlık takılmayı önler.", "Aktif güç planında USB Selective Suspend değerini 0 (Kapalı) yapar.", "Normal Moda dönüldüğünde otomatik eski haline gelir."));
            spCtrl.Children.Add(MakeCheckWithInfo(ChkOptPcie, "PCIe Güç Tasarrufu (ASPM) Kapat", "Ekran kartı (GPU) ve NVMe SSD'nin PCIe hattında güç tasarrufuna geçip uyanma gecikmesi yaratmasını engeller.", "Aktif güç planında PCI Express Link State Power Management değerini 0 (Kapalı) yapar.", "Özellikle rekabetçi oyunlarda anlık frame drop'ları azaltır."));
            spCtrl.Children.Add(MakeCheckWithInfo(ChkOptThrot, "Power Throttling Kapat", "Windows'un arka plandaki ses/Discord veya oyun yardımcı thread'lerini düşük frekansa çekip gecikme yaratmasını önler.", "PowerThrottlingOff=1 olarak ayarlar (Normal Modda 0'a geri döner).", "Hem FPS akıcılığı hem de Discord ses gecikmesi için önerilir."));
            spCtrl.Children.Add(MakeCheckWithInfo(ChkOptHags, "GPU Donanım Hızlandırmalı Zamanlama (HAGS)", "Ekran kartının kendi VRAM ve iş kuyruğunu doğrudan yönetmesini sağlar; CPU üzerindeki darboğazı ve giriş gecikmesini düşürür.", "GraphicsDrivers\\HwSchMode=2 yapar (NVIDIA DLSS 3 Frame Gen için de zorunludur).", "RTX / RX ekran kartlarında önerilir."));
            spCtrl.Children.Add(MakeCheckWithInfo(ChkOptTransp, "Windows Şeffaflık Efektlerini Kapat", "Masaüstü pencere yöneticisinin (DWM) bulanıklık/şeffaflık render yükünü kaldırarak ekran kartını oyuna ayırır.", "Personalize\\EnableTransparency=0 yapar (Normal Modda 1'e geri döner).", "Özellikle orta segment GPU'larda ve pencereli tam ekran (Borderless) oyunlarda ekstra FPS kazandırır."));
            spCtrl.Children.Add(MakeCheckWithInfo(ChkOptDvr, "Oyun Modu AÇIK + DVR KAPALI", "Windows'un arka planda sürekli video tamponu kaydetmesini (GameDVR) kapatarak ekran kartı üzerindeki gizli yükü ve mikro takılmaları kaldırır.", "AutoGameModeEnabled=1 ve GameDVR_Enabled=0 olarak ayarlar.", "Tüm oyunlarda daha akıcı kare süreleri (frame time) sağlar."));
            spCtrl.Children.Add(MakeCheckWithInfo(ChkOptRam, "Boşta Bekleyen RAM Temizle", "Arka planda açık kalmış tarayıcı ve uygulamaların gereksiz tuttuğu RAM bloklarını serbest bırakır.", "Windows EmptyWorkingSet API ile boşta bekleyen bellek sayfalarını temizler (hiçbir uygulamayı kapatmaz).", "16 GB veya daha az RAM'li sistemlerde oyun içi takılmaları ciddi oranda azaltır."));
            spCtrl.Children.Add(MakeCheckWithInfo(ChkOptNet, "Oyun İçi Ping Optimizasyonu", "FPS Boost açıldığında Nagle algoritmasını ve Windows ağ kısıtlamasını da otomatik uygular.", "TcpAckFrequency=1, TCPNoDelay=1 ve NetworkThrottlingIndex=Max uygular.", "Normal Moda dönüldüğünde eski haline gelir."));
            spCtrl.Children.Add(MakeCheckWithInfo(ChkOptGpuPrio, "GPU & CPU Oyun Zamanlayıcı Önceliği", "Windows zamanlayıcısına oyunlara en yüksek ekran kartı ve işlemci önceliğini vermesini söyler.", "Multimedia\\SystemProfile\\Tasks\\Games altında GPU Priority=8, Priority=6, SFIO Priority=High yapar.", "Özellikle rekabetçi FPS oyunlarında %1 Low FPS düşüşlerini engeller."));
            spCtrl.Children.Add(MakeCheckWithInfo(ChkOptTemp, "Geçici Dosyaları (%TEMP%) Temizle", "Windows geçici klasöründe birikmiş eski artık dosyaları silerek SSD'de yer açar.", "Yalnızca kullanılmayan %TEMP% dosyalarını siler — kişisel dosyalarına dokunmaz.", "İsteğe bağlıdır, varsayılan olarak kapalı gelir."));

            ChkAutoGameBoost = new CheckBox
            {
                Content = "Oyun açılınca otomatik FPS Boost + Özel Profil + EQ aç (kapanınca geri al)",
                IsChecked = true, Foreground = H("#38BDF8"), FontWeight = FontWeights.SemiBold, FontSize = 11, Margin = new Thickness(0, 0, 0, 8)
            };
            ChkAutoGameBoost.Click += (s, e) => AutoGameBoostEnabled = ChkAutoGameBoost.IsChecked == true;
            spCtrl.Children.Add(ChkAutoGameBoost);

            LblFpsLog = new TextBlock { Text = "Hazır — FPS Boost açıldığında yapılan tüm işlemler burada listelenir.", FontFamily = new System.Windows.Media.FontFamily("Consolas"), FontSize = 10.5, Foreground = H("#CBD5E1"), TextWrapping = TextWrapping.Wrap };
            spCtrl.Children.Add(LblFpsLog);

            p.Children.Add(MinimalRow(out spGames));
            DockPanel gHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            BtnScanGames = new Button
            {
                Content = "Oyunları Tara", Padding = new Thickness(9, 4, 9, 4),
                Background = H("#1F2A44"), Foreground = H("#00D8FF"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand
            };
            BtnScanGames.Click += (s, e) => RunGameScan();
            DockPanel.SetDock(BtnScanGames, Dock.Right);
            gHdr.Children.Add(BtnScanGames);
            gHdr.Children.Add(new TextBlock { Text = "Yüklü Oyunlar (Steam / Epic / Riot)", FontSize = 12, FontWeight = FontWeights.Bold, Foreground = H("#E6EEFF"), VerticalAlignment = VerticalAlignment.Center });
            spGames.Children.Add(gHdr);

            PanelGames = new StackPanel();
            PanelGames.Children.Add(new TextBlock { Text = "Oyunlar taranıyor...", FontSize = 11, Foreground = H("#6B7794") });
            spGames.Children.Add(PanelGames);

            // 3) Startup Programs Manager (Disables bloatware slowing down boot & stealing RAM!)
            StackPanel spStart;
            p.Children.Add(MinimalRow(out spStart));
            DockPanel stHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button bRefStart = new Button { Content = "Listeyi Yenile", Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(6, 0, 0, 0), Background = H("#1F2A44"), Foreground = H("#00D8FF"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            bRefStart.Click += (s, e) => RefreshStartupApps();
            Button biStart = MakeInfoBtn("Başlangıç Uygulamaları Yöneticisi", "Windows açılırken arka planda otomatik başlayıp CPU ve RAM tüketen gereksiz programları tek tıkla devre dışı bırakmanı sağlar.", "Seçtiğin uygulamayı Registry Run anahtarından güvenli yedek anahtarına taşır; 'Etkinleştir' dediğinde anında geri gelir.", "Antivirüs ve Mehnex FPS Boost Center güvenlik amacıyla listeden hariç tutulur.");
            DockPanel.SetDock(biStart, Dock.Right);
            DockPanel.SetDock(bRefStart, Dock.Right);
            stHdr.Children.Add(biStart); stHdr.Children.Add(bRefStart);
            stHdr.Children.Add(new TextBlock { Text = "🚀 Başlangıç Uygulamaları (Açılış Hızlandırıcı)", FontSize = 12, FontWeight = FontWeights.Bold, Foreground = H("#E6EEFF"), VerticalAlignment = VerticalAlignment.Center });
            spStart.Children.Add(stHdr);
            PanelStartup = new StackPanel();
            spStart.Children.Add(PanelStartup);
            RefreshStartupApps();
        }

        private void RefreshStartupApps()
        {
            if (PanelStartup == null) return;
            PanelStartup.Children.Clear();
            var apps = SystemOptimizer.GetStartupApps();
            if (apps.Count == 0)
            {
                PanelStartup.Children.Add(new TextBlock { Text = "Başlangıçta çalışan gereksiz program bulunamadı ✓", FontSize = 11, Foreground = H("#00E68A") });
                return;
            }
            foreach (var app in apps)
            {
                var item = app;
                DockPanel row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
                Button bTog = new Button
                {
                    Content = item.IsEnabled ? "Devre Dışı Bırak" : "Etkinleştir",
                    Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(8, 0, 0, 0),
                    Background = item.IsEnabled ? H("#4A1826") : H("#1A3A3A"),
                    Foreground = item.IsEnabled ? H("#FF7A93") : H("#00E68A"),
                    BorderThickness = new Thickness(0), FontSize = 10, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand
                };
                bTog.Click += (s, e) =>
                {
                    SystemOptimizer.ToggleStartupApp(item, !item.IsEnabled);
                    RefreshStartupApps();
                };
                DockPanel.SetDock(bTog, Dock.Right);
                row.Children.Add(bTog);
                row.Children.Add(new TextBlock
                {
                    Text = (item.IsEnabled ? "● " : "○ ") + item.Name,
                    FontSize = 11.5, Foreground = item.IsEnabled ? H("#E6EEFF") : H("#6B7794"),
                    TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
                });
                PanelStartup.Children.Add(row);
            }
        }

        private BoostOptions ReadBoostOptions()
        {
            return new BoostOptions
            {
                StopServices = ChkOptSvc == null || ChkOptSvc.IsChecked == true,
                HighPerfPower = ChkOptPower == null || ChkOptPower.IsChecked == true,
                UnparkCpuCores = ChkOptUnpark == null || ChkOptUnpark.IsChecked == true,
                DisableUsbSuspend = ChkOptUsb == null || ChkOptUsb.IsChecked == true,
                DisablePcieAspm = ChkOptPcie == null || ChkOptPcie.IsChecked == true,
                DisablePowerThrottling = ChkOptThrot == null || ChkOptThrot.IsChecked == true,
                EnableHags = ChkOptHags == null || ChkOptHags.IsChecked == true,
                DisableTransparency = ChkOptTransp != null && ChkOptTransp.IsChecked == true,
                GameModeAndNoDvr = ChkOptDvr == null || ChkOptDvr.IsChecked == true,
                TrimRam = ChkOptRam == null || ChkOptRam.IsChecked == true,
                NetworkLowLatency = ChkOptNet == null || ChkOptNet.IsChecked == true,
                GpuGamePriority = ChkOptGpuPrio == null || ChkOptGpuPrio.IsChecked == true,
                CleanTemp = ChkOptTemp != null && ChkOptTemp.IsChecked == true
            };
        }

        private void ActivateFpsBoost()
        {
            BtnFpsEnable.IsEnabled = false;
            var opts = ReadBoostOptions();
            LblFpsLog.Text = "Seçili FPS Boost optimizasyonları uygulanıyor...";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                BoostResult r = FpsBooster.EnableBoost(opts);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    BtnFpsEnable.IsEnabled = true;
                    LblFpsStatus.Text = "⚡ BOOST AKTİF (" + r.StoppedCount + " Servis Kapalı)";
                    LblFpsStatus.Foreground = H("#00E68A");
                    LblFpsLog.Text = string.Join("\n", r.Details.ToArray());
                }));
            });
        }

        private void RestoreFpsBoost()
        {
            BtnFpsRestore.IsEnabled = false;
            LblFpsLog.Text = "Kapatılan servisler ve güç planı geri yükleniyor...";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                BoostResult r = FpsBooster.RestoreNormal();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    BtnFpsRestore.IsEnabled = true;
                    LblFpsStatus.Text = "NORMAL MOD";
                    LblFpsStatus.Foreground = H("#8F9DB8");
                    LblFpsLog.Text = r.Details.Count > 0 ? string.Join("\n", r.Details.ToArray()) : "Tüm servisler zaten normal durumda.";
                }));
            });
        }

        private void RunGameScan()
        {
            BtnScanGames.IsEnabled = false;
            PanelGames.Children.Clear();
            PanelGames.Children.Add(new TextBlock { Text = "Disklerdeki Steam, Epic ve Riot oyunları taranıyor...", FontSize = 11, Foreground = H("#8F9DB8") });
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var games = FpsBooster.ScanInstalledGames();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    BtnScanGames.IsEnabled = true;
                    PanelGames.Children.Clear();
                    if (games.Count == 0)
                    {
                        PanelGames.Children.Add(new TextBlock { Text = "Yüklü oyun bulunamadı (üstten manuel FPS Boost açabilirsin).", FontSize = 11, Foreground = H("#7A88A8") });
                        return;
                    }
                    foreach (var g in games)
                    {
                        var gm = g;
                        DockPanel row = new DockPanel { Margin = new Thickness(0, 0, 0, 7) };
                        Button bPlay = new Button
                        {
                            Content = string.IsNullOrEmpty(gm.LaunchCmd) ? "Profil + Boost" : "Profil + Başlat",
                            Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(8, 0, 0, 0),
                            Background = H("#1A3A3A"), Foreground = H("#00E68A"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center
                        };
                        bPlay.Click += (snd, ev) =>
                        {
                            if (CmbGameEq != null) CmbGameEq.SelectedItem = gm.EqPreset;
                            ApplyNamedEqPreset(gm.EqPreset);
                            Engine.SetAllFansPercent(gm.FanTargetPct);
                            ActivateFpsBoost();
                            if (!string.IsNullOrEmpty(gm.LaunchCmd)) { try { Process.Start(gm.LaunchCmd); } catch { } }
                        };
                        DockPanel.SetDock(bPlay, Dock.Right);
                        row.Children.Add(bPlay);
                        StackPanel inf = new StackPanel();
                        inf.Children.Add(new TextBlock { Text = gm.Name, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = H("#E6EEFF"), TextTrimming = TextTrimming.CharacterEllipsis });
                        inf.Children.Add(new TextBlock { Text = string.Format("{0}  •  EQ: {1}  •  Fan: %{2}", gm.Platform, gm.EqPreset, gm.FanTargetPct), FontSize = 9.8, Foreground = H("#8F9DB8"), TextTrimming = TextTrimming.CharacterEllipsis });
                        row.Children.Add(inf);
                        PanelGames.Children.Add(row);
                    }
                }));
            });
        }

        private void BuildSpecsTab(StackPanel p)
        {
            StackPanel spTop;
            p.Children.Add(MinimalRow(out spTop));
            DockPanel dh = new DockPanel();
            Button bRef = new Button { Content = "Donanımı Yenile", Padding = new Thickness(10, 5, 10, 5), Background = H("#1F2A44"), Foreground = H("#00D8FF"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            bRef.Click += (s, e) => LoadHardwareSpecsUi();
            Button biSp = MakeInfoBtn("CPU-Z / GPU-Z & HWiNFO64 Entegrasyonu", "İşlemci, ekran kartı (gerçek 64-bit VRAM), anakart/BIOS, tüm RAM slotları ve disklerin teknik kimliğini okur. Bilgisayarda HWiNFO64 (Shared Memory açık) çalışıyorsa canlı sensörleri doğrudan HWiNFO64'ten de çeker.", "WMI SMBIOS/EDID + 64-bit GPU Registry + HWiNFO_SENS_SM2 paylaşımlı bellek okur — sistemde hiçbir değişiklik yapmaz.", "HWiNFO64 kullanıyorsan Ayarlar > Shared Memory Support'u açtığında Mehnex FPS Boost Center otomatik HWiNFO64'e bağlanır.");
            DockPanel.SetDock(biSp, Dock.Right);
            DockPanel.SetDock(bRef, Dock.Right);
            dh.Children.Add(biSp); dh.Children.Add(bRef);
            LblSensorSrcBanner = new TextBlock { Text = "Sensör Motoru: Taranıyor...", FontSize = 12, FontWeight = FontWeights.Bold, Foreground = H("#00E68A"), VerticalAlignment = VerticalAlignment.Center };
            dh.Children.Add(LblSensorSrcBanner);
            spTop.Children.Add(dh);

            PanelSpecsHost = new StackPanel();
            p.Children.Add(PanelSpecsHost);
        }

        private void LoadHardwareSpecsUi()
        {
            if (PanelSpecsHost == null) return;
            PanelSpecsHost.Children.Clear();
            PanelSpecsHost.Children.Add(new TextBlock { Text = "CPU-Z / GPU-Z donanım verileri okunuyor...", FontSize = 11.5, Foreground = H("#8F9DB8"), Margin = new Thickness(4) });
            ThreadPool.QueueUserWorkItem(_ =>
            {
                FullHardwareSpecs sp = HardwareSpecsScanner.ScanAll();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    PanelSpecsHost.Children.Clear();
                    Action<string, string, List<SpecPair>> addSec = (title, hex, items) =>
                    {
                        if (items == null || items.Count == 0) return;
                        StackPanel cardSp;
                        PanelSpecsHost.Children.Add(MinimalRow(out cardSp));
                        cardSp.Children.Add(new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeights.Bold, Foreground = H(hex), Margin = new Thickness(0, 0, 0, 7) });
                        foreach (var it in items) AddKeyVal(cardSp, it.Key, it.Val, H("#E6EEFF"));
                    };
                    addSec("🧠 CPU-Z — İşlemci Detayları", "#00D8FF", sp.CpuSpecs);
                    addSec("🎮 GPU-Z — Ekran Kartı & VRAM Detayları", "#00E68A", sp.GpuSpecs);
                    addSec("🧩 Anakart & BIOS Bilgileri", "#C48BFF", sp.MoboSpecs);
                    addSec("⚡ Bellek (RAM) Modülleri & Slotlar", "#FFB800", sp.RamSpecs);
                    addSec("💾 Depolama (NVMe / SSD / HDD)", "#7DD3FC", sp.DiskSpecs);
                }));
            });
        }

        private void RegisterForegroundRawInput()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;
                HwndSource src = HwndSource.FromHwnd(hwnd);
                if (src != null) src.AddHook(WndProc);
                uint sz = (uint)Marshal.SizeOf(typeof(Native.RAWINPUTDEVICE));
                // Foreground-only (dwFlags=0) for BOTH Mouse & Keyboard so 8000 Hz mice NEVER flood the background WPF queue or freeze the UI!
                Native.RAWINPUTDEVICE[] mDev = { new Native.RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x02, dwFlags = 0, hwndTarget = hwnd } };
                Native.RAWINPUTDEVICE[] kDev = { new Native.RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x06, dwFlags = 0, hwndTarget = hwnd } };
                bool okM = Native.RegisterRawInputDevices(mDev, 1, sz);
                bool okK = Native.RegisterRawInputDevices(kDev, 1, sz);
                RawInputRegistered = okM || okK;
            }
            catch { }
        }

        private void RecordMousePacket(long now)
        {
            MousePacketTicks.Enqueue(now);
            long cutoff = now - (Stopwatch.Frequency / 4);
            while (MousePacketTicks.Count > 0 && MousePacketTicks.Peek() < cutoff)
                MousePacketTicks.Dequeue();

            if (MousePacketTicks.Count >= 3)
            {
                double spanSec = (now - MousePacketTicks.Peek()) / (double)Stopwatch.Frequency;
                if (spanSec >= 0.02)
                {
                    CurMouseHz = (MousePacketTicks.Count - 1) / spanSec;
                    CurMouseMs = 1000.0 / CurMouseHz;
                    if (CurMouseHz > PeakMouseHz) PeakMouseHz = CurMouseHz;
                    if (CurMouseMs < MinMouseMs) MinMouseMs = CurMouseMs;
                }
            }
            LastMouseTick = now;
        }

        private void RecordKeyEvent(long now, ushort vkey, bool isUp)
        {
            if (LastKbTick != 0)
            {
                double dt = (now - LastKbTick) * TicksToMs;
                if (dt >= 0.1 && dt < 1500.0)
                {
                    CurKbHz = 1000.0 / dt;
                    if (CurKbHz > PeakKbHz) PeakKbHz = CurKbHz;
                }
            }
            LastKbTick = now;

            string kName = ((WinForms.Keys)vkey).ToString();
            if (!isUp)
            {
                if (LastKbVk != vkey)
                {
                    LastKeyName = kName;
                    LastKbDownTick = now;
                    if (LastKbReleaseTick != 0 && LastReleasedVk != vkey)
                    {
                        double sw = (now - LastKbReleaseTick) * TicksToMs;
                        if (sw > 0 && sw < 2000)
                        {
                            LastSwitchMs = sw;
                            LastSwitchDesc = string.Format("{0}→{1}: {2:0.0} ms", ((WinForms.Keys)LastReleasedVk), kName, sw);
                            PushFeed("Geçiş " + LastSwitchDesc);
                        }
                    }
                    LastKbVk = vkey;
                }
            }
            else
            {
                if (LastKbDownTick != 0 && LastKbVk == vkey)
                {
                    LastHoldMs = (now - LastKbDownTick) * TicksToMs;
                    PushFeed(string.Format("Tuş {0} • Basılı: {1:0.0} ms", kName, LastHoldMs));
                }
                LastKbReleaseTick = now;
                LastReleasedVk = vkey;
                if (LastKbVk == vkey) LastKbVk = 0;
            }
        }

        private void PushFeed(string line)
        {
            EventFeed.Enqueue(line);
            while (EventFeed.Count > 7) EventFeed.Dequeue();
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // 8-way frameless window resizing (edges & corners)
            if (msg == 0x0084 /*WM_NCHITTEST*/)
            {
                int sx = (short)(lParam.ToInt64() & 0xFFFF);
                int sy = (short)((lParam.ToInt64() >> 16) & 0xFFFF);
                System.Windows.Point pt = PointFromScreen(new System.Windows.Point(sx, sy));
                const double edge = 8.0;
                bool left = pt.X <= edge;
                bool right = pt.X >= ActualWidth - edge;
                bool top = pt.Y <= edge;
                bool bottom = pt.Y >= ActualHeight - edge;

                if (top && left) { handled = true; return new IntPtr(13); }       // HTTOPLEFT
                if (top && right) { handled = true; return new IntPtr(14); }      // HTTOPRIGHT
                if (bottom && left) { handled = true; return new IntPtr(16); }    // HTBOTTOMLEFT
                if (bottom && right) { handled = true; return new IntPtr(17); }   // HTBOTTOMRIGHT
                if (left) { handled = true; return new IntPtr(10); }              // HTLEFT
                if (right) { handled = true; return new IntPtr(11); }             // HTRIGHT
                if (top) { handled = true; return new IntPtr(12); }               // HTTOP
                if (bottom) { handled = true; return new IntPtr(15); }            // HTBOTTOM
            }

            if (msg == Native.WM_HOTKEY)
            {
                int hkId = wParam.ToInt32();
                if (hkId == 9001) TriggerScreenshotUi(false);
                else if (hkId == 9002) ToggleLiveRecordingUi();
                else if (hkId == 9003) SaveInstantReplayUi();
                else if (hkId == 9004) ToggleHudOverlay();
                handled = true;
                return IntPtr.Zero;
            }

            // Live USB Plug & Play hardware watcher (auto-adapts Keyboard/Mouse/Headset/Devices tabs!)
            if (msg == 0x0219 /*WM_DEVICECHANGE*/ && ((int)wParam == 0x0007 || (int)wParam == 0x8000 || (int)wParam == 0x8004))
            {
                long now = Stopwatch.GetTimestamp();
                if (LastDeviceChangeTick == 0 || (now - LastDeviceChangeTick) * TicksToMs > 1800.0)
                {
                    LastDeviceChangeTick = now;
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        ShowQuickToast("🔌 USB Donanım Algılandı — Sekmeler Uyarlandı ✓");
                        foreach (Action cb in OnUsbHardwareChangedCallbacks) { try { cb(); } catch { } }
                    }));
                }
            }

            if (msg == Native.WM_INPUT)
            {
                // ZERO-ALLOCATION fast path (handles 8000 Hz mice with <0.5us per packet & ZERO UI freeze!)
                uint sz = 128;
                uint hdrSz = (uint)(IntPtr.Size == 8 ? 24 : 16);
                uint got = Native.GetRawInputData(lParam, Native.RID_INPUT, RawInputBuf, ref sz, hdrSz);
                if (got >= hdrSz + 16 && got != unchecked((uint)-1))
                {
                    long now = Stopwatch.GetTimestamp();
                    int dwType = Marshal.ReadInt32(RawInputBuf, 0);
                    int dOff = (int)hdrSz;

                    if (dwType == (int)Native.RIM_TYPEMOUSE)
                    {
                        int btnFlags = Marshal.ReadInt16(RawInputBuf, dOff + 4) & 0xFFFF;
                        int lastX = Marshal.ReadInt32(RawInputBuf, dOff + 12);
                        int lastY = Marshal.ReadInt32(RawInputBuf, dOff + 16);

                        if (lastX != 0 || lastY != 0)
                        {
                            LastRawMouseTick = now;
                            RecordMousePacket(now);
                        }
                        if ((btnFlags & 0x0001) != 0 || (btnFlags & 0x0004) != 0)
                        {
                            string bName = (btnFlags & 0x0001) != 0 ? "Sol Tık" : "Sağ Tık";
                            if (LastClickTick != 0) LastClickMs = (now - LastClickTick) * TicksToMs;
                            LastClickTick = now;
                            PushFeed(string.Format("Mouse {0} • {1:0.00} ms ({2:0} Hz)", bName, CurMouseMs, CurMouseHz));
                        }
                    }
                    else if (dwType == (int)Native.RIM_TYPEKEYBOARD)
                    {
                        ushort flags = (ushort)Marshal.ReadInt16(RawInputBuf, dOff + 2);
                        ushort vkey  = (ushort)Marshal.ReadInt16(RawInputBuf, dOff + 6);
                        LastRawKbTick = now;
                        RecordKeyEvent(now, vkey, (flags & 0x01) != 0);
                    }
                }
            }
            return IntPtr.Zero;
        }

        private void RefreshReactionTab()
        {
            long now = Stopwatch.GetTimestamp();
            if (LastMouseTick != 0 && (now - LastMouseTick) * TicksToMs > 1500.0)
            {
                CurMouseHz = 0;
                MousePacketTicks.Clear();
            }
            if (LastKbTick != 0 && (now - LastKbTick) * TicksToMs > 2000.0)
            {
                CurKbHz = 0;
            }

            // Pull true active-motion inter-packet Hz from dedicated 8000 Hz GlobalRawInputMonitor!
            double gMsHz, gMsMs, gMsPeak, gKbHz, gKbMs, gKbPeak;
            bool gMsAct, gKbAct;
            GlobalRawInputMonitor.GetLiveStats(out gMsHz, out gMsMs, out gMsPeak, out gMsAct, out gKbHz, out gKbMs, out gKbPeak, out gKbAct);

            double liveMsHz = gMsHz > 0 ? gMsHz : CurMouseHz;
            double liveMsMs = liveMsHz > 0 ? (1000.0 / liveMsHz) : 0;
            if (gMsPeak > PeakMouseHz) PeakMouseHz = gMsPeak;
            if (liveMsMs > 0 && liveMsMs < MinMouseMs) MinMouseMs = liveMsMs;

            // Keyboard: show LIVE instant Hz while typing (from GlobalRawInputMonitor or foreground CurKbHz)!
            double liveKbHz = gKbAct && gKbHz > 0 ? gKbHz : CurKbHz;
            if (gKbPeak > PeakKbHz) PeakKbHz = gKbPeak;
            if (liveKbHz > PeakKbHz) PeakKbHz = liveKbHz;

            if (HudWin != null && HudWin.IsVisible)
            {
                HudWin.MouseHz = liveMsHz;
                HudWin.MouseMs = liveMsMs;
                HudWin.PeakMouseHz = PeakMouseHz;
                HudWin.HwMouseHz = HwMsHz;
                HudWin.HwKbHz = HwKbHz;
                HudWin.MouseMovingBg = gMsAct || (LastBgMouseMoveTick != 0 && (now - LastBgMouseMoveTick) * TicksToMs < 400.0);
                HudWin.KbHz = gKbAct ? liveKbHz : 0;
                HudWin.KbMs = (gKbAct && liveKbHz > 0) ? (1000.0 / liveKbHz) : 0;
                HudWin.PeakKbHz = PeakKbHz;
            }

            if ((ActiveTab != 3 && ActiveTab != 4) || !IsVisible) return;

            if (liveMsHz > 0)
                LblMsHz.Text = string.Format("{0:0} Hz", liveMsHz);
            else if (HwMsHz > 0)
                LblMsHz.Text = string.Format("{0} Hz (Hazır)", HwMsHz);
            else if (PeakMouseHz > 0)
                LblMsHz.Text = string.Format("{0:0} Hz (Son)", PeakMouseHz);
            else
                LblMsHz.Text = "Hareket ettir...";

            LblMsMeta.Text = string.Format("Anlık: {0} ms  •  Zirve: {1:0} Hz\nEn Hızlı: {2} ms  •  Tık: {3} ms  (Çip: {4} Hz)",
                liveMsHz > 0 ? liveMsMs.ToString("0.00") : (HwMsHz > 0 ? (1000.0 / HwMsHz).ToString("0.00") : "--"),
                PeakMouseHz,
                MinMouseMs < 900 ? MinMouseMs.ToString("0.00") : "--",
                LastClickMs > 0 ? LastClickMs.ToString("0.0") : "--",
                HwMsHz > 0 ? HwMsHz.ToString() : "-");

            if (liveKbHz > 0)
                LblKbHz.Text = string.Format("{0:0} Hz", liveKbHz);
            else if (HwKbHz > 0)
                LblKbHz.Text = string.Format("{0} Hz (Hazır)", HwKbHz);
            else if (PeakKbHz > 0)
                LblKbHz.Text = string.Format("{0:0} Hz (Son)", PeakKbHz);
            else
                LblKbHz.Text = "Tuşa bas...";

            LblKbMeta.Text = string.Format("Son Tuş: {0} ({1} ms)  •  Zirve: {2:0} Hz\nGeçiş: {3}  (Çip: {4} Hz)",
                LastKeyName,
                LastHoldMs > 0 ? LastHoldMs.ToString("0.0") : "--",
                PeakKbHz,
                LastSwitchDesc,
                HwKbHz > 0 ? HwKbHz.ToString() : "-");

            if (EventFeed.Count > 0) LblEventLog.Text = string.Join("\n", EventFeed.ToArray());
        }

        private void SetupTray()
        {
            WinForms.ContextMenuStrip m = new WinForms.ContextMenuStrip();
            MiSummary = new WinForms.ToolStripMenuItem("Yükleniyor...") { Enabled = false };
            MiBatts = new WinForms.ToolStripMenuItem("Piller...") { Enabled = false };
            m.Items.Add(MiSummary);
            m.Items.Add(MiBatts);
            m.Items.Add(new WinForms.ToolStripSeparator());
            m.Items.Add(new WinForms.ToolStripMenuItem("Göster / Gizle", null, (s, e) => ToggleWindow()));
            m.Items.Add(new WinForms.ToolStripMenuItem("Tüm Fanlar: Otomatik", null, (s, e) => Engine.SetAllFansAuto()));
            m.Items.Add(new WinForms.ToolStripSeparator());
            m.Items.Add(new WinForms.ToolStripMenuItem("Çıkış", null, (s, e) =>
            {
                Running = false;
                try { ScreenRecorder.ShutdownAll(); } catch { }
                try { DailyTools.ToggleKeepAwake(false); } catch { }
                if (SystemOptimizer.LowLatencyActive) SystemOptimizer.RestoreDefaultLatency();
                if (FpsBooster.IsBoostActive) FpsBooster.RestoreNormal();
                Engine.Close();
                try { GlobalRawInputMonitor.Stop(); } catch { }
                Tray.Visible = false;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    try { if (HudWin != null) HudWin.Close(); } catch { }
                    try
                    {
                        IntPtr hwnd = new WindowInteropHelper(this).Handle;
                        Native.UnregisterHotKey(hwnd, 9001);
                        Native.UnregisterHotKey(hwnd, 9002);
                        Native.UnregisterHotKey(hwnd, 9003);
                    }
                    catch { }
                    Application.Current.Shutdown();
                }));
            }));

            System.Drawing.Icon initIcon = null;
            try
            {
                string icoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
                if (File.Exists(icoPath)) initIcon = new System.Drawing.Icon(icoPath, 32, 32);
                else initIcon = System.Drawing.Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName);
            }
            catch { }
            if (initIcon == null) initIcon = System.Drawing.SystemIcons.Application;

            Tray = new WinForms.NotifyIcon { Icon = initIcon, ContextMenuStrip = m, Text = "Mehnex FPS Boost Center", Visible = true };
            Tray.MouseClick += (s, e) => { if (e.Button == WinForms.MouseButtons.Left) ToggleWindow(); };
            Tray.DoubleClick += (s, e) => ToggleWindow();
        }

        private void ToggleWindow()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (IsVisible) { Hide(); if (LiveInputTimer != null) LiveInputTimer.Stop(); }
                else { Show(); Activate(); if ((ActiveTab == 3 || ActiveTab == 4) && LiveInputTimer != null) LiveInputTimer.Start(); }
            }));
        }

        private void StartPollLoop()
        {
            Thread t = new Thread(() =>
            {
                bool first = true;
                while (Running)
                {
                    try
                    {
                        bool uiOrHudVisible = IsVisible || (HudWin != null && HudWin.IsVisible);
                        // Zero-overhead Game Mode: if a game is running and both main window & HUD are hidden, skip heavy SMBus/SMART/WMI polling so DPC latency stays 0!
                        if (first || uiOrHudVisible || AutoBoostedGame == null)
                        {
                            Snapshot snap = Engine.Sample(first);
                            if (first) first = false;
                            if (uiOrHudVisible && !RenderPending)
                            {
                                RenderPending = true;
                                Dispatcher.BeginInvoke(new Action(() =>
                                {
                                    try { Render(snap); }
                                    finally { RenderPending = false; }
                                }));
                            }
                        }

                        // Automatic 75+ Game Profile Watcher (ON by default! Applies High Priority, RAM Purge, X3D CCD0, Bg Throttle & Game EQ on launch!)
                        if (AutoGameBoostEnabled)
                        {
                            int gPid; string gExe;
                            GameAutoProfile prof = GameAutoProfileEngine.DetectRunningGame(out gPid, out gExe);
                            if (prof != null && AutoBoostedGame != prof.DisplayName)
                            {
                                AutoBoostedGame = prof.DisplayName;
                                string summary = GameAutoProfileEngine.ApplyPerGameAutoProfile(prof, gPid, gExe);
                                Dispatcher.BeginInvoke(new Action(() =>
                                {
                                    ApplyNamedEqPreset(prof.EqPreset);
                                    if (CmbGameEq != null) CmbGameEq.SelectedItem = prof.EqPreset;
                                    if (LblFpsStatus != null) { LblFpsStatus.Text = "⚡ OTO PROFİL (" + prof.DisplayName + ")"; LblFpsStatus.Foreground = H("#10E88A"); }
                                    if (LblFpsLog != null) LblFpsLog.Text = summary + "\n✓ Özel Ses EQ: " + prof.EqPreset;
                                    if (LblAutoGameBanner != null) { LblAutoGameBanner.Text = summary; LblAutoGameBanner.Foreground = H("#10E88A"); }
                                    ShowQuickToast("🎮 " + prof.DisplayName + " Profili Otomatik Açıldı!");
                                }));
                            }
                            else if (prof == null && AutoBoostedGame != null)
                            {
                                AutoBoostedGame = null;
                                string restMsg = GameAutoProfileEngine.RestoreAfterGameExit();
                                Dispatcher.BeginInvoke(new Action(() =>
                                {
                                    if (LblFpsStatus != null) { LblFpsStatus.Text = "NORMAL MOD (Oyun Kapandı)"; LblFpsStatus.Foreground = H("#8F9DB8"); }
                                    if (LblFpsLog != null) LblFpsLog.Text = restMsg;
                                    if (LblAutoGameBanner != null) { LblAutoGameBanner.Text = "Bekleniyor (" + GameAutoProfileEngine.TotalSupportedGameCount + " oyun destekli) — Oyun açılınca profil otomatik devreye girer."; LblAutoGameBanner.Foreground = H("#94A3B8"); }
                                }));
                            }
                        }
                    }
                    catch { }
                    // Fast 500ms refresh while viewing Fans tab (zero perceived lag), 1500ms on other tabs
                    int steps = (ActiveTab == 1 && IsVisible) ? 5 : 15;
                    for (int i = 0; i < steps && Running; i++)
                        Thread.Sleep(100);
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private static MediaBrush TempColor(double t)
        {
            if (t <= 0) return H("#7A88A8");
            if (t >= 80) return H("#FF335C");
            if (t >= 65) return H("#FFB800");
            return H("#00E68A");
        }

        private void Render(Snapshot s)
        {
            LastSnapshot = s;
            if (HudWin != null && HudWin.IsVisible) HudWin.PushSnapshot(s);
            // Single Tray Icon (always updated; heavy WPF controls only updated when visible!)
            if (s.HwKbHz > 0) HwKbHz = s.HwKbHz;
            if (s.HwMsHz > 0 && s.HwMsHz != HwMsHz)
            {
                HwMsHz = s.HwMsHz;
                if (CmbMsHz != null)
                {
                    string targetHz = HwMsHz + " Hz";
                    for (int i = 0; i < CmbMsHz.Items.Count; i++)
                        if (string.Equals(CmbMsHz.Items[i].ToString(), targetHz, StringComparison.OrdinalIgnoreCase))
                        { CmbMsHz.SelectedIndex = i; break; }
                }
            }
            UpdateTray(s);
            if (!IsVisible) return;

            // Dynamically detect REAL connected Mouse, Keyboard & Headset on ANY PC (strict category separation!)
            BatteryEntry mouseEnt = null, kbEnt = null, hsEnt = null;
            foreach (var b in s.Batteries)
            {
                string nmLow = (b.Name ?? "").ToLowerInvariant();
                string tpLow = (b.Type ?? "").ToLowerInvariant();
                if (tpLow.Contains("laptop")) continue;

                bool isHeadset = tpLow.Contains("kulaklık") || tpLow.Contains("hoparlör") || tpLow.Contains("ses")
                    || nmLow.Contains("headset") || nmLow.Contains("headphone") || nmLow.Contains("kulaklık")
                    || nmLow.Contains("cloud") || nmLow.Contains("arctis") || nmLow.Contains("kraken")
                    || nmLow.Contains("blackshark") || nmLow.Contains("fuxi") || nmLow.Contains("havit")
                    || nmLow.Contains("quantum") || nmLow.Contains("aula") || nmLow.Contains("audio") || nmLow.Contains("speakers");

                bool isKb = !isHeadset && (tpLow.Contains("klavye") || nmLow.Contains("keyboard") || nmLow.Contains("klavye")
                    || nmLow.Contains("tirus") || nmLow.Contains("he80") || nmLow.Contains("mad68") || nmLow.Contains("wooting")
                    || nmLow.Contains("keychron") || nmLow.Contains("akko") || nmLow.Contains("apex") || nmLow.Contains("huntsman")
                    || nmLow.Contains("blackwidow") || nmLow.Contains("alloy") || nmLow.Contains("f75") || nmLow.Contains("f99"));

                bool isMouse = !isHeadset && !isKb && (tpLow.Contains("mouse") || nmLow.Contains("mouse") || nmLow.Contains("fare")
                    || nmLow.Contains("flow pro") || nmLow.Contains("superlight") || nmLow.Contains("viper")
                    || nmLow.Contains("deathadder") || nmLow.Contains("basilisk") || nmLow.Contains("aerox")
                    || nmLow.Contains("g pro") || nmLow.Contains("g502") || nmLow.Contains("g305") || nmLow.Contains("atk") || nmLow.Contains("vxe"));

                if (isHeadset && (hsEnt == null || (b.Percent >= 0 && hsEnt.Percent < 0))) hsEnt = b;
                else if (isKb && (kbEnt == null || (b.Percent >= 0 && kbEnt.Percent < 0))) kbEnt = b;
                else if (isMouse && (mouseEnt == null || (b.Percent >= 0 && mouseEnt.Percent < 0))) mouseEnt = b;
            }

            // Update Klavye Summary Card (Tab 3 — only when Tab 3 is active!)
            if (ActiveTab == 3 && LblKbDeviceHeader != null)
            {
                LblKbDeviceHeader.Text = kbEnt != null ? ("⌨ " + kbEnt.Name) : "⌨ Bağlı Klavye";
                if (kbEnt != null && kbEnt.Online && kbEnt.Percent >= 0)
                {
                    LblKbBattVal.Text = "%" + kbEnt.Percent + (kbEnt.Charging ? " ⚡" : "");
                    LblKbBattVal.Foreground = kbEnt.Charging ? H("#00D8FF") : (kbEnt.Percent <= 20 ? H("#FF335C") : H("#00E68A"));
                    BarKbBatt.Value = kbEnt.Percent; BarKbBatt.Foreground = LblKbBattVal.Foreground; BarKbBatt.Visibility = Visibility.Visible;
                }
                else
                {
                    LblKbBattVal.Text = kbEnt != null ? "Bağlı" : "USB";
                    LblKbBattVal.Foreground = H("#00D8FF");
                    BarKbBatt.Visibility = Visibility.Collapsed;
                }
                string kbHzStr = HwKbHz > 0 ? string.Format("{0} Hz ({1:0.000} ms)", HwKbHz, 1000.0 / HwKbHz) : "Standart HID";
                LblKbBattMeta.Text = string.Format("{0}  •  Donanım Tepkisi: {1}", kbEnt != null ? kbEnt.Type : "USB Klavye", kbHzStr);
                if (LblKbSwitchInfo != null) LblKbSwitchInfo.Text = "Switch: " + TirusRgbLibrary.DetectSwitchAndChipInfo(kbEnt != null ? kbEnt.Name : "");
            }
            if (LblKbCardTitle != null) LblKbCardTitle.Text = kbEnt != null ? ("Canlı Tepki — " + kbEnt.Name) : "Canlı Klavye Tepkime Ölçer (Tuşlara Bas)";

            // Update Mouse Summary Card (Tab 4 — only when Tab 4 is active!)
            if (ActiveTab == 4 && LblMouseTabDevice != null)
            {
                LblMouseTabDevice.Text = mouseEnt != null ? ("🖱 " + mouseEnt.Name) : "🖱 Bağlı Mouse";
                string msHzStr = HwMsHz > 0 ? string.Format("{0} Hz ({1:0.000} ms)", HwMsHz, 1000.0 / HwMsHz) : "Canlı Ölçüm";
                if (mouseEnt != null && mouseEnt.Online && mouseEnt.Percent >= 0)
                {
                    MediaBrush mc = mouseEnt.Charging ? H("#00D8FF") : (mouseEnt.Percent <= 20 ? H("#FF335C") : (mouseEnt.Percent < 50 ? H("#FFB800") : H("#00E68A")));
                    LblMsBattVal.Text = "%" + mouseEnt.Percent + (mouseEnt.Charging ? " ⚡" : "");
                    LblMsBattVal.Foreground = mc;
                    BarMsBatt.Value = mouseEnt.Percent; BarMsBatt.Foreground = mc; BarMsBatt.Visibility = Visibility.Visible;
                    double fullHrs = HwMsHz >= 8000 ? 20.0 : (HwMsHz >= 4000 ? 32.0 : (HwMsHz >= 2000 ? 50.0 : 80.0));
                    string volt = mouseEnt.Mv > 0 ? string.Format(" • {0:0.00}V", mouseEnt.Mv / 1000.0) : "";
                    string eta = mouseEnt.Charging
                        ? ("⚡ Şarj Oluyor • Tam şarja: ~" + FormatDuration((int)Math.Round(((100 - mouseEnt.Percent) / 100.0) * 120.0)))
                        : ("Kalan Kullanım: ~" + FormatDuration((int)Math.Round((mouseEnt.Percent / 100.0) * fullHrs * 60.0)));
                    LblMsBattMeta.Text = string.Format("{0}{1}  •  Çip: {2}\n{3}", mouseEnt.Type, volt, msHzStr, eta);
                }
                else
                {
                    LblMsBattVal.Text = mouseEnt != null ? "Bağlı" : "USB";
                    LblMsBattVal.Foreground = H("#00D8FF");
                    BarMsBatt.Visibility = Visibility.Collapsed;
                    LblMsBattMeta.Text = string.Format("{0}  •  Çip: {1}", mouseEnt != null ? mouseEnt.Type : "USB / Kablosuz Mouse", msHzStr);
                }
            }
            if (LblMsCardTitle != null) LblMsCardTitle.Text = mouseEnt != null ? ("Canlı Tepki — " + mouseEnt.Name) : "Canlı Mouse Tepki Ölçer (Fareyi Oynat)";

            // Update Kulaklık Summary Card (Tab 5 — only when Tab 5 is active!)
            if (ActiveTab == 5 && LblHsDeviceHeader != null)
            {
                string activeOutName = (OutEndpoints.Count > 0 && CmbOutDev != null && CmbOutDev.SelectedIndex >= 0 && CmbOutDev.SelectedIndex < OutEndpoints.Count)
                    ? OutEndpoints[CmbOutDev.SelectedIndex].Name : "";
                string hsName = (hsEnt != null && !string.IsNullOrEmpty(hsEnt.Name)) ? hsEnt.Name : (!string.IsNullOrEmpty(activeOutName) ? activeOutName : "Bağlı Kulaklık / Ses");
                LblHsDeviceHeader.Text = "🎧 " + hsName;
                if (hsEnt != null && hsEnt.Online && hsEnt.Percent >= 0)
                {
                    MediaBrush hc = hsEnt.Charging ? H("#00D8FF") : (hsEnt.Percent <= 20 ? H("#FF335C") : (hsEnt.Percent < 50 ? H("#FFB800") : H("#00E68A")));
                    LblHsBattVal.Text = "%" + hsEnt.Percent + (hsEnt.Charging ? " ⚡" : "");
                    LblHsBattVal.Foreground = hc;
                    BarHsBatt.Value = hsEnt.Percent; BarHsBatt.Foreground = hc; BarHsBatt.Visibility = Visibility.Visible;
                    string volt = hsEnt.Mv > 0 ? string.Format(" • {0:0.00}V", hsEnt.Mv / 1000.0) : "";
                    string eta = hsEnt.Charging
                        ? ("⚡ Şarj Oluyor • Tam şarja: ~" + FormatDuration((int)Math.Round(((100 - hsEnt.Percent) / 100.0) * 270.0)))
                        : ("Kalan Kullanım: ~" + FormatDuration((int)Math.Round((hsEnt.Percent / 100.0) * 80.0 * 60.0)));
                    LblHsBattMeta.Text = string.Format("{0}{1}\n{2}", hsEnt.Type, volt, eta);
                }
                else
                {
                    LblHsBattVal.Text = "Bağlı";
                    LblHsBattVal.Foreground = H("#00D8FF");
                    BarHsBatt.Visibility = Visibility.Collapsed;
                    LblHsBattMeta.Text = hsEnt != null ? hsEnt.Type : "Aktif Windows Ses Çıkışı (Ses ve 10-Bant EQ hazır)";
                }
            }

            // Update Connected Monitors (Tab 2 — dirty-checked + zero memory leak!)
            if (ActiveTab == 2 && PanelMonitors != null)
            {
                StringBuilder mSig = new StringBuilder();
                foreach (var mon in s.Monitors)
                    mSig.Append(mon.Name).Append('|').Append(mon.Width).Append('x').Append(mon.Height).Append('@').Append(mon.RefreshHz).Append('|').Append(mon.IsPrimary).Append(';');
                string curMonSig = mSig.ToString();
                if (curMonSig != LastMonSignature)
                {
                    LastMonSignature = curMonSig;
                    PanelMonitors.Children.Clear();
                    if (s.Monitors.Count == 0)
                    {
                        PanelMonitors.Children.Add(new TextBlock { Text = "Monitör bilgisi okunamadı.", FontSize = 11.5, Foreground = H("#7A88A8"), Margin = new Thickness(4) });
                    }
                    foreach (var mon in s.Monitors)
                    {
                        StackPanel msp;
                        PanelMonitors.Children.Add(MakeTransientCard(out msp));
                        DockPanel mdp = new DockPanel();
                        TextBlock mhz = new TextBlock { Text = mon.RefreshHz + " Hz", FontSize = 16, FontWeight = FontWeights.ExtraBold, Foreground = mon.RefreshHz >= 120 ? H("#00E68A") : H("#00D8FF") };
                        DockPanel.SetDock(mhz, Dock.Right);
                        mdp.Children.Add(mhz);
                        mdp.Children.Add(new TextBlock { Text = mon.Name + (mon.IsPrimary ? "  (Ana Ekran)" : ""), FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = H("#E6EEFF"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0) });
                        msp.Children.Add(mdp);
                        double frameMs = mon.RefreshHz > 0 ? (1000.0 / mon.RefreshHz) : 16.6;
                        string orient = mon.IsPortrait ? "Dikey" : "Yatay";
                        string pnp = !string.IsNullOrEmpty(mon.PnpId) ? (" • " + mon.PnpId) : "";
                        msp.Children.Add(new TextBlock
                        {
                            Text = string.Format("Çözünürlük: {0} × {1} px ({2})  •  Kare: {3:0.0} ms  •  {4}-bit{5}", mon.Width, mon.Height, orient, frameMs, mon.BitsPerPixel, pnp),
                            FontSize = 11, Foreground = H("#9AA8C4"), Margin = new Thickness(0, 3, 0, 0)
                        });
                    }
                }
            }

            if (LblSensorSrcBanner != null) LblSensorSrcBanner.Text = "Canlı Sensör Kaynağı: " + s.SensorSource;

            // Update Sidebar Mini Telemetry Pill & Boost Center Circular Gauges
            if (LblSideMiniStats != null)
            {
                double rPct = (s.RamUsed / Math.Max(1, s.RamTotal)) * 100.0;
                double gMsHz, gMsMs, gMsPeak, gKbHz, gKbMs, gKbPeak;
                bool gMsAct, gKbAct;
                GlobalRawInputMonitor.GetLiveStats(out gMsHz, out gMsMs, out gMsPeak, out gMsAct, out gKbHz, out gKbMs, out gKbPeak, out gKbAct);
                double dispMsHz = gMsHz > 0 ? gMsHz : (CurMouseHz > 0 ? CurMouseHz : (gMsPeak > 0 ? gMsPeak : (HwMsHz > 0 ? HwMsHz : PeakMouseHz)));
                LblSideMiniStats.Text = string.Format("CPU: {0}°  •  GPU: {1}°\nRAM: %{2:0}  •  M: {3}",
                    s.CpuTemp > 0 ? Math.Round(s.CpuTemp).ToString() : "--",
                    Math.Round(s.GpuTemp), rPct, dispMsHz > 0 ? (Math.Round(dispMsHz) + "Hz") : "--");

                if (ActiveTab == 14 && LblGaugeCpuPct != null)
                {
                    LblGaugeCpuPct.Text = string.Format("%{0:0}", s.CpuLoad);
                    LblGaugeCpuMeta.Text = s.CpuPower > 0
                        ? string.Format("{0}°C  •  {1:0}W  •  {2}", s.CpuTemp > 0 ? Math.Round(s.CpuTemp).ToString() : "--", s.CpuPower, s.CpuName)
                        : string.Format("{0}°C  •  {1}", s.CpuTemp > 0 ? Math.Round(s.CpuTemp).ToString() : "--", s.CpuName);
                    UpdateGaugeArc(ArcCpu, s.CpuLoad, s.CpuLoad >= 85 ? "#FF3B5C" : "#00E5FF");

                    LblGaugeRamPct.Text = string.Format("%{0:0}", rPct);
                    LblGaugeRamMeta.Text = string.Format("{0:0.0} / {1:0.0} GB", s.RamUsed, s.RamTotal);
                    UpdateGaugeArc(ArcRam, rPct, rPct >= 80 ? "#FFB800" : "#C48BFF");

                    LblGaugeGpuPct.Text = string.Format("%{0:0}", s.GpuLoad);
                    LblGaugeGpuMeta.Text = string.Format("{0}°C  •  {1:0}W", Math.Round(s.GpuTemp), s.GpuPower);
                    UpdateGaugeArc(ArcGpu, s.GpuLoad, s.GpuTemp >= 80 ? "#FF3B5C" : "#10E88A");
                }
            }

            // Tab 0 (Isı & Sensörler): only update heavy sparklines, mobo & disks when Tab 0 is active!
            if (s.CpuTemp > 0)
            {
                CpuTempHistory.Enqueue(s.CpuTemp);
                while (CpuTempHistory.Count > 45) CpuTempHistory.Dequeue();
            }
            if (s.GpuTemp > 0)
            {
                GpuTempHistory.Enqueue(s.GpuTemp);
                while (GpuTempHistory.Count > 45) GpuTempHistory.Dequeue();
            }

            if (ActiveTab == 0)
            {
                // Dynamic Hardware Titles (Universal for ANY PC!)
                LblCpuTitle.Text = s.CpuName;
                LblGpuTitle.Text = s.GpuName;
                LblRamTitle.Text = string.Format("Bellek ({0:0} GB RAM)", Math.Ceiling(s.RamTotal));
                LblMoboTitle.Text = s.MoboName;

                // CPU (Temp + Usage % + Clock + Power + Per-Core Clocks + Live Sparkline)
                LblCpuVal.Text = s.CpuTemp > 0 ? (s.CpuTemp.ToString("0.0") + "°C") : "--°C";
                LblCpuVal.Foreground = s.CpuTemp > 0 ? TempColor(s.CpuTemp) : H("#00E5FF");
                LblCpuMeta.Text = string.Format("Yük: %{0:0.0}  •  Saat: {1}  •  Güç: {2}",
                    s.CpuLoad,
                    s.CpuClockMhz > 0 ? (Math.Round(s.CpuClockMhz) + " MHz") : "--",
                    s.CpuPower > 0 ? (s.CpuPower.ToString("0.0") + "W") : "--");
                if (LblCpuCores != null)
                    LblCpuCores.Text = s.CpuCoreClocks.Count > 0 ? ("Çekirdekler: " + string.Join("  ", s.CpuCoreClocks.ToArray())) : "";
                BarCpu.Value = Math.Min(100, s.CpuLoad);
                if (s.CpuTemp > 0) DrawSparkline(CpuSparkCanvas, CpuTempHistory, 25, 95, ThemeAccents[CurrentThemeIdx]);

                // GPU (Temp + Usage % + Clock + HotSpot + VRAM Used/Total + Power + Live Sparkline)
                LblGpuVal.Text = Math.Round(s.GpuTemp) + "°C";
                LblGpuVal.Foreground = TempColor(s.GpuTemp);
                string vramUsageStr = (s.GpuVramTotalMb > 0)
                    ? string.Format("  •  Bellek: {0:0.0}/{1:0.0} GB", s.GpuVramUsedMb / 1024.0, s.GpuVramTotalMb / 1024.0)
                    : "";
                LblGpuMeta.Text = string.Format("Yük: %{0:0}  •  {1}  •  HotSpot: {2}  •  VRAM: {3}{4}  •  {5}W",
                    s.GpuLoad,
                    s.GpuClockMhz > 0 ? (Math.Round(s.GpuClockMhz) + " MHz") : "--",
                    s.GpuHotSpot > 0 ? (Math.Round(s.GpuHotSpot) + "°C") : "-",
                    s.GpuMemTemp > 0 ? (Math.Round(s.GpuMemTemp) + "°C") : "-",
                    vramUsageStr,
                    Math.Round(s.GpuPower));
                BarGpu.Value = Math.Min(100, s.GpuLoad);
                BarGpu.Foreground = TempColor(s.GpuTemp);
                if (s.GpuTemp > 0) DrawSparkline(GpuSparkCanvas, GpuTempHistory, 25, 95, "#10E88A");

                // RAM (Temp + Usage % + GB — supports 1, 2, or 4 DIMMs cleanly!)
                double ramPct = (s.RamUsed / Math.Max(1, s.RamTotal)) * 100.0;
                double ramMaxT = -1;
                foreach (double rt in s.RamTemps) if (rt > ramMaxT) ramMaxT = rt;
                LblRamVal.Text = ramMaxT > 0 ? (ramMaxT.ToString("0.0") + "°C") : ("%" + Math.Round(ramPct));
                LblRamVal.Foreground = ramMaxT > 0 ? TempColor(ramMaxT) : H("#C48BFF");
                string dimmDetail = "";
                if (s.RamTemps.Count > 0)
                {
                    StringBuilder dsb = new StringBuilder("  •  ");
                    for (int i = 0; i < s.RamTemps.Count; i++) { if (i > 0) dsb.Append(" "); dsb.Append("D").Append(i + 1).Append(":").Append(s.RamTemps[i].ToString("0.0")).Append("°"); }
                    dimmDetail = dsb.ToString();
                }
                else dimmDetail = "  •  (RAM'de ısı sensörü yok)";
                LblRamMeta.Text = string.Format("Kullanım: %{0:0}  ({1} / {2} GB){3}", ramPct, s.RamUsed, s.RamTotal, dimmDetail);
                BarRam.Value = Math.Min(100, ramPct);

                // Mobo
                PanelMobo.Children.Clear();
                if (s.MoboTemps.Count == 0)
                    PanelMobo.Children.Add(new TextBlock { Text = "SuperIO sensörleri için PawnIO sürücüsü bekleniyor", FontSize = 11, Foreground = H("#6B7794") });
                else
                    foreach (var mt in s.MoboTemps) AddKeyVal(PanelMobo, mt.Name, mt.Temp + "°C", TempColor(mt.Temp));

                // Disks
                PanelDisks.Children.Clear();
                if (s.DiskTemps.Count == 0)
                    PanelDisks.Children.Add(new TextBlock { Text = "Disk ısı sensörü okunamadı (SMART / NVMe desteklenmiyor olabilir)", FontSize = 11, Foreground = H("#6B7794") });
                else
                    foreach (var d in s.DiskTemps) AddKeyVal(PanelDisks, d.Name, d.Temp + "°C", TempColor(d.Temp));
            }

            // Fans (rebuild controls only when fan list changes so sliders stay buttery smooth!)
            LblSuperIoNote.Visibility = s.HasSuperIo ? Visibility.Collapsed : Visibility.Visible;
            StringBuilder sig = new StringBuilder();
            foreach (var f in s.Fans) sig.Append(f.Id).Append(';');
            string curSig = sig.ToString();
            if (curSig != LastFanSignature)
            {
                LastFanSignature = curSig;
                PanelFans.Children.Clear();
                FanValLabels.Clear();
                FanSliders.Clear();
                if (s.Fans.Count == 0)
                {
                    PanelFans.Children.Add(new TextBlock { Text = "Fan sensörü bulunamadı. PawnIO servisinin kurulu olduğundan emin ol veya 'Tüm PWM Kanallarını Göster'i aç.", FontSize = 11.5, Foreground = H("#8F9DB8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) });
                }
                foreach (var f in s.Fans)
                {
                    StackPanel sp;
                    PanelFans.Children.Add(MinimalRow(out sp));
                    DockPanel dp = new DockPanel();
                    TextBlock valTb = new TextBlock { FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = H("#00D8FF") };
                    DockPanel.SetDock(valTb, Dock.Right);
                    dp.Children.Add(valTb);
                    dp.Children.Add(new TextBlock { Text = f.Name, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = H("#E6EEFF"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0) });
                    sp.Children.Add(dp);
                    FanValLabels[f.Id] = valTb;

                    if (f.Control != null)
                    {
                        DockPanel ctrlRow = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
                        string fid = f.Id;
                        Button bOto = new Button
                        {
                            Content = "Oto", Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(5, 0, 0, 0),
                            Background = H("#232B42"), Foreground = H("#CBD5E1"), BorderThickness = new Thickness(0), FontSize = 10.5, Cursor = Cursors.Hand
                        };
                        bOto.Click += (snd, ev) =>
                        {
                            Engine.SetFanAuto(fid);
                            TextBlock tbRef;
                            if (FanValLabels.TryGetValue(fid, out tbRef)) tbRef.Text = "Oto (BIOS / Sürücü)";
                        };
                        Button b100 = new Button
                        {
                            Content = "%100", Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(5, 0, 0, 0),
                            Background = H("#6B1830"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 10.5, Cursor = Cursors.Hand
                        };
                        b100.Click += (snd, ev) =>
                        {
                            Engine.SetFanPercentAsync(fid, 100f);
                            Slider sRef;
                            if (FanSliders.TryGetValue(fid, out sRef)) { UpdatingFanSliders = true; sRef.Value = 100; UpdatingFanSliders = false; }
                        };
                        Button b50 = new Button
                        {
                            Content = "%50", Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(5, 0, 0, 0),
                            Background = H("#1F2A44"), Foreground = H("#00E5FF"), BorderThickness = new Thickness(0), FontSize = 10.5, Cursor = Cursors.Hand
                        };
                        b50.Click += (snd, ev) =>
                        {
                            Engine.SetFanPercentAsync(fid, 50f);
                            Slider sRef;
                            if (FanSliders.TryGetValue(fid, out sRef)) { UpdatingFanSliders = true; sRef.Value = 50; UpdatingFanSliders = false; }
                        };

                        DockPanel.SetDock(bOto, Dock.Right);
                        DockPanel.SetDock(b100, Dock.Right);
                        DockPanel.SetDock(b50, Dock.Right);
                        ctrlRow.Children.Add(bOto);
                        ctrlRow.Children.Add(b100);
                        ctrlRow.Children.Add(b50);

                        // Safety floor: 30% minimum on manual sliders so exhaust/case fans stay above physical stall threshold (~28%)!
                        float initTarget;
                        double initVal = Engine.TryGetLockedTarget(fid, out initTarget) ? initTarget : f.Pct;
                        Slider sl = new Slider
                        {
                            Minimum = 30, Maximum = 100,
                            Value = Math.Max(30, Math.Min(100, initVal)),
                            TickFrequency = 5, IsSnapToTickEnabled = true,
                            IsMoveToPointEnabled = true,
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        sl.AddHandler(System.Windows.Controls.Primitives.Thumb.DragStartedEvent,
                            new System.Windows.Controls.Primitives.DragStartedEventHandler((snd, ev) => UserDraggingSlider = true));
                        sl.AddHandler(System.Windows.Controls.Primitives.Thumb.DragCompletedEvent,
                            new System.Windows.Controls.Primitives.DragCompletedEventHandler((snd, ev) =>
                            {
                                UserDraggingSlider = false;
                                float targetV = (float)Math.Round(sl.Value);
                                Engine.SetFanPercentAsync(fid, targetV);
                                TextBlock tbRef;
                                if (FanValLabels.TryGetValue(fid, out tbRef))
                                    tbRef.Text = string.Format("Kilitlendi  •  %{0:0} 🔒", targetV);
                            }));
                        sl.ValueChanged += (snd, ev) =>
                        {
                            if (UpdatingFanSliders) return;
                            float targetV = (float)Math.Round(sl.Value);
                            TextBlock tbRef;
                            if (UserDraggingSlider)
                            {
                                // While dragging, only preview % without spamming hardware PWM writes!
                                if (FanValLabels.TryGetValue(fid, out tbRef))
                                    tbRef.Text = string.Format("Seçilen  •  %{0:0}", targetV);
                                return;
                            }
                            // Single click on slider track: apply immediately (latest-wins, zero queue lag!)
                            Engine.SetFanPercentAsync(fid, targetV);
                            if (FanValLabels.TryGetValue(fid, out tbRef))
                                tbRef.Text = string.Format("Kilitlendi  •  %{0:0} 🔒", targetV);
                        };
                        ctrlRow.Children.Add(sl);
                        sp.Children.Add(ctrlRow);
                        FanSliders[f.Id] = sl;
                    }
                }
            }
            UpdatingFanSliders = true;
            try
            {
                foreach (var f in s.Fans)
                {
                    float lockedPct;
                    bool isLocked = Engine.TryGetLockedTarget(f.Id, out lockedPct);
                    TextBlock tb;
                    if (FanValLabels.TryGetValue(f.Id, out tb))
                    {
                        string rpmPart = f.Rpm > 0 ? (f.Rpm + " RPM") : "0 RPM";
                        if (isLocked)
                        {
                            if (f.Pct >= 0 && Math.Abs(f.Pct - lockedPct) >= 3)
                                tb.Text = string.Format("{0}  •  Gerçek %{1:0} → Hedef %{2:0} 🔒", rpmPart, f.Pct, lockedPct);
                            else
                                tb.Text = string.Format("{0}  •  %{1:0} 🔒", rpmPart, lockedPct);
                        }
                        else
                        {
                            tb.Text = rpmPart + (f.Pct >= 0 ? ("  •  %" + f.Pct + " (Oto)") : "");
                        }
                    }
                    Slider sl;
                    if (!UserDraggingSlider && FanSliders.TryGetValue(f.Id, out sl))
                    {
                        double dispPct = isLocked ? lockedPct : f.Pct;
                        if (dispPct >= 0)
                            sl.Value = Math.Max(sl.Minimum, Math.Min(sl.Maximum, dispPct));
                    }
                }
            }
            finally { UpdatingFanSliders = false; }

            // Batteries (Universal: Bluetooth, Laptop, 2.4GHz Dongles — only when Tab 2 is active + zero leak!)
            if (ActiveTab == 2)
            {
            StringBuilder bSig = new StringBuilder();
            foreach (var b in s.Batteries)
                bSig.Append(b.Name).Append('|').Append(b.Online).Append('|').Append(b.Percent).Append('|').Append(b.Charging).Append('|').Append(b.Mv).Append('|').Append(b.Type).Append(';');
            string newBattSig = bSig.ToString();
            if (newBattSig != LastBattSignature)
            {
                LastBattSignature = newBattSig;
                PanelBatts.Children.Clear();
                if (s.Batteries.Count == 0)
                {
                    PanelBatts.Children.Add(new TextBlock { Text = "Bağlı kablosuz / pilli cihaz bulunamadı.", FontSize = 12, Foreground = H("#7A88A8"), Margin = new Thickness(4) });
                }
                foreach (var b in s.Batteries)
                {
                    StackPanel sp;
                    PanelBatts.Children.Add(MakeTransientCard(out sp));
                    DockPanel dp = new DockPanel();
                    bool hasPct = b.Online && b.Percent >= 0;
                    MediaBrush col = !b.Online ? H("#7A88A8")
                        : (!hasPct ? H("#00D8FF")
                        : (b.Charging ? H("#00D8FF")
                        : (b.Percent <= 20 ? H("#FF335C") : (b.Percent < 50 ? H("#FFB800") : H("#00E68A")))));
                    string rightTxt = !b.Online ? "Uyku" : (hasPct ? ("%" + b.Percent + (b.Charging ? " ⚡" : "")) : "Bağlı ✓");
                    TextBlock tv = new TextBlock { Text = rightTxt, FontSize = hasPct ? 17 : 13, FontWeight = FontWeights.Bold, Foreground = col };
                    DockPanel.SetDock(tv, Dock.Right);
                    dp.Children.Add(tv);
                    dp.Children.Add(new TextBlock { Text = b.Name, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = H("#E6EEFF"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0) });
                    sp.Children.Add(dp);

                    string etaLine = b.Type;
                    if (hasPct)
                    {
                        bool isHeadset = b.Name.IndexOf("HyperX", StringComparison.OrdinalIgnoreCase) >= 0 || b.Type.IndexOf("Kulaklık", StringComparison.OrdinalIgnoreCase) >= 0;
                        bool isBt = b.Type.IndexOf("Bluetooth", StringComparison.OrdinalIgnoreCase) >= 0;
                        double fullRunHours = isHeadset ? 80.0 : (isBt ? 30.0 : (HwMsHz >= 8000 ? 20.0 : (HwMsHz >= 4000 ? 32.0 : (HwMsHz >= 2000 ? 50.0 : 80.0))));
                        double fullChargeMins = isHeadset ? 270.0 : 120.0;
                        string voltStr = b.Mv > 0 ? string.Format(" • {0:0.00}V", b.Mv / 1000.0) : "";

                        if (b.Charging)
                        {
                            int remMins = (int)Math.Round(((100 - b.Percent) / 100.0) * fullChargeMins);
                            string chgEta = remMins <= 2 ? "Tam Doldu!" : FormatDuration(remMins);
                            etaLine = string.Format("{0}{1}\n⚡ Şarj Oluyor  •  Tam şarja: ~{2}", b.Type, voltStr, chgEta);
                        }
                        else
                        {
                            int runMins = (int)Math.Round((b.Percent / 100.0) * fullRunHours * 60.0);
                            etaLine = string.Format("{0}{1}\nTahmini Kalan Kullanım: ~{2}", b.Type, voltStr, FormatDuration(runMins));
                        }
                    }
                    sp.Children.Add(new TextBlock { Text = etaLine, FontSize = 11, Foreground = H("#9AA8C4"), Margin = new Thickness(0, 3, 0, 2) });
                    List<string> hwIds = new List<string>();
                    if (!string.IsNullOrEmpty(b.Manufacturer)) hwIds.Add("Üretici: " + b.Manufacturer);
                    if (!string.IsNullOrEmpty(b.SerialNumber)) hwIds.Add("Seri No: " + b.SerialNumber);
                    if (!string.IsNullOrEmpty(b.MacAddress)) hwIds.Add("MAC: " + b.MacAddress);
                    if (!string.IsNullOrEmpty(b.VidPid)) hwIds.Add(b.VidPid);
                    if (hwIds.Count > 0)
                        sp.Children.Add(new TextBlock { Text = string.Join("  •  ", hwIds.ToArray()), FontSize = 10.2, FontFamily = new System.Windows.Media.FontFamily("Consolas"), Foreground = H("#7DD3FC"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, hasPct ? 6 : 0) });
                    if (hasPct)
                        sp.Children.Add(new ProgressBar { Height = 5, Maximum = 100, Value = b.Percent, Background = H("#232A3E"), Foreground = col, BorderThickness = new Thickness(0) });
                }
            }
            }
        }

        private string LastBattSignature = "";
        private string LastMonSignature = "";
        private int LastTrayMainT = -999;
        private int LastTrayMinB = -999;

        private static string FormatDuration(int totalMinutes)
        {
            if (totalMinutes < 60) return totalMinutes + " dk";
            int h = totalMinutes / 60;
            int m = totalMinutes % 60;
            return m == 0 ? (h + " sa") : (h + " sa " + m + " dk");
        }

        private void UpdateTray(Snapshot s)
        {
            int hx = -1, ms = -1, minB = -1;
            foreach (var b in s.Batteries)
            {
                if (!b.Online || b.Percent < 0) continue;
                if (minB < 0 || b.Percent < minB) minB = b.Percent;
                string tl = (b.Name + " " + b.Type).ToLowerInvariant();
                if (hx < 0 && (tl.Contains("kulaklık") || tl.Contains("headset") || tl.Contains("hyperx") || tl.Contains("cloud"))) hx = b.Percent;
                else if (ms < 0 && (tl.Contains("mouse") || tl.Contains("fare") || tl.Contains("flow") || tl.Contains("lightspeed") || tl.Contains("dongle"))) ms = b.Percent;
            }
            int mainT = s.CpuTemp > 0 ? (int)Math.Round(s.CpuTemp) : (int)Math.Round(s.GpuTemp);

            if (mainT != LastTrayMainT || minB != LastTrayMinB)
            {
                LastTrayMainT = mainT;
                LastTrayMinB = minB;
                using (Bitmap bmp = new Bitmap(32, 32))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.Clear(System.Drawing.Color.Transparent);
                    using (SolidBrush bg = new SolidBrush(System.Drawing.Color.FromArgb(240, 15, 18, 28))) g.FillRectangle(bg, 0, 0, 32, 32);
                    System.Drawing.Color tCol = mainT >= 80 ? System.Drawing.Color.FromArgb(255, 55, 75) : (mainT >= 65 ? System.Drawing.Color.FromArgb(255, 185, 0) : System.Drawing.Color.FromArgb(0, 220, 255));
                    System.Drawing.Color bCol = minB < 0 ? System.Drawing.Color.Gray : (minB <= 20 ? System.Drawing.Color.FromArgb(255, 65, 85) : System.Drawing.Color.FromArgb(0, 235, 135));
                    using (Font f = new Font("Segoe UI", 12.5f, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel))
                    using (SolidBrush tb = new SolidBrush(tCol))
                    using (SolidBrush bb = new SolidBrush(bCol))
                    {
                        StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                        g.DrawString(mainT + "°", f, tb, new RectangleF(0, 0, 32, 16), sf);
                        g.DrawString(minB >= 0 ? (minB + "%") : "--", f, bb, new RectangleF(0, 15, 32, 17), sf);
                    }
                    IntPtr hIcon = bmp.GetHicon();
                    Tray.Icon = System.Drawing.Icon.FromHandle(hIcon);
                    if (LastHicon != IntPtr.Zero) Native.DestroyIcon(LastHicon);
                    LastHicon = hIcon;
                }
            }

            string tip = string.Format("CPU:{0}° GPU:{1}°\nK:%{2} M:%{3}",
                s.CpuTemp > 0 ? ((int)Math.Round(s.CpuTemp)).ToString() : "-",
                (int)Math.Round(s.GpuTemp),
                hx >= 0 ? hx.ToString() : "-", ms >= 0 ? ms.ToString() : "-");
            Tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            MiSummary.Text = string.Format("CPU: {0}°C | GPU: {1}°C | RAM: {2}/{3}GB", s.CpuTemp > 0 ? s.CpuTemp.ToString() : "-", (int)Math.Round(s.GpuTemp), s.RamUsed, s.RamTotal);
            MiBatts.Text = string.Format("Kulaklık: {0} | Mouse: {1}", hx >= 0 ? ("%" + hx) : "Bağlı", ms >= 0 ? ("%" + ms) : "Bağlı");
        }

        private static void AddKeyVal(StackPanel host, string k, string v, MediaBrush valBrush)
        {
            DockPanel dp = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            TextBlock tv = new TextBlock { Text = v, FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = valBrush, Margin = new Thickness(8, 0, 0, 0) };
            DockPanel.SetDock(tv, Dock.Right);
            dp.Children.Add(tv);
            dp.Children.Add(new TextBlock { Text = k, FontSize = 11.5, Foreground = H("#CBD5E1"), TextTrimming = TextTrimming.CharacterEllipsis });
            host.Children.Add(dp);
        }

        private void DrawSparkline(Canvas canvas, Queue<double> values, double minVal, double maxVal, string hexColor)
        {
            if (canvas == null || values == null || values.Count < 2) return;
            double w = canvas.ActualWidth > 20 ? canvas.ActualWidth : 340;
            double h = canvas.ActualHeight > 10 ? canvas.ActualHeight : 44;
            canvas.Children.Clear();

            double[] arr = values.ToArray();
            double lo = minVal, hi = maxVal;
            foreach (double v in arr) { if (v < lo) lo = v; if (v > hi) hi = v; }
            if (hi - lo < 5) hi = lo + 5;

            System.Windows.Shapes.Polyline line = new System.Windows.Shapes.Polyline
            {
                Stroke = H(hexColor),
                StrokeThickness = 1.8,
                StrokeLineJoin = PenLineJoin.Round
            };
            System.Windows.Shapes.Polygon fill = new System.Windows.Shapes.Polygon();
            MediaColor c = (MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(hexColor);
            fill.Fill = new System.Windows.Media.LinearGradientBrush(
                MediaColor.FromArgb(70, c.R, c.G, c.B),
                MediaColor.FromArgb(4, c.R, c.G, c.B), 90);

            PointCollection pts = new PointCollection();
            PointCollection fillPts = new PointCollection();
            fillPts.Add(new System.Windows.Point(0, h));

            double stepX = w / Math.Max(1, arr.Length - 1);
            for (int i = 0; i < arr.Length; i++)
            {
                double norm = (arr[i] - lo) / (hi - lo);
                double x = i * stepX;
                double y = h - 4 - (norm * (h - 8));
                pts.Add(new System.Windows.Point(x, y));
                fillPts.Add(new System.Windows.Point(x, y));
            }
            fillPts.Add(new System.Windows.Point(w, h));
            line.Points = pts;
            fill.Points = fillPts;
            canvas.Children.Add(fill);
            canvas.Children.Add(line);
        }

        private void ToggleKeepAwakeUi()
        {
            bool next = !DailyTools.KeepAwakeEnabled;
            DailyTools.ToggleKeepAwake(next);
            if (BtnQuickAwake != null)
            {
                BtnQuickAwake.Background = next ? H(ThemeActiveBgs[CurrentThemeIdx]) : H("#141B2D");
                BtnQuickAwake.Foreground = next ? H(ThemeAccents[CurrentThemeIdx]) : H("#9AA8C4");
                BtnQuickAwake.Content = next ? "☕ Uyanık: AÇIK" : "☕ Uyanık";
            }
            if (LblAwakeStatus != null)
            {
                LblAwakeStatus.Text = next ? "AKTİF — Ekran kapanması ve uyku modu engelleniyor" : "Kapalı — Normal Windows güç planı devrede";
                LblAwakeStatus.Foreground = next ? H("#10E88A") : H("#8F9DB8");
            }
            ShowQuickToast(next ? "Uyanık Tut: AÇIK ☕" : "Uyanık Tut: KAPALI");
        }

        private void BuildDailyToolsTab(StackPanel p)
        {
            // =========================================================================
            // 1) ROW 1: PC SAĞLIK PUANI (10 ÜZERİNDEN) + LAPTOP PİL SAĞLIĞI (2-KOLON BENTO)
            // =========================================================================
            Grid v4HealthGrid = new Grid();
            v4HealthGrid.ColumnDefinitions.Add(new ColumnDefinition());
            v4HealthGrid.ColumnDefinitions.Add(new ColumnDefinition());

            StackPanel spRel;
            Border bRel = MinimalRow(out spRel); bRel.Margin = new Thickness(0, 0, 5, 10);
            Grid.SetColumn(bRel, 0); v4HealthGrid.Children.Add(bRel);
            DockPanel relHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            Border relBadge = new Border { Background = H("#12243A"), CornerRadius = new CornerRadius(7), Padding = new Thickness(9, 2, 9, 2) };
            TextBlock lblRelBadge = new TextBlock { Text = "-- / 10", FontSize = 12, FontWeight = FontWeights.ExtraBold, Foreground = H("#00E5FF") };
            relBadge.Child = lblRelBadge;
            DockPanel.SetDock(relBadge, Dock.Right);
            relHdr.Children.Add(relBadge);
            relHdr.Children.Add(new TextBlock { Text = "🛡 PC Sağlık Puanı", FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = H("#F4F7FF"), VerticalAlignment = VerticalAlignment.Center });
            spRel.Children.Add(relHdr);
            TextBlock lblRelScore = new TextBlock { Text = "Windows'un PC'ne her gün verdiği 10 üzerinden kararlılık puanını ve puanı düşüren gerçek çökmeleri gösterir.", FontSize = 11, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
            spRel.Children.Add(lblRelScore);
            WrapPanel relBtns = new WrapPanel();
            Button bScanRel = new Button { Content = "📊 Puanı Ölç", Padding = new Thickness(11, 6, 11, 6), Margin = new Thickness(0, 0, 6, 4), Background = H("#00D2FF"), Foreground = H("#06101B"), BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bScanRel.Click += (s, e) =>
            {
                bScanRel.IsEnabled = false; lblRelScore.Text = "Windows günlük sağlık puanı ve çökme nedenleri taranıyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    var rel = WindowsHealthAndBatteryEngine.ReadReliabilityScore();
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        bScanRel.IsEnabled = true;
                        if (rel.Score >= 0)
                        {
                            lblRelBadge.Text = rel.Score.ToString("0.0") + " / 10";
                            lblRelBadge.Foreground = rel.Score >= 7.5 ? H("#10E88A") : (rel.Score >= 5 ? H("#FFB800") : H("#FF5577"));
                            string evs = rel.RecentEvents.Count > 0
                                ? ("\nPuanı düşüren son çökmeler:\n" + string.Join("\n", rel.RecentEvents.GetRange(0, Math.Min(3, rel.RecentEvents.Count)).ToArray()))
                                : "\nYakın zamanda kritik çökme yok ✓ Puanın her gün otomatik yükselecek.";
                            lblRelScore.Text = "Son ölçüm (" + rel.DateStr + "):" + evs;
                            lblRelScore.Foreground = H("#CBD5E1");
                        }
                        else lblRelScore.Text = "Henüz puan oluşmamış — 'Tam Grafik'ten bakabilirsin.";
                    }));
                });
            };
            Button bRepairRel = new Button { Content = "🛠 Onar & Puanı Yükselt", Padding = new Thickness(11, 6, 11, 6), Margin = new Thickness(0, 0, 6, 4), Background = H("#10B981"), Foreground = H("#04120C"), BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand, ToolTip = "Bozuk Windows dosyalarını (SFC + DISM) onarır, eski çökme dökümlerini temizler ve Güvenilirlik İzleyicisini yeniler" };
            bRepairRel.Click += (s, e) =>
            {
                bRepairRel.IsEnabled = false;
                lblRelScore.Foreground = H("#7DD3FC");
                lblRelScore.Text = "PC Sağlık Onarımı başlatılıyor (SFC + DISM + Çökme Temizliği)... Bu işlem 1–2 dk sürebilir.";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = WindowsHealthAndBatteryEngine.RepairPcStabilityAndBoostScore(step =>
                    {
                        Dispatcher.BeginInvoke(new Action(() => lblRelScore.Text = step));
                    });
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        bRepairRel.IsEnabled = true;
                        lblRelScore.Foreground = H("#10E88A");
                        lblRelScore.Text = res;
                        ShowQuickToast("PC Sağlık Onarımı Tamam ✓");
                    }));
                });
            };
            Button bResetRel = new Button { Content = "♻ Eski Geçmişi Sıfırla", Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 6, 4), Background = H("#2A1B3D"), Foreground = H("#C084FC"), BorderThickness = new Thickness(0), FontSize = 10.6, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand, ToolTip = "14 günlük eski çökme geçmişini temizler ve puanı temiz sayfadan başlatır" };
            bResetRel.Click += (s, e) =>
            {
                bResetRel.IsEnabled = false;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string r = WindowsHealthAndBatteryEngine.ResetReliabilityHistory();
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        bResetRel.IsEnabled = true;
                        lblRelScore.Foreground = H("#10E88A");
                        lblRelScore.Text = r;
                        lblRelBadge.Text = "Sıfırlandı ✓";
                        lblRelBadge.Foreground = H("#10E88A");
                        ShowQuickToast("Çökme geçmişi sıfırlandı ✓");
                    }));
                });
            };
            Button bOpenRel = new Button { Content = "📈 Tam Grafik", Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 4), Background = H("#18233A"), Foreground = H("#E2E8F0"), BorderThickness = new Thickness(0), FontSize = 10.8, Cursor = Cursors.Hand };
            bOpenRel.Click += (s, e) => WindowsHealthAndBatteryEngine.OpenReliabilityMonitor();
            relBtns.Children.Add(bScanRel); relBtns.Children.Add(bRepairRel); relBtns.Children.Add(bResetRel); relBtns.Children.Add(bOpenRel);
            spRel.Children.Add(relBtns);

            StackPanel spBatH;
            Border bBatH = MinimalRow(out spBatH); bBatH.Margin = new Thickness(5, 0, 0, 10);
            Grid.SetColumn(bBatH, 1); v4HealthGrid.Children.Add(bBatH);
            DockPanel batHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            Border batBadge = new Border { Background = H("#102822"), CornerRadius = new CornerRadius(7), Padding = new Thickness(9, 2, 9, 2) };
            TextBlock lblBatBadge = new TextBlock { Text = "Laptop", FontSize = 11.5, FontWeight = FontWeights.ExtraBold, Foreground = H("#10E88A") };
            batBadge.Child = lblBatBadge;
            DockPanel.SetDock(batBadge, Dock.Right);
            batHdr.Children.Add(batBadge);
            batHdr.Children.Add(new TextBlock { Text = "🔋 Laptop Pil Sağlığı", FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = H("#F4F7FF"), VerticalAlignment = VerticalAlignment.Center });
            spBatH.Children.Add(batHdr);
            TextBlock lblBatH = new TextBlock { Text = "Bataryanın fabrika çıkışı ile şu anki kapasitesini karşılaştırıp yıpranma yüzdesini söyler.", FontSize = 11, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
            spBatH.Children.Add(lblBatH);
            WrapPanel batBtns = new WrapPanel();
            Button bScanBat = new Button { Content = "🔋 Pil Sağlığını Ölç", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 0), Background = H("#10B981"), Foreground = H("#04120C"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bScanBat.Click += (s, e) =>
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    var bh = WindowsHealthAndBatteryEngine.ReadLaptopBatteryHealth();
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (!bh.HasBattery) { lblBatBadge.Text = "Masaüstü"; lblBatH.Text = "Bu bilgisayar masaüstü (dahili laptop bataryası yok)."; }
                        else
                        {
                            lblBatBadge.Text = "%" + bh.HealthPct;
                            lblBatBadge.Foreground = bh.HealthPct >= 80 ? H("#10E88A") : (bh.HealthPct >= 60 ? H("#FFB800") : H("#FF5577"));
                            lblBatH.Text = string.Format("Yıpranma: %{0} • Döngü: {1}\nTasarım: {2} mWh → Şu an: {3} mWh", bh.WearPct, bh.CycleCount, bh.DesignCapacityMwh, bh.FullChargeCapacityMwh);
                            lblBatH.Foreground = H("#CBD5E1");
                        }
                    }));
                });
            };
            Button bRepBat = new Button { Content = "📄 HTML Rapor", Padding = new Thickness(11, 6, 11, 6), Background = H("#18233A"), Foreground = H("#E2E8F0"), BorderThickness = new Thickness(0), FontSize = 11, Cursor = Cursors.Hand };
            bRepBat.Click += (s, e) => { lblBatH.Text = WindowsHealthAndBatteryEngine.GenerateAndOpenBatteryReport(); };
            batBtns.Children.Add(bScanBat); batBtns.Children.Add(bRepBat);
            spBatH.Children.Add(batBtns);
            p.Children.Add(v4HealthGrid);

            // =========================================================================
            // 2) ROW 2: 3 AYRI TEMİZ KART (İNTERNETSİZ DÖNÜŞTÜRÜCÜ • RENK SEÇİCİ • KAR YAĞIŞI)
            // =========================================================================
            Grid v4TriGrid = new Grid();
            for (int ci = 0; ci < 3; ci++) v4TriGrid.ColumnDefinitions.Add(new ColumnDefinition());

            // Col 0: Offline Image Converter
            StackPanel spConv;
            Border bConv = MinimalRow(out spConv); bConv.Margin = new Thickness(0, 0, 5, 10);
            Grid.SetColumn(bConv, 0); v4TriGrid.Children.Add(bConv);
            spConv.Children.Add(new TextBlock { Text = "🔄 İnternetsiz Dönüştürücü", FontSize = 12.8, FontWeight = FontWeights.Bold, Foreground = H("#C084FC"), Margin = new Thickness(0, 0, 0, 4) });
            TextBlock lblConvStat = new TextBlock { Text = "Siteye yüklemeden fotoğrafı PNG, JPG, BMP, GIF veya ICO'ya çevir.", FontSize = 10.6, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            spConv.Children.Add(lblConvStat);
            DockPanel convAct = new DockPanel();
            ComboBox cmbConvFmt = new ComboBox { ItemsSource = new string[] { "PNG", "JPG", "BMP", "GIF", "ICO" }, SelectedIndex = 0, Width = 72, Height = 28, Margin = new Thickness(0, 0, 6, 0) };
            DockPanel.SetDock(cmbConvFmt, Dock.Left);
            Button bPickFile = new Button { Content = "📂 Seç & Çevir", Height = 28, Background = H("#6D28D9"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bPickFile.Click += (s, e) =>
            {
                Microsoft.Win32.OpenFileDialog ofd = new Microsoft.Win32.OpenFileDialog { Filter = "Görseller|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff" };
                if (ofd.ShowDialog() == true)
                {
                    string fmt = cmbConvFmt.SelectedItem != null ? cmbConvFmt.SelectedItem.ToString() : "PNG";
                    lblConvStat.Text = OfflineFileConverter.ConvertImage(ofd.FileName, fmt, 0);
                    lblConvStat.Foreground = H("#10E88A");
                    ShowQuickToast("Dönüştürüldü ✓");
                }
            };
            convAct.Children.Add(cmbConvFmt); convAct.Children.Add(bPickFile);
            spConv.Children.Add(convAct);

            // Col 1: Live Screen Color Picker (with dedicated Close button + Global Left-Click / Right-Click / ESC!)
            StackPanel spEye;
            Border bEye = MinimalRow(out spEye); bEye.Margin = new Thickness(5, 0, 5, 10);
            Grid.SetColumn(bEye, 1); v4TriGrid.Children.Add(bEye);
            spEye.Children.Add(new TextBlock { Text = "🎨 Canlı Renk Seçici", FontSize = 12.8, FontWeight = FontWeights.Bold, Foreground = H("#00E5FF"), Margin = new Thickness(0, 0, 0, 4) });
            TextBlock lblEyeStat = new TextBlock { Text = "Sol tıkla kopyala • Sağ tık veya ESC ile hemen kapat.", FontSize = 10.6, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            spEye.Children.Add(lblEyeStat);
            LiveColorPickerWindow activePicker = null;
            Button bLiveEye = new Button { Content = "🎨 Renk Seçiciyi Başlat", Height = 28, Background = H("#1E3A5F"), Foreground = H("#7DD3FC"), BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bLiveEye.Click += (s, e) =>
            {
                if (activePicker != null)
                {
                    try { activePicker.Close(); } catch { }
                    activePicker = null;
                    bLiveEye.Content = "🎨 Renk Seçiciyi Başlat";
                    bLiveEye.Background = H("#1E3A5F");
                    bLiveEye.Foreground = H("#7DD3FC");
                    return;
                }
                activePicker = new LiveColorPickerWindow(hex =>
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        lblEyeStat.Text = "✓ Kopyalandı: " + hex;
                        lblEyeStat.Foreground = H("#10E88A");
                        ShowQuickToast("Renk: " + hex);
                    }));
                });
                activePicker.Closed += (snd, ev) =>
                {
                    activePicker = null;
                    bLiveEye.Content = "🎨 Renk Seçiciyi Başlat";
                    bLiveEye.Background = H("#1E3A5F");
                    bLiveEye.Foreground = H("#7DD3FC");
                };
                bLiveEye.Content = "✖ Renk Seçiciyi Kapat";
                bLiveEye.Background = H("#6B1830");
                bLiveEye.Foreground = MediaBrushes.White;
                activePicker.Show();
            };
            spEye.Children.Add(bLiveEye);

            // Col 2: Desktop Snowfall
            StackPanel spSnow;
            Border bSnowCard = MinimalRow(out spSnow); bSnowCard.Margin = new Thickness(5, 0, 0, 10);
            Grid.SetColumn(bSnowCard, 2); v4TriGrid.Children.Add(bSnowCard);
            spSnow.Children.Add(new TextBlock { Text = "❄ Masaüstü Kar Efekti", FontSize = 12.8, FontWeight = FontWeights.Bold, Foreground = H("#7DD3FC"), Margin = new Thickness(0, 0, 0, 4) });
            spSnow.Children.Add(new TextBlock { Text = "Tıklamayı engellemeden masaüstüne hafif ve şık kar yağdırır.", FontSize = 10.6, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            DesktopSnowOverlay snowWin = null;
            Button bSnow = new Button { Content = "❄ Kar Yağışını Aç", Height = 28, Background = H("#18233A"), Foreground = H("#7DD3FC"), BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bSnow.Click += (s, e) =>
            {
                if (snowWin == null) { snowWin = new DesktopSnowOverlay(); snowWin.Show(); bSnow.Content = "❄ Kar Yağışını Kapat"; bSnow.Background = H("#0F3647"); ShowQuickToast("Kar Yağışı AÇIK ❄"); }
                else { try { snowWin.Close(); } catch { } snowWin = null; bSnow.Content = "❄ Kar Yağışını Aç"; bSnow.Background = H("#18233A"); ShowQuickToast("Kar Yağışı KAPALI"); }
            };
            spSnow.Children.Add(bSnow);
            p.Children.Add(v4TriGrid);

            // =========================================================================
            // 3) ROW 3: ARGUS HIZLI İŞLEM YÖNETİCİSİ + TOPLU PROGRAM KURUCU (WINGET)
            // =========================================================================
            StackPanel spArgus;
            p.Children.Add(MinimalRow(out spArgus));
            DockPanel argHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            StackPanel argList = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            Button bArgRefresh = new Button { Content = "⚡ Şimdi Tara (<50ms)", Padding = new Thickness(11, 5, 11, 5), Background = H("#1E3A5F"), Foreground = H("#00E5FF"), BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            Action loadFastProcs = () =>
            {
                argList.Children.Clear();
                var top = FastProcessInspector.GetTopProcesses(6);
                foreach (var fp in top)
                {
                    var capFp = fp;
                    Border rowB = new Border { Background = H("#0C1322"), BorderBrush = H("#1C2842"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 0, 4) };
                    DockPanel r = new DockPanel();
                    Button bKill = new Button { Content = "Sonlandır", Padding = new Thickness(9, 2, 9, 2), Background = H("#3B1520"), Foreground = H("#FF6B81"), BorderThickness = new Thickness(0), FontSize = 10.2, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
                    bKill.Click += (snd, ev) => { try { Process.GetProcessById(capFp.Pid).Kill(); ShowQuickToast(capFp.Name + " kapatıldı"); } catch { } };
                    DockPanel.SetDock(bKill, Dock.Right);
                    r.Children.Add(bKill);
                    r.Children.Add(new TextBlock { Text = string.Format("{0}   •   {1} MB RAM   (PID {2} • {3})", capFp.Name, capFp.RamMb, capFp.Pid, capFp.Priority), FontSize = 11.2, FontWeight = FontWeights.SemiBold, Foreground = H("#E2E8F0"), VerticalAlignment = VerticalAlignment.Center });
                    rowB.Child = r;
                    argList.Children.Add(rowB);
                }
            };
            bArgRefresh.Click += (s, e) => loadFastProcs();
            DockPanel.SetDock(bArgRefresh, Dock.Right);
            argHdr.Children.Add(bArgRefresh);
            argHdr.Children.Add(new TextBlock { Text = "⚡ Hızlı İşlem Denetleyici (En Çok RAM Yiyenler)", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#F4F7FF"), VerticalAlignment = VerticalAlignment.Center });
            spArgus.Children.Add(argHdr);
            spArgus.Children.Add(new TextBlock { Text = "Görev Yöneticisi'ni beklemeden en çok RAM tüketen uygulamaları anında gör ve tek tıkla kapat.", FontSize = 10.8, Foreground = H("#9AA8C4") });
            spArgus.Children.Add(argList);

            StackPanel spBulk;
            p.Children.Add(MinimalRow(out spBulk));
            spBulk.Children.Add(new TextBlock { Text = "📦 Formattan Sonra Toplu Program Kurucu (Resmi Winget)", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#38BDF8"), Margin = new Thickness(0, 0, 0, 3) });
            spBulk.Children.Add(new TextBlock { Text = "Tek tek site gezme! İstediğin programları işaretle, resmi Microsoft Winget deposundan sessizce kursun.", FontSize = 10.8, Foreground = H("#9AA8C4"), Margin = new Thickness(0, 0, 0, 8) });
            Grid bulkGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            for (int c = 0; c < 4; c++) bulkGrid.ColumnDefinitions.Add(new ColumnDefinition());
            int bRows = (int)Math.Ceiling(BulkAppInstallerEngine.EssentialApps.Length / 4.0);
            for (int r = 0; r < bRows; r++) bulkGrid.RowDefinitions.Add(new RowDefinition());
            List<KeyValuePair<CheckBox, string>> bulkChecks = new List<KeyValuePair<CheckBox, string>>();
            for (int i = 0; i < BulkAppInstallerEngine.EssentialApps.Length; i++)
            {
                var app = BulkAppInstallerEngine.EssentialApps[i];
                CheckBox cb = new CheckBox { Content = app.Name, Foreground = H("#E2E8F0"), FontSize = 11, Margin = new Thickness(0, 0, 6, 6), ToolTip = app.Desc };
                Grid.SetRow(cb, i / 4); Grid.SetColumn(cb, i % 4);
                bulkGrid.Children.Add(cb);
                bulkChecks.Add(new KeyValuePair<CheckBox, string>(cb, app.WingetId));
            }
            spBulk.Children.Add(bulkGrid);
            DockPanel bulkAct = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            Button bInstBulk = new Button { Content = "🚀 Seçilenleri Sessizce Kur", Padding = new Thickness(14, 6, 14, 6), Background = H("#10B981"), Foreground = H("#04120C"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            TextBlock lblBulkStat = new TextBlock { Text = "Kurmak istediğin programları yukarıdan işaretle.", FontSize = 10.8, Foreground = H("#9AA8C4"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            bInstBulk.Click += (s, e) =>
            {
                List<string> ids = new List<string>();
                foreach (var kv in bulkChecks) if (kv.Key.IsChecked == true) ids.Add(kv.Value);
                lblBulkStat.Text = BulkAppInstallerEngine.InstallSelectedWinget(ids);
            };
            DockPanel.SetDock(bInstBulk, Dock.Left);
            bulkAct.Children.Add(bInstBulk); bulkAct.Children.Add(lblBulkStat);
            spBulk.Children.Add(bulkAct);

            spBulk.Children.Add(new TextBlock { Text = "Önerilen Ücretsiz Açık Kaynak Windows Araçları:", FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = H("#7A8AA8"), Margin = new Thickness(0, 2, 0, 5) });
            WrapPanel wpEco = new WrapPanel();
            foreach (var eco in BulkAppInstallerEngine.ProEcosystemApps)
            {
                var capEco = eco;
                Button eb = new Button { Content = "🌐 " + capEco.Name, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#162035"), Foreground = H("#7DD3FC"), BorderThickness = new Thickness(0), FontSize = 10.6, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand, ToolTip = capEco.Desc };
                eb.Click += (s, e) => { try { Process.Start(capEco.Url); } catch { } };
                wpEco.Children.Add(eb);
            }
            spBulk.Children.Add(wpEco);

            // 4. Keep Awake + Shutdown Timer Side-by-Side
            Grid topGrid = new Grid();
            topGrid.ColumnDefinitions.Add(new ColumnDefinition());
            topGrid.ColumnDefinitions.Add(new ColumnDefinition());

            StackPanel spAwake;
            Border bAwake = MinimalRow(out spAwake); bAwake.Margin = new Thickness(0, 0, 5, 10);
            Grid.SetColumn(bAwake, 0); topGrid.Children.Add(bAwake);
            DockPanel hdrA = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button biA = MakeInfoBtn("Uyanık Tut (Caffeine)", "İndirme, render veya film izlerken bilgisayarın uyku moduna geçmesini ve ekranın kararmasını engeller.", "Windows SetThreadExecutionState API'sini çağırır. Güç ayarlarını kalıcı değiştirmez; kapattığında normale döner.", "Üst çubuktaki '☕ Uyanık' butonundan da her sekmeden tek tıkla açıp kapatabilirsin.");
            DockPanel.SetDock(biA, Dock.Right); hdrA.Children.Add(biA);
            hdrA.Children.Add(new TextBlock { Text = "☕ Uyanık Tut (Ekran & Uyku Kilidi)", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF") });
            spAwake.Children.Add(hdrA);
            LblAwakeStatus = new TextBlock { Text = "Kapalı — Normal Windows güç planı devrede", FontSize = 11.5, Foreground = H("#8F9DB8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
            spAwake.Children.Add(LblAwakeStatus);
            Button btnToggleAwake = new Button { Content = "☕ Uyanık Tut'u Aç / Kapat", Height = 34, Background = H("#1B2844"), Foreground = H("#00E5FF"), BorderThickness = new Thickness(0), FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnToggleAwake.Click += (s, e) => ToggleKeepAwakeUi();
            spAwake.Children.Add(btnToggleAwake);

            StackPanel spShut;
            Border bShut = MinimalRow(out spShut); bShut.Margin = new Thickness(5, 0, 0, 10);
            Grid.SetColumn(bShut, 1); topGrid.Children.Add(bShut);
            DockPanel hdrS = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button biS = MakeInfoBtn("Otomatik Kapatma Zamanlayıcı (Saat/Dk/Sn + Oto Yedek)", "Saat, dakika ve saniye girerek bilgisayarı otomatik kapatır veya yeniden başlatır.", "Süre dolduğunda 'Kapatmadan önce Geri Yükleme Noktası al' açıksa önce taze Windows Geri Yükleme Noktası oluşturur, hemen ardından güvenle kapatır.", "İstediğin an 'İptal Et' tuşuyla geri sayımı anında durdurabilirsin.");
            DockPanel.SetDock(biS, Dock.Right); hdrS.Children.Add(biS);
            hdrS.Children.Add(new TextBlock { Text = "⏱ Otomatik Kapatma (Saat • Dk • Sn)", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF") });
            spShut.Children.Add(hdrS);
            LblShutdownStatus = new TextBlock { Text = "Aktif zamanlayıcı yok", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = H("#FFB800"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            spShut.Children.Add(LblShutdownStatus);

            CheckBox chkShutRestore = new CheckBox
            {
                Content = "🛡 Kapatmadan önce otomatik Geri Yükleme Noktası al",
                IsChecked = true, Foreground = H("#10E88A"), FontSize = 10.8, FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 8)
            };
            spShut.Children.Add(chkShutRestore);

            // Live Countdown Timer with Auto Restore Point before Shutdown/Restart
            DispatcherTimer shutTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            DateTime shutTargetUtc = DateTime.MinValue;
            string shutPendingMode = "shutdown";
            bool shutExecuting = false;

            Action cancelCountdown = () =>
            {
                shutTimer.Stop();
                shutExecuting = false;
                DailyTools.CancelPowerAction();
                LblShutdownStatus.Foreground = H("#FFB800");
                LblShutdownStatus.Text = "Zamanlayıcı iptal edildi.";
                ShowQuickToast("Kapatma iptal edildi ✓");
            };

            Action<int, string> startCountdown = (totalSecs, mode) =>
            {
                if (totalSecs < 1) totalSecs = 10;
                shutTimer.Stop();
                shutExecuting = false;
                shutPendingMode = mode;
                shutTargetUtc = DateTime.UtcNow.AddSeconds(totalSecs);
                TimeSpan ts0 = TimeSpan.FromSeconds(totalSecs);
                string actName = mode == "restart" ? "Yeniden Başlatma" : "Kapatma";
                LblShutdownStatus.Foreground = H("#00E5FF");
                LblShutdownStatus.Text = string.Format("⏱ Kalan: {0:D2}:{1:D2}:{2:D2}  •  {3}{4}", (int)ts0.TotalHours, ts0.Minutes, ts0.Seconds, actName, chkShutRestore.IsChecked == true ? " (+ Oto Yedek)" : "");
                shutTimer.Start();
                ShowQuickToast(actName + " zamanlandı ✓");
            };

            shutTimer.Tick += (s, e) =>
            {
                if (shutExecuting) return;
                TimeSpan rem = shutTargetUtc - DateTime.UtcNow;
                if (rem.TotalSeconds <= 0)
                {
                    shutTimer.Stop();
                    shutExecuting = true;
                    bool takeRp = chkShutRestore.IsChecked == true;
                    string modeNow = shutPendingMode;
                    LblShutdownStatus.Foreground = H("#10E88A");
                    LblShutdownStatus.Text = takeRp ? "🛡 Kapatmadan önce Geri Yükleme Noktası alınıyor..." : "Bilgisayar kapatılıyor...";
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        if (takeRp)
                        {
                            try
                            {
                                ProcessStartInfo rpPsi = new ProcessStartInfo("powershell.exe",
                                    "-NoProfile -ExecutionPolicy Bypass -Command \"Enable-ComputerRestore -Drive 'C:\\' -ErrorAction SilentlyContinue; Set-ItemProperty -LiteralPath 'HKLM:\\Software\\Microsoft\\Windows NT\\CurrentVersion\\SystemRestore' -Name 'SystemRestorePointCreationFrequency' -Value 0 -Type DWord -Force -ErrorAction SilentlyContinue; Checkpoint-Computer -Description 'Mehnex_Kapatma_Oncesi_Yedek' -RestorePointType MODIFY_SETTINGS\"")
                                { UseShellExecute = false, CreateNoWindow = true };
                                using (Process rp = Process.Start(rpPsi)) { if (rp != null) rp.WaitForExit(90000); }
                            }
                            catch { }
                        }
                        if (!shutExecuting) return; // user cancelled during restore point creation
                        try
                        {
                            string flag = modeNow == "restart" ? "/r /t 3 /f" : "/s /t 3 /f";
                            Process.Start(new ProcessStartInfo("shutdown.exe", flag) { UseShellExecute = false, CreateNoWindow = true });
                        }
                        catch { }
                    });
                }
                else
                {
                    string actName = shutPendingMode == "restart" ? "Yeniden Başlatma" : "Kapatma";
                    LblShutdownStatus.Text = string.Format("⏱ Kalan: {0:D2}:{1:D2}:{2:D2}  •  {3}{4}", (int)rem.TotalHours, rem.Minutes, rem.Seconds, actName, chkShutRestore.IsChecked == true ? " (+ Oto Yedek)" : "");
                }
            };

            // Saat / Dakika / Saniye Inputs
            WrapPanel hmsRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            TextBox txtHr = new TextBox { Text = "0", Width = 44, Height = 28, VerticalContentAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center };
            TxtShutdownMins = new TextBox { Text = "30", Width = 44, Height = 28, VerticalContentAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center };
            TextBox txtSec = new TextBox { Text = "0", Width = 44, Height = 28, VerticalContentAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center };
            hmsRow.Children.Add(txtHr);
            hmsRow.Children.Add(new TextBlock { Text = " saat  ", FontSize = 11, Foreground = H("#9AA8C4"), VerticalAlignment = VerticalAlignment.Center });
            hmsRow.Children.Add(TxtShutdownMins);
            hmsRow.Children.Add(new TextBlock { Text = " dk  ", FontSize = 11, Foreground = H("#9AA8C4"), VerticalAlignment = VerticalAlignment.Center });
            hmsRow.Children.Add(txtSec);
            hmsRow.Children.Add(new TextBlock { Text = " sn", FontSize = 11, Foreground = H("#9AA8C4"), VerticalAlignment = VerticalAlignment.Center });
            spShut.Children.Add(hmsRow);

            // Quick presets
            WrapPanel quickMins = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            int[] presets = { 15, 30, 60, 120 };
            foreach (int pm in presets)
            {
                int capM = pm;
                Button bp = new Button { Content = capM >= 60 ? ((capM / 60) + " sa") : (capM + " dk"), Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(0, 0, 5, 4), Background = H("#1A2236"), Foreground = H("#CBD5E1"), BorderThickness = new Thickness(0), FontSize = 10.6, Cursor = Cursors.Hand };
                bp.Click += (s, e) => { txtHr.Text = (capM / 60).ToString(); TxtShutdownMins.Text = (capM % 60).ToString(); txtSec.Text = "0"; startCountdown(capM * 60, "shutdown"); };
                quickMins.Children.Add(bp);
            }
            spShut.Children.Add(quickMins);

            // Action buttons
            WrapPanel shutBtns = new WrapPanel();
            Button bStartShut = new Button { Content = "⏻ Kapatmayı Başlat", Padding = new Thickness(11, 5, 11, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#0095CC"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bStartShut.Click += (s, e) =>
            {
                int h = 0, m = 0, sc = 0;
                int.TryParse(txtHr.Text.Trim(), out h);
                int.TryParse(TxtShutdownMins.Text.Trim(), out m);
                int.TryParse(txtSec.Text.Trim(), out sc);
                int total = Math.Max(0, h) * 3600 + Math.Max(0, m) * 60 + Math.Max(0, sc);
                startCountdown(total > 0 ? total : 60, "shutdown");
            };
            Button bStartRest = new Button { Content = "🔄 Yeniden Başlat", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#1E3A5F"), Foreground = H("#7DD3FC"), BorderThickness = new Thickness(0), FontSize = 10.6, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            bStartRest.Click += (s, e) =>
            {
                int h = 0, m = 0, sc = 0;
                int.TryParse(txtHr.Text.Trim(), out h);
                int.TryParse(TxtShutdownMins.Text.Trim(), out m);
                int.TryParse(txtSec.Text.Trim(), out sc);
                int total = Math.Max(0, h) * 3600 + Math.Max(0, m) * 60 + Math.Max(0, sc);
                startCountdown(total > 0 ? total : 60, "restart");
            };
            Button bCancelShut = new Button { Content = "İptal Et", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 0, 4), Background = H("#6B1830"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 10.6, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            bCancelShut.Click += (s, e) => cancelCountdown();
            shutBtns.Children.Add(bStartShut); shutBtns.Children.Add(bStartRest); shutBtns.Children.Add(bCancelShut);
            spShut.Children.Add(shutBtns);
            p.Children.Add(topGrid);

            // 2. Quick System Shortcuts + Screen Color Picker
            StackPanel spShort;
            p.Children.Add(MinimalRow(out spShort));
            spShort.Children.Add(new TextBlock { Text = "🛠 Tek Tık Windows Kısayolları & Ekran Renk Seçici", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), Margin = new Thickness(0, 0, 0, 8) });
            WrapPanel wpTools = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            Action<string, Action> addShortBtn = (title, act) =>
            {
                Button b = new Button { Content = title, Padding = new Thickness(11, 6, 11, 6), Margin = new Thickness(0, 0, 6, 6), Background = H("#182136"), Foreground = H("#DCE6FA"), BorderBrush = H("#263454"), BorderThickness = new Thickness(1), FontSize = 11.2, Cursor = Cursors.Hand };
                b.Click += (s, e) => act();
                wpTools.Children.Add(b);
            };
            addShortBtn("📊 Görev Yöneticisi", () => DailyTools.OpenSystemTool("taskmgr.exe", ""));
            addShortBtn("🔌 Aygıt Yöneticisi", () => DailyTools.OpenSystemTool("devmgmt.msc", ""));
            addShortBtn("⚙ Hizmetler", () => DailyTools.OpenSystemTool("services.msc", ""));
            addShortBtn("🔊 Ses Ayarları", () => DailyTools.OpenSystemTool("mmsys.cpl", ""));
            addShortBtn("🌐 Ağ Bağlantıları", () => DailyTools.OpenSystemTool("ncpa.cpl", ""));
            addShortBtn("🔋 Güç Planları", () => DailyTools.OpenSystemTool("powercfg.cpl", ""));
            addShortBtn("🗑 Çöp Kutusu Boşalt", () => { LblDailyActionLog.Text = DailyTools.EmptyRecycleBin(); });
            addShortBtn("🔄 Masaüstünü Yenile (Explorer)", () => { LblDailyActionLog.Text = DailyTools.RestartExplorer(); });
            spShort.Children.Add(wpTools);

            // Screen Color Picker Row
            DockPanel colorRow = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
            ColorPreviewBox = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(6), Background = H("#00E5FF"), BorderBrush = MediaBrushes.White, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 8, 0) };
            Button btnPickColor = new Button { Content = "🎨 2 sn Sonra İmleç Rengini Al", Padding = new Thickness(11, 5, 11, 5), Background = H("#231A3D"), Foreground = H("#C48BFF"), BorderThickness = new Thickness(0), FontSize = 11.2, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            btnPickColor.Click += (s, e) =>
            {
                btnPickColor.IsEnabled = false;
                LblColorResult.Text = "İmleci istediğin rengin üzerine götür (2 sn)...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    Thread.Sleep(2000);
                    string hex, rgb;
                    string info = DailyTools.PickColorUnderCursor(out hex, out rgb);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        btnPickColor.IsEnabled = true;
                        LblColorResult.Text = info + " (Panoya kopyalandı ✓)";
                        try { ColorPreviewBox.Background = H(hex); Clipboard.SetText(hex); } catch { }
                    }));
                });
            };
            DockPanel.SetDock(ColorPreviewBox, Dock.Left);
            DockPanel.SetDock(btnPickColor, Dock.Right);
            colorRow.Children.Add(ColorPreviewBox);
            colorRow.Children.Add(btnPickColor);
            LblColorResult = new TextBlock { Text = "Ekrandaki herhangi bir rengin HEX/RGB kodunu al", FontSize = 11.2, Foreground = H("#9AA8C4"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 8, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            colorRow.Children.Add(LblColorResult);
            spShort.Children.Add(colorRow);

            LblDailyActionLog = new TextBlock { Text = "", FontSize = 11, Foreground = H("#10E88A"), Margin = new Thickness(0, 4, 0, 0) };
            spShort.Children.Add(LblDailyActionLog);

            // 3. Smart Clipboard History + Persistent Quick Notes Side-by-Side
            Grid botGrid = new Grid();
            botGrid.ColumnDefinitions.Add(new ColumnDefinition());
            botGrid.ColumnDefinitions.Add(new ColumnDefinition());

            StackPanel spClip;
            Border bClip = MinimalRow(out spClip); bClip.Margin = new Thickness(0, 0, 5, 10);
            Grid.SetColumn(bClip, 0); botGrid.Children.Add(bClip);
            DockPanel hdrC = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            Button bClrClip = new Button { Content = "Temizle", Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(5, 0, 0, 0), Background = H("#261B28"), Foreground = H("#FF6B81"), BorderThickness = new Thickness(0), FontSize = 10.5, Cursor = Cursors.Hand };
            bClrClip.Click += (s, e) => { ClipboardHistory.Clear(); RenderClipboardHistory(); };
            Button bPauseClip = new Button { Content = "Duraklat", Padding = new Thickness(8, 3, 8, 3), Background = H("#1B2438"), Foreground = H("#CBD5E1"), BorderThickness = new Thickness(0), FontSize = 10.5, Cursor = Cursors.Hand };
            bPauseClip.Click += (s, e) => { ClipboardPaused = !ClipboardPaused; bPauseClip.Content = ClipboardPaused ? "Devam Et" : "Duraklat"; };
            DockPanel.SetDock(bClrClip, Dock.Right); DockPanel.SetDock(bPauseClip, Dock.Right);
            hdrC.Children.Add(bClrClip); hdrC.Children.Add(bPauseClip);
            hdrC.Children.Add(new TextBlock { Text = "📋 Akıllı Pano Geçmişi (Son 15)", FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), VerticalAlignment = VerticalAlignment.Center });
            spClip.Children.Add(hdrC);
            PanelClipboard = new StackPanel();
            PanelClipboard.Children.Add(new TextBlock { Text = "Kopyaladığın metinler burada otomatik birikir. Tıklayıp tekrar kopyalayabilirsin.", FontSize = 11, Foreground = H("#7A8AA8"), TextWrapping = TextWrapping.Wrap });
            spClip.Children.Add(PanelClipboard);

            StackPanel spNote;
            Border bNote = MinimalRow(out spNote); bNote.Margin = new Thickness(5, 0, 0, 10);
            Grid.SetColumn(bNote, 1); botGrid.Children.Add(bNote);
            spNote.Children.Add(new TextBlock { Text = "📝 Kalıcı Hızlı Notlar (Otomatik Kayıt)", FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), Margin = new Thickness(0, 0, 0, 8) });
            TxtQuickNotes = new TextBox
            {
                Text = DailyTools.LoadNotes(),
                Height = 170, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontSize = 11.8
            };
            TxtQuickNotes.TextChanged += (s, e) => DailyTools.SaveNotes(TxtQuickNotes.Text);
            spNote.Children.Add(TxtQuickNotes);
            p.Children.Add(botGrid);
        }

        private void RenderClipboardHistory()
        {
            if (PanelClipboard == null) return;
            PanelClipboard.Children.Clear();
            if (ClipboardHistory.Count == 0)
            {
                PanelClipboard.Children.Add(new TextBlock { Text = "Pano geçmişi boş.", FontSize = 11, Foreground = H("#7A8AA8") });
                return;
            }
            for (int i = 0; i < ClipboardHistory.Count; i++)
            {
                string item = ClipboardHistory[i];
                string preview = item.Replace("\r", " ").Replace("\n", " ").Trim();
                if (preview.Length > 52) preview = preview.Substring(0, 52) + "...";
                Button b = new Button
                {
                    Content = preview, HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 0, 4),
                    Background = H("#161E30"), Foreground = H("#DCE6FA"), BorderThickness = new Thickness(0),
                    FontSize = 11, Cursor = Cursors.Hand, ToolTip = "Tekrar kopyalamak için tıkla"
                };
                string cap = item;
                b.Click += (s, e) =>
                {
                    try { LastClipText = cap; Clipboard.SetText(cap); ShowQuickToast("Panoya kopyalandı ✓"); } catch { }
                };
                PanelClipboard.Children.Add(b);
            }
        }

        private void BuildNetworkDiskTab(StackPanel p)
        {
            // 1. Live Network Traffic + Sparkline
            StackPanel spNet;
            p.Children.Add(MinimalRow(out spNet));
            DockPanel hdrN = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button btnFlush = new Button { Content = "🔄 DNS & Winsock Yenile", Padding = new Thickness(10, 4, 10, 4), Background = H("#18253E"), Foreground = H("#00E5FF"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            btnFlush.Click += (s, e) =>
            {
                btnFlush.IsEnabled = false;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = SystemInsight.FlushDnsAndRenew();
                    Dispatcher.BeginInvoke(new Action(() => { btnFlush.IsEnabled = true; LblNetActionLog.Text = res; ShowQuickToast("Ağ önbelleği yenilendi ✓"); }));
                });
            };
            DockPanel.SetDock(btnFlush, Dock.Right);
            hdrN.Children.Add(btnFlush);
            hdrN.Children.Add(new TextBlock { Text = "📡 Canlı Ağ Trafiği & Kimlik", FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), VerticalAlignment = VerticalAlignment.Center });
            spNet.Children.Add(hdrN);

            Grid netNums = new Grid { Margin = new Thickness(0, 2, 0, 6) };
            netNums.ColumnDefinitions.Add(new ColumnDefinition());
            netNums.ColumnDefinitions.Add(new ColumnDefinition());
            LblNetDown = new TextBlock { Text = "↓ 0.00 Mbps", FontSize = 19, FontWeight = FontWeights.ExtraBold, Foreground = H("#00E5FF") };
            LblNetUp = new TextBlock { Text = "↑ 0.00 Mbps", FontSize = 19, FontWeight = FontWeights.ExtraBold, Foreground = H("#10E88A") };
            Grid.SetColumn(LblNetDown, 0); Grid.SetColumn(LblNetUp, 1);
            netNums.Children.Add(LblNetDown); netNums.Children.Add(LblNetUp);
            spNet.Children.Add(netNums);

            LblNetMeta = new TextBlock { Text = "Adaptör okunuyor...", FontSize = 11.2, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
            spNet.Children.Add(LblNetMeta);

            Border netSparkWrap = new Border { Background = H("#0A0E18"), BorderBrush = H("#192236"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7), Height = 52, ClipToBounds = true };
            NetSparkCanvas = new Canvas { Background = MediaBrushes.Transparent };
            netSparkWrap.Child = NetSparkCanvas;
            spNet.Children.Add(netSparkWrap);
            LblNetActionLog = new TextBlock { Text = "", FontSize = 11, Foreground = H("#10E88A"), Margin = new Thickness(0, 5, 0, 0) };
            spNet.Children.Add(LblNetActionLog);

            // 2. Top RAM Processes
            StackPanel spProc;
            p.Children.Add(MinimalRow(out spProc));
            DockPanel hdrP = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            Button btnRefProc = new Button { Content = "↻ Yenile", Padding = new Thickness(9, 4, 9, 4), Background = H("#1A2338"), Foreground = H("#CBD5E1"), BorderThickness = new Thickness(0), FontSize = 11, Cursor = Cursors.Hand };
            btnRefProc.Click += (s, e) => RefreshDrivesAndProcsUi();
            DockPanel.SetDock(btnRefProc, Dock.Right);
            hdrP.Children.Add(btnRefProc);
            hdrP.Children.Add(new TextBlock { Text = "🔥 En Çok RAM Tüketen Uygulamalar (Top 10)", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), VerticalAlignment = VerticalAlignment.Center });
            spProc.Children.Add(hdrP);
            PanelTopProcs = new StackPanel();
            spProc.Children.Add(PanelTopProcs);

            // 3. Disk Drives + Large File Hunter
            StackPanel spDsk;
            p.Children.Add(MinimalRow(out spDsk));
            spDsk.Children.Add(new TextBlock { Text = "💾 Disk Doluluk Haritası & Büyük Dosya Avcısı (>100 MB)", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), Margin = new Thickness(0, 0, 0, 8) });
            PanelDiskDrives = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            spDsk.Children.Add(PanelDiskDrives);

            DockPanel hunterBar = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            CmbLargeFileDrive = new ComboBox { Width = 110, Height = 28, Margin = new Thickness(0, 0, 8, 0) };
            Button btnHunt = new Button { Content = "🔍 Büyük Dosyaları Tara (>100 MB)", Padding = new Thickness(12, 5, 12, 5), Background = H("#0082B3"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11.2, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            btnHunt.Click += (s, e) =>
            {
                string drv = CmbLargeFileDrive.SelectedItem != null ? CmbLargeFileDrive.SelectedItem.ToString() : "C:\\";
                btnHunt.IsEnabled = false;
                PanelLargeFiles.Children.Clear();
                PanelLargeFiles.Children.Add(new TextBlock { Text = drv + " taranıyor, lütfen bekle...", FontSize = 11.2, Foreground = H("#FFB800") });
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    var files = SystemInsight.FindLargeFiles(drv, 100, 15);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        btnHunt.IsEnabled = true;
                        PanelLargeFiles.Children.Clear();
                        if (files.Count == 0)
                        {
                            PanelLargeFiles.Children.Add(new TextBlock { Text = "100 MB üstü dosya bulunamadı.", FontSize = 11, Foreground = H("#8F9DB8") });
                            return;
                        }
                        foreach (var f in files)
                        {
                            DockPanel row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                            string capPath = f.FullPath;
                            Button bOpen = new Button { Content = "Klasörü Aç", Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(8, 0, 0, 0), Background = H("#1B2438"), Foreground = H("#00E5FF"), BorderThickness = new Thickness(0), FontSize = 10.5, Cursor = Cursors.Hand };
                            bOpen.Click += (snd, ev) => DailyTools.OpenSystemTool("explorer.exe", "/select,\"" + capPath + "\"");
                            TextBlock sz = new TextBlock { Text = f.SizeMb >= 1024 ? string.Format("{0:0.00} GB", f.SizeMb / 1024.0) : (f.SizeMb + " MB"), FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = H("#FFB800"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
                            DockPanel.SetDock(bOpen, Dock.Right);
                            DockPanel.SetDock(sz, Dock.Right);
                            row.Children.Add(bOpen); row.Children.Add(sz);
                            row.Children.Add(new TextBlock { Text = f.FileName, FontSize = 11.2, Foreground = H("#DCE6FA"), ToolTip = f.FullPath, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
                            PanelLargeFiles.Children.Add(row);
                        }
                    }));
                });
            };
            DockPanel.SetDock(CmbLargeFileDrive, Dock.Left);
            DockPanel.SetDock(btnHunt, Dock.Left);
            hunterBar.Children.Add(CmbLargeFileDrive);
            hunterBar.Children.Add(btnHunt);
            spDsk.Children.Add(hunterBar);

            PanelLargeFiles = new StackPanel();
            spDsk.Children.Add(PanelLargeFiles);
        }

        private void RefreshDrivesAndProcsUi()
        {
            if (PanelTopProcs != null)
            {
                var procs = SystemInsight.GetTopMemoryProcesses(10);
                PanelTopProcs.Children.Clear();
                foreach (var pr in procs)
                {
                    DockPanel row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
                    int pid = pr.Pid; string nm = pr.Name;
                    Button bKill = new Button { Content = "Sonlandır", Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(5, 0, 0, 0), Background = H("#5E182B"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 10.5, Cursor = Cursors.Hand };
                    bKill.Click += (s, e) => { LblNetActionLog.Text = SystemInsight.KillProcessById(pid, nm); RefreshDrivesAndProcsUi(); };
                    Button bHigh = new Button { Content = "Yüksek Öncelik", Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(5, 0, 0, 0), Background = H("#1B2844"), Foreground = H("#00E5FF"), BorderThickness = new Thickness(0), FontSize = 10.5, Cursor = Cursors.Hand };
                    bHigh.Click += (s, e) => { LblNetActionLog.Text = SystemInsight.BoostProcessPriority(pid, nm); };
                    TextBlock mb = new TextBlock { Text = pr.MemoryMb.ToString("0.0") + " MB", FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = pr.MemoryMb > 1000 ? H("#FF5A79") : H("#CBD5E1"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
                    DockPanel.SetDock(bKill, Dock.Right);
                    DockPanel.SetDock(bHigh, Dock.Right);
                    DockPanel.SetDock(mb, Dock.Right);
                    row.Children.Add(bKill); row.Children.Add(bHigh); row.Children.Add(mb);
                    row.Children.Add(new TextBlock { Text = pr.Name + "  (PID " + pr.Pid + " • " + pr.Priority + ")", FontSize = 11.5, Foreground = H("#E6EEFF"), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
                    PanelTopProcs.Children.Add(row);
                }
            }

            if (PanelDiskDrives != null)
            {
                var drives = SystemInsight.GetDrives();
                PanelDiskDrives.Children.Clear();
                if (CmbLargeFileDrive != null && CmbLargeFileDrive.Items.Count == 0)
                {
                    foreach (var d in drives) CmbLargeFileDrive.Items.Add(d.Name);
                    if (CmbLargeFileDrive.Items.Count > 0) CmbLargeFileDrive.SelectedIndex = 0;
                }
                foreach (var d in drives)
                {
                    StackPanel dsp = new StackPanel { Margin = new Thickness(0, 0, 0, 7) };
                    DockPanel hdr = new DockPanel();
                    MediaBrush col = d.UsedPct >= 90 ? H("#FF3B5C") : (d.UsedPct >= 75 ? H("#FFB800") : H("#10E88A"));
                    TextBlock pct = new TextBlock { Text = string.Format("%{0:0} Dolu  •  {1} GB Boş", d.UsedPct, d.FreeGb), FontSize = 11.2, FontWeight = FontWeights.Bold, Foreground = col };
                    DockPanel.SetDock(pct, Dock.Right);
                    hdr.Children.Add(pct);
                    hdr.Children.Add(new TextBlock { Text = string.Format("{0} ({1} • {2}) — {3} / {4} GB", d.Name, d.Label, d.Format, d.UsedGb, d.TotalGb), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = H("#E6EEFF") });
                    dsp.Children.Add(hdr);
                    dsp.Children.Add(new ProgressBar { Height = 5, Maximum = 100, Value = d.UsedPct, Background = H("#1C2438"), Foreground = col, BorderThickness = new Thickness(0), Margin = new Thickness(0, 4, 0, 0) });
                    PanelDiskDrives.Children.Add(dsp);
                }
            }
        }

        private void OnUtilityTick()
        {
            try
            {
                // 1. Update Shutdown Countdown
                if (LblShutdownStatus != null && DailyTools.ShutdownTargetTime.HasValue)
                    LblShutdownStatus.Text = DailyTools.GetShutdownCountdown();

                // 2. Smart Clipboard Watcher (only when Tab 9 is active so we NEVER block UI thread on clipboard locks!)
                if (ActiveTab == 9 && IsVisible && !ClipboardPaused && Clipboard.ContainsText())
                {
                    string txt = Clipboard.GetText();
                    if (!string.IsNullOrWhiteSpace(txt) && txt != LastClipText)
                    {
                        LastClipText = txt;
                        ClipboardHistory.Remove(txt);
                        ClipboardHistory.Insert(0, txt);
                        if (ClipboardHistory.Count > 15) ClipboardHistory.RemoveAt(15);
                        RenderClipboardHistory();
                    }
                }

                // 3. Live Network Speed & Optional Process Refresh (ONLY when Tab 10 is active & offloaded to background thread!)
                if (ActiveTab == 10 && IsVisible && LblNetDown != null)
                {
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        var net = SystemInsight.SampleNetwork();
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (ActiveTab != 10 || LblNetDown == null) return;
                            LblNetDown.Text = string.Format("↓ {0:0.00} Mbps", net.DownMbps);
                            LblNetUp.Text = string.Format("↑ {0:0.00} Mbps", net.UpMbps);
                            LblNetMeta.Text = string.Format("{0}\nYerel IP: {1}  •  Ağ Geçidi: {2}  •  DNS: {3}  •  Aktif TCP: {4}",
                                net.AdapterName, net.LocalIp, net.Gateway, net.DnsList, net.ActiveTcpCount);
                            NetDownHistory.Enqueue(net.DownMbps);
                            while (NetDownHistory.Count > 45) NetDownHistory.Dequeue();
                            DrawSparkline(NetSparkCanvas, NetDownHistory, 0, Math.Max(10, net.DownMbps * 1.2), ThemeAccents[CurrentThemeIdx]);
                        }));
                    });
                    if (++InsightTickCounter % 5 == 0) RefreshDrivesAndProcsUi();
                }

                // 4. Auto RAM Optimizer (every 30s when enabled)
                if (AutoRamEnabled && ++AutoRamTickCounter >= 30)
                {
                    AutoRamTickCounter = 0;
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        string res = MemoryEngine.DeepPurgeRam(true, false, true);
                        Dispatcher.BeginInvoke(new Action(() => { if (LblAutoRamStatus != null) LblAutoRamStatus.Text = res + " (" + DateTime.Now.ToString("HH:mm:ss") + ")"; }));
                    });
                }

                // 5. Live RAM Engine Stats + Smart Standby Cleaner (ISLC Mode)
                if (ActiveTab == 11 || SmartStandbyEnabled)
                {
                    var rd = MemoryEngine.GetRamDetails();
                    if (ActiveTab == 11 && LblRamHeroUsed != null)
                    {
                        LblRamHeroUsed.Text = string.Format("{0:0.00} / {1:0.0} GB  (%{2:0})", rd.UsedGb, rd.TotalGb, rd.UsedPct);
                        LblRamHeroAvail.Text = string.Format("Boş: {0:0.00} GB", rd.AvailGb);
                        LblRamHeroCache.Text = string.Format("Standby / Önbellek: {0:0.00} GB", rd.SystemCacheGb);
                        LblRamHeroCommit.Text = string.Format("Commit: {0:0.0} / {1:0.0} GB", rd.CommitUsedGb, rd.CommitLimitGb);
                        BarRamEngine.Value = Math.Min(100, rd.UsedPct);
                        BarRamEngine.Foreground = rd.UsedPct >= 85 ? H("#FF3B5C") : (rd.UsedPct >= 70 ? H("#FFB800") : H("#10E88A"));
                    }
                    if (SmartStandbyEnabled)
                    {
                        if (SmartStandbyCooldown > 0) SmartStandbyCooldown--;
                        else if (rd.AvailGb * 1024.0 < SmartStandbyThresholdMb)
                        {
                            SmartStandbyCooldown = 15;
                            ThreadPool.QueueUserWorkItem(_ =>
                            {
                                string res = MemoryEngine.DeepPurgeRam(true, true, true);
                                Dispatcher.BeginInvoke(new Action(() => { if (LblRamEngineLog != null) LblRamEngineLog.Text = "[Oto Standby] " + res; }));
                            });
                        }
                    }
                }
            }
            catch { }
        }

        private void BuildRamAndLimiterTab(StackPanel p)
        {
            // ==================== 1) KERNEL RAM MOTORU & STANDBY CLEANER ====================
            StackPanel spRam;
            p.Children.Add(MinimalRow(out spRam));
            DockPanel ramHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button biRamE = MakeInfoBtn("Kernel RAM Motoru & Standby Temizleyici", "Windows'un arka planda gigabaytlarca şişirdiği Standby List önbelleğini, Modified List'i ve kullanılmayan Working Set'leri doğrudan Windows kernel API (NtSetSystemInformation) ile boşaltır.", "ISLC (Intelligent Standby List Cleaner) ile aynı kernel çağrısını kullanır. Oyunlarda RAM şişmesine bağlı takılmaları (stutter) azaltır ve anında gerçek RAM açar.", "'Akıllı Standby Koruyucu'yu açarsan boş RAM seçtiğin eşiğin altına düştüğünde otomatik temizlik yapar.");
            DockPanel.SetDock(biRamE, Dock.Right); ramHdr.Children.Add(biRamE);
            LblRamHeroAvail = new TextBlock { Text = "Boş: -- GB", FontSize = 14, FontWeight = FontWeights.ExtraBold, Foreground = H("#10E88A"), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(LblRamHeroAvail, Dock.Right); ramHdr.Children.Add(LblRamHeroAvail);
            ramHdr.Children.Add(new TextBlock { Text = "🧠 Kernel Bellek Motoru (Standby & WorkingSet)", FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), VerticalAlignment = VerticalAlignment.Center });
            spRam.Children.Add(ramHdr);

            Grid ramStats = new Grid { Margin = new Thickness(0, 2, 0, 6) };
            ramStats.ColumnDefinitions.Add(new ColumnDefinition());
            ramStats.ColumnDefinitions.Add(new ColumnDefinition());
            ramStats.ColumnDefinitions.Add(new ColumnDefinition());
            LblRamHeroUsed = new TextBlock { Text = "-- / -- GB", FontSize = 12, FontWeight = FontWeights.Bold, Foreground = H("#00E5FF") };
            LblRamHeroCache = new TextBlock { Text = "Standby / Önbellek: -- GB", FontSize = 11.5, Foreground = H("#FFB800"), HorizontalAlignment = HorizontalAlignment.Center };
            LblRamHeroCommit = new TextBlock { Text = "Commit: -- / -- GB", FontSize = 11.5, Foreground = H("#C48BFF"), HorizontalAlignment = HorizontalAlignment.Right };
            Grid.SetColumn(LblRamHeroUsed, 0); Grid.SetColumn(LblRamHeroCache, 1); Grid.SetColumn(LblRamHeroCommit, 2);
            ramStats.Children.Add(LblRamHeroUsed); ramStats.Children.Add(LblRamHeroCache); ramStats.Children.Add(LblRamHeroCommit);
            spRam.Children.Add(ramStats);

            BarRamEngine = new ProgressBar { Height = 7, Maximum = 100, Background = H("#1C2438"), Foreground = H("#10E88A"), BorderThickness = new Thickness(0), Margin = new Thickness(0, 0, 0, 10) };
            spRam.Children.Add(BarRamEngine);

            WrapPanel ramBtns = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            Button btnDeepPurge = new Button { Content = "⚡ Derin RAM Temizle (Standby + Modified + WorkingSet)", Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 6, 4), Background = H("#00B870"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnDeepPurge.Click += (s, e) =>
            {
                btnDeepPurge.IsEnabled = false; LblRamEngineLog.Text = "Kernel bellek listeleri boşaltılıyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = MemoryEngine.DeepPurgeRam(true, true, true);
                    Dispatcher.BeginInvoke(new Action(() => { btnDeepPurge.IsEnabled = true; LblRamEngineLog.Text = res; ShowQuickToast(res.Split('•')[0].Trim()); }));
                });
            };
            Button btnStandbyOnly = new Button { Content = "🧹 Sadece Standby Önbelleği Boşalt", Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 6, 4), Background = H("#1B2844"), Foreground = H("#00E5FF"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            btnStandbyOnly.Click += (s, e) =>
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = MemoryEngine.DeepPurgeRam(true, false, false);
                    Dispatcher.BeginInvoke(new Action(() => { LblRamEngineLog.Text = res; ShowQuickToast(res.Split('•')[0].Trim()); }));
                });
            };
            ramBtns.Children.Add(btnDeepPurge); ramBtns.Children.Add(btnStandbyOnly);
            spRam.Children.Add(ramBtns);

            // Smart Standby Auto-Cleaner (ISLC Mode)
            DockPanel islcRow = new DockPanel { Margin = new Thickness(0, 2, 0, 8) };
            ComboBox cmbIslcMb = new ComboBox { Width = 140, Height = 26 };
            cmbIslcMb.Items.Add("Boş < 2 GB olunca"); cmbIslcMb.Items.Add("Boş < 4 GB olunca"); cmbIslcMb.Items.Add("Boş < 6 GB olunca"); cmbIslcMb.Items.Add("Boş < 8 GB olunca");
            cmbIslcMb.SelectedIndex = 1;
            cmbIslcMb.SelectionChanged += (s, e) =>
            {
                int[] vals = { 2048, 4096, 6144, 8192 };
                if (cmbIslcMb.SelectedIndex >= 0 && cmbIslcMb.SelectedIndex < vals.Length) SmartStandbyThresholdMb = vals[cmbIslcMb.SelectedIndex];
            };
            DockPanel.SetDock(cmbIslcMb, Dock.Right);
            CheckBox chkIslc = new CheckBox { Content = "🛡 Akıllı Standby Koruyucu (ISLC Modu — Boş RAM düşünce otomatik boşaltır)", Foreground = H("#EEF4FF"), FontSize = 11.2, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            chkIslc.Click += (s, e) =>
            {
                SmartStandbyEnabled = chkIslc.IsChecked == true;
                SmartStandbyCooldown = 0;
                LblRamEngineLog.Text = SmartStandbyEnabled ? ("✓ Akıllı Standby Koruyucu aktif (Eşik: " + (SmartStandbyThresholdMb / 1024) + " GB)") : "Akıllı Standby Koruyucu kapatıldı.";
            };
            islcRow.Children.Add(cmbIslcMb); islcRow.Children.Add(chkIslc);
            spRam.Children.Add(islcRow);

            // Fix Windows Broken RAM Management
            Border fixBox = new Border { Background = H("#0D1220"), BorderBrush = H("#1E2942"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 2, 0, 6) };
            StackPanel fsp = new StackPanel();
            fsp.Children.Add(new TextBlock { Text = "🔧 Windows Bozuk RAM Yönetimini Düzenle (Kalıcı Optimizasyon)", FontSize = 12, FontWeight = FontWeights.Bold, Foreground = H("#FFB800"), Margin = new Thickness(0, 0, 0, 6) });
            CheckBox chkNoComp = new CheckBox { Content = "Memory Compression (RAM Sıkıştırma) Kapat — CPU yükünü ve oyun içi takılmayı azaltır (16GB+ RAM için ideal)", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 10.8, Margin = new Thickness(0, 0, 0, 4) };
            CheckBox chkNoSysMain = new CheckBox { Content = "SysMain (Superfetch) Devre Dışı Bırak — Gereksiz arka plan RAM şişmesini ve disk okumasını keser", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 10.8, Margin = new Thickness(0, 0, 0, 4) };
            CheckBox chkKernPage = new CheckBox { Content = "Kernel Paging & Cache Optimize Et (DisablePagingExecutive=1, LargeSystemCache=0)", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 10.8, Margin = new Thickness(0, 0, 0, 8) };
            fsp.Children.Add(chkNoComp); fsp.Children.Add(chkNoSysMain); fsp.Children.Add(chkKernPage);

            WrapPanel fixBtns = new WrapPanel();
            Button btnFixRam = new Button { Content = "🛠 Windows RAM Yönetimini Düzenle", Padding = new Thickness(11, 6, 11, 6), Margin = new Thickness(0, 0, 6, 2), Background = H("#0082B3"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11.2, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnFixRam.Click += (s, e) =>
            {
                bool c1 = chkNoComp.IsChecked == true, c2 = chkNoSysMain.IsChecked == true, c3 = chkKernPage.IsChecked == true;
                btnFixRam.IsEnabled = false; LblRamEngineLog.Text = "Windows bellek yönetimi düzenleniyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = MemoryEngine.FixWindowsRamManagement(c1, c2, c3);
                    Dispatcher.BeginInvoke(new Action(() => { btnFixRam.IsEnabled = true; LblRamEngineLog.Text = res; ShowQuickToast("Windows RAM Yönetimi Optimize Edildi ✓"); }));
                });
            };
            Button btnRestRam = new Button { Content = "Varsayılana Dön", Padding = new Thickness(10, 6, 10, 6), Background = H("#232B42"), Foreground = H("#CBD5E1"), BorderThickness = new Thickness(0), FontSize = 11, Cursor = Cursors.Hand };
            btnRestRam.Click += (s, e) =>
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = MemoryEngine.RestoreWindowsRamDefaults();
                    Dispatcher.BeginInvoke(new Action(() => { LblRamEngineLog.Text = res; }));
                });
            };
            fixBtns.Children.Add(btnFixRam); fixBtns.Children.Add(btnRestRam);
            fsp.Children.Add(fixBtns);
            fixBox.Child = fsp;
            spRam.Children.Add(fixBox);

            LblRamEngineLog = new TextBlock { Text = "", FontSize = 11, Foreground = H("#7DD3FC"), TextWrapping = TextWrapping.Wrap };
            spRam.Children.Add(LblRamEngineLog);
        }

        private void BuildAppLimiterTab(StackPanel p)
        {
            // ==================== UYGULAMA BAZLI KAYNAK SINIRLAYICI ====================
            StackPanel spLim;
            p.Children.Add(MinimalRow(out spLim));
            DockPanel limHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            Button biLim = MakeInfoBtn("Uygulama Bazlı Kaynak Sınırlayıcı", "Seçtiğin herhangi bir uygulamaya (Chrome, Discord, Steam, OBS vb.) gerçek Windows kernel sınırları koyar: CPU % tavanı (Job Object), RAM tavanı (Hard Working Set), İnternet hız limiti (Windows QoS) ve GPU tercihi (iGPU / dGPU + EcoQoS).", "Tüm sınırlar gerçek Windows API'leri ile uygulanır; 'Sınırı Kaldır' veya 'Tümünü Temizle' ile anında eski haline döner.", "Oyun oynarken arka plandaki tarayıcıya örn. 'RAM <= 512 MB, CPU <= %15, İnternet <= 500 KB/s, GPU: Güç Tasarrufu' vererek FPS'ini koruyabilirsin.");
            Button btnRefLim = new Button { Content = "↻ Listeyi Yenile", Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(0, 0, 4, 0), Background = H("#1A2338"), Foreground = H("#00E5FF"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            btnRefLim.Click += (s, e) => RefreshLimiterAppsUi();
            DockPanel.SetDock(biLim, Dock.Right); DockPanel.SetDock(btnRefLim, Dock.Right);
            limHdr.Children.Add(biLim); limHdr.Children.Add(btnRefLim);
            limHdr.Children.Add(new TextBlock { Text = "🎛 Uygulama Bazlı Kaynak Sınırlayıcı (RAM • CPU • İnternet • GPU)", FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), VerticalAlignment = VerticalAlignment.Center });
            spLim.Children.Add(limHdr);

            // App Selector
            DockPanel appRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            TextBlock lblSelApp = new TextBlock { Text = "Hedef Uygulama:", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = H("#CBD5E1"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            DockPanel.SetDock(lblSelApp, Dock.Left);
            CmbLimitApp = new ComboBox { Height = 30 };
            appRow.Children.Add(lblSelApp); appRow.Children.Add(CmbLimitApp);
            spLim.Children.Add(appRow);

            // 4-Column Limit Grid (RAM, CPU %, Internet, GPU)
            Grid limGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            limGrid.ColumnDefinitions.Add(new ColumnDefinition());
            limGrid.ColumnDefinitions.Add(new ColumnDefinition());
            limGrid.ColumnDefinitions.Add(new ColumnDefinition());
            limGrid.ColumnDefinitions.Add(new ColumnDefinition());

            // Col 0: RAM Limit
            StackPanel cRam = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
            cRam.Children.Add(new TextBlock { Text = "🧠 RAM Limiti", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = H("#C48BFF"), Margin = new Thickness(0, 0, 0, 4) });
            ComboBox cmbRamCap = new ComboBox { Height = 28 };
            string[] ramOpts = { "Sınırsız", "128 MB", "256 MB", "512 MB", "1024 MB (1 GB)", "2048 MB (2 GB)", "4096 MB (4 GB)" };
            int[] ramVals = { 0, 128, 256, 512, 1024, 2048, 4096 };
            foreach (string o in ramOpts) cmbRamCap.Items.Add(o);
            cmbRamCap.SelectedIndex = 0;
            cRam.Children.Add(cmbRamCap);
            Grid.SetColumn(cRam, 0); limGrid.Children.Add(cRam);

            // Col 1: CPU % Limit
            StackPanel cCpu = new StackPanel { Margin = new Thickness(3, 0, 3, 0) };
            cCpu.Children.Add(new TextBlock { Text = "⚙ CPU % Tavanı", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = H("#00E5FF"), Margin = new Thickness(0, 0, 0, 4) });
            ComboBox cmbCpuCap = new ComboBox { Height = 28 };
            string[] cpuOpts = { "Sınırsız", "%10 Tavan", "%20 Tavan", "%30 Tavan", "%50 Tavan", "%75 Tavan" };
            int[] cpuVals = { 0, 10, 20, 30, 50, 75 };
            foreach (string o in cpuOpts) cmbCpuCap.Items.Add(o);
            cmbCpuCap.SelectedIndex = 0;
            cCpu.Children.Add(cmbCpuCap);
            Grid.SetColumn(cCpu, 1); limGrid.Children.Add(cCpu);

            // Col 2: Internet Bandwidth Limit
            StackPanel cNet = new StackPanel { Margin = new Thickness(3, 0, 3, 0) };
            cNet.Children.Add(new TextBlock { Text = "🌐 İnternet Limiti", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = H("#10E88A"), Margin = new Thickness(0, 0, 0, 4) });
            ComboBox cmbNetCap = new ComboBox { Height = 28 };
            string[] netOpts = { "Sınırsız", "250 KB/s", "500 KB/s", "1 MB/s", "2 MB/s", "5 MB/s", "10 MB/s" };
            int[] netVals = { 0, 250, 500, 1000, 2000, 5000, 10000 };
            foreach (string o in netOpts) cmbNetCap.Items.Add(o);
            cmbNetCap.SelectedIndex = 0;
            cNet.Children.Add(cmbNetCap);
            Grid.SetColumn(cNet, 2); limGrid.Children.Add(cNet);

            // Col 3: GPU Preference
            StackPanel cGpu = new StackPanel { Margin = new Thickness(6, 0, 0, 0) };
            cGpu.Children.Add(new TextBlock { Text = "🎮 GPU Tercihi", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = H("#FFB800"), Margin = new Thickness(0, 0, 0, 4) });
            ComboBox cmbGpuCap = new ComboBox { Height = 28 };
            cmbGpuCap.Items.Add("Varsayılan");
            cmbGpuCap.Items.Add("Güç Tasarrufu (iGPU / Düşük)");
            cmbGpuCap.Items.Add("Yüksek Performans (dGPU)");
            cmbGpuCap.SelectedIndex = 0;
            cGpu.Children.Add(cmbGpuCap);
            Grid.SetColumn(cGpu, 3); limGrid.Children.Add(cGpu);

            spLim.Children.Add(limGrid);

            // Extra row: Core Affinity + EcoQoS + Apply/Clear Buttons
            DockPanel extraLim = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            ComboBox cmbCoreLim = new ComboBox { Width = 145, Height = 26, Margin = new Thickness(0, 0, 10, 0) };
            cmbCoreLim.Items.Add("Tüm Çekirdekler"); cmbCoreLim.Items.Add("Son 1 Çekirdek"); cmbCoreLim.Items.Add("Son 2 Çekirdek"); cmbCoreLim.Items.Add("Son 4 Çekirdek");
            cmbCoreLim.SelectedIndex = 0;
            int[] coreVals = { 0, 1, 2, 4 };
            CheckBox chkEcoQos = new CheckBox { Content = "🍃 EcoQoS (Düşük Güç / Arka Plan Modu)", Foreground = H("#CBD5E1"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(cmbCoreLim, Dock.Left);
            extraLim.Children.Add(cmbCoreLim); extraLim.Children.Add(chkEcoQos);
            spLim.Children.Add(extraLim);

            WrapPanel limBtns = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            Button btnApplyLim = new Button { Content = "🔒 Seçili Uygulamaya Sınırları Uygula", Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 6, 4), Background = H("#0082B3"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnApplyLim.Click += (s, e) =>
            {
                int idx = CmbLimitApp.SelectedIndex;
                if (idx < 0 || idx >= LimitAppItems.Count) { LblLimiterLog.Text = "Önce listeden bir uygulama seç!"; return; }
                var app = LimitAppItems[idx];
                int rCap = ramVals[Math.Max(0, cmbRamCap.SelectedIndex)];
                int cCap = cpuVals[Math.Max(0, cmbCpuCap.SelectedIndex)];
                int nCap = netVals[Math.Max(0, cmbNetCap.SelectedIndex)];
                int coreCap = coreVals[Math.Max(0, cmbCoreLim.SelectedIndex)];
                string gMode = cmbGpuCap.SelectedItem != null ? cmbGpuCap.SelectedItem.ToString() : "Varsayılan";
                bool eco = chkEcoQos.IsChecked == true;
                btnApplyLim.IsEnabled = false;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = AppLimiter.ApplyLimits(app.Name, app.ExePath, cCap, rCap, nCap, gMode, eco, coreCap);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        btnApplyLim.IsEnabled = true;
                        LblLimiterLog.Text = res;
                        ShowQuickToast(app.Name + " sınırlandırıldı 🔒");
                        RenderActiveLimits();
                    }));
                });
            };
            Button btnClearAllLim = new Button { Content = "🔓 Tüm Sınırları Temizle", Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 4), Background = H("#5E182B"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            btnClearAllLim.Click += (s, e) =>
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = AppLimiter.RemoveAllLimits();
                    Dispatcher.BeginInvoke(new Action(() => { LblLimiterLog.Text = res; RenderActiveLimits(); }));
                });
            };
            limBtns.Children.Add(btnApplyLim); limBtns.Children.Add(btnClearAllLim);
            spLim.Children.Add(limBtns);

            LblLimiterLog = new TextBlock { Text = "", FontSize = 11, Foreground = H("#10E88A"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            spLim.Children.Add(LblLimiterLog);

            spLim.Children.Add(new TextBlock { Text = "AKTİF UYGULAMA SINIRLARI", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = H("#64748B"), Margin = new Thickness(0, 2, 0, 5) });
            PanelActiveLimits = new StackPanel();
            RenderActiveLimits();
            spLim.Children.Add(PanelActiveLimits);
        }

        private void RefreshLimiterAppsUi()
        {
            if (CmbLimitApp == null) return;
            LimitAppItems = AppLimiter.GetRunningApps();
            CmbLimitApp.Items.Clear();
            foreach (var a in LimitAppItems)
                CmbLimitApp.Items.Add(string.Format("{0}.exe  —  {1:0.0} MB RAM  ({2})", a.Name, a.RamMb, a.Priority));
            if (CmbLimitApp.Items.Count > 0) CmbLimitApp.SelectedIndex = 0;
        }

        private void RenderActiveLimits()
        {
            if (PanelActiveLimits == null) return;
            PanelActiveLimits.Children.Clear();
            if (AppLimiter.ActiveRules.Count == 0)
            {
                PanelActiveLimits.Children.Add(new TextBlock { Text = "Henüz aktif uygulama sınırlaması yok.", FontSize = 11, Foreground = H("#7A8AA8") });
                return;
            }
            foreach (var kv in AppLimiter.ActiveRules)
            {
                var r = kv.Value;
                string pName = r.ProcessName;
                DockPanel row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
                Button bRem = new Button { Content = "Sınırı Kaldır", Padding = new Thickness(9, 3, 9, 3), Background = H("#2A1B2E"), Foreground = H("#FF6B81"), BorderThickness = new Thickness(0), FontSize = 10.5, Cursor = Cursors.Hand };
                bRem.Click += (s, e) =>
                {
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        string msg = AppLimiter.RemoveLimit(pName);
                        Dispatcher.BeginInvoke(new Action(() => { LblLimiterLog.Text = msg; RenderActiveLimits(); }));
                    });
                };
                DockPanel.SetDock(bRem, Dock.Right);
                row.Children.Add(bRem);
                List<string> tags = new List<string>();
                if (r.RamCapMb > 0) tags.Add("RAM<=" + r.RamCapMb + "MB");
                if (r.CpuCapPct > 0) tags.Add("CPU<=%" + r.CpuCapPct);
                if (r.NetCapKbps > 0) tags.Add("Net<=" + r.NetCapKbps + "KB/s");
                if (!string.IsNullOrEmpty(r.GpuMode) && r.GpuMode != "Varsayılan") tags.Add(r.GpuMode);
                if (r.EcoMode) tags.Add("EcoQoS");
                row.Children.Add(new TextBlock { Text = "🔒 " + r.ProcessName + ".exe  •  " + (tags.Count > 0 ? string.Join(" | ", tags.ToArray()) : "Sınır yok"), FontSize = 11.5, Foreground = H("#E6EEFF"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                PanelActiveLimits.Children.Add(row);
            }
        }

        private static string HotkeyCfgPath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KontrolPanel");
                try { Directory.CreateDirectory(dir); } catch { }
                return Path.Combine(dir, "recorder_hotkeys.txt");
            }
        }

        private void LoadHotkeyPrefs()
        {
            try
            {
                if (File.Exists(HotkeyCfgPath))
                {
                    string[] parts = File.ReadAllText(HotkeyCfgPath).Trim().Split(',');
                    if (parts.Length >= 3)
                    {
                        int.TryParse(parts[0], out HkSsIdx);
                        int.TryParse(parts[1], out HkRecIdx);
                        int.TryParse(parts[2], out HkReplayIdx);
                        if (parts.Length >= 4) int.TryParse(parts[3], out HkHudIdx);
                    }
                }
            }
            catch { }
        }

        private void RegisterGlobalRecorderHotkeys()
        {
            try
            {
                LoadHotkeyPrefs();
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                Native.UnregisterHotKey(hwnd, 9001);
                Native.UnregisterHotKey(hwnd, 9002);
                Native.UnregisterHotKey(hwnd, 9003);
                Native.UnregisterHotKey(hwnd, 9004);

                // SS options: 0=Alt+F9, 1=Ctrl+Shift+F9, 2=Alt+S, 3=F9
                uint[] ssMods = { Native.MOD_ALT, Native.MOD_CONTROL | Native.MOD_SHIFT, Native.MOD_ALT, 0 };
                uint[] ssVks  = { 0x78, 0x78, 0x53, 0x78 };
                // Rec options: 0=Alt+F10, 1=Ctrl+Shift+F10, 2=Ctrl+F10, 3=F10
                uint[] recMods = { Native.MOD_ALT, Native.MOD_CONTROL | Native.MOD_SHIFT, Native.MOD_CONTROL, 0 };
                uint[] recVks  = { 0x79, 0x79, 0x79, 0x79 };
                // Replay options: 0=Alt+F11, 1=Ctrl+Shift+F11, 2=Alt+G, 3=F11
                uint[] repMods = { Native.MOD_ALT, Native.MOD_CONTROL | Native.MOD_SHIFT, Native.MOD_ALT, 0 };
                uint[] repVks  = { 0x7A, 0x7A, 0x47, 0x7A };
                int i1 = Math.Max(0, Math.Min(3, HkSsIdx));
                int i2 = Math.Max(0, Math.Min(3, HkRecIdx));
                int i3 = Math.Max(0, Math.Min(3, HkReplayIdx));

                bool ok1 = Native.RegisterHotKey(hwnd, 9001, ssMods[i1], ssVks[i1]);
                bool ok2 = Native.RegisterHotKey(hwnd, 9002, recMods[i2], recVks[i2]);
                bool ok3 = Native.RegisterHotKey(hwnd, 9003, repMods[i3], repVks[i3]);

                // HUD Toggle options: 0=Alt+H, 1=Alt+F12, 2=Ctrl+Shift+O, 3=Kapalı
                if (HkHudIdx >= 0 && HkHudIdx <= 2)
                {
                    uint[] hudMods = { Native.MOD_ALT, Native.MOD_ALT, Native.MOD_CONTROL | Native.MOD_SHIFT };
                    uint[] hudVks  = { 0x48, 0x7B, 0x4F };
                    Native.RegisterHotKey(hwnd, 9004, hudMods[HkHudIdx], hudVks[HkHudIdx]);
                }

                if (LblHotkeyStatus != null)
                    LblHotkeyStatus.Text = string.Format("Kısayollar aktif ✓  (SS:{0} • Kayıt:{1} • Replay:{2})", ok1 ? "✓" : "!", ok2 ? "✓" : "!", ok3 ? "✓" : "!");
            }
            catch { }
        }

        private void TriggerScreenshotUi(bool allMonitors)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string savedPath;
                string msg = ScreenRecorder.TakeScreenshot(allMonitors, out savedPath);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (LblRecStatus != null) LblRecStatus.Text = msg;
                    ShowQuickToast("📸 SS Kaydedildi & Kopyalandı ✓");
                }));
            });
        }

        private void ToggleLiveRecordingUi()
        {
            if (ScreenRecorder.IsLiveRecording)
            {
                string msg = ScreenRecorder.StopLiveRecording();
                if (LblRecStatus != null) LblRecStatus.Text = msg;
                if (BtnLiveRecToggle != null) { BtnLiveRecToggle.Content = "🔴 Canlı Video Kaydı Başlat"; BtnLiveRecToggle.Background = H("#B91C1C"); }
                ShowQuickToast("⏹ Video kaydedildi ✓");
            }
            else
            {
                int fps = (CmbRecFps != null && CmbRecFps.SelectedIndex == 1) ? 60 : 30;
                string msg = ScreenRecorder.StartLiveRecording(fps);
                if (LblRecStatus != null) LblRecStatus.Text = msg;
                if (ScreenRecorder.IsLiveRecording && BtnLiveRecToggle != null)
                {
                    BtnLiveRecToggle.Content = "⏹ Kaydı Durdur & Kaydet";
                    BtnLiveRecToggle.Background = H("#0082B3");
                    ShowQuickToast("🔴 Kayıt Başladı (" + fps + " FPS)");
                }
            }
        }

        private void ToggleInstantReplayUi()
        {
            if (ScreenRecorder.IsReplayRunning)
            {
                string msg = ScreenRecorder.StopInstantReplay();
                if (LblReplayStatus != null) LblReplayStatus.Text = msg;
                if (BtnReplayToggle != null) { BtnReplayToggle.Content = "▶ Geçmişe Dönük Kaydı Başlat"; BtnReplayToggle.Background = H("#0082B3"); }
            }
            else
            {
                int[] minVals = { 1, 5, 10, 20, 30 };
                int mins = (CmbReplayMins != null && CmbReplayMins.SelectedIndex >= 0 && CmbReplayMins.SelectedIndex < minVals.Length)
                    ? minVals[CmbReplayMins.SelectedIndex] : 20;
                int fps = (CmbRecFps != null && CmbRecFps.SelectedIndex == 1) ? 60 : 30;
                string msg = ScreenRecorder.StartInstantReplay(mins, fps);
                if (LblReplayStatus != null) LblReplayStatus.Text = msg;
                if (ScreenRecorder.IsReplayRunning && BtnReplayToggle != null)
                {
                    BtnReplayToggle.Content = "⏹ Geçmişe Dönük Kaydı Durdur";
                    BtnReplayToggle.Background = H("#8F1830");
                    ShowQuickToast("⏪ Son " + mins + " dk Replay Aktif ✓");
                }
            }
        }

        private void SaveInstantReplayUi()
        {
            if (LblReplayStatus != null) LblReplayStatus.Text = "⏪ Geçmişe dönük kayıt MP4 olarak birleştiriliyor...";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string msg = ScreenRecorder.SaveInstantReplayNow();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (LblReplayStatus != null) LblReplayStatus.Text = msg;
                    ShowQuickToast("⏪ Replay Kaydedildi ✓");
                }));
            });
        }

        private void BuildRecorderAndShortcutsTab(StackPanel p)
        {
            LoadHotkeyPrefs();

            // ==================== 1) SCREENSHOT, LIVE RECORDING & 20-MIN INSTANT REPLAY ====================
            Grid topRec = new Grid();
            topRec.ColumnDefinitions.Add(new ColumnDefinition());
            topRec.ColumnDefinitions.Add(new ColumnDefinition());

            // Left: SS + Live Video Recording
            StackPanel spRec;
            Border bRec = MinimalRow(out spRec); bRec.Margin = new Thickness(0, 0, 5, 10);
            Grid.SetColumn(bRec, 0); topRec.Children.Add(bRec);
            DockPanel recHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button btnOpenDir = new Button { Content = "📁 Klasörü Aç", Padding = new Thickness(8, 3, 8, 3), Background = H("#1A2338"), Foreground = H("#00E5FF"), BorderThickness = new Thickness(0), FontSize = 10.5, Cursor = Cursors.Hand };
            btnOpenDir.Click += (s, e) => { ScreenRecorder.EnsureDirs(); DailyTools.OpenSystemTool("explorer.exe", "\"" + ScreenRecorder.BaseOutDir + "\""); };
            DockPanel.SetDock(btnOpenDir, Dock.Right);
            recHdr.Children.Add(btnOpenDir);
            recHdr.Children.Add(new TextBlock { Text = "📸 Ekran Görüntüsü (SS) & Canlı Video", FontSize = 12.8, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), VerticalAlignment = VerticalAlignment.Center });
            spRec.Children.Add(recHdr);

            WrapPanel ssRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 7) };
            Button bSsMain = new Button { Content = "📸 SS Al (Ana Ekran)", Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 6, 4), Background = H("#1B2844"), Foreground = H("#00E5FF"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bSsMain.Click += (s, e) => TriggerScreenshotUi(false);
            Button bSsAll = new Button { Content = "🖥 SS Al (Tüm Ekranlar)", Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 6, 4), Background = H("#1A2236"), Foreground = H("#CBD5E1"), BorderThickness = new Thickness(0), FontSize = 11, Cursor = Cursors.Hand };
            bSsAll.Click += (s, e) => TriggerScreenshotUi(true);
            ssRow.Children.Add(bSsMain); ssRow.Children.Add(bSsAll);
            spRec.Children.Add(ssRow);

            DockPanel vidRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            CmbRecFps = new ComboBox { Width = 78, Height = 30, Margin = new Thickness(0, 0, 6, 0) };
            CmbRecFps.Items.Add("30 FPS"); CmbRecFps.Items.Add("60 FPS"); CmbRecFps.SelectedIndex = 0;
            DockPanel.SetDock(CmbRecFps, Dock.Left);
            BtnLiveRecToggle = new Button { Content = "🔴 Canlı Video Kaydı Başlat", Height = 30, Background = H("#B91C1C"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11.2, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            BtnLiveRecToggle.Click += (s, e) => ToggleLiveRecordingUi();
            vidRow.Children.Add(CmbRecFps); vidRow.Children.Add(BtnLiveRecToggle);
            spRec.Children.Add(vidRow);

            bool hasFf = !string.IsNullOrEmpty(ScreenRecorder.FindFfmpegExe());
            Button btnInstFf = new Button
            {
                Content = hasFf ? "✓ Video Motoru (FFmpeg) Hazır" : "📥 Video Motoru (FFmpeg) Kur (Tek Tık)",
                Height = 28, Margin = new Thickness(0, 0, 0, 5),
                Background = hasFf ? H("#102822") : H("#2B1842"), Foreground = hasFf ? H("#10E88A") : H("#D8B4FE"),
                BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand
            };
            btnInstFf.Click += (s, e) =>
            {
                btnInstFf.IsEnabled = false;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = ScreenRecorder.InstallFfmpeg(prog => Dispatcher.BeginInvoke(new Action(() => LblRecStatus.Text = prog)));
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        btnInstFf.IsEnabled = true;
                        LblRecStatus.Text = res;
                        if (!string.IsNullOrEmpty(ScreenRecorder.FindFfmpegExe())) { btnInstFf.Content = "✓ Video Motoru (FFmpeg) Hazır"; btnInstFf.Background = H("#102822"); btnInstFf.Foreground = H("#10E88A"); }
                    }));
                });
            };
            spRec.Children.Add(btnInstFf);

            LblRecStatus = new TextBlock { Text = "Kayıtlar: Masaüstü\\KontrolPanel_Kayitlar\\ (SS panoya da kopyalanır)", FontSize = 10.5, Foreground = H("#8F9DB8"), TextWrapping = TextWrapping.Wrap };
            spRec.Children.Add(LblRecStatus);

            // Right: Instant Replay (Last 1 / 5 / 10 / 20 / 30 Minutes!)
            StackPanel spRep;
            Border bRep = MinimalRow(out spRep); bRep.Margin = new Thickness(5, 0, 0, 10);
            Grid.SetColumn(bRep, 1); topRec.Children.Add(bRep);
            DockPanel repHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button biRep = MakeInfoBtn("Geçmişe Dönük Kayıt (Instant Replay)", "NVIDIA ShadowPlay / AMD ReLive gibi arka planda sürekli dairesel tampon (30 sn'lik segmentler) tutar. Oyun sırasında güzel bir an yaşandığında tek tuşla son 20 dakikayı 1 saniyede MP4 kaydedersin!", "Geçici tampon diskte şişme yapmaz (sürekli en eski segmentin üzerine yazar). Kaydet dediğinde re-encode yapmadan kayıpsız birleştirir.", "Önce Video Motoru (FFmpeg)'yi kur, sonra 'Geçmişe Dönük Kaydı Başlat'a bas.");
            DockPanel.SetDock(biRep, Dock.Right); repHdr.Children.Add(biRep);
            repHdr.Children.Add(new TextBlock { Text = "⏪ Geçmişe Dönük Kayıt (Son 20 Dakika!)", FontSize = 12.8, FontWeight = FontWeights.Bold, Foreground = H("#FFB800"), VerticalAlignment = VerticalAlignment.Center });
            spRep.Children.Add(repHdr);

            DockPanel repSel = new DockPanel { Margin = new Thickness(0, 0, 0, 7) };
            CmbReplayMins = new ComboBox { Width = 118, Height = 28, Margin = new Thickness(0, 0, 6, 0) };
            CmbReplayMins.Items.Add("Son 1 Dakika"); CmbReplayMins.Items.Add("Son 5 Dakika");
            CmbReplayMins.Items.Add("Son 10 Dakika"); CmbReplayMins.Items.Add("Son 20 Dakika"); CmbReplayMins.Items.Add("Son 30 Dakika");
            CmbReplayMins.SelectedIndex = 3; // Default: 20 minutes!
            DockPanel.SetDock(CmbReplayMins, Dock.Left);
            BtnReplayToggle = new Button { Content = "▶ Geçmişe Dönük Kaydı Başlat", Height = 28, Background = H("#0082B3"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            BtnReplayToggle.Click += (s, e) => ToggleInstantReplayUi();
            repSel.Children.Add(CmbReplayMins); repSel.Children.Add(BtnReplayToggle);
            spRep.Children.Add(repSel);

            Button btnSaveReplay = new Button { Content = "💾 ŞİMDİ KAYDET (Geçmişi MP4 Olarak Al)", Height = 32, Margin = new Thickness(0, 0, 0, 6), Background = H("#00B870"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11.2, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnSaveReplay.Click += (s, e) => SaveInstantReplayUi();
            spRep.Children.Add(btnSaveReplay);

            LblReplayStatus = new TextBlock { Text = "Kapalı — Başlattığında son 20 dakikayı arka planda hazır tutar", FontSize = 10.5, Foreground = H("#8F9DB8"), TextWrapping = TextWrapping.Wrap };
            spRep.Children.Add(LblReplayStatus);

            p.Children.Add(topRec);

            // ==================== 2) GLOBAL HOTKEY ASSIGNMENT ====================
            StackPanel spHk;
            p.Children.Add(MinimalRow(out spHk));
            spHk.Children.Add(new TextBlock { Text = "⌨ Kayıt & SS Kısayol Tuşu Atama (Oyun İçinden Bile Çalışır)", FontSize = 12.8, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), Margin = new Thickness(0, 0, 0, 8) });
            Grid hkGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            hkGrid.ColumnDefinitions.Add(new ColumnDefinition());
            hkGrid.ColumnDefinitions.Add(new ColumnDefinition());
            hkGrid.ColumnDefinitions.Add(new ColumnDefinition());
            hkGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel hk1 = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
            hk1.Children.Add(new TextBlock { Text = "📸 SS Al Tuşu", FontSize = 10.5, Foreground = H("#00E5FF"), Margin = new Thickness(0, 0, 0, 3) });
            CmbHkSs = new ComboBox { Height = 26 };
            CmbHkSs.Items.Add("Alt + F9"); CmbHkSs.Items.Add("Ctrl + Shift + F9"); CmbHkSs.Items.Add("Alt + S"); CmbHkSs.Items.Add("F9");
            CmbHkSs.SelectedIndex = Math.Max(0, Math.Min(3, HkSsIdx));
            hk1.Children.Add(CmbHkSs); Grid.SetColumn(hk1, 0);

            StackPanel hk2 = new StackPanel { Margin = new Thickness(3, 0, 3, 0) };
            hk2.Children.Add(new TextBlock { Text = "🔴 Canlı Kayıt Tuşu", FontSize = 10.5, Foreground = H("#FF5A79"), Margin = new Thickness(0, 0, 0, 3) });
            CmbHkRec = new ComboBox { Height = 26 };
            CmbHkRec.Items.Add("Alt + F10"); CmbHkRec.Items.Add("Ctrl + Shift + F10"); CmbHkRec.Items.Add("Ctrl + F10"); CmbHkRec.Items.Add("F10");
            CmbHkRec.SelectedIndex = Math.Max(0, Math.Min(3, HkRecIdx));
            hk2.Children.Add(CmbHkRec); Grid.SetColumn(hk2, 1);

            StackPanel hk3 = new StackPanel { Margin = new Thickness(3, 0, 8, 0) };
            hk3.Children.Add(new TextBlock { Text = "⏪ Replay Kaydet Tuşu", FontSize = 10.5, Foreground = H("#FFB800"), Margin = new Thickness(0, 0, 0, 3) });
            CmbHkReplay = new ComboBox { Height = 26 };
            CmbHkReplay.Items.Add("Alt + F11"); CmbHkReplay.Items.Add("Ctrl + Shift + F11"); CmbHkReplay.Items.Add("Alt + G"); CmbHkReplay.Items.Add("F11");
            CmbHkReplay.SelectedIndex = Math.Max(0, Math.Min(3, HkReplayIdx));
            hk3.Children.Add(CmbHkReplay); Grid.SetColumn(hk3, 2);

            Button btnSaveHk = new Button { Content = "💾 Tuşları Kaydet", Padding = new Thickness(12, 6, 12, 6), Background = H("#1B2844"), Foreground = H("#00E5FF"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Bottom };
            btnSaveHk.Click += (s, e) =>
            {
                HkSsIdx = Math.Max(0, CmbHkSs.SelectedIndex);
                HkRecIdx = Math.Max(0, CmbHkRec.SelectedIndex);
                HkReplayIdx = Math.Max(0, CmbHkReplay.SelectedIndex);
                try { File.WriteAllText(HotkeyCfgPath, HkSsIdx + "," + HkRecIdx + "," + HkReplayIdx); } catch { }
                RegisterGlobalRecorderHotkeys();
                ShowQuickToast("Kayıt kısayolları güncellendi ✓");
            };
            Grid.SetColumn(btnSaveHk, 3);
            hkGrid.Children.Add(hk1); hkGrid.Children.Add(hk2); hkGrid.Children.Add(hk3); hkGrid.Children.Add(btnSaveHk);
            spHk.Children.Add(hkGrid);

            LblHotkeyStatus = new TextBlock { Text = "Varsayılan: Alt+F9 (SS) • Alt+F10 (Video) • Alt+F11 (20dk Replay)", FontSize = 10.5, Foreground = H("#10E88A") };
            spHk.Children.Add(LblHotkeyStatus);
        }

        private void BuildShortcutsTab(StackPanel p)
        {
            // ==================== COMPLETE WINDOWS SHORTCUTS GUIDE (90+ SHORTCUTS) ====================
            StackPanel spSc;
            p.Children.Add(MinimalRow(out spSc));
            DockPanel scHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            TxtShortcutSearch = new TextBox { Width = 220, Height = 28, ToolTip = "Kısayol veya özellik ara (örn: ekran, gpu, masaüstü, sekme)" };
            TxtShortcutSearch.TextChanged += (s, e) => RenderShortcutsList();
            DockPanel.SetDock(TxtShortcutSearch, Dock.Right);
            scHdr.Children.Add(TxtShortcutSearch);
            scHdr.Children.Add(new TextBlock { Text = "📖 Windows Tüm Kısayollar Rehberi (" + WindowsShortcutsLibrary.All.Count + " Kısayol)", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), VerticalAlignment = VerticalAlignment.Center });
            spSc.Children.Add(scHdr);

            WrapPanel catBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            string[] scCats = { "Tümü", "Genel", "Pencere", "Ekran & Oyun", "Sistem", "Dosya Gezgini", "Metin & Emoji", "Tarayıcı" };
            foreach (string c in scCats)
            {
                string capC = c;
                Button bc = new Button { Content = capC, Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(0, 0, 5, 4), Background = H("#182136"), Foreground = H("#CBD5E1"), BorderThickness = new Thickness(0), FontSize = 10.8, Cursor = Cursors.Hand };
                bc.Click += (s, e) => { ShortcutCatFilter = capC; RenderShortcutsList(); };
                catBar.Children.Add(bc);
            }
            spSc.Children.Add(catBar);

            PanelShortcutsList = new StackPanel();
            spSc.Children.Add(PanelShortcutsList);
            RenderShortcutsList();
        }

        private void RenderShortcutsList()
        {
            if (PanelShortcutsList == null) return;
            PanelShortcutsList.Children.Clear();
            string q = TxtShortcutSearch != null ? TxtShortcutSearch.Text.Trim().ToLowerInvariant() : "";
            int shown = 0;
            foreach (var item in WindowsShortcutsLibrary.All)
            {
                if (ShortcutCatFilter != "Tümü" && item.Category != ShortcutCatFilter) continue;
                if (!string.IsNullOrEmpty(q) &&
                    !item.Keys.ToLowerInvariant().Contains(q) &&
                    !item.Description.ToLowerInvariant().Contains(q) &&
                    !item.Category.ToLowerInvariant().Contains(q)) continue;

                Border row = new Border { Background = H("#0D1220"), BorderBrush = H("#1A2338"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7), Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 0, 4) };
                DockPanel dp = new DockPanel();
                Border badge = new Border { Background = H("#1B2844"), BorderBrush = H("#2A3F66"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 10, 0), MinWidth = 135 };
                badge.Child = new TextBlock { Text = item.Keys, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = H("#00E5FF"), HorizontalAlignment = HorizontalAlignment.Center };
                DockPanel.SetDock(badge, Dock.Left);
                TextBlock catTag = new TextBlock { Text = item.Category, FontSize = 9.5, Foreground = H("#64748B"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
                DockPanel.SetDock(catTag, Dock.Right);
                dp.Children.Add(badge);
                dp.Children.Add(catTag);
                dp.Children.Add(new TextBlock { Text = item.Description, FontSize = 11.3, Foreground = H("#DCE6FA"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
                row.Child = dp;
                PanelShortcutsList.Children.Add(row);
                shown++;
            }
            if (shown == 0)
                PanelShortcutsList.Children.Add(new TextBlock { Text = "Aramana uygun kısayol bulunamadı.", FontSize = 11, Foreground = H("#7A8AA8") });
        }

        private void BuildHudStudioTab(StackPanel p)
        {
            Action applyAndSave = () =>
            {
                HudCfg.Save();
                if (HudWin != null && HudWin.IsVisible) HudWin.ApplyConfig(HudCfg);
            };

            // ==================== 1) MAIN CONTROLS + STEAM / NVIDIA / RTSS PRESETS ====================
            StackPanel spTop;
            p.Children.Add(MinimalRow(out spTop));
            DockPanel topHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            Button btnReset = new Button { Content = "↻ Ort. FPS & Zirve Sıfırla", Padding = new Thickness(9, 4, 9, 4), Background = H("#1A2338"), Foreground = H("#94A3B8"), BorderThickness = new Thickness(0), FontSize = 10.5, Cursor = Cursors.Hand };
            btnReset.Click += (s, e) => { PeakMouseHz = 0; PeakKbHz = 0; if (HudWin != null) HudWin.ResetFpsStats(); ShowQuickToast("HUD istatistikleri sıfırlandı ✓"); };
            DockPanel.SetDock(btnReset, Dock.Right);
            topHdr.Children.Add(btnReset);
            topHdr.Children.Add(new TextBlock { Text = "🎮 FPS Göstergesi — Canlı Kontrol & Hazır Modlar", FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), VerticalAlignment = VerticalAlignment.Center });
            spTop.Children.Add(topHdr);

            WrapPanel mainBtns = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            BtnHudStudioToggle = new Button { Content = "▶ FPS HUD'u Başlat", Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 8, 4), Background = H("#0082B3"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 12, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            BtnHudStudioToggle.Click += (s, e) => ToggleHudOverlay();

            BtnHudStudioLock = new Button { Content = "🔒 Konumu Sabitle (Oyun Modu)", Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 8, 4), Background = H("#00B870"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            BtnHudStudioLock.Click += (s, e) =>
            {
                if (HudWin == null || !HudWin.IsVisible) ToggleHudOverlay();
                HudCfg.Locked = !HudCfg.Locked;
                if (HudWin != null) HudWin.ApplyLockState();
                BtnHudStudioLock.Content = HudCfg.Locked ? "🔓 Kilidi Aç (Sürükle)" : "🔒 Konumu Sabitle (Oyun Modu)";
                BtnHudStudioLock.Background = HudCfg.Locked ? H("#2B2110") : H("#00B870");
                BtnHudStudioLock.Foreground = HudCfg.Locked ? H("#FFB800") : MediaBrushes.White;
                ShowQuickToast(HudCfg.Locked ? "HUD Sabitlendi (Tıklama Geçirgen) 🔒" : "HUD'u tutup istediğin yere sürükle ✥");
            };
            mainBtns.Children.Add(BtnHudStudioToggle); mainBtns.Children.Add(BtnHudStudioLock);
            spTop.Children.Add(mainBtns);

            // 4 One-Click Presets (Steam / Horizontal Bar / RivaTuner Pro / E-Spor)
            spTop.Children.Add(new TextBlock { Text = "HAZIR ŞABLONLAR (TEK TIKLA UYGULA)", FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = H("#64748B"), Margin = new Thickness(0, 0, 0, 5) });
            WrapPanel presetsRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            Action<string, Action> addPresetBtn = (lbl, act) =>
            {
                Button b = new Button { Content = lbl, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#182136"), Foreground = H("#DCE6FA"), BorderBrush = H("#263454"), BorderThickness = new Thickness(1), FontSize = 11, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
                b.Click += (s, e) =>
                {
                    if (HudWin == null || !HudWin.IsVisible) ToggleHudOverlay();
                    act();
                    SyncHudCheckBoxes();
                    applyAndSave();
                    ShowQuickToast("Şablon: " + lbl);
                };
                presetsRow.Children.Add(b);
            };
            addPresetBtn("🎯 Sadece FPS", () =>
            {
                HudCfg.Horizontal = false; HudCfg.BgOpacityPct = 40; HudCfg.ShowBorder = false;
                HudCfg.ShowFps = true; HudCfg.ShowFrametime = false; HudCfg.ShowAvgFps = false; HudCfg.ShowLow1Fps = false; HudCfg.ShowFpsGraph = false;
                HudCfg.ShowCpuTemp = false; HudCfg.ShowCpuLoad = false; HudCfg.ShowCpuClock = false; HudCfg.ShowCpuPower = false;
                HudCfg.ShowGpuTemp = false; HudCfg.ShowGpuHotSpot = false; HudCfg.ShowGpuVramTemp = false; HudCfg.ShowGpuLoad = false; HudCfg.ShowGpuClock = false; HudCfg.ShowGpuPower = false;
                HudCfg.ShowRam = false; HudCfg.ShowRamTemp = false; HudCfg.ShowDisk = false; HudCfg.ShowFans = false; HudCfg.ShowMouseHz = false; HudCfg.ShowKbHz = false; HudCfg.ShowClockTime = false;
            });
            addPresetBtn("📋 Az Detay (Yatay: FPS + CPU/GPU + RAM)", () =>
            {
                HudCfg.Horizontal = true; HudCfg.BgOpacityPct = 78; HudCfg.ShowBorder = true;
                HudCfg.ShowFps = true; HudCfg.ShowFrametime = true; HudCfg.ShowAvgFps = false; HudCfg.ShowLow1Fps = true; HudCfg.ShowFpsGraph = false;
                HudCfg.ShowCpuTemp = true; HudCfg.ShowCpuLoad = true; HudCfg.ShowCpuClock = false; HudCfg.ShowCpuPower = true;
                HudCfg.ShowGpuTemp = true; HudCfg.ShowGpuHotSpot = false; HudCfg.ShowGpuVramTemp = false; HudCfg.ShowGpuLoad = true; HudCfg.ShowGpuClock = false; HudCfg.ShowGpuPower = true;
                HudCfg.ShowRam = true; HudCfg.ShowRamTemp = false; HudCfg.ShowDisk = false; HudCfg.ShowFans = false; HudCfg.ShowMouseHz = true; HudCfg.ShowKbHz = false; HudCfg.ShowClockTime = false;
                if (HudWin != null) HudWin.MoveToPreset(1);
            });
            addPresetBtn("🔥 Orta Detay (FPS + Grafik + Isı + Mouse/Klavye Hz)", () =>
            {
                HudCfg.Horizontal = false; HudCfg.BgOpacityPct = 72; HudCfg.ShowBorder = true;
                HudCfg.ShowFps = true; HudCfg.ShowFrametime = true; HudCfg.ShowAvgFps = true; HudCfg.ShowLow1Fps = true; HudCfg.ShowFpsGraph = true;
                HudCfg.ShowCpuTemp = true; HudCfg.ShowCpuLoad = true; HudCfg.ShowCpuClock = false; HudCfg.ShowCpuPower = true;
                HudCfg.ShowGpuTemp = true; HudCfg.ShowGpuHotSpot = true; HudCfg.ShowGpuVramTemp = false; HudCfg.ShowGpuLoad = true; HudCfg.ShowGpuClock = false; HudCfg.ShowGpuPower = true;
                HudCfg.ShowRam = true; HudCfg.ShowRamTemp = false; HudCfg.ShowDisk = false; HudCfg.ShowFans = false; HudCfg.ShowMouseHz = true; HudCfg.ShowKbHz = true; HudCfg.ShowClockTime = false;
            });
            addPresetBtn("📊 Çok Detay (Tüm 21 Veri: Isı, HotSpot, MHz, Watt, Fan)", () =>
            {
                HudCfg.Horizontal = false; HudCfg.BgOpacityPct = 82; HudCfg.ShowBorder = true;
                HudCfg.ShowFps = true; HudCfg.ShowFrametime = true; HudCfg.ShowAvgFps = true; HudCfg.ShowLow1Fps = true; HudCfg.ShowFpsGraph = true;
                HudCfg.ShowCpuTemp = true; HudCfg.ShowCpuLoad = true; HudCfg.ShowCpuClock = true; HudCfg.ShowCpuPower = true;
                HudCfg.ShowGpuTemp = true; HudCfg.ShowGpuHotSpot = true; HudCfg.ShowGpuVramTemp = true; HudCfg.ShowGpuLoad = true; HudCfg.ShowGpuClock = true; HudCfg.ShowGpuPower = true;
                HudCfg.ShowRam = true; HudCfg.ShowRamTemp = true; HudCfg.ShowDisk = true; HudCfg.ShowFans = true; HudCfg.ShowMouseHz = true; HudCfg.ShowKbHz = true; HudCfg.ShowClockTime = false;
            });
            spTop.Children.Add(presetsRow);

            // 5 Quick Position Presets
            WrapPanel posRow = new WrapPanel();
            string[] pNames = { "↖ Sol Üst", "⬆ Üst Orta", "↗ Sağ Üst", "↙ Sol Alt", "↘ Sağ Alt" };
            for (int pi = 0; pi < 5; pi++)
            {
                int capPi = pi;
                Button bp = new Button { Content = pNames[pi], Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(0, 0, 5, 2), Background = H("#141B2D"), Foreground = H("#CBD5E1"), BorderThickness = new Thickness(0), FontSize = 10.5, Cursor = Cursors.Hand };
                bp.Click += (s, e) => { if (HudWin == null || !HudWin.IsVisible) ToggleHudOverlay(); if (HudWin != null) HudWin.MoveToPreset(capPi); };
                posRow.Children.Add(bp);
            }
            spTop.Children.Add(posRow);

            // ==================== 2) APPEARANCE: SIZE, OPACITY, FONT, COLOR & HOTKEY ====================
            StackPanel spStyle;
            p.Children.Add(MinimalRow(out spStyle));
            spStyle.Children.Add(new TextBlock { Text = "🎨 Görünüm, Boyut (%60–%200), Font & Renk", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), Margin = new Thickness(0, 0, 0, 8) });

            Grid slGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            slGrid.ColumnDefinitions.Add(new ColumnDefinition());
            slGrid.ColumnDefinitions.Add(new ColumnDefinition());

            // Size Slider + (- / +) buttons
            StackPanel szSp = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
            TextBlock tbSz = new TextBlock { Text = "HUD Boyutu: %" + Math.Round(HudCfg.Scale * 100), FontSize = 11.2, FontWeight = FontWeights.SemiBold, Foreground = H("#00E5FF"), Margin = new Thickness(0, 0, 0, 4) };
            DockPanel szBar = new DockPanel();
            Slider slSz = new Slider { Minimum = 60, Maximum = 200, Value = Math.Round(HudCfg.Scale * 100), TickFrequency = 5, IsSnapToTickEnabled = true, IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center };
            Button bMinus = new Button { Content = "−", Width = 26, Height = 24, Margin = new Thickness(0, 0, 6, 0), Background = H("#1B2438"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            Button bPlus  = new Button { Content = "+", Width = 26, Height = 24, Margin = new Thickness(6, 0, 0, 0), Background = H("#1B2438"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bMinus.Click += (s, e) => { slSz.Value = Math.Max(60, slSz.Value - 10); };
            bPlus.Click  += (s, e) => { slSz.Value = Math.Min(200, slSz.Value + 10); };
            slSz.ValueChanged += (s, e) => { HudCfg.Scale = slSz.Value / 100.0; tbSz.Text = "HUD Boyutu: %" + Math.Round(slSz.Value); applyAndSave(); };
            DockPanel.SetDock(bMinus, Dock.Left); DockPanel.SetDock(bPlus, Dock.Right);
            szBar.Children.Add(bMinus); szBar.Children.Add(bPlus); szBar.Children.Add(slSz);
            szSp.Children.Add(tbSz); szSp.Children.Add(szBar);
            Grid.SetColumn(szSp, 0); slGrid.Children.Add(szSp);

            // Background Opacity Slider (0% = Text only RTSS style!)
            StackPanel opSp = new StackPanel { Margin = new Thickness(10, 0, 0, 0) };
            TextBlock tbOp = new TextBlock { Text = "Arka Plan Opaklığı: %" + Math.Round(HudCfg.BgOpacityPct) + " (%0 = Sadece Yazı)", FontSize = 11.2, FontWeight = FontWeights.SemiBold, Foreground = H("#10E88A"), Margin = new Thickness(0, 0, 0, 4) };
            Slider slOp = new Slider { Minimum = 0, Maximum = 100, Value = HudCfg.BgOpacityPct, IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center };
            slOp.ValueChanged += (s, e) => { HudCfg.BgOpacityPct = slOp.Value; tbOp.Text = "Arka Plan Opaklığı: %" + Math.Round(slOp.Value) + (slOp.Value <= 5 ? " (Şeffaf)" : ""); applyAndSave(); };
            opSp.Children.Add(tbOp); opSp.Children.Add(slOp);
            Grid.SetColumn(opSp, 1); slGrid.Children.Add(opSp);
            spStyle.Children.Add(slGrid);

            // Font + Layout + Border + Optional Hotkey Row
            WrapPanel styleOpts = new WrapPanel { Margin = new Thickness(0, 0, 0, 9) };
            ComboBox cmbFont = new ComboBox { Width = 140, Height = 26, Margin = new Thickness(0, 0, 10, 4) };
            cmbFont.Items.Add("Consolas"); cmbFont.Items.Add("Segoe UI"); cmbFont.Items.Add("Bahnschrift");
            cmbFont.SelectedItem = HudCfg.FontName;
            if (cmbFont.SelectedIndex < 0) cmbFont.SelectedIndex = 0;
            cmbFont.SelectionChanged += (s, e) => { if (cmbFont.SelectedItem != null) { HudCfg.FontName = cmbFont.SelectedItem.ToString(); applyAndSave(); } };
            styleOpts.Children.Add(cmbFont);

            CheckBox chkHor = new CheckBox { Content = "Yatay Bar Modu", IsChecked = HudCfg.Horizontal, Foreground = H("#CBD5E1"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 4) };
            chkHor.Click += (s, e) => { HudCfg.Horizontal = chkHor.IsChecked == true; applyAndSave(); };
            HudCheckBoxes["Horizontal"] = chkHor;
            styleOpts.Children.Add(chkHor);

            CheckBox chkBdr = new CheckBox { Content = "Neon Çerçeve", IsChecked = HudCfg.ShowBorder, Foreground = H("#CBD5E1"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 4) };
            chkBdr.Click += (s, e) => { HudCfg.ShowBorder = chkBdr.IsChecked == true; applyAndSave(); };
            HudCheckBoxes["ShowBorder"] = chkBdr;
            styleOpts.Children.Add(chkBdr);

            ComboBox cmbHudHk = new ComboBox { Width = 135, Height = 26, Margin = new Thickness(0, 0, 0, 4), ToolTip = "HUD Aç/Kapat Kısayolu (İsteğe bağlı)" };
            cmbHudHk.Items.Add("Kısayol: Alt + H"); cmbHudHk.Items.Add("Kısayol: Alt + F12"); cmbHudHk.Items.Add("Kısayol: Ctrl+Shift+O"); cmbHudHk.Items.Add("Kısayol: Kapalı");
            cmbHudHk.SelectedIndex = Math.Max(0, Math.Min(3, HkHudIdx));
            cmbHudHk.SelectionChanged += (s, e) =>
            {
                HkHudIdx = Math.Max(0, cmbHudHk.SelectedIndex);
                try { File.WriteAllText(HotkeyCfgPath, HkSsIdx + "," + HkRecIdx + "," + HkReplayIdx + "," + HkHudIdx); } catch { }
                RegisterGlobalRecorderHotkeys();
            };
            styleOpts.Children.Add(cmbHudHk);
            spStyle.Children.Add(styleOpts);

            // 10 Neon Accent Colors
            StackPanel colorRow = new StackPanel { Orientation = Orientation.Horizontal };
            colorRow.Children.Add(new TextBlock { Text = "HUD Rengi:  ", FontSize = 11, Foreground = H("#8F9DB8"), VerticalAlignment = VerticalAlignment.Center });
            string[] hudCols = { "#00E5FF", "#10E88A", "#FF3B5C", "#FFB800", "#A855F7", "#F97316", "#F472B6", "#38BDF8", "#84CC16", "#FFFFFF" };
            foreach (string hc in hudCols)
            {
                string capHc = hc;
                Border sw = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = H(capHc), BorderBrush = H("#334155"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand, ToolTip = capHc };
                sw.MouseLeftButtonUp += (s, e) => { HudCfg.AccentHex = capHc; applyAndSave(); };
                colorRow.Children.Add(sw);
            }
            spStyle.Children.Add(colorRow);

            // ==================== 3) 21 INDIVIDUAL METRIC TOGGLES (4 CATEGORIES) ====================
            StackPanel spMet;
            p.Children.Add(MinimalRow(out spMet));
            spMet.Children.Add(new TextBlock { Text = "📊 Gösterilecek Değerleri Tek Tek Seç (21 Veri)", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), Margin = new Thickness(0, 0, 0, 10) });

            Grid metGrid = new Grid();
            metGrid.ColumnDefinitions.Add(new ColumnDefinition());
            metGrid.ColumnDefinitions.Add(new ColumnDefinition());
            metGrid.ColumnDefinitions.Add(new ColumnDefinition());
            metGrid.ColumnDefinitions.Add(new ColumnDefinition());

            Action<StackPanel, string, string, bool, Action<bool>> addM = (col, key, lbl, init, setter) =>
            {
                CheckBox cb = new CheckBox { Content = lbl, IsChecked = init, Foreground = H("#DCE6FA"), FontSize = 11, Margin = new Thickness(0, 0, 0, 6) };
                cb.Click += (s, e) => { setter(cb.IsChecked == true); applyAndSave(); };
                HudCheckBoxes[key] = cb;
                col.Children.Add(cb);
            };

            StackPanel c1 = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            c1.Children.Add(new TextBlock { Text = "FPS & GRAFİK", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = H("#00E5FF"), Margin = new Thickness(0, 0, 0, 6) });
            addM(c1, "ShowFps", "Canlı FPS", HudCfg.ShowFps, v => HudCfg.ShowFps = v);
            addM(c1, "ShowFrametime", "Frametime (ms)", HudCfg.ShowFrametime, v => HudCfg.ShowFrametime = v);
            addM(c1, "ShowAvgFps", "Ortalama (Avg) FPS", HudCfg.ShowAvgFps, v => HudCfg.ShowAvgFps = v);
            addM(c1, "ShowLow1Fps", "%1 Low FPS", HudCfg.ShowLow1Fps, v => HudCfg.ShowLow1Fps = v);
            addM(c1, "ShowFpsGraph", "Canlı Frametime Grafiği", HudCfg.ShowFpsGraph, v => HudCfg.ShowFpsGraph = v);
            Grid.SetColumn(c1, 0); metGrid.Children.Add(c1);

            StackPanel c2 = new StackPanel { Margin = new Thickness(4, 0, 4, 0) };
            c2.Children.Add(new TextBlock { Text = "İŞLEMCİ (CPU)", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = H("#38BDF8"), Margin = new Thickness(0, 0, 0, 6) });
            addM(c2, "ShowCpuTemp", "CPU Sıcaklık (°C)", HudCfg.ShowCpuTemp, v => HudCfg.ShowCpuTemp = v);
            addM(c2, "ShowCpuLoad", "CPU Kullanım (%)", HudCfg.ShowCpuLoad, v => HudCfg.ShowCpuLoad = v);
            addM(c2, "ShowCpuClock", "CPU Frekans (MHz)", HudCfg.ShowCpuClock, v => HudCfg.ShowCpuClock = v);
            addM(c2, "ShowCpuPower", "CPU Güç (Watt)", HudCfg.ShowCpuPower, v => HudCfg.ShowCpuPower = v);
            Grid.SetColumn(c2, 1); metGrid.Children.Add(c2);

            StackPanel c3 = new StackPanel { Margin = new Thickness(4, 0, 4, 0) };
            c3.Children.Add(new TextBlock { Text = "EKRAN KARTI (GPU)", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = H("#10E88A"), Margin = new Thickness(0, 0, 0, 6) });
            addM(c3, "ShowGpuTemp", "GPU Sıcaklık (°C)", HudCfg.ShowGpuTemp, v => HudCfg.ShowGpuTemp = v);
            addM(c3, "ShowGpuHotSpot", "GPU HotSpot (°C)", HudCfg.ShowGpuHotSpot, v => HudCfg.ShowGpuHotSpot = v);
            addM(c3, "ShowGpuVramTemp", "GPU VRAM Isı (°C)", HudCfg.ShowGpuVramTemp, v => HudCfg.ShowGpuVramTemp = v);
            addM(c3, "ShowGpuLoad", "GPU Kullanım (%)", HudCfg.ShowGpuLoad, v => HudCfg.ShowGpuLoad = v);
            addM(c3, "ShowGpuClock", "GPU Frekans (MHz)", HudCfg.ShowGpuClock, v => HudCfg.ShowGpuClock = v);
            addM(c3, "ShowGpuPower", "GPU Güç (Watt)", HudCfg.ShowGpuPower, v => HudCfg.ShowGpuPower = v);
            Grid.SetColumn(c3, 2); metGrid.Children.Add(c3);

            StackPanel c4 = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
            c4.Children.Add(new TextBlock { Text = "RAM, DİSK & GİRİŞ", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = H("#C48BFF"), Margin = new Thickness(0, 0, 0, 6) });
            addM(c4, "ShowRam", "RAM Kullanım (GB/%)", HudCfg.ShowRam, v => HudCfg.ShowRam = v);
            addM(c4, "ShowRamTemp", "RAM Isı (°C)", HudCfg.ShowRamTemp, v => HudCfg.ShowRamTemp = v);
            addM(c4, "ShowDisk", "SSD Sıcaklık (°C)", HudCfg.ShowDisk, v => HudCfg.ShowDisk = v);
            addM(c4, "ShowFans", "Fan Hızları (RPM)", HudCfg.ShowFans, v => HudCfg.ShowFans = v);
            addM(c4, "ShowMouseHz", "Canlı Mouse Hz/ms", HudCfg.ShowMouseHz, v => HudCfg.ShowMouseHz = v);
            addM(c4, "ShowKbHz", "Klavye Hz/ms", HudCfg.ShowKbHz, v => HudCfg.ShowKbHz = v);
            addM(c4, "ShowClockTime", "Sistem Saati", HudCfg.ShowClockTime, v => HudCfg.ShowClockTime = v);
            Grid.SetColumn(c4, 3); metGrid.Children.Add(c4);

            spMet.Children.Add(metGrid);
        }

        private void SyncHudCheckBoxes()
        {
            Action<string, bool> set = (k, v) => { CheckBox cb; if (HudCheckBoxes.TryGetValue(k, out cb)) cb.IsChecked = v; };
            set("Horizontal", HudCfg.Horizontal); set("ShowBorder", HudCfg.ShowBorder);
            set("ShowFps", HudCfg.ShowFps); set("ShowFrametime", HudCfg.ShowFrametime); set("ShowAvgFps", HudCfg.ShowAvgFps); set("ShowLow1Fps", HudCfg.ShowLow1Fps); set("ShowFpsGraph", HudCfg.ShowFpsGraph);
            set("ShowCpuTemp", HudCfg.ShowCpuTemp); set("ShowCpuLoad", HudCfg.ShowCpuLoad); set("ShowCpuClock", HudCfg.ShowCpuClock); set("ShowCpuPower", HudCfg.ShowCpuPower);
            set("ShowGpuTemp", HudCfg.ShowGpuTemp); set("ShowGpuHotSpot", HudCfg.ShowGpuHotSpot); set("ShowGpuVramTemp", HudCfg.ShowGpuVramTemp); set("ShowGpuLoad", HudCfg.ShowGpuLoad); set("ShowGpuClock", HudCfg.ShowGpuClock); set("ShowGpuPower", HudCfg.ShowGpuPower);
            set("ShowRam", HudCfg.ShowRam); set("ShowRamTemp", HudCfg.ShowRamTemp); set("ShowDisk", HudCfg.ShowDisk); set("ShowFans", HudCfg.ShowFans); set("ShowMouseHz", HudCfg.ShowMouseHz); set("ShowKbHz", HudCfg.ShowKbHz); set("ShowClockTime", HudCfg.ShowClockTime);
        }

        private static void UpdateGaugeArc(System.Windows.Shapes.Path arc, double pct, string hexColor)
        {
            if (arc == null) return;
            double clamped = Math.Max(2, Math.Min(99.5, pct));
            double angle = (clamped / 100.0) * 359.9;
            double rad = (angle - 90.0) * Math.PI / 180.0;
            double cx = 36, cy = 36, r = 29;
            double ex = cx + r * Math.Cos(rad);
            double ey = cy + r * Math.Sin(rad);
            bool large = angle > 180.0;
            PathFigure fig = new PathFigure { StartPoint = new System.Windows.Point(cx, cy - r) };
            fig.Segments.Add(new ArcSegment(new System.Windows.Point(ex, ey), new System.Windows.Size(r, r), 0, large, SweepDirection.Clockwise, true));
            PathGeometry geo = new PathGeometry();
            geo.Figures.Add(fig);
            arc.Data = geo;
            arc.Stroke = H(hexColor);
        }

        private Border BuildGaugeCard(string title, out TextBlock pctLbl, out TextBlock metaLbl, out System.Windows.Shapes.Path arcPath, string initHex)
        {
            StackPanel inner;
            Border card = MinimalRow(out inner);
            inner.HorizontalAlignment = HorizontalAlignment.Center;
            inner.Children.Add(new TextBlock { Text = title, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = H("#8F9DB8"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) });

            Grid g = new Grid { Width = 72, Height = 72, HorizontalAlignment = HorizontalAlignment.Center };
            System.Windows.Shapes.Ellipse bgRing = new System.Windows.Shapes.Ellipse { Width = 58, Height = 58, Stroke = H("#1E2942"), StrokeThickness = 6 };
            arcPath = new System.Windows.Shapes.Path { Stroke = H(initHex), StrokeThickness = 6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            pctLbl = new TextBlock { Text = "--%", FontSize = 14, FontWeight = FontWeights.ExtraBold, Foreground = H("#EEF4FF"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(bgRing); g.Children.Add(arcPath); g.Children.Add(pctLbl);
            inner.Children.Add(g);

            metaLbl = new TextBlock { Text = "--", FontSize = 10.2, Foreground = H("#9AA8C4"), HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 0), MaxWidth = 145 };
            inner.Children.Add(metaLbl);
            return card;
        }

        private void BuildBoostCenterTab(StackPanel p)
        {
            BoostIsLaptop = BoostAndDiagnostics.IsLaptopPc();

            Grid hero = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(270) });
            hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // ==================== LEFT HERO: RGB BOOST DIAL ====================
            StackPanel spLeft;
            Border bLeft = MinimalRow(out spLeft); bLeft.Margin = new Thickness(0, 0, 10, 0);
            Grid.SetColumn(bLeft, 0); hero.Children.Add(bLeft);

            // Desktop / Laptop Toggle
            Grid devToggle = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            devToggle.ColumnDefinitions.Add(new ColumnDefinition()); devToggle.ColumnDefinitions.Add(new ColumnDefinition());
            Button btnDesk = new Button { Content = "🖥 MASAÜSTÜ", Height = 30, Margin = new Thickness(0, 0, 3, 0), FontSize = 11, FontWeight = FontWeights.Bold, BorderThickness = new Thickness(0), Cursor = Cursors.Hand };
            Button btnLap  = new Button { Content = "💻 LAPTOP", Height = 30, Margin = new Thickness(3, 0, 0, 0), FontSize = 11, FontWeight = FontWeights.Bold, BorderThickness = new Thickness(0), Cursor = Cursors.Hand };
            Action syncDevBtns = () =>
            {
                btnDesk.Background = !BoostIsLaptop ? H("#0082B3") : H("#161E30"); btnDesk.Foreground = !BoostIsLaptop ? MediaBrushes.White : H("#8F9DB8");
                btnLap.Background  = BoostIsLaptop  ? H("#0082B3") : H("#161E30"); btnLap.Foreground  = BoostIsLaptop  ? MediaBrushes.White : H("#8F9DB8");
                if (LblBoostFooter != null) LblBoostFooter.Text = (BoostIsLaptop ? "LAPTOP" : "MASAÜSTÜ") + " • " + (BoostProfileIdx == 0 ? "22" : (BoostProfileIdx == 1 ? "38" : "48")) + " AYAR HAZIR";
            };
            btnDesk.Click += (s, e) => { BoostIsLaptop = false; syncDevBtns(); };
            btnLap.Click  += (s, e) => { BoostIsLaptop = true;  syncDevBtns(); };
            Grid.SetColumn(btnDesk, 0); Grid.SetColumn(btnLap, 1);
            devToggle.Children.Add(btnDesk); devToggle.Children.Add(btnLap);
            spLeft.Children.Add(devToggle);

            // Circular RGB / Neon Boost Button
            System.Windows.Media.LinearGradientBrush rgbRing = new System.Windows.Media.LinearGradientBrush { StartPoint = new System.Windows.Point(0, 0), EndPoint = new System.Windows.Point(1, 1) };
            rgbRing.GradientStops.Add(new GradientStop((MediaColor)System.Windows.Media.ColorConverter.ConvertFromString("#FF2A6D"), 0.0));
            rgbRing.GradientStops.Add(new GradientStop((MediaColor)System.Windows.Media.ColorConverter.ConvertFromString("#FFB800"), 0.35));
            rgbRing.GradientStops.Add(new GradientStop((MediaColor)System.Windows.Media.ColorConverter.ConvertFromString("#10E88A"), 0.68));
            rgbRing.GradientStops.Add(new GradientStop((MediaColor)System.Windows.Media.ColorConverter.ConvertFromString("#00E5FF"), 1.0));

            BoostDialRing = new Border
            {
                Width = 172, Height = 172, CornerRadius = new CornerRadius(86),
                BorderBrush = rgbRing, BorderThickness = new Thickness(5),
                Background = H("#0B101C"), HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 14), Cursor = Cursors.Hand,
                ToolTip = "Tek tıkla tüm optimizasyonları uygula / geri al"
            };
            StackPanel dialInner = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            dialInner.Children.Add(new TextBlock { Text = "PRO ENGINE", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = H("#64748B"), HorizontalAlignment = HorizontalAlignment.Center });
            LblBoostDialMain = new TextBlock { Text = "BOOST", FontSize = 26, FontWeight = FontWeights.ExtraBold, Foreground = H("#EEF4FF"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 2) };
            LblBoostDialSub  = new TextBlock { Text = "BAŞLATMAK İÇİN TIKLA", FontSize = 9.8, FontWeight = FontWeights.Bold, Foreground = H("#00E5FF"), HorizontalAlignment = HorizontalAlignment.Center };
            dialInner.Children.Add(LblBoostDialMain); dialInner.Children.Add(LblBoostDialSub);
            BoostDialRing.Child = dialInner;

            BoostDialRing.MouseLeftButtonUp += (s, e) =>
            {
                BoostDialRing.IsEnabled = false;
                if (!BoostMasterActive)
                {
                    LblBoostDialSub.Text = "UYGULANIYOR...";
                    int prof = BoostProfileIdx;
                    bool lap = BoostIsLaptop;
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        List<string> logs = new List<string>();
                        var r = FpsBooster.EnableBoost(new BoostOptions
                        {
                            StopServices = true, HighPerfPower = !lap || prof >= 1,
                            UnparkCpuCores = prof >= 1, DisableUsbSuspend = !lap,
                            DisablePcieAspm = !lap && prof >= 1, DisablePowerThrottling = prof >= 1,
                            EnableHags = true, DisableTransparency = prof >= 2,
                            GameModeAndNoDvr = true, TrimRam = true, NetworkLowLatency = true,
                            GpuGamePriority = true, CleanTemp = true
                        });
                        logs.AddRange(r.Details);
                        if (prof >= 1) logs.Add(FpsBooster.ApplyUltraPerformanceTweaks());
                        if (prof >= 2) logs.Add(MemoryEngine.FixWindowsRamManagement(true, true, true));
                        else logs.Add(MemoryEngine.DeepPurgeRam(true, true, true));

                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            BoostMasterActive = true;
                            BoostDialRing.IsEnabled = true;
                            LblBoostDialMain.Text = "AKTİF";
                            LblBoostDialMain.Foreground = H("#10E88A");
                            LblBoostDialSub.Text = (prof == 0 ? "22" : (prof == 1 ? "38" : "48")) + " AYAR AKTİF ✓";
                            LblBoostDialSub.Foreground = H("#10E88A");
                            ShowQuickToast("PRO BOOST AKTİF ⚡");
                            ShowBoostDiagLines("⚡ PRO BOOST UYGULANDI (" + (lap ? "Laptop" : "Masaüstü") + ")", logs);
                        }));
                    });
                }
                else
                {
                    LblBoostDialSub.Text = "GERİ ALINIYOR...";
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        var r = FpsBooster.RestoreNormal();
                        FpsBooster.RestoreUltraPerformanceTweaks();
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            BoostMasterActive = false;
                            BoostDialRing.IsEnabled = true;
                            LblBoostDialMain.Text = "BOOST";
                            LblBoostDialMain.Foreground = H("#EEF4FF");
                            LblBoostDialSub.Text = "BAŞLATMAK İÇİN TIKLA";
                            LblBoostDialSub.Foreground = H("#00E5FF");
                            ShowQuickToast("Normal moda dönüldü ✓");
                            ShowBoostDiagLines("✓ Tüm Boost ayarları güvenle geri alındı", r.Details);
                        }));
                    });
                }
            };
            spLeft.Children.Add(BoostDialRing);

            // 3 Optimization Profiles (Dengeli / Yarış / Ultra Max)
            Grid profGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            profGrid.ColumnDefinitions.Add(new ColumnDefinition());
            profGrid.ColumnDefinitions.Add(new ColumnDefinition());
            profGrid.ColumnDefinitions.Add(new ColumnDefinition());
            Button[] pBtns = new Button[3];
            string[] pLabels = { "🛡 DENGELİ", "🔥 YARIŞ", "⚡ ULTRA" };
            TextBlock lblProfDesc = new TextBlock { Text = "Oyun ve akıcılık için tam performans ayarları.", FontSize = 10.5, Foreground = H("#9AA8C4"), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            Action syncProf = () =>
            {
                string[] descs = {
                    "Günlük kullanım ve oyun için güvenli ayarlar (22 ayar).",
                    "Yüksek FPS, düşük ping, 0.5ms zamanlayıcı ve RAM temizliği (38 ayar).",
                    "Maksimum E-Spor: tüm kernel RAM, CPU ve GPU optimizasyonları (48 ayar)."
                };
                for (int i = 0; i < 3; i++)
                {
                    pBtns[i].Background = (i == BoostProfileIdx) ? H("#1B2844") : H("#111726");
                    pBtns[i].Foreground = (i == BoostProfileIdx) ? H("#00E5FF") : H("#8F9DB8");
                }
                lblProfDesc.Text = descs[BoostProfileIdx];
                syncDevBtns();
            };
            for (int i = 0; i < 3; i++)
            {
                int capI = i;
                Button pb = new Button { Content = pLabels[i], Height = 28, Margin = new Thickness(2, 0, 2, 0), FontSize = 10.2, FontWeight = FontWeights.Bold, BorderThickness = new Thickness(0), Cursor = Cursors.Hand };
                pb.Click += (s, e) => { BoostProfileIdx = capI; syncProf(); };
                pBtns[i] = pb; Grid.SetColumn(pb, i); profGrid.Children.Add(pb);
            }
            spLeft.Children.Add(profGrid);
            spLeft.Children.Add(lblProfDesc);

            LblBoostFooter = new TextBlock { Text = "MASAÜSTÜ • 38 AYAR HAZIR", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = H("#64748B"), HorizontalAlignment = HorizontalAlignment.Center };
            spLeft.Children.Add(LblBoostFooter);
            syncProf();

            // ==================== RIGHT PANEL: 3 LIVE GAUGES + 3 DIAGNOSTIC CARDS ====================
            StackPanel spRight = new StackPanel();
            Grid.SetColumn(spRight, 1); hero.Children.Add(spRight);

            // Row 1: 3 Circular Telemetry Gauges
            Grid gaugeRow = new Grid { Margin = new Thickness(0, 0, 0, 0) };
            gaugeRow.ColumnDefinitions.Add(new ColumnDefinition());
            gaugeRow.ColumnDefinitions.Add(new ColumnDefinition());
            gaugeRow.ColumnDefinitions.Add(new ColumnDefinition());
            Border gc1 = BuildGaugeCard("İŞLEMCİ (CPU)", out LblGaugeCpuPct, out LblGaugeCpuMeta, out ArcCpu, "#00E5FF"); gc1.Margin = new Thickness(0, 0, 5, 10);
            Border gc2 = BuildGaugeCard("BELLEK (RAM)", out LblGaugeRamPct, out LblGaugeRamMeta, out ArcRam, "#C48BFF"); gc2.Margin = new Thickness(5, 0, 5, 10);
            Border gc3 = BuildGaugeCard("EKRAN KARTI (GPU)", out LblGaugeGpuPct, out LblGaugeGpuMeta, out ArcGpu, "#10E88A"); gc3.Margin = new Thickness(5, 0, 0, 10);
            Grid.SetColumn(gc1, 0); Grid.SetColumn(gc2, 1); Grid.SetColumn(gc3, 2);
            gaugeRow.Children.Add(gc1); gaugeRow.Children.Add(gc2); gaugeRow.Children.Add(gc3);
            spRight.Children.Add(gaugeRow);

            // Row 2: 3 Quick Diagnostic Cards (Sistem Puanı, Performans Testi, Lag Evde mi Hatta mı?)
            Grid diagRow = new Grid();
            diagRow.ColumnDefinitions.Add(new ColumnDefinition());
            diagRow.ColumnDefinitions.Add(new ColumnDefinition());
            diagRow.ColumnDefinitions.Add(new ColumnDefinition());

            Action<int, string, string, string, string, Action> addDiagCard = (col, title, sub, btnTxt, hex, act) =>
            {
                StackPanel dsp;
                Border db = MinimalRow(out dsp);
                db.Margin = new Thickness(col == 0 ? 0 : 5, 0, col == 2 ? 0 : 5, 10);
                dsp.Children.Add(new TextBlock { Text = title, FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = H(hex) });
                dsp.Children.Add(new TextBlock { Text = sub, FontSize = 10.2, Foreground = H("#8F9DB8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 8), MinHeight = 28 });
                Button b = new Button { Content = btnTxt, Height = 28, Background = H("#1A2338"), Foreground = H(hex), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
                b.Click += (s, e) => act();
                dsp.Children.Add(b);
                Grid.SetColumn(db, col); diagRow.Children.Add(db);
            };

            addDiagCard(0, "🏆 SİSTEM PUANI", "Neyin FPS kaybettirdiğini gör ve tek tıkla düzelt", "Analiz Et", "#FFB800", () => RunSystemScoreUi());
            addDiagCard(1, "📈 PERFORMANS TESTİ", "Boost öncesi ve sonrası skor farkını ölç", "Ölç", "#00E5FF", () =>
            {
                ShowBoostDiagLines("📈 Performans Testi Çalışıyor...", new List<string> { "CPU & Bellek hızı ölçülüyor..." });
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = BoostAndDiagnostics.RunQuickPerformanceBench();
                    Dispatcher.BeginInvoke(new Action(() => ShowBoostDiagLines("📈 Performans Benchmark Sonucu", new List<string> { res })));
                });
            });
            addDiagCard(2, "📡 LAG TEŞHİSİ", "Gecikme ev Wi-Fi/modemde mi, İSS hattında mı?", "Test Et", "#10E88A", () =>
            {
                ShowBoostDiagLines("📡 Ağ & Modem Gecikmesi Ölçülüyor...", new List<string> { "Ev modemi ve 1.1.1.1 aynı anda test ediliyor (3 sn)..." });
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = BoostAndDiagnostics.DiagnoseLagSource();
                    Dispatcher.BeginInvoke(new Action(() => ShowBoostDiagLines("📡 Lag Kaynağı Teşhis Raporu", new List<string>(res.Split('\n')))));
                });
            });
            spRight.Children.Add(diagRow);

            // Row 3: Quick Shortcut Strip to Key Modules
            StackPanel spShort;
            spRight.Children.Add(MinimalRow(out spShort));
            WrapPanel wpQ = new WrapPanel();
            Action<string, int> addJump = (txt, tabIdx) =>
            {
                Button b = new Button { Content = txt, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#161E30"), Foreground = H("#DCE6FA"), BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
                b.Click += (s, e) => SelectTab(tabIdx);
                wpQ.Children.Add(b);
            };
            addJump("🏆 Pro FPS Kasası (14+ Yeni)", 23);
            addJump("🎞 Frame Gen (2X/4X)", 22);
            addJump("🎮 FPS Göstergesi", 13);
            addJump("🔥 CPU & GPU Pro", 17);
            addJump("🧠 RAM Temizleyici", 11);
            addJump("🚦 Uygulama Sınırla", 18);
            addJump("🌀 Fan Kontrolü", 1);
            addJump("⌨ 160 RGB", 3);
            addJump("🛡 PC Sağlık & Araçlar", 9);
            addJump("🎬 Ekran Kaydı & SS", 12);
            addJump("🧬 BIOS & Temizlik", 15);
            spShort.Children.Add(wpQ);

            p.Children.Add(hero);

            // Bottom Dynamic Results / System Audit Host
            StackPanel spRes;
            p.Children.Add(MinimalRow(out spRes));
            PanelBoostDiagResult = spRes;
            PanelBoostDiagResult.Children.Add(new TextBlock { Text = "💡 Yukarıdan 'Analiz Et'e basarak bilgisayarında neyin FPS kaybettirdiğini görebilir veya büyük BOOST çarkıyla tek tıkla sistemi hızlandırabilirsin.", FontSize = 11.2, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap });

            // ==================== AUTOMATIC GAME PROFILE ENGINE (75+ GAMES) ====================
            StackPanel spAutoG;
            p.Children.Add(MinimalRow(out spAutoG));
            DockPanel agHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            CheckBox chkAutoTop = new CheckBox { Content = "Otomatik Algılama AKTİF", IsChecked = AutoGameBoostEnabled, Foreground = H("#10E88A"), FontSize = 11, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            chkAutoTop.Click += (s, e) =>
            {
                AutoGameBoostEnabled = chkAutoTop.IsChecked == true;
                if (ChkAutoGameBoost != null) ChkAutoGameBoost.IsChecked = AutoGameBoostEnabled;
                ShowQuickToast(AutoGameBoostEnabled ? "Otomatik Oyun Profili AÇIK ✓" : "Otomatik Oyun Profili KAPALI");
            };
            DockPanel.SetDock(chkAutoTop, Dock.Right);
            agHdr.Children.Add(chkAutoTop);
            agHdr.Children.Add(new TextBlock { Text = "🤖 Otomatik Oyun Algılama & Profil Motoru (" + GameAutoProfileEngine.TotalSupportedGameCount + "+ Oyun)", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#38BDF8"), VerticalAlignment = VerticalAlignment.Center });
            spAutoG.Children.Add(agHdr);

            LblAutoGameBanner = new TextBlock
            {
                Text = "Bekleniyor (" + GameAutoProfileEngine.TotalSupportedGameCount + " oyun destekli) — Oyun açıldığı an Yüksek Öncelik + Derin RAM Temizliği + Arka Plan Kısma + X3D CCD0 + Özel Ses EQ otomatik açılır, oyun kapanınca geri alınır!",
                FontSize = 10.8, Foreground = H("#94A3B8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
            };
            spAutoG.Children.Add(LblAutoGameBanner);

            DockPanel customRow = new DockPanel();
            TextBox txtCustExe = new TextBox { Width = 185, Height = 28, Margin = new Thickness(0, 0, 6, 0), ToolTip = "Özel oyun .exe adı (örn: valorant, cs2, mygame)" };
            TextBox txtCustName = new TextBox { Width = 175, Height = 28, Margin = new Thickness(0, 0, 6, 0), ToolTip = "Görünen oyun adı (örn: Benim Oyunum)" };
            Button btnAddCustGame = new Button { Content = "+ Özel Oyun Ekle", Padding = new Thickness(11, 5, 11, 5), Background = H("#1B2844"), Foreground = H("#38BDF8"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnAddCustGame.Click += (s, e) =>
            {
                string msg = GameAutoProfileEngine.AddCustomGameExe(txtCustExe.Text, txtCustName.Text, "VALORANT (Ayak Sesi & Netlik)");
                LblAutoGameBanner.Text = msg; LblAutoGameBanner.Foreground = H("#10E88A");
                txtCustExe.Text = ""; txtCustName.Text = "";
            };
            DockPanel.SetDock(txtCustExe, Dock.Left); DockPanel.SetDock(txtCustName, Dock.Left); DockPanel.SetDock(btnAddCustGame, Dock.Left);
            customRow.Children.Add(txtCustExe); customRow.Children.Add(txtCustName); customRow.Children.Add(btnAddCustGame);
            customRow.Children.Add(new TextBlock { Text = "  İpucu: Örn. 'metin2client' veya istediğin oyunun .exe adını ekle", FontSize = 10.2, Foreground = H("#64748B"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            spAutoG.Children.Add(customRow);

            // ==================== EXTREME WINDOWS & ULTRA RAM OPTIMIZER ====================
            StackPanel spExt;
            p.Children.Add(MinimalRow(out spExt));
            spExt.Children.Add(new TextBlock { Text = "🔥 Derin Windows & Ekstrem RAM Optimizasyonu (Maksimum FPS + Minimum RAM)", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#10E88A"), Margin = new Thickness(0, 0, 0, 4) });
            spExt.Children.Add(new TextBlock { Text = "Windows'un arka planda RAM ve FPS yiyen tüm gereksiz yüklerini (MPO stutter, GameDVR, Telemetri, UWP arka plan uygulamaları, SysMain/WSearch, giriş gecikmesi) güvenle kapatır ve tek tıkla geri alınabilir.", FontSize = 10.6, Foreground = H("#8F9DB8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });

            WrapPanel extChecks = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            CheckBox cbExtPow  = new CheckBox { Content = "⚡ Nihai Performans + Core Unpark %100 + PCIe/USB Uyku Kapat", IsChecked = true, Foreground = H("#DCE6FA"), FontSize = 10.8, Margin = new Thickness(0, 0, 14, 5) };
            CheckBox cbExtMpo  = new CheckBox { Content = "🎮 MPO Stutter Kapat + HAGS AÇIK + GameDVR/Kayıt KAPALI", IsChecked = true, Foreground = H("#DCE6FA"), FontSize = 10.8, Margin = new Thickness(0, 0, 14, 5) };
            CheckBox cbExtCpu  = new CheckBox { Content = "🚀 CPU Zamanlayıcı (0x26) + MMCSS Oyun Önceliği", IsChecked = true, Foreground = H("#DCE6FA"), FontSize = 10.8, Margin = new Thickness(0, 0, 14, 5) };
            CheckBox cbExtBg   = new CheckBox { Content = "🧹 Arka Plan UWP Uygulamaları + Windows Telemetri Kapat", IsChecked = true, Foreground = H("#DCE6FA"), FontSize = 10.8, Margin = new Thickness(0, 0, 14, 5) };
            CheckBox cbExtRam  = new CheckBox { Content = "🧠 Ekstrem RAM Düşürücü (Kernel Purge + 7 Servis + Çekirdek Paging)", IsChecked = true, Foreground = H("#10E88A"), FontWeight = FontWeights.SemiBold, FontSize = 10.8, Margin = new Thickness(0, 0, 14, 5) };
            CheckBox cbExtInp  = new CheckBox { Content = "🎯 Düşük Giriş Gecikmesi (Mouse/Klavye Queue=32 + 0ms Menü)", IsChecked = true, Foreground = H("#DCE6FA"), FontSize = 10.8, Margin = new Thickness(0, 0, 14, 5) };
            CheckBox cbExtVis  = new CheckBox { Content = "🪟 Windows Şeffaflık & Pencere Animasyonlarını Kapat (Ekstra DWM FPS)", IsChecked = false, Foreground = H("#94A3B8"), FontSize = 10.8, Margin = new Thickness(0, 0, 14, 5) };
            extChecks.Children.Add(cbExtPow); extChecks.Children.Add(cbExtMpo); extChecks.Children.Add(cbExtCpu);
            extChecks.Children.Add(cbExtBg); extChecks.Children.Add(cbExtRam); extChecks.Children.Add(cbExtInp); extChecks.Children.Add(cbExtVis);
            spExt.Children.Add(extChecks);

            TextBlock lblExtLog = new TextBlock { Text = "", FontSize = 10.8, Foreground = H("#7DD3FC"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
            WrapPanel extBtns = new WrapPanel();
            Button btnRunExt = new Button { Content = "🚀 Ultra Optimizasyonu Uygula (Maks. FPS + Min. RAM)", Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 8, 4), Background = H("#00B870"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnRunExt.Click += (s, e) =>
            {
                ExtremeOptOptions eo = new ExtremeOptOptions
                {
                    UltimatePowerPlan = cbExtPow.IsChecked == true,
                    DisableMpoAndDvr = cbExtMpo.IsChecked == true,
                    CpuQuantumAndMmcss = cbExtCpu.IsChecked == true,
                    DisableBgAppsAndTelemetry = cbExtBg.IsChecked == true,
                    ExtremeRamAndServices = cbExtRam.IsChecked == true,
                    InputQueueAndUsbLatency = cbExtInp.IsChecked == true,
                    DisableVisualBloat = cbExtVis.IsChecked == true
                };
                btnRunExt.IsEnabled = false;
                lblExtLog.Text = "Derin Windows & Ekstrem RAM optimizasyonları uygulanıyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = GameAutoProfileEngine.ApplyExtremeWindowsOptimization(eo);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        btnRunExt.IsEnabled = true;
                        lblExtLog.Text = res;
                        ShowQuickToast("Ultra Windows & RAM Optimizasyonu Tamamlandı 🚀");
                        RunSystemScoreUi();
                    }));
                });
            };
            Button btnRestExt = new Button { Content = "↩ Windows Varsayılanına Döndür", Padding = new Thickness(11, 8, 11, 8), Margin = new Thickness(0, 0, 0, 4), Background = H("#1E293B"), Foreground = H("#CBD5E1"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            btnRestExt.Click += (s, e) =>
            {
                btnRestExt.IsEnabled = false;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = GameAutoProfileEngine.RestoreWindowsDefaults();
                    Dispatcher.BeginInvoke(new Action(() => { btnRestExt.IsEnabled = true; lblExtLog.Text = res; ShowQuickToast("Windows Varsayılanına Döndü ✓"); }));
                });
            };
            extBtns.Children.Add(btnRunExt); extBtns.Children.Add(btnRestExt);
            spExt.Children.Add(extBtns);
            spExt.Children.Add(lblExtLog);
        }

        private void ShowBoostDiagLines(string title, List<string> lines)
        {
            if (PanelBoostDiagResult == null) return;
            PanelBoostDiagResult.Children.Clear();
            PanelBoostDiagResult.Children.Add(new TextBlock { Text = title, FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = H("#00E5FF"), Margin = new Thickness(0, 0, 0, 6) });
            foreach (string l in lines)
                PanelBoostDiagResult.Children.Add(new TextBlock { Text = l, FontSize = 11.2, Foreground = H("#DCE6FA"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 3) });
        }

        private void RunSystemScoreUi()
        {
            if (PanelBoostDiagResult == null) return;
            double cT = LastSnapshot != null ? LastSnapshot.CpuTemp : 50;
            double gT = LastSnapshot != null ? LastSnapshot.GpuTemp : 45;
            double rPct = LastSnapshot != null ? ((LastSnapshot.RamUsed / Math.Max(1, LastSnapshot.RamTotal)) * 100.0) : 50;
            var rep = BoostAndDiagnostics.RunSystemScoreAudit(cT, gT, rPct);

            PanelBoostDiagResult.Children.Clear();
            DockPanel hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            MediaBrush scCol = rep.Score >= 85 ? H("#10E88A") : (rep.Score >= 60 ? H("#FFB800") : H("#FF3B5C"));
            TextBlock tbScore = new TextBlock { Text = rep.Score + " / 100  •  " + rep.Grade, FontSize = 14, FontWeight = FontWeights.ExtraBold, Foreground = scCol };
            DockPanel.SetDock(tbScore, Dock.Right);
            hdr.Children.Add(tbScore);
            hdr.Children.Add(new TextBlock { Text = "🏆 Sistem Puanı & FPS Kaybı Analizi", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), VerticalAlignment = VerticalAlignment.Center });
            PanelBoostDiagResult.Children.Add(hdr);

            foreach (var iss in rep.Issues)
            {
                DockPanel row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
                if (!string.IsNullOrEmpty(iss.FixKey))
                {
                    string fk = iss.FixKey;
                    Button bFix = new Button { Content = "Tek Tıkla Düzelt", Padding = new Thickness(9, 3, 9, 3), Margin = new Thickness(8, 0, 0, 0), Background = H("#0082B3"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
                    bFix.Click += (s, e) =>
                    {
                        bFix.IsEnabled = false;
                        ThreadPool.QueueUserWorkItem(_ =>
                        {
                            string msg = BoostAndDiagnostics.ApplyQuickAuditFix(fk);
                            Dispatcher.BeginInvoke(new Action(() => { ShowQuickToast(msg); RunSystemScoreUi(); }));
                        });
                    };
                    DockPanel.SetDock(bFix, Dock.Right);
                    row.Children.Add(bFix);
                }
                MediaBrush c = iss.Severity == "KRİTİK" ? H("#FF3B5C") : (iss.Severity == "ORTA" ? H("#FFB800") : H("#10E88A"));
                string icon = iss.Severity == "KRİTİK" ? "✖" : (iss.Severity == "ORTA" ? "⚠" : "✓");
                row.Children.Add(new TextBlock { Text = icon + "  " + iss.Title + " — " + iss.Detail, FontSize = 11.2, Foreground = c, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
                PanelBoostDiagResult.Children.Add(row);
            }
        }

        private void BuildFormatBiosTab(StackPanel p)
        {
            // ==================== 1) BIOS & GPU DRIVER STABILITY ====================
            StackPanel spBios;
            p.Children.Add(MinimalRow(out spBios));
            spBios.Children.Add(new TextBlock { Text = "🧬 BIOS, Güvenlik & GPU Sürücü Koruma (AMD / NVIDIA Çökme Önleyici)", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#00E5FF"), Margin = new Thickness(0, 0, 0, 6) });

            Border biosInfoBox = new Border { Background = H("#0B1120"), BorderBrush = H("#1D2A44"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 8) };
            TextBlock lblBiosSecSummary = new TextBlock { Text = "BIOS, Secure Boot, TPM 2.0 ve RAM XMP/EXPO okunuyor...", FontSize = 10.8, Foreground = H("#7DD3FC"), TextWrapping = TextWrapping.Wrap };
            biosInfoBox.Child = lblBiosSecSummary;
            spBios.Children.Add(biosInfoBox);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string bsum = HardwareSpecsScanner.ReadBiosSecuritySummary();
                Dispatcher.BeginInvoke(new Action(() => lblBiosSecSummary.Text = bsum));
            });

            bool fbOn = BoostAndDiagnostics.IsFastStartupEnabled();
            bool wuBlk = BoostAndDiagnostics.IsWinUpdateDriverBlocked();
            WrapPanel biosBtns = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };

            Button btnFb = new Button { Content = fbOn ? "⚡ Hızlı Başlatmayı Kapat (Önerilen)" : "✓ Hızlı Başlatma Kapalı (Geri Aç)", Padding = new Thickness(11, 6, 11, 6), Margin = new Thickness(0, 0, 6, 4), Background = fbOn ? H("#3B2B14") : H("#102822"), Foreground = fbOn ? H("#FFB800") : H("#10E88A"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnFb.Click += (s, e) =>
            {
                bool next = !BoostAndDiagnostics.IsFastStartupEnabled();
                LblBiosLog.Text = BoostAndDiagnostics.SetFastStartup(next);
                btnFb.Content = next ? "⚡ Hızlı Başlatmayı Kapat (Önerilen)" : "✓ Hızlı Başlatma Kapalı (Geri Aç)";
                btnFb.Background = next ? H("#3B2B14") : H("#102822"); btnFb.Foreground = next ? H("#FFB800") : H("#10E88A");
            };

            Button btnWu = new Button { Content = wuBlk ? "✓ Windows Update GPU Sürücü Engeli AÇIK" : "🛡 Windows Update GPU Sürücü Ezmesini Engelle (DDU)", Padding = new Thickness(11, 6, 11, 6), Margin = new Thickness(0, 0, 6, 4), Background = wuBlk ? H("#102822") : H("#1B2844"), Foreground = wuBlk ? H("#10E88A") : H("#00E5FF"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnWu.Click += (s, e) =>
            {
                bool next = !BoostAndDiagnostics.IsWinUpdateDriverBlocked();
                LblBiosLog.Text = BoostAndDiagnostics.SetWinUpdateDriverBlock(next);
                btnWu.Content = next ? "✓ Windows Update GPU Sürücü Engeli AÇIK" : "🛡 Windows Update GPU Sürücü Ezmesini Engelle (DDU)";
                btnWu.Background = next ? H("#102822") : H("#1B2844"); btnWu.Foreground = next ? H("#10E88A") : H("#00E5FF");
            };

            Button btnUefi = new Button { Content = "🔁 Doğrudan UEFI BIOS'a Gir", Padding = new Thickness(11, 6, 11, 6), Margin = new Thickness(0, 0, 0, 4), Background = H("#5E182B"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnUefi.Click += (s, e) =>
            {
                if (MessageBox.Show("Bilgisayar yeniden başlatılıp doğrudan UEFI BIOS ekranına girsin mi?", "UEFI BIOS", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    LblBiosLog.Text = BoostAndDiagnostics.RebootToBiosUefi();
            };

            biosBtns.Children.Add(btnFb); biosBtns.Children.Add(btnWu); biosBtns.Children.Add(btnUefi);
            spBios.Children.Add(biosBtns);
            LblBiosLog = new TextBlock { Text = "İpucu: AMD/NVIDIA sürücü ayarlarının sıfırlanmaması için Hızlı Başlatma kapalı, DDU temizliği sırasında Windows Update sürücü engeli açık olmalıdır.", FontSize = 10.8, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap };
            spBios.Children.Add(LblBiosLog);

            // ==================== 2) DEEP SYSTEM & SHADER CLEANER ====================
            StackPanel spClean;
            p.Children.Add(MinimalRow(out spClean));
            DockPanel clHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            LblCleanerSize = new TextBlock { Text = "Hesaplanıyor...", FontSize = 12, FontWeight = FontWeights.Bold, Foreground = H("#FFB800"), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(LblCleanerSize, Dock.Right);
            clHdr.Children.Add(LblCleanerSize);
            clHdr.Children.Add(new TextBlock { Text = "🧹 Derin Sistem, Update & Shader Önbellek Temizleyici", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#10E88A") });
            spClean.Children.Add(clHdr);
            spClean.Children.Add(new TextBlock { Text = "Windows Temp, Prefetch, Windows Update İndirme Önbelleği, NVIDIA/AMD/DirectX Shader Cache ve Geri Dönüşüm Kutusunu temizler.", FontSize = 10.8, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });

            WrapPanel clBtns = new WrapPanel { Margin = new Thickness(0, 0, 0, 5) };
            Button btnCalc = new Button { Content = "🔍 Boyutu Hesapla", Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 6, 4), Background = H("#1A2338"), Foreground = H("#00E5FF"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            btnCalc.Click += (s, e) =>
            {
                LblCleanerSize.Text = "Taranıyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    double mb = BoostAndDiagnostics.MeasureCleanableMb();
                    Dispatcher.BeginInvoke(new Action(() => LblCleanerSize.Text = mb >= 1024 ? string.Format("Temizlenebilir: {0:0.00} GB", mb / 1024.0) : ("Temizlenebilir: " + mb + " MB")));
                });
            };
            Button btnCleanNow = new Button { Content = "🧹 Şimdi Derin Temizlik Yap", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 0, 4), Background = H("#00B870"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11.2, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnCleanNow.Click += (s, e) =>
            {
                btnCleanNow.IsEnabled = false; LblCleanerLog.Text = "Gereksiz dosyalar ve önbellekler temizleniyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = BoostAndDiagnostics.RunDeepCleaner();
                    double rem = BoostAndDiagnostics.MeasureCleanableMb();
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        btnCleanNow.IsEnabled = true;
                        LblCleanerLog.Text = res;
                        LblCleanerSize.Text = "Kalan: " + rem + " MB";
                        ShowQuickToast("Derin Temizlik Tamamlandı 🧹");
                    }));
                });
            };
            clBtns.Children.Add(btnCalc); clBtns.Children.Add(btnCleanNow);
            spClean.Children.Add(clBtns);
            LblCleanerLog = new TextBlock { Text = "", FontSize = 11, Foreground = H("#7DD3FC"), TextWrapping = TextWrapping.Wrap };
            spClean.Children.Add(LblCleanerLog);

            // ==================== 3) POST-FORMAT 1-CLICK APP INSTALLER ====================
            StackPanel spFmt;
            p.Children.Add(MinimalRow(out spFmt));
            spFmt.Children.Add(new TextBlock { Text = "💻 Format Sonrası Tek Tık Kurulum Merkezi (Resmi Winget Kaynakları)", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), Margin = new Thickness(0, 0, 0, 8) });

            WrapPanel appChecks = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            List<KeyValuePair<CheckBox, FormatAppDef>> pairs = new List<KeyValuePair<CheckBox, FormatAppDef>>();
            foreach (var app in BoostAndDiagnostics.PostFormatApps)
            {
                CheckBox cb = new CheckBox { Content = app.Name + " (" + app.Category + ")", IsChecked = app.DefaultChecked, Foreground = H("#DCE6FA"), FontSize = 11, Margin = new Thickness(0, 0, 14, 6), MinWidth = 225 };
                pairs.Add(new KeyValuePair<CheckBox, FormatAppDef>(cb, app));
                appChecks.Children.Add(cb);
            }
            spFmt.Children.Add(appChecks);

            Button btnInstFmt = new Button { Content = "📥 Seçilen Programları Tek Tıkla Kur", Padding = new Thickness(14, 7, 14, 7), HorizontalAlignment = HorizontalAlignment.Left, Background = H("#0082B3"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 0, 6) };
            btnInstFmt.Click += (s, e) =>
            {
                List<FormatAppDef> selected = new List<FormatAppDef>();
                foreach (var kv in pairs) if (kv.Key.IsChecked == true) selected.Add(kv.Value);
                if (selected.Count == 0) { LblFormatLog.Text = "Kurmak için en az 1 program seç!"; return; }
                btnInstFmt.IsEnabled = false;
                LblFormatLog.Text = selected.Count + " program resmi Winget üzerinden kuruluyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    List<string> results = new List<string>();
                    foreach (var a in selected)
                    {
                        Dispatcher.BeginInvoke(new Action(() => LblFormatLog.Text = "Kuruluyor: " + a.Name + "..."));
                        results.Add(BoostAndDiagnostics.InstallWingetApp(a.WingetId, a.Name));
                    }
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        btnInstFmt.IsEnabled = true;
                        LblFormatLog.Text = string.Join("\n", results.ToArray());
                        ShowQuickToast("Format sonrası kurulum tamamlandı ✓");
                    }));
                });
            };
            spFmt.Children.Add(btnInstFmt);
            LblFormatLog = new TextBlock { Text = "", FontSize = 11, Foreground = H("#10E88A"), TextWrapping = TextWrapping.Wrap };
            spFmt.Children.Add(LblFormatLog);

            // =========================================================================
            // PRO SİSTEM ARAÇLARI (Anti-Cheat Güvenli İşlem Düşürücü + Dosya Kilidi Bulucu + Driver Store Temizleyici + Shader Cache)
            // =========================================================================
            StackPanel spPro1, spPro2, spPro3;

            // 1) Anti-Cheat Safe Process Reducer
            p.Children.Add(MinimalRow(out spPro1));
            spPro1.Children.Add(new TextBlock { Text = "⚡ Görev Yöneticisi İşlem Düşürücü (Anti-Cheat Güvenli — 4 Adım)", FontSize = 12.6, FontWeight = FontWeights.Bold, Foreground = H("#00E5FF"), Margin = new Thickness(0, 0, 0, 4) });
            spPro1.Children.Add(new TextBlock { Text = "Ses, ağ ve Vanguard/FACEIT/EAC anti-cheat hizmetlerine ASLA dokunmadan gereksiz Windows arka plan işlemlerini gerçekten azaltır. Tek tıkla geri alınabilir.", FontSize = 10.5, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            CheckBox chkPrWid = new CheckBox { Content = "Windows 11 Widgets (Haberler & İlgi Alanları) kapat", IsChecked = true, Foreground = H("#E2E8F0"), FontSize = 11, Margin = new Thickness(0, 0, 0, 4) };
            CheckBox chkPrBrw = new CheckBox { Content = "Edge / Chrome / Brave arka plan uzantıları & Startup Boost kapat", IsChecked = true, Foreground = H("#E2E8F0"), FontSize = 11, Margin = new Thickness(0, 0, 0, 4) };
            CheckBox chkPrTel = new CheckBox { Content = "Telemetri & Hata Raporlama hizmetlerini kapat (DiagTrack, WerSvc, MapsBroker)", IsChecked = true, Foreground = H("#E2E8F0"), FontSize = 11, Margin = new Thickness(0, 0, 0, 4) };
            CheckBox chkPrApp = new CheckBox { Content = "Microsoft Compatibility Appraiser & CEIP zamanlanmış görevlerini kapat", IsChecked = true, Foreground = H("#E2E8F0"), FontSize = 11, Margin = new Thickness(0, 0, 0, 8) };
            spPro1.Children.Add(chkPrWid); spPro1.Children.Add(chkPrBrw); spPro1.Children.Add(chkPrTel); spPro1.Children.Add(chkPrApp);

            TextBlock lblPrStat = new TextBlock { Text = "", FontSize = 10.6, Foreground = H("#10E88A"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
            WrapPanel prBtns = new WrapPanel();
            Button bPrApply = new Button { Content = "🚀 İşlemleri Güvenle Düşür", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#10B981"), Foreground = H("#04120C"), BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bPrApply.Click += (snd, ev) =>
            {
                bool w = chkPrWid.IsChecked == true, b = chkPrBrw.IsChecked == true, t = chkPrTel.IsChecked == true, a = chkPrApp.IsChecked == true;
                lblPrStat.Text = "⏳ Uygulanıyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = ProToolsSuite.ApplySafeProcessReducer(w, b, t, a);
                    Dispatcher.BeginInvoke(new Action(() => { lblPrStat.Text = res; ShowQuickToast("İşlem Optimizasyonu Tamam ✓"); }));
                });
            };
            Button bPrUndo = new Button { Content = "↩ Varsayılana Geri Al", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#1E293B"), Foreground = H("#E2E8F0"), BorderThickness = new Thickness(0), FontSize = 10.5, Cursor = Cursors.Hand };
            bPrUndo.Click += (snd, ev) =>
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = ProToolsSuite.RestoreSafeProcessReducer();
                    Dispatcher.BeginInvoke(new Action(() => { lblPrStat.Text = res; ShowQuickToast("Geri Alındı ✓"); }));
                });
            };
            Button bShaderClean = new Button { Content = "🧹 GPU Shader Cache Temizle (CS2 / Stutter Fix)", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#2D1F3D"), Foreground = H("#C084FC"), BorderThickness = new Thickness(0), FontSize = 10.6, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bShaderClean.Click += (snd, ev) =>
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = ProToolsSuite.CleanGpuShaderCaches();
                    Dispatcher.BeginInvoke(new Action(() => { lblPrStat.Text = res; ShowQuickToast("Shader Cache Temizlendi ✓"); }));
                });
            };
            prBtns.Children.Add(bPrApply); prBtns.Children.Add(bPrUndo); prBtns.Children.Add(bShaderClean);
            spPro1.Children.Add(prBtns);
            spPro1.Children.Add(lblPrStat);

            // 2) Argus-Style File Lock Finder & Unlocker
            p.Children.Add(MinimalRow(out spPro2));
            spPro2.Children.Add(new TextBlock { Text = "🔓 Dosya Kilidi Bulucu (Bu Dosyayı Hangi Program Tutuyor?)", FontSize = 12.6, FontWeight = FontWeights.Bold, Foreground = H("#FFB800"), Margin = new Thickness(0, 0, 0, 4) });
            spPro2.Children.Add(new TextBlock { Text = "Silinmeyen veya 'başka bir program tarafından kullanılıyor' hatası veren dosyayı seç — Windows Restart Manager API ile kilitleyen uygulamayı anında bul ve kapat.", FontSize = 10.5, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            DockPanel lockRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            TextBox txtLockPath = new TextBox { Height = 26, Padding = new Thickness(6, 3, 6, 3), Background = H("#161B28"), Foreground = MediaBrushes.White, BorderBrush = H("#26304A"), CaretBrush = MediaBrushes.White };
            Button bPickLock = new Button { Content = "📂 Dosya Seç & Tara", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(6, 0, 0, 0), Background = H("#F59E0B"), Foreground = H("#1A1000"), BorderThickness = new Thickness(0), FontSize = 10.6, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            DockPanel.SetDock(bPickLock, Dock.Right);
            lockRow.Children.Add(bPickLock); lockRow.Children.Add(txtLockPath);
            spPro2.Children.Add(lockRow);
            StackPanel spLockResults = new StackPanel();
            spPro2.Children.Add(spLockResults);
            bPickLock.Click += (snd, ev) =>
            {
                Microsoft.Win32.OpenFileDialog ofd = new Microsoft.Win32.OpenFileDialog { Title = "Kilidini Kontrol Etmek İstediğin Dosyayı Seç" };
                if (ofd.ShowDialog() == true)
                {
                    txtLockPath.Text = ofd.FileName;
                    spLockResults.Children.Clear();
                    var locks = ProToolsSuite.FindLockingProcesses(ofd.FileName);
                    if (locks.Count == 0)
                    {
                        spLockResults.Children.Add(new TextBlock { Text = "✓ Bu dosyayı şu an kilitleyen hiçbir açık program yok (serbest).", FontSize = 10.8, Foreground = H("#10E88A") });
                    }
                    else
                    {
                        foreach (var lp in locks)
                        {
                            var capLp = lp;
                            DockPanel r = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                            Button bk = new Button { Content = "Kilidi Aç (Kapat)", Padding = new Thickness(8, 2, 8, 2), Background = H("#EF4444"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 10, Cursor = Cursors.Hand };
                            bk.Click += (s2, e2) =>
                            {
                                try { Process.GetProcessById(capLp.Pid).Kill(); bk.Content = "Kapatıldı ✓"; bk.IsEnabled = false; }
                                catch (Exception ex) { ShowQuickToast("Kapatılamadı: " + ex.Message); }
                            };
                            DockPanel.SetDock(bk, Dock.Right);
                            r.Children.Add(bk);
                            r.Children.Add(new TextBlock { Text = string.Format("🔒 {0} ({1} — PID: {2})", capLp.AppName, capLp.ProcessName, capLp.Pid), FontSize = 10.8, Foreground = H("#FDE047"), VerticalAlignment = VerticalAlignment.Center });
                            spLockResults.Children.Add(r);
                        }
                    }
                }
            };

            // 3) Driver Store Explorer (Old Driver Package Cleaner)
            p.Children.Add(MinimalRow(out spPro3));
            spPro3.Children.Add(new TextBlock { Text = "🗑️ Eski Sürücü Deposu Temizleyici (Driver Store Cleaner)", FontSize = 12.6, FontWeight = FontWeights.Bold, Foreground = H("#38BDF8"), Margin = new Thickness(0, 0, 0, 4) });
            spPro3.Children.Add(new TextBlock { Text = "Windows DriverStore içinde biriken eski ekran kartı/ses/ağ sürücü kopyalarını (genelde 5–15 GB yer kaplar) tarar ve aktif sürücülere dokunmadan eski paketleri güvenle temizler.", FontSize = 10.5, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            TextBlock lblDrvStoreStat = new TextBlock { Text = "Henüz taranmadı.", FontSize = 10.6, Foreground = H("#CBD5E1"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
            List<DriverStoreEntry> foundOldDrivers = new List<DriverStoreEntry>();
            WrapPanel dsBtns = new WrapPanel();
            Button bDsScan = new Button { Content = "🔍 Eski Sürücü Paketlerini Tara", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#1F2A44"), Foreground = H("#38BDF8"), BorderThickness = new Thickness(0), FontSize = 10.6, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            Button bDsClean = new Button { Content = "🧹 Bulunan Eski Sürücüleri Güvenle Temizle", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 4), Background = H("#10B981"), Foreground = H("#04120C"), BorderThickness = new Thickness(0), FontSize = 10.6, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand, IsEnabled = false };
            bDsScan.Click += (snd, ev) =>
            {
                bDsScan.IsEnabled = false;
                lblDrvStoreStat.Text = "⏳ pnputil ile Windows Sürücü Deposu taranıyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    var old = ProToolsSuite.ScanOldDriverPackages();
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        bDsScan.IsEnabled = true;
                        foundOldDrivers = old;
                        bDsClean.IsEnabled = old.Count > 0;
                        if (old.Count == 0) lblDrvStoreStat.Text = "✓ Sürücü depon tertemiz! Fazladan eski sürücü paketi bulunamadı.";
                        else
                        {
                            StringBuilder sb = new StringBuilder();
                            sb.AppendFormat("⚠️ {0} adet eski/yedek sürücü paketi bulundu:\n", old.Count);
                            for (int i = 0; i < Math.Min(8, old.Count); i++)
                                sb.AppendFormat("• {0} ({1} — {2})\n", old[i].PublishedName, old[i].OriginalName, old[i].Provider);
                            if (old.Count > 8) sb.AppendFormat("... ve {0} paket daha.", old.Count - 8);
                            lblDrvStoreStat.Text = sb.ToString().Trim();
                        }
                    }));
                });
            };
            bDsClean.Click += (snd, ev) =>
            {
                bDsClean.IsEnabled = false;
                lblDrvStoreStat.Text = "⏳ Eski sürücü paketleri temizleniyor (aktif sürücüler korunuyor)...";
                var toClean = new List<DriverStoreEntry>(foundOldDrivers);
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = ProToolsSuite.CleanOldDriverPackages(toClean);
                    Dispatcher.BeginInvoke(new Action(() => { lblDrvStoreStat.Text = res; ShowQuickToast("Sürücü Deposu Temizlendi ✓"); }));
                });
            };
            dsBtns.Children.Add(bDsScan); dsBtns.Children.Add(bDsClean);
            spPro3.Children.Add(dsBtns);
            spPro3.Children.Add(lblDrvStoreStat);
        }

        private static string UiStudioCfgPath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KontrolPanel");
                try { Directory.CreateDirectory(dir); } catch { }
                return Path.Combine(dir, "ui_studio.txt");
            }
        }

        private void LoadUiStudioPrefs()
        {
            try
            {
                if (!File.Exists(UiStudioCfgPath)) return;
                foreach (string line in File.ReadAllLines(UiStudioCfgPath))
                {
                    int eq = line.IndexOf('='); if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim(); string v = line.Substring(eq + 1).Trim();
                    double dv; int iv; bool bv;
                    if (k == "Accent") CustomAccentOverride = v;
                    else if (k == "Opacity" && double.TryParse(v, out dv)) UiWindowOpacity = Math.Max(75, Math.Min(100, dv));
                    else if (k == "Radius" && double.TryParse(v, out dv)) UiCardRadius = Math.Max(0, Math.Min(20, dv));
                    else if (k == "Density" && int.TryParse(v, out iv)) UiCardDensity = Math.Max(0, Math.Min(2, iv));
                    else if (k == "TopAccent" && bool.TryParse(v, out bv)) UiShowTopAccent = bv;
                    else if (k == "UseCustom" && bool.TryParse(v, out bv)) UseCustomTheme = bv;
                    else if (k == "CustShell" && v.StartsWith("#")) CustShellBg = v;
                    else if (k == "CustSide" && v.StartsWith("#")) CustSideBg = v;
                    else if (k == "CustCard" && v.StartsWith("#")) CustCardBg = v;
                    else if (k == "CustBorder" && v.StartsWith("#")) CustBorderBg = v;
                    else if (k == "CustLight" && bool.TryParse(v, out bv)) CustIsLight = bv;
                    else if (k == "RgbEdgeOn" && bool.TryParse(v, out bv)) UiRgbEdgeEnabled = bv;
                    else if (k == "RgbEdgeMode" && int.TryParse(v, out iv)) UiRgbEdgeMode = Math.Max(0, Math.Min(5, iv));
                    else if (k == "RgbEdgeThick" && double.TryParse(v, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out dv)) UiRgbEdgeThickness = Math.Max(1.0, Math.Min(4.0, dv));
                    else if (k == "RgbEdgeSpeed" && int.TryParse(v, out iv)) UiRgbEdgeSpeed = Math.Max(1, Math.Min(10, iv));
                    else if (k == "RgbEdgeOp" && double.TryParse(v, out dv)) UiRgbEdgeOpacity = Math.Max(20, Math.Min(100, dv));
                }
            }
            catch { }
        }

        private void UpdateRgbEdgeFrame()
        {
            if (ShellBorder == null) return;
            if (!UiRgbEdgeEnabled)
            {
                ShellBorder.BorderThickness = new Thickness(1);
                ShellBorder.BorderBrush = H(UseCustomTheme ? CustBorderBg : ThemeCardBorders[CurrentThemeIdx]);
                if (TopAccentStrip != null) TopAccentStrip.Visibility = UiShowTopAccent ? Visibility.Visible : Visibility.Collapsed;
                return;
            }
            if (TopAccentStrip != null) TopAccentStrip.Visibility = Visibility.Collapsed;
            if (!IsVisible || WindowState == WindowState.Minimized) return; // 0% CPU when hidden/gaming!

            ShellBorder.CornerRadius = new CornerRadius(AllowsTransparency ? 16 : 0);
            ShellBorder.BorderThickness = new Thickness(UiRgbEdgeThickness);

            RgbEdgeAngle = (RgbEdgeAngle + (0.012 * UiRgbEdgeSpeed)) % (Math.PI * 2.0);
            double cx = 0.5 + 0.5 * Math.Cos(RgbEdgeAngle);
            double cy = 0.5 + 0.5 * Math.Sin(RgbEdgeAngle);
            System.Windows.Point sp = new System.Windows.Point(cx, cy);
            System.Windows.Point ep = new System.Windows.Point(1.0 - cx, 1.0 - cy);

            byte alpha = (byte)Math.Max(45, Math.Min(255, Math.Round((UiRgbEdgeOpacity / 100.0) * 255.0)));
            if (UiRgbEdgeMode == 2)
            {
                double pulse = 0.25 + 0.75 * (0.5 + 0.5 * Math.Sin(RgbEdgeAngle * 2.0));
                alpha = (byte)Math.Max(30, Math.Min(255, Math.Round(alpha * pulse)));
            }

            if (UiRgbEdgeMode == 5)
            {
                string accHex = (!string.IsNullOrEmpty(CustomAccentOverride) && CustomAccentOverride.StartsWith("#")) ? CustomAccentOverride : ThemeAccents[CurrentThemeIdx];
                MediaColor c = (MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(accHex);
                ShellBorder.BorderBrush = new MediaBrush(MediaColor.FromArgb(alpha, c.R, c.G, c.B));
                return;
            }

            GradientStopCollection stops = new GradientStopCollection();
            if (UiRgbEdgeMode == 0 || UiRgbEdgeMode == 2)
            {
                stops.Add(new GradientStop(MediaColor.FromArgb(alpha, 0, 229, 255), 0.00));
                stops.Add(new GradientStop(MediaColor.FromArgb(alpha, 124, 58, 237), 0.25));
                stops.Add(new GradientStop(MediaColor.FromArgb(alpha, 255, 46, 196), 0.50));
                stops.Add(new GradientStop(MediaColor.FromArgb(alpha, 255, 184, 0), 0.75));
                stops.Add(new GradientStop(MediaColor.FromArgb(alpha, 16, 232, 138), 1.00));
            }
            else if (UiRgbEdgeMode == 1)
            {
                stops.Add(new GradientStop(MediaColor.FromArgb(alpha, 0, 229, 255), 0.0));
                stops.Add(new GradientStop(MediaColor.FromArgb(alpha, 14, 165, 233), 0.35));
                stops.Add(new GradientStop(MediaColor.FromArgb(alpha, 255, 42, 109), 0.7));
                stops.Add(new GradientStop(MediaColor.FromArgb(alpha, 168, 85, 247), 1.0));
            }
            else if (UiRgbEdgeMode == 3)
            {
                stops.Add(new GradientStop(MediaColor.FromArgb(alpha, 255, 30, 66), 0.0));
                stops.Add(new GradientStop(MediaColor.FromArgb(alpha, 255, 115, 0), 0.5));
                stops.Add(new GradientStop(MediaColor.FromArgb(alpha, 255, 214, 0), 1.0));
            }
            else
            {
                stops.Add(new GradientStop(MediaColor.FromArgb(alpha, 16, 232, 138), 0.0));
                stops.Add(new GradientStop(MediaColor.FromArgb(alpha, 0, 229, 255), 0.5));
                stops.Add(new GradientStop(MediaColor.FromArgb(alpha, 168, 85, 247), 1.0));
            }
            ShellBorder.BorderBrush = new System.Windows.Media.LinearGradientBrush(stops, sp, ep);
        }

        private void ApplyUiCustomizations(bool save)
        {
            try
            {
                if (AllowsTransparency) Opacity = Math.Max(0.75, Math.Min(1.0, UiWindowOpacity / 100.0));
                if (TopAccentStrip != null) TopAccentStrip.Visibility = UiShowTopAccent ? Visibility.Visible : Visibility.Collapsed;
                Thickness cardPad = UiCardDensity == 0 ? new Thickness(10, 8, 10, 8) : (UiCardDensity == 2 ? new Thickness(18, 15, 18, 15) : new Thickness(14, 12, 14, 12));
                foreach (Border cb in AllCardBorders)
                {
                    if (cb == null) continue;
                    cb.CornerRadius = new CornerRadius(UiCardRadius);
                    cb.Padding = cardPad;
                }
                if (save)
                {
                    File.WriteAllLines(UiStudioCfgPath, new[] {
                        "Accent=" + (CustomAccentOverride ?? ""),
                        "Opacity=" + Math.Round(UiWindowOpacity),
                        "Radius=" + Math.Round(UiCardRadius),
                        "Density=" + UiCardDensity,
                        "TopAccent=" + UiShowTopAccent,
                        "UseCustom=" + UseCustomTheme,
                        "CustShell=" + CustShellBg,
                        "CustSide=" + CustSideBg,
                        "CustCard=" + CustCardBg,
                        "CustBorder=" + CustBorderBg,
                        "CustLight=" + CustIsLight,
                        "RgbEdgeOn=" + UiRgbEdgeEnabled,
                        "RgbEdgeMode=" + UiRgbEdgeMode,
                        "RgbEdgeThick=" + UiRgbEdgeThickness.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture),
                        "RgbEdgeSpeed=" + UiRgbEdgeSpeed,
                        "RgbEdgeOp=" + Math.Round(UiRgbEdgeOpacity)
                    });
                }
                UpdateRgbEdgeFrame();
            }
            catch { }
        }

        private void BuildUiStudioTab(StackPanel p)
        {
            // 0) Customizable Thin Animated RGB Window Edge Outline!
            StackPanel spEdge;
            p.Children.Add(MinimalRow(out spEdge));
            DockPanel edgeHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            CheckBox chkEdgeOn = new CheckBox { Content = "Kenar RGB Çizgisi AÇIK", IsChecked = UiRgbEdgeEnabled, Foreground = H("#10E88A"), FontSize = 11.2, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            chkEdgeOn.Click += (s, e) => { UiRgbEdgeEnabled = chkEdgeOn.IsChecked == true; ApplyUiCustomizations(true); };
            DockPanel.SetDock(chkEdgeOn, Dock.Right);
            edgeHdr.Children.Add(chkEdgeOn);
            edgeHdr.Children.Add(new TextBlock { Text = "🌈 Pencere Kenar RGB Çizgi Efekti (İnce Neon Çerçeve)", FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = H("#38BDF8"), VerticalAlignment = VerticalAlignment.Center });
            spEdge.Children.Add(edgeHdr);

            Grid edgeGrid = new Grid();
            for (int c = 0; c < 4; c++) edgeGrid.ColumnDefinitions.Add(new ColumnDefinition());

            StackPanel ec0 = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
            ec0.Children.Add(new TextBlock { Text = "Efekt Modu", FontSize = 10.5, Foreground = H("#94A3B8"), Margin = new Thickness(0, 0, 0, 4) });
            ComboBox cmbEdgeMode = new ComboBox { Height = 28 };
            cmbEdgeMode.Items.Add("🌈 Gökkuşağı Akış");
            cmbEdgeMode.Items.Add("⚡ Siber Çift Renk");
            cmbEdgeMode.Items.Add("🌊 Nefes Alan RGB");
            cmbEdgeMode.Items.Add("🔥 Alev Çizgisi");
            cmbEdgeMode.Items.Add("❄️ Buz & Aurora");
            cmbEdgeMode.Items.Add("🎨 Sabit Vurgu Rengi");
            cmbEdgeMode.SelectedIndex = UiRgbEdgeMode;
            cmbEdgeMode.SelectionChanged += (s, e) => { if (cmbEdgeMode.SelectedIndex >= 0) { UiRgbEdgeMode = cmbEdgeMode.SelectedIndex; ApplyUiCustomizations(true); } };
            ec0.Children.Add(cmbEdgeMode); Grid.SetColumn(ec0, 0); edgeGrid.Children.Add(ec0);

            StackPanel ec1 = new StackPanel { Margin = new Thickness(4, 0, 4, 0) };
            TextBlock lblThick = new TextBlock { Text = "Çizgi Kalınlığı: " + UiRgbEdgeThickness.ToString("0.0") + " px", FontSize = 10.5, Foreground = H("#94A3B8"), Margin = new Thickness(0, 0, 0, 4) };
            Slider slThick = new Slider { Minimum = 1.0, Maximum = 4.0, Value = UiRgbEdgeThickness, TickFrequency = 0.2, IsSnapToTickEnabled = true };
            slThick.ValueChanged += (s, e) => { UiRgbEdgeThickness = Math.Round(slThick.Value, 1); lblThick.Text = "Çizgi Kalınlığı: " + UiRgbEdgeThickness.ToString("0.0") + " px"; ApplyUiCustomizations(true); };
            ec1.Children.Add(lblThick); ec1.Children.Add(slThick); Grid.SetColumn(ec1, 1); edgeGrid.Children.Add(ec1);

            StackPanel ec2 = new StackPanel { Margin = new Thickness(4, 0, 4, 0) };
            TextBlock lblSpd = new TextBlock { Text = "Akış Hızı: " + UiRgbEdgeSpeed, FontSize = 10.5, Foreground = H("#94A3B8"), Margin = new Thickness(0, 0, 0, 4) };
            Slider slSpd = new Slider { Minimum = 1, Maximum = 10, Value = UiRgbEdgeSpeed, TickFrequency = 1, IsSnapToTickEnabled = true };
            slSpd.ValueChanged += (s, e) => { UiRgbEdgeSpeed = (int)slSpd.Value; lblSpd.Text = "Akış Hızı: " + UiRgbEdgeSpeed; ApplyUiCustomizations(true); };
            ec2.Children.Add(lblSpd); ec2.Children.Add(slSpd); Grid.SetColumn(ec2, 2); edgeGrid.Children.Add(ec2);

            StackPanel ec3 = new StackPanel { Margin = new Thickness(6, 0, 0, 0) };
            TextBlock lblEop = new TextBlock { Text = "Parlaklık: %" + Math.Round(UiRgbEdgeOpacity), FontSize = 10.5, Foreground = H("#94A3B8"), Margin = new Thickness(0, 0, 0, 4) };
            Slider slEop = new Slider { Minimum = 20, Maximum = 100, Value = UiRgbEdgeOpacity, TickFrequency = 5, IsSnapToTickEnabled = true };
            slEop.ValueChanged += (s, e) => { UiRgbEdgeOpacity = slEop.Value; lblEop.Text = "Parlaklık: %" + Math.Round(UiRgbEdgeOpacity); ApplyUiCustomizations(true); };
            ec3.Children.Add(lblEop); ec3.Children.Add(slEop); Grid.SetColumn(ec3, 3); edgeGrid.Children.Add(ec3);

            spEdge.Children.Add(edgeGrid);
            // 1) 10 Full Themes (7 Dark + 3 Light) Visual Cards
            StackPanel spTh;
            p.Children.Add(MinimalRow(out spTh));
            spTh.Children.Add(new TextBlock { Text = "🎨 16 Hazır Tema (12 Karanlık + 4 Aydınlık)", FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), Margin = new Thickness(0, 0, 0, 8) });

            WrapPanel thWrap = new WrapPanel();
            for (int i = 0; i < ThemeNames.Length; i++)
            {
                int capI = i;
                Border card = new Border
                {
                    Width = 152, Height = 56, CornerRadius = new CornerRadius(9),
                    Background = H(ThemeCardBgs[capI]), BorderBrush = H(ThemeAccents[capI]), BorderThickness = new Thickness(1.5),
                    Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(10, 7, 10, 7), Cursor = Cursors.Hand
                };
                StackPanel csp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                csp.Children.Add(new TextBlock { Text = ThemeNames[capI], FontSize = 11.2, FontWeight = FontWeights.Bold, Foreground = ThemeIsLight[capI] ? H("#0F172A") : H("#F4F7FF"), TextTrimming = TextTrimming.CharacterEllipsis });
                StackPanel bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 0) };
                bar.Children.Add(new Border { Width = 28, Height = 5, CornerRadius = new CornerRadius(2), Background = H(ThemeAccents[capI]), Margin = new Thickness(0, 0, 4, 0) });
                bar.Children.Add(new Border { Width = 18, Height = 5, CornerRadius = new CornerRadius(2), Background = H(ThemeSecondaries[capI]) });
                csp.Children.Add(bar);
                card.Child = csp;
                card.MouseLeftButtonUp += (s, e) =>
                {
                    UseCustomTheme = false;
                    CustomAccentOverride = "";
                    ApplyTheme(capI, true);
                    ApplyUiCustomizations(true);
                };
                thWrap.Children.Add(card);
            }
            spTh.Children.Add(thWrap);

            // 2) Custom Accent Color (12 Neon Swatches + Custom HEX)
            StackPanel spAcc;
            p.Children.Add(MinimalRow(out spAcc));
            spAcc.Children.Add(new TextBlock { Text = "✨ Özel Vurgu Rengi (12 Renk + HEX Kodu)", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), Margin = new Thickness(0, 0, 0, 8) });
            WrapPanel accRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            string[] accCols = { "#00E5FF", "#38BDF8", "#10E88A", "#84CC16", "#FFB800", "#F97316", "#FF3B5C", "#F472B6", "#A855F7", "#818CF8", "#E2E8F0", "#14B8A6" };
            foreach (string hx in accCols)
            {
                string capHx = hx;
                Border sw = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = H(capHx), BorderBrush = H("#334155"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 7, 4), Cursor = Cursors.Hand, ToolTip = capHx };
                sw.MouseLeftButtonUp += (s, e) => { CustomAccentOverride = capHx; ApplyTheme(CurrentThemeIdx, false); ApplyUiCustomizations(true); ShowQuickToast("Vurgu Rengi: " + capHx); };
                accRow.Children.Add(sw);
            }
            spAcc.Children.Add(accRow);

            DockPanel hexRow = new DockPanel();
            TextBox txtHex = new TextBox { Width = 110, Height = 28, Text = string.IsNullOrEmpty(CustomAccentOverride) ? ThemeAccents[CurrentThemeIdx] : CustomAccentOverride, Margin = new Thickness(0, 0, 8, 0) };
            Button bHex = new Button { Content = "HEX Uygula", Padding = new Thickness(12, 5, 12, 5), Background = H("#0082B3"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bHex.Click += (s, e) =>
            {
                string hx = txtHex.Text.Trim();
                if (!hx.StartsWith("#")) hx = "#" + hx;
                try
                {
                    var _test = (MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(hx);
                    CustomAccentOverride = hx;
                    ApplyTheme(CurrentThemeIdx, false);
                    ApplyUiCustomizations(true);
                    ShowQuickToast("Özel HEX uygulandı: " + hx);
                }
                catch { ShowQuickToast("Geçersiz HEX kodu (örn: #00E5FF)"); }
            };
            DockPanel.SetDock(txtHex, Dock.Left); DockPanel.SetDock(bHex, Dock.Left);
            hexRow.Children.Add(txtHex); hexRow.Children.Add(bHex);
            spAcc.Children.Add(hexRow);

            // 3) Window Opacity, Card Radius, Density & Sidebar Layout
            StackPanel spLay;
            p.Children.Add(MinimalRow(out spLay));
            spLay.Children.Add(new TextBlock { Text = "📐 Pencere Şeffaflığı, Kart Yuvarlaklığı & Düzen", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), Margin = new Thickness(0, 0, 0, 10) });

            Grid layGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            layGrid.ColumnDefinitions.Add(new ColumnDefinition()); layGrid.ColumnDefinitions.Add(new ColumnDefinition());

            StackPanel g1 = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
            TextBlock tbWinOp = new TextBlock { Text = "Pencere Opaklığı: %" + Math.Round(UiWindowOpacity), FontSize = 11, Foreground = H("#CBD5E1"), Margin = new Thickness(0, 0, 0, 4) };
            Slider slWinOp = new Slider { Minimum = 75, Maximum = 100, Value = UiWindowOpacity, IsMoveToPointEnabled = true };
            slWinOp.ValueChanged += (s, e) => { UiWindowOpacity = slWinOp.Value; tbWinOp.Text = "Pencere Opaklığı: %" + Math.Round(slWinOp.Value); ApplyUiCustomizations(true); };
            g1.Children.Add(tbWinOp); g1.Children.Add(slWinOp); Grid.SetColumn(g1, 0);

            StackPanel g2 = new StackPanel { Margin = new Thickness(10, 0, 0, 0) };
            TextBlock tbRad = new TextBlock { Text = "Kart Köşe Yuvarlaklığı: " + Math.Round(UiCardRadius) + " px", FontSize = 11, Foreground = H("#CBD5E1"), Margin = new Thickness(0, 0, 0, 4) };
            Slider slRad = new Slider { Minimum = 0, Maximum = 20, Value = UiCardRadius, TickFrequency = 2, IsSnapToTickEnabled = true, IsMoveToPointEnabled = true };
            slRad.ValueChanged += (s, e) => { UiCardRadius = slRad.Value; tbRad.Text = "Kart Köşe Yuvarlaklığı: " + Math.Round(slRad.Value) + " px"; ApplyUiCustomizations(true); };
            g2.Children.Add(tbRad); g2.Children.Add(slRad); Grid.SetColumn(g2, 1);
            layGrid.Children.Add(g1); layGrid.Children.Add(g2);
            spLay.Children.Add(layGrid);

            WrapPanel layOpts = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            ComboBox cmbDens = new ComboBox { Width = 140, Height = 28, Margin = new Thickness(0, 0, 10, 4) };
            cmbDens.Items.Add("Yoğunluk: Kompakt"); cmbDens.Items.Add("Yoğunluk: Normal"); cmbDens.Items.Add("Yoğunluk: Ferah");
            cmbDens.SelectedIndex = UiCardDensity;
            cmbDens.SelectionChanged += (s, e) => { UiCardDensity = Math.Max(0, cmbDens.SelectedIndex); ApplyUiCustomizations(true); };
            layOpts.Children.Add(cmbDens);

            CheckBox chkTopStrip = new CheckBox { Content = "Üst Neon Gradient Çizgi", IsChecked = UiShowTopAccent, Foreground = H("#CBD5E1"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 4) };
            chkTopStrip.Click += (s, e) => { UiShowTopAccent = chkTopStrip.IsChecked == true; ApplyUiCustomizations(true); };
            layOpts.Children.Add(chkTopStrip);

            Button bResetUi = new Button { Content = "↺ Varsayılan Tasarıma Sıfırla", Padding = new Thickness(10, 5, 10, 5), Background = H("#232B42"), Foreground = H("#CBD5E1"), BorderThickness = new Thickness(0), FontSize = 11, Cursor = Cursors.Hand };
            bResetUi.Click += (s, e) =>
            {
                CustomAccentOverride = ""; UiWindowOpacity = 100; UiCardRadius = 12; UiCardDensity = 1; UiShowTopAccent = true;
                slWinOp.Value = 100; slRad.Value = 12; cmbDens.SelectedIndex = 1; chkTopStrip.IsChecked = true;
                ApplyTheme(0, true); ApplyUiCustomizations(true);
                ShowQuickToast("Arayüz varsayılanlara sıfırlandı ✓");
            };
            layOpts.Children.Add(bResetUi);
            spLay.Children.Add(layOpts);

            // 4) Custom Theme Builder (Create Your Own Theme — Every Color Customizable!)
            StackPanel spCust;
            p.Children.Add(MinimalRow(out spCust));
            spCust.Children.Add(new TextBlock { Text = "🛠 Kendi Özel Temanı Oluştur (Tüm Renkleri Kendin Ayarla)", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#00E5FF"), Margin = new Thickness(0, 0, 0, 8) });

            Grid custGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            for (int ci = 0; ci < 4; ci++) custGrid.ColumnDefinitions.Add(new ColumnDefinition());
            Func<int, string, string, TextBox> addColBox = (col, lbl, val) =>
            {
                StackPanel csp = new StackPanel { Margin = new Thickness(col == 0 ? 0 : 4, 0, col == 3 ? 0 : 4, 0) };
                csp.Children.Add(new TextBlock { Text = lbl, FontSize = 10.5, Foreground = H("#9AA8C4"), Margin = new Thickness(0, 0, 0, 3) });
                TextBox tb = new TextBox { Text = val, Height = 28 };
                csp.Children.Add(tb); Grid.SetColumn(csp, col); custGrid.Children.Add(csp);
                return tb;
            };
            TextBox tbShell = addColBox(0, "Pencere Arka Plan", CustShellBg);
            TextBox tbSide  = addColBox(1, "Sol Menü Rengi", CustSideBg);
            TextBox tbCard  = addColBox(2, "Kart Rengi", CustCardBg);
            TextBox tbBdr   = addColBox(3, "Kenarlık Rengi", CustBorderBg);
            spCust.Children.Add(custGrid);

            WrapPanel custActions = new WrapPanel();
            CheckBox chkCustLight = new CheckBox { Content = "Aydınlık Yazı Modu (Koyu Yazı)", IsChecked = CustIsLight, Foreground = H("#CBD5E1"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 4) };
            Button btnApplyCust = new Button { Content = "💾 Özel Temamı Uygula & Kaydet", Padding = new Thickness(12, 6, 12, 6), Background = H("#00B870"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11.2, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnApplyCust.Click += (s, e) =>
            {
                try
                {
                    string s1 = tbShell.Text.Trim(), s2 = tbSide.Text.Trim(), s3 = tbCard.Text.Trim(), s4 = tbBdr.Text.Trim();
                    if (!s1.StartsWith("#")) s1 = "#" + s1; if (!s2.StartsWith("#")) s2 = "#" + s2;
                    if (!s3.StartsWith("#")) s3 = "#" + s3; if (!s4.StartsWith("#")) s4 = "#" + s4;
                    H(s1); H(s2); H(s3); H(s4); // validate hex
                    CustShellBg = s1; CustSideBg = s2; CustCardBg = s3; CustBorderBg = s4;
                    CustIsLight = chkCustLight.IsChecked == true;
                    UseCustomTheme = true;
                    ApplyTheme(CurrentThemeIdx, false);
                    ApplyUiCustomizations(true);
                    ShowQuickToast("Kendi Özel Teman Uygulandı 🎨");
                }
                catch { ShowQuickToast("Geçersiz HEX renk kodu! Örn: #0B0E17"); }
            };
            custActions.Children.Add(chkCustLight); custActions.Children.Add(btnApplyCust);
            spCust.Children.Add(custActions);
        }

        private void CheckAppUpdateAsync(bool silent)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                UpdateCheckResult res = AutoUpdater.CheckForUpdate();
                LastUpdateInfo = res;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (BtnQuickUpdate == null) return;
                    if (res.HasUpdate)
                    {
                        BtnQuickUpdate.Content = "⬆ Güncelle (v" + res.LatestVersion + ")";
                        BtnQuickUpdate.Background = H("#00B870");
                        BtnQuickUpdate.Foreground = MediaBrushes.White;
                        BtnQuickUpdate.BorderBrush = H("#10E88A");
                        ShowQuickToast("Yeni güncelleme hazır: v" + res.LatestVersion + " ⬆");

                        // Automatically notify user once per new version with exact changelog ("Şunlar düzeltildi!")
                        try
                        {
                            string flagFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KontrolPanel", "last_notified_ver.txt");
                            string lastNotified = File.Exists(flagFile) ? File.ReadAllText(flagFile).Trim() : "";
                            if (silent && IsVisible && lastNotified != res.LatestVersion)
                            {
                                Directory.CreateDirectory(Path.GetDirectoryName(flagFile));
                                File.WriteAllText(flagFile, res.LatestVersion);
                                OnUpdateButtonClicked();
                            }
                        }
                        catch { }
                    }
                    else if (!silent)
                    {
                        ShowQuickToast(res.Message);
                    }
                }));
            });
        }

        private void OnUpdateButtonClicked()
        {
            if (LastUpdateInfo != null && LastUpdateInfo.HasUpdate)
            {
                string prompt = string.Format("Mehnex FPS Boost Center v{0} yayınlandı! (Mevcut: v{1})\n\nYenilikler:\n{2}\n\nŞimdi tek tıkla indirip güncellensin mi?",
                    LastUpdateInfo.LatestVersion, LastUpdateInfo.CurrentVersion, LastUpdateInfo.ReleaseNotes);
                if (MessageBox.Show(prompt, "Yeni Güncelleme Hazır", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
                {
                    BtnQuickUpdate.IsEnabled = false;
                    BtnQuickUpdate.Content = "⬇ %0";
                    var capInfo = LastUpdateInfo;
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        string msg = AutoUpdater.DownloadAndInstallUpdate(capInfo, pct =>
                        {
                            Dispatcher.BeginInvoke(new Action(() => { if (BtnQuickUpdate != null) BtnQuickUpdate.Content = "⬇ %" + pct; }));
                        });
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (BtnQuickUpdate != null) { BtnQuickUpdate.IsEnabled = true; BtnQuickUpdate.Content = "⬆ Güncelle"; }
                            ShowQuickToast(msg);
                        }));
                    });
                }
                return;
            }
            ShowQuickToast("Güncelleme kontrol ediliyor...");
            CheckAppUpdateAsync(false);
        }

        private void ToggleHudOverlay()
        {
            if (HudWin != null && HudWin.IsVisible)
            {
                HudWin.Close();
                HudWin = null;
                if (BtnQuickHud != null) { BtnQuickHud.Background = H("#141B2D"); BtnQuickHud.Foreground = H("#9AA8C4"); BtnQuickHud.Content = "🎮 FPS HUD"; }
                if (BtnHudToggleMain != null) { BtnHudToggleMain.Content = "▶ FPS HUD Aç"; BtnHudToggleMain.Background = H("#0082B3"); }
                if (BtnHudStudioToggle != null) { BtnHudStudioToggle.Content = "▶ FPS HUD'u Başlat"; BtnHudStudioToggle.Background = H("#0082B3"); }
                ShowQuickToast("FPS HUD kapatıldı");
            }
            else
            {
                HudWin = new FpsOverlayWindow(HudCfg);
                if (LastSnapshot != null) HudWin.PushSnapshot(LastSnapshot);
                HudWin.Show();
                HudWin.OnTick();
                if (BtnQuickHud != null) { BtnQuickHud.Background = H(ThemeActiveBgs[CurrentThemeIdx]); BtnQuickHud.Foreground = H(ThemeAccents[CurrentThemeIdx]); BtnQuickHud.Content = "🎮 HUD: AÇIK"; }
                if (BtnHudToggleMain != null) { BtnHudToggleMain.Content = "⏹ FPS HUD Kapat"; BtnHudToggleMain.Background = H("#8F1830"); }
                if (BtnHudStudioToggle != null) { BtnHudStudioToggle.Content = "⏹ FPS HUD'u Kapat"; BtnHudStudioToggle.Background = H("#8F1830"); }
                ShowQuickToast("FPS HUD Açıldı (Sürükleyip Sabitle) 🎮");
            }
        }

        private void ScanRgbDevicesUi()
        {
            if (PanelRgbDevices == null) return;
            PanelRgbDevices.Children.Clear();
            PanelRgbDevices.Children.Add(new TextBlock { Text = "Bağlı tüm RGB cihazlar (Klavye, Mouse, Kulaklık, Kasa) taranıyor...", FontSize = 11, Foreground = H("#FFB800") });
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var devs = OpenRgbSdkClient.ListAllDevices();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    DiscoveredRgbDevices = devs;
                    PanelRgbDevices.Children.Clear();
                    if (CmbRgbTarget != null)
                    {
                        CmbRgbTarget.Items.Clear();
                        CmbRgbTarget.Items.Add("Tüm RGB Cihazlar (Senkronize)");
                        foreach (var d in devs) CmbRgbTarget.Items.Add(d.Category + " — " + d.Name);
                        CmbRgbTarget.SelectedIndex = 0;
                    }
                    if (devs.Count == 0)
                    {
                        PanelRgbDevices.Children.Add(new TextBlock
                        {
                            Text = "Henüz RGB cihazı görünmüyor. Tüm marka klavye, mouse, kulaklık ve RAM'leri tek tek kontrol etmek için yukarıdaki '📥 OpenRGB Kur & Başlat' butonuna tıkla!",
                            FontSize = 11.2, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap
                        });
                        return;
                    }

                    string[] swatchHex = { "#FF1E42", "#FF5A5F", "#FF7A00", "#FFB800", "#FFE600", "#10E88A", "#00F5D4", "#00E5FF", "#38BDF8", "#3B82F6", "#6366F1", "#A855F7", "#FF2EC4", "#FFFFFF" };
                    foreach (var d in devs)
                    {
                        var capDev = d;
                        Border card = new Border { Background = H("#0D1220"), BorderBrush = H("#1E2942"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 6) };
                        StackPanel csp = new StackPanel();
                        DockPanel top = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
                        Button bOff = new Button { Content = "LED Kapat", Padding = new Thickness(8, 2, 8, 2), Background = H("#261B28"), Foreground = H("#FF6B81"), BorderThickness = new Thickness(0), FontSize = 10, Cursor = Cursors.Hand };
                        bOff.Click += (s, e) =>
                        {
                            ThreadPool.QueueUserWorkItem(__ =>
                            {
                                string r = OpenRgbSdkClient.SetSingleDeviceColor(capDev, 0, 0, 0, 0);
                                Dispatcher.BeginInvoke(new Action(() => LblRgbStatus.Text = r));
                            });
                        };
                        DockPanel.SetDock(bOff, Dock.Right);
                        top.Children.Add(bOff);
                        string icon = capDev.Category == "Klavye" ? "⌨" : (capDev.Category == "Mouse" ? "🖱" : (capDev.Category == "Kulaklık" ? "🎧" : "💡"));
                        top.Children.Add(new TextBlock { Text = icon + "  " + capDev.Name + "  [" + capDev.Category + " • " + capDev.LedCount + " LED]", FontSize = 11.8, FontWeight = FontWeights.SemiBold, Foreground = H("#EEF4FF"), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
                        csp.Children.Add(top);

                        DockPanel palRow = new DockPanel();
                        Slider slDevBr = new Slider { Minimum = 10, Maximum = 100, Value = 100, Width = 85, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Cihaz Parlaklığı" };
                        DockPanel.SetDock(slDevBr, Dock.Right);
                        palRow.Children.Add(slDevBr);

                        WrapPanel dots = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                        foreach (string hex in swatchHex)
                        {
                            MediaColor mc = (MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(hex);
                            byte cr = mc.R, cg = mc.G, cb = mc.B;
                            Border sw = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = H(hex), BorderBrush = H("#334155"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand, ToolTip = hex + " uygula" };
                            sw.MouseLeftButtonUp += (s, e) =>
                            {
                                int brPct = (int)slDevBr.Value;
                                ThreadPool.QueueUserWorkItem(__ =>
                                {
                                    string r = OpenRgbSdkClient.SetSingleDeviceColor(capDev, cr, cg, cb, brPct);
                                    Dispatcher.BeginInvoke(new Action(() => { LblRgbStatus.Text = r; ShowQuickToast(capDev.Category + " RGB ✓"); }));
                                });
                            };
                            dots.Children.Add(sw);
                        }
                        palRow.Children.Add(dots);
                        csp.Children.Add(palRow);
                        card.Child = csp;
                        PanelRgbDevices.Children.Add(card);
                    }
                }));
            });
        }
        private void BuildX3dTab(StackPanel p)
        {
            var x3dInfo = X3dOptimizer.Inspect();

            // 1) Universal Auto-Detected CPU & GPU Hero Card
            StackPanel spTop;
            p.Children.Add(MinimalRow(out spTop));
            DockPanel x3dHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            Border tagChip = new Border { Background = H("#102822"), CornerRadius = new CornerRadius(6), Padding = new Thickness(9, 3, 9, 3) };
            tagChip.Child = new TextBlock { Text = x3dInfo.CpuFamilyBadge, FontSize = 10.2, FontWeight = FontWeights.ExtraBold, Foreground = H("#10E88A") };
            DockPanel.SetDock(tagChip, Dock.Right);
            x3dHdr.Children.Add(tagChip);
            x3dHdr.Children.Add(new TextBlock { Text = x3dInfo.CpuName, FontSize = 14, FontWeight = FontWeights.Bold, Foreground = H("#F4F7FF"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            spTop.Children.Add(x3dHdr);

            Grid stGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            for (int i = 0; i < 4; i++) stGrid.ColumnDefinitions.Add(new ColumnDefinition());
            Action<int, string, string, string> addTile = (col, lbl, val, hex) =>
            {
                Border tb = new Border { Background = H("#0B101C"), BorderBrush = H("#1E293B"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(col == 0 ? 0 : 4, 0, col == 3 ? 0 : 4, 0) };
                StackPanel tsp = new StackPanel();
                tsp.Children.Add(new TextBlock { Text = lbl, FontSize = 9.5, Foreground = H("#64748B") });
                tsp.Children.Add(new TextBlock { Text = val, FontSize = 11.4, FontWeight = FontWeights.Bold, Foreground = H(hex), Margin = new Thickness(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
                tb.Child = tsp; Grid.SetColumn(tb, col); stGrid.Children.Add(tb);
            };
            addTile(0, "İŞLEMCİ / İZLEK", x3dInfo.CpuVendor + " • " + x3dInfo.LogicalCores + " İzlek", "#00E5FF");
            addTile(1, "EKRAN KARTI", x3dInfo.GpuVendor + " • " + x3dInfo.GpuName, "#10E88A");
            addTile(2, "VBS / ÇEKİRDEK YALITIMI", x3dInfo.VbsEnabled ? "AÇIK (FPS Düşürür)" : "Kapalı ✓", x3dInfo.VbsEnabled ? "#FFB800" : "#10E88A");
            addTile(3, "GÜÇ PLANI", x3dInfo.ActivePowerPlan, "#A855F7");
            spTop.Children.Add(stGrid);

            spTop.Children.Add(new TextBlock { Text = x3dInfo.Recommendation, FontSize = 11, Foreground = H("#CBD5E1"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });

            TextBlock lblX3dLog = new TextBlock { Text = "", FontSize = 11, Foreground = H("#10E88A"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
            WrapPanel x3dBtns = new WrapPanel();

            Button bX3dOpt = new Button { Content = "Oto Optimum İşlemci Profilini Uygula", Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 8, 6), Background = H("#00D2FF"), Foreground = H("#06101B"), BorderThickness = new Thickness(0), FontSize = 11.3, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bX3dOpt.Click += (s, e) =>
            {
                bX3dOpt.IsEnabled = false; lblX3dLog.Text = "İşlemci mimarisine özel profil uygulanıyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = X3dOptimizer.ApplyOptimalX3dProfile(x3dInfo);
                    Dispatcher.BeginInvoke(new Action(() => { bX3dOpt.IsEnabled = true; lblX3dLog.Text = res; ShowQuickToast("İşlemci Profili Aktif ✓"); }));
                });
            };

            Button bX3dVbs = new Button { Content = x3dInfo.VbsEnabled ? "VBS / Çekirdek Yalıtımını Kapat (+%5-12 FPS)" : "VBS Kapalı (Geri Aç)", Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 8, 6), Background = x3dInfo.VbsEnabled ? H("#3B2B14") : H("#102822"), Foreground = x3dInfo.VbsEnabled ? H("#FFB800") : H("#10E88A"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bX3dVbs.Click += (s, e) =>
            {
                bool next = !x3dInfo.VbsEnabled;
                lblX3dLog.Text = X3dOptimizer.SetVbsMemoryIntegrity(next);
                x3dInfo.VbsEnabled = next;
                bX3dVbs.Content = next ? "VBS / Çekirdek Yalıtımını Kapat (+%5-12 FPS)" : "VBS Kapalı (Geri Aç)";
            };

            Button bX3dCcd = new Button { Content = "Çalışan Oyunu Performans Çekirdeklerine Sabitle", Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 8, 6), Background = H("#1B2844"), Foreground = H("#38BDF8"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            bX3dCcd.Click += (s, e) => { lblX3dLog.Text = X3dOptimizer.PinRunningGamesToCcd0(); };

            x3dBtns.Children.Add(bX3dOpt); x3dBtns.Children.Add(bX3dVbs); x3dBtns.Children.Add(bX3dCcd);
            spTop.Children.Add(x3dBtns);
            spTop.Children.Add(lblX3dLog);

            // 2) ThrottleStop / Ryzen Pro Direct Tuning Card (Speed Shift EPP, Turbo Boost, Core Unpark, Hybrid P-Core, Hidden Attributes!)
            StackPanel spTune;
            p.Children.Add(MinimalRow(out spTune));
            spTune.Children.Add(new TextBlock { Text = "GİZLİ İŞLEMCİ AYARLARI (THROTTLESTOP / RYZEN PRO MOTORU)", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = H("#38BDF8"), Margin = new Thickness(0, 0, 0, 8) });

            DockPanel eppRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            TextBlock lblEppVal = new TextBlock { Text = "0 (Maks Hız)", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = H("#10E88A"), Width = 92, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Slider slEpp = new Slider { Minimum = 0, Maximum = 100, Value = 0, TickFrequency = 5, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
            slEpp.ValueChanged += (s, e) => { int v = (int)Math.Round(slEpp.Value); lblEppVal.Text = v == 0 ? "0 (Maks Hız)" : (v <= 30 ? (v + " (Performans)") : (v <= 60 ? (v + " (Dengeli)") : (v + " (Tasarruf)"))); };
            DockPanel.SetDock(lblEppVal, Dock.Right);
            eppRow.Children.Add(lblEppVal);
            eppRow.Children.Add(new TextBlock { Text = "Speed Shift / CPPC EPP:", FontSize = 11.4, Foreground = H("#E2E8F0"), VerticalAlignment = VerticalAlignment.Center });
            eppRow.Children.Add(slEpp);
            spTune.Children.Add(eppRow);

            DockPanel bmRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            ComboBox cmbBoost = new ComboBox { Width = 240, Height = 26, FontSize = 11 };
            cmbBoost.Items.Add("0 — Kapalı (En Serin / Laptop Sessiz)");
            cmbBoost.Items.Add("1 — Etkin (Standart Turbo)");
            cmbBoost.Items.Add("2 — Agresif (Maksimum FPS — Önerilen)");
            cmbBoost.Items.Add("4 — Verimli Agresif (Serin + Yüksek Hız)");
            cmbBoost.SelectedIndex = 2;
            DockPanel.SetDock(cmbBoost, Dock.Right);
            bmRow.Children.Add(cmbBoost);
            bmRow.Children.Add(new TextBlock { Text = "Turbo Boost Frekans Politikası:", FontSize = 11.4, Foreground = H("#E2E8F0"), VerticalAlignment = VerticalAlignment.Center });
            spTune.Children.Add(bmRow);

            CheckBox chkUnpark = AddSettingsToggleRow(spTune, "Core Parking %0 (Core Unpark)", "Tüm işlemci çekirdeklerini her an uyanık tutar — oyun içi ani FPS düşüşlerini (micro-stutter) yok eder.", true);
            CheckBox chkHybrid = AddSettingsToggleRow(spTune, "Hybrid P-Core / V-Cache Oyun Önceliği", "Intel 12–14. Nesil / Core Ultra AI ve AMD Çift-CCD işlemcilerde oyunları performans çekirdeklerine yönlendirir.", x3dInfo.IsHybridIntel || x3dInfo.IsAiCpu || x3dInfo.IsDualCcd, false);

            WrapPanel tuneBtns = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            Button bApplyTune = new Button { Content = "İşlemci Ayarlarını Uygula", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 4), Background = H("#10B981"), Foreground = H("#04120C"), BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bApplyTune.Click += (s, e) =>
            {
                int epp = (int)Math.Round(slEpp.Value);
                int[] bmMap = { 0, 1, 2, 4 };
                int bm = bmMap[Math.Max(0, Math.Min(3, cmbBoost.SelectedIndex))];
                bool unp = chkUnpark.IsChecked == true, hyb = chkHybrid.IsChecked == true;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string r = X3dOptimizer.SetSpeedShiftAndBoost(epp, bm, unp, hyb);
                    Dispatcher.BeginInvoke(new Action(() => { lblX3dLog.Text = r; ShowQuickToast("CPU Ayarları Uygulandı ✓"); }));
                });
            };
            Button bUnlockHidden = new Button { Content = "Gizli Windows CPU Ayarlarının Kilidini Aç", Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 6, 4), Background = H("#1E293B"), Foreground = H("#7DD3FC"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            bUnlockHidden.Click += (s, e) => { lblX3dLog.Text = X3dOptimizer.UnlockHiddenPowerCfgAttributes(); ShowQuickToast("Gizli Ayarlar Açıldı ✓"); };
            Button bOpenVendorTool = new Button { Content = "Önerilen Araç: " + x3dInfo.RecommendedToolName, Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 6, 4), Background = H("#2D1F3D"), Foreground = H("#C084FC"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bOpenVendorTool.Click += (s, e) => { try { Process.Start(new ProcessStartInfo(x3dInfo.RecommendedToolUrl) { UseShellExecute = true }); } catch { } };
            tuneBtns.Children.Add(bApplyTune); tuneBtns.Children.Add(bUnlockHidden); tuneBtns.Children.Add(bOpenVendorTool);
            spTune.Children.Add(tuneBtns);

            // 3) Universal GPU & "Patates PC" Extreme FPS Mode Card
            StackPanel spGpuPot;
            p.Children.Add(MinimalRow(out spGpuPot));
            spGpuPot.Children.Add(new TextBlock { Text = "EVRENSEL EKRAN KARTI & PATATES PC EKSTREM FPS MODU", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = H("#F59E0B"), Margin = new Thickness(0, 0, 0, 4) });
            spGpuPot.Children.Add(new TextBlock { Text = "NVIDIA (GT/GTX/RTX), AMD (Radeon/RX) ve Intel (HD/UHD/Arc) tüm ekran kartları + eski/düşük sistemler için HAGS, MPO Stutter Fix, PCIe Tam Bant, görsel efekt azaltma ve Shader/RAM temizliği.", FontSize = 10.6, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });

            WrapPanel potBtns = new WrapPanel();
            Button bGpuBoost = new Button { Content = "Evrensel GPU & PCIe Boost (HAGS + MPO Fix)", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 4), Background = H("#1E3A5F"), Foreground = H("#7DD3FC"), BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bGpuBoost.Click += (s, e) =>
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string r = X3dOptimizer.ApplyUniversalGpuAndPotatoBoost(false);
                    Dispatcher.BeginInvoke(new Action(() => { lblX3dLog.Text = r; ShowQuickToast("GPU Boost Aktif ✓"); }));
                });
            };
            Button bPotato = new Button { Content = "Patates PC Ekstrem FPS Modu (Düşük Sistem Kurtarıcı)", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 4), Background = H("#D97706"), Foreground = H("#180C00"), BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bPotato.Click += (s, e) =>
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string r = X3dOptimizer.ApplyUniversalGpuAndPotatoBoost(true);
                    Dispatcher.BeginInvoke(new Action(() => { lblX3dLog.Text = r; ShowQuickToast("Patates PC Modu Aktif ✓"); }));
                });
            };
            Button bRestoreCpuGpu = new Button { Content = "Varsayılana Geri Al", Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 6, 4), Background = H("#1E293B"), Foreground = H("#E2E8F0"), BorderThickness = new Thickness(0), FontSize = 10.5, Cursor = Cursors.Hand };
            bRestoreCpuGpu.Click += (s, e) =>
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string r = X3dOptimizer.RestoreAllCpuGpuDefaults();
                    Dispatcher.BeginInvoke(new Action(() => { lblX3dLog.Text = r; ShowQuickToast("Varsayılana Döndü ✓"); }));
                });
            };
            potBtns.Children.Add(bGpuBoost); potBtns.Children.Add(bPotato); potBtns.Children.Add(bRestoreCpuGpu);
            spGpuPot.Children.Add(potBtns);

            // 4) Clean BIOS Recommendation Card (adapts automatically to AMD vs Intel!)
            StackPanel spGuide;
            p.Children.Add(MinimalRow(out spGuide));
            spGuide.Children.Add(new TextBlock { Text = x3dInfo.IsIntel ? "ÖNERİLEN INTEL BIOS & THROTTLESTOP REHBERİ" : "ÖNERİLEN AMD RYZEN / X3D BIOS REHBERİ", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = H("#38BDF8"), Margin = new Thickness(0, 0, 0, 6) });
            string[] tips = x3dInfo.IsIntel ? new[] {
                "•  XMP Profili: AÇIK (RAM'lerin tam MHz ve düşük gecikmede çalışması %1 Low FPS'i doğrudan yükseltir)",
                "•  Resizable BAR (Above 4G Decoding): Enabled (GPU bellek erişimini tam açar)",
                "•  Intel Speed Shift Technology (SST): Enabled • C-States: Gaming için isteğe bağlı kapalı/oto",
                "•  Laptop HX/H işlemcilerde ThrottleStop ile BD PROCHOT & PL1/PL2 termal limitlerini kontrol edebilirsin"
            } : new[] {
                "•  EXPO / XMP Profili: AÇIK (RAM'lerin tam frekansında çalışması %1 Low FPS'i doğrudan yükseltir)",
                "•  PBO + Curve Optimizer: All Core Negative -15 veya -20 (Daha serin çalışma ve daha yüksek Boost frekansı)",
                "•  Memory Context Restore: Enabled (DDR5 açılış süresini 40 saniyeden 12 saniyeye indirir)",
                "•  CPPC Dynamic Preferred Cores: Driver • Resizable BAR (SAM): Enabled"
            };
            foreach (string t in tips)
                spGuide.Children.Add(new TextBlock { Text = t, FontSize = 11.2, Foreground = H("#CBD5E1"), Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap });

            // 5) v4.0.1 CLEAN 2-COLUMN BENTO: Windows %20 CPU Unlocker + Win11 Reklam & Gereksizleri Kapat
            Grid v4SysGrid = new Grid();
            v4SysGrid.ColumnDefinitions.Add(new ColumnDefinition());
            v4SysGrid.ColumnDefinitions.Add(new ColumnDefinition());

            int curResp = SystemResponsivenessEngine.GetCurrentResponsiveness();
            StackPanel spV4Left;
            Border bV4Left = MinimalRow(out spV4Left); bV4Left.Margin = new Thickness(0, 0, 5, 10);
            Grid.SetColumn(bV4Left, 0); v4SysGrid.Children.Add(bV4Left);
            DockPanel respHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Border respBadge = new Border { Background = curResp == 0 ? H("#102822") : H("#3B2B14"), CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 2, 8, 2) };
            TextBlock lblRespBadge = new TextBlock { Text = curResp == 0 ? "Açık ✓" : ("%" + curResp + " Kilitli"), FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = curResp == 0 ? H("#10E88A") : H("#FFB800") };
            respBadge.Child = lblRespBadge;
            DockPanel.SetDock(respBadge, Dock.Right);
            respHdr.Children.Add(respBadge);
            respHdr.Children.Add(new TextBlock { Text = "🔓 Windows %20 CPU Kilidi Açıcı", FontSize = 12.8, FontWeight = FontWeights.Bold, Foreground = H("#F4F7FF"), VerticalAlignment = VerticalAlignment.Center });
            spV4Left.Children.Add(respHdr);
            spV4Left.Children.Add(new TextBlock { Text = "Windows normalde işlemcinin %20'sini arka plan işlerine ayırır. Tek tıkla tüm işlemci gücünü oyunlara ver.", FontSize = 10.8, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
            TextBlock lblV4LeftLog = new TextBlock { Text = "", FontSize = 10.5, Foreground = H("#10E88A"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
            WrapPanel wpResp = new WrapPanel();
            Button bUnlock20 = new Button { Content = "🔓 %20 Kilidi Aç", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 0), Background = H("#10B981"), Foreground = H("#04120C"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bUnlock20.Click += (s, e) => { lblV4LeftLog.Text = SystemResponsivenessEngine.ApplyUnlock(0); lblRespBadge.Text = "Açık ✓"; lblRespBadge.Foreground = H("#10E88A"); ShowQuickToast("%20 CPU Kilidi Açıldı ✓"); };
            Button bRest20 = new Button { Content = "Varsayılana Dön", Padding = new Thickness(10, 6, 10, 6), Background = H("#1E293B"), Foreground = H("#E2E8F0"), BorderThickness = new Thickness(0), FontSize = 10.6, Cursor = Cursors.Hand };
            bRest20.Click += (s, e) => { lblV4LeftLog.Text = SystemResponsivenessEngine.RestoreDefault(); lblRespBadge.Text = "%20 Kilitli"; lblRespBadge.Foreground = H("#FFB800"); ShowQuickToast("Varsayılana Döndü ✓"); };
            wpResp.Children.Add(bUnlock20); wpResp.Children.Add(bRest20);
            spV4Left.Children.Add(wpResp); spV4Left.Children.Add(lblV4LeftLog);

            StackPanel spV4Right;
            Border bV4Right = MinimalRow(out spV4Right); bV4Right.Margin = new Thickness(5, 0, 0, 10);
            Grid.SetColumn(bV4Right, 1); v4SysGrid.Children.Add(bV4Right);
            spV4Right.Children.Add(new TextBlock { Text = "🧹 Win11 Reklam & Gereksizleri Kapat", FontSize = 12.8, FontWeight = FontWeights.Bold, Foreground = H("#7DD3FC"), Margin = new Thickness(0, 0, 0, 6) });
            CheckBox chkAds = new CheckBox { Content = "Win11 Reklam & Öneri İpuçlarını Kapat", IsChecked = true, Foreground = H("#E2E8F0"), FontSize = 10.8, Margin = new Thickness(0, 0, 0, 5) };
            CheckBox chkBing = new CheckBox { Content = "Başlat Menüsü Bing Web Aramasını Kapat", IsChecked = true, Foreground = H("#E2E8F0"), FontSize = 10.8, Margin = new Thickness(0, 0, 0, 5) };
            CheckBox chkWid = new CheckBox { Content = "Görev Çubuğu Widget'larını Kapat", IsChecked = true, Foreground = H("#E2E8F0"), FontSize = 10.8, Margin = new Thickness(0, 0, 0, 5) };
            CheckBox chkCtx = new CheckBox { Content = "Klasik Hızlı Sağ Tık Menüsü (Win10 Tarzı)", IsChecked = false, Foreground = H("#E2E8F0"), FontSize = 10.8, Margin = new Thickness(0, 0, 0, 8) };
            spV4Right.Children.Add(chkAds); spV4Right.Children.Add(chkBing); spV4Right.Children.Add(chkWid); spV4Right.Children.Add(chkCtx);
            TextBlock lblV4RightLog = new TextBlock { Text = "", FontSize = 10.5, Foreground = H("#7DD3FC"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
            WrapPanel wpDebBtn = new WrapPanel();
            Button bDebApply = new Button { Content = "🧹 Uygula", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 0), Background = H("#00D2FF"), Foreground = H("#06101B"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bDebApply.Click += (s, e) => { lblV4RightLog.Text = Win11DebloatEngine.ApplySafeDebloat(chkAds.IsChecked == true, chkBing.IsChecked == true, chkWid.IsChecked == true, chkCtx.IsChecked == true); ShowQuickToast("Win11 Sadeleştirildi ✓"); };
            Button bDebRest = new Button { Content = "Geri Al", Padding = new Thickness(10, 6, 10, 6), Background = H("#1E293B"), Foreground = H("#E2E8F0"), BorderThickness = new Thickness(0), FontSize = 10.6, Cursor = Cursors.Hand };
            bDebRest.Click += (s, e) => { lblV4RightLog.Text = Win11DebloatEngine.RestoreDefaults(); ShowQuickToast("Varsayılana Döndü ✓"); };
            wpDebBtn.Children.Add(bDebApply); wpDebBtn.Children.Add(bDebRest);
            spV4Right.Children.Add(wpDebBtn); spV4Right.Children.Add(lblV4RightLog);

            p.Children.Add(v4SysGrid);
        }

        private void BuildFrameGenTab(StackPanel p)
        {
            // Dedicated, super-easy 3-Step Frame Generation & Upscaler Studio!
            StackPanel spHero;
            p.Children.Add(MinimalRow(out spHero));
            DockPanel fgHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Border fgBadge = new Border { Background = H("#102822"), CornerRadius = new CornerRadius(7), Padding = new Thickness(10, 3, 10, 3) };
            fgBadge.Child = new TextBlock { Text = "🛡 Anti-Cheat Ban Kalkanı AKTİF", FontSize = 10.6, FontWeight = FontWeights.Bold, Foreground = H("#10E88A") };
            DockPanel.SetDock(fgBadge, Dock.Right);
            fgHdr.Children.Add(fgBadge);
            fgHdr.Children.Add(new TextBlock { Text = "🎞 Frame Generation & Upscaler Merkezi (OptiScaler • FSR3 • MFG)", FontSize = 14.5, FontWeight = FontWeights.Bold, Foreground = H("#00E5FF"), VerticalAlignment = VerticalAlignment.Center });
            spHero.Children.Add(fgHdr);
            spHero.Children.Add(new TextBlock
            {
                Text = "Tek oyunculu (hikayeli) oyunlarda (Cyberpunk 2077, RDR2, Witcher 3, Alan Wake 2, God of War vb.) FPS'i 2x–4x artıran Frame Generation modlarını tek tıkla yedekli kurar ve tek tıkla kaldırır. Online / Anti-Cheat oyunlarda ban riskini önlemek için otomatik kilitlidir.",
                FontSize = 11.2, Foreground = H("#CBD5E1"), TextWrapping = TextWrapping.Wrap
            });

            List<DetectedGameEntry> fgGames = new List<DetectedGameEntry>();
            DetectedGameEntry selectedFgGame = null;
            ComboBox cmbFgGames = new ComboBox { Height = 30, FontSize = 11.5 };
            TextBlock lblFgInfo = new TextBlock { Text = "Başlamak için '🔍 Oyunları Tara' veya '📂 Oyun .exe Seç' butonuna tıkla.", FontSize = 11.2, FontWeight = FontWeights.SemiBold, Foreground = H("#7DD3FC"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };

            // STEP 1 CARD: PICK GAME
            StackPanel spStep1;
            p.Children.Add(MinimalRow(out spStep1));
            spStep1.Children.Add(new TextBlock { Text = "ADIM 1 — Hedef Tek Oyunculu Oyunu Seç", FontSize = 12.6, FontWeight = FontWeights.Bold, Foreground = H("#F4F7FF"), Margin = new Thickness(0, 0, 0, 8) });
            DockPanel fgPickRow = new DockPanel();
            Button bFgExe = new Button { Content = "📂 Oyun .exe Seç", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(6, 0, 0, 0), Background = H("#18233A"), Foreground = H("#E2E8F0"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            Button bFgScan = new Button { Content = "🔍 Oyunları Tara", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(6, 0, 0, 0), Background = H("#00D2FF"), Foreground = H("#06101B"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            DockPanel.SetDock(bFgExe, Dock.Right);
            DockPanel.SetDock(bFgScan, Dock.Right);
            fgPickRow.Children.Add(bFgExe);
            fgPickRow.Children.Add(bFgScan);
            fgPickRow.Children.Add(cmbFgGames);
            spStep1.Children.Add(fgPickRow);
            spStep1.Children.Add(lblFgInfo);

            Action updateFgSelectionLabel = () =>
            {
                if (selectedFgGame == null) return;
                if (selectedFgGame.HasAntiCheat)
                {
                    lblFgInfo.Foreground = H("#FF6B81");
                    lblFgInfo.Text = "🚫 " + selectedFgGame.Name + " — ANTİ-CHEAT TESPİT EDİLDİ (" + selectedFgGame.AntiCheatReason + "). Ban riskini önlemek için bu oyuna mod kurulumu kilitlidir!";
                }
                else
                {
                    lblFgInfo.Foreground = selectedFgGame.HasInstalledMod ? H("#10E88A") : H("#7DD3FC");
                    lblFgInfo.Text = (selectedFgGame.HasInstalledMod ? "✓ Mod Kurulu: " : "✓ Güvenli Tek Oyunculu Hedef: ") + selectedFgGame.Name + "   →   " + selectedFgGame.BinDir;
                }
            };

            cmbFgGames.SelectionChanged += (s, e) =>
            {
                int idx = cmbFgGames.SelectedIndex;
                if (idx >= 0 && idx < fgGames.Count) { selectedFgGame = fgGames[idx]; updateFgSelectionLabel(); }
            };

            bFgScan.Click += (s, e) =>
            {
                bFgScan.IsEnabled = false; lblFgInfo.Text = "Steam, Epic Games, GOG ve disklerdeki oyunlar taranıyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    var found = FrameGenModManager.ScanInstalledSinglePlayerAndAllGames();
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        bFgScan.IsEnabled = true;
                        fgGames = found;
                        cmbFgGames.Items.Clear();
                        foreach (var g in fgGames) cmbFgGames.Items.Add(g.ToString());
                        if (fgGames.Count > 0) cmbFgGames.SelectedIndex = 0;
                        else lblFgInfo.Text = "Otomatik oyun bulunamadı — sağdaki '📂 Oyun .exe Seç' ile oyunun .exe dosyasını gösterebilirsin.";
                    }));
                });
            };

            bFgExe.Click += (s, e) =>
            {
                Microsoft.Win32.OpenFileDialog ofd = new Microsoft.Win32.OpenFileDialog { Filter = "Oyun Çalıştırılabilir Dosyası (*.exe)|*.exe", Title = "Tek Oyunculu Oyunun .exe Dosyasını Seç" };
                if (ofd.ShowDialog() == true)
                {
                    var ent = FrameGenModManager.InspectFromExePath(ofd.FileName);
                    if (ent != null)
                    {
                        fgGames.Insert(0, ent);
                        cmbFgGames.Items.Insert(0, ent.ToString());
                        cmbFgGames.SelectedIndex = 0;
                    }
                }
            };

            // STEP 2 CARD: 3-COLUMN MOD INSTALL OPTIONS
            Grid modGrid = new Grid();
            for (int c = 0; c < 3; c++) modGrid.ColumnDefinitions.Add(new ColumnDefinition());

            StackPanel spM1; Border bM1 = MinimalRow(out spM1); bM1.Margin = new Thickness(0, 0, 5, 10); Grid.SetColumn(bM1, 0); modGrid.Children.Add(bM1);
            spM1.Children.Add(new TextBlock { Text = "🚀 Resmi OptiScaler", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#00E5FF"), Margin = new Thickness(0, 0, 0, 4) });
            spM1.Children.Add(new TextBlock { Text = "Tüm GPU'larda (RTX 20/30/40/50, AMD RX, Intel Arc) DLSS / FSR 3.1 / XeSS / Frame Gen açar. Otomatik indirir ve kurar.", FontSize = 10.6, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
            Button bFgOpti = new Button { Content = "🚀 İndir & Oyuna Kur", Height = 32, Background = H("#00D2FF"), Foreground = H("#06101B"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bFgOpti.Click += (s, e) =>
            {
                var target = selectedFgGame;
                if (target == null) { lblFgInfo.Text = "Önce Adım 1'den bir oyun seç!"; return; }
                bFgOpti.IsEnabled = false; lblFgInfo.Text = "Resmi OptiScaler GitHub'dan indiriliyor, çıkarılıyor ve yedekli kuruluyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = FrameGenModManager.DownloadOfficialOptiScalerAndInstall(target);
                    Dispatcher.BeginInvoke(new Action(() => { bFgOpti.IsEnabled = true; lblFgInfo.Foreground = res.StartsWith("🚫") ? H("#FF6B81") : H("#10E88A"); lblFgInfo.Text = res; ShowQuickToast("OptiScaler ✓"); }));
                });
            };
            spM1.Children.Add(bFgOpti);

            StackPanel spM2; Border bM2 = MinimalRow(out spM2); bM2.Margin = new Thickness(5, 0, 5, 10); Grid.SetColumn(bM2, 1); modGrid.Children.Add(bM2);
            spM2.Children.Add(new TextBlock { Text = "📁 Kendi MFG / Mod Klasörün", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#10E88A"), Margin = new Thickness(0, 0, 0, 4) });
            spM2.Children.Add(new TextBlock { Text = "Bilgisayarındaki MFG / Frame Gen klasörünü (version.dll, dlssg_sm86 vb.) seçtiğin oyunun doğru klasörüne yedekli kurar.", FontSize = 10.6, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
            Button bFgLocal = new Button { Content = "📁 Klasör Seç & Kur", Height = 32, Background = H("#10B981"), Foreground = H("#04120C"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bFgLocal.Click += (s, e) =>
            {
                var target = selectedFgGame;
                if (target == null) { lblFgInfo.Text = "Önce Adım 1'den bir oyun seç!"; return; }
                using (var fbd = new System.Windows.Forms.FolderBrowserDialog { Description = "İçinde version.dll / dlssg / OptiScaler dosyaları olan mod klasörünü seç" })
                {
                    if (fbd.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    {
                        string res = FrameGenModManager.InstallModFolderIntoGame(target, fbd.SelectedPath);
                        lblFgInfo.Foreground = res.StartsWith("🚫") ? H("#FF6B81") : H("#10E88A");
                        lblFgInfo.Text = res;
                        ShowQuickToast(res.StartsWith("✓") ? "Mod Kuruldu ✓" : "Engellendi");
                    }
                }
            };
            spM2.Children.Add(bFgLocal);

            StackPanel spM3; Border bM3 = MinimalRow(out spM3); bM3.Margin = new Thickness(5, 0, 0, 10); Grid.SetColumn(bM3, 2); modGrid.Children.Add(bM3);
            spM3.Children.Add(new TextBlock { Text = "🌐 Nukem9 dlssg-to-fsr3", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = H("#C084FC"), Margin = new Thickness(0, 0, 0, 4) });
            spM3.Children.Add(new TextBlock { Text = "RTX 2000 & 3000 serisi ekran kartlarında DLSS Frame Generation'ı FSR 3 üzerinden açan popüler açık kaynak mod.", FontSize = 10.6, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
            Button bFgNukem = new Button { Content = "🌐 Resmi Sayfayı Aç", Height = 32, Background = H("#1E3A5F"), Foreground = H("#7DD3FC"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bFgNukem.Click += (s, e) => { try { Process.Start("https://github.com/Nukem9/dlssg-to-fsr3/releases"); } catch { } };
            spM3.Children.Add(bFgNukem);
            p.Children.Add(modGrid);

            // STEP 3 CARD: 1-CLICK CLEAN UNINSTALL
            StackPanel spStep3;
            p.Children.Add(MinimalRow(out spStep3));
            DockPanel s3Row = new DockPanel();
            Button bFgUninst = new Button { Content = "🗑 Modu Kaldır & Orijinale Dön", Padding = new Thickness(14, 7, 14, 7), Background = H("#3B1520"), Foreground = H("#FF6B81"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bFgUninst.Click += (s, e) =>
            {
                string res = FrameGenModManager.UninstallModFromGame(selectedFgGame);
                lblFgInfo.Foreground = H("#FFB800");
                lblFgInfo.Text = res;
                ShowQuickToast("Mod Kaldırıldı ✓");
            };
            DockPanel.SetDock(bFgUninst, Dock.Right);
            s3Row.Children.Add(bFgUninst);
            StackPanel s3Txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            s3Txt.Children.Add(new TextBlock { Text = "ADIM 3 — İstediğin An Tertemiz Kaldır", FontSize = 12.6, FontWeight = FontWeights.Bold, Foreground = H("#F4F7FF") });
            s3Txt.Children.Add(new TextBlock { Text = "Kurulan tüm mod dosyalarını siler ve otomatik yedeklenen orijinal oyun dosyalarını geri yükler.", FontSize = 10.6, Foreground = H("#9AA8C4"), TextWrapping = TextWrapping.Wrap });
            s3Row.Children.Add(s3Txt);
            spStep3.Children.Add(s3Row);

            // STEP 4 CARD: ONLINE / FIVEM ANTI-CHEAT-SAFE FRAME GEN (ZERO DLL INJECTION!)
            StackPanel spOnlineFg;
            p.Children.Add(MinimalRow(out spOnlineFg));
            spOnlineFg.Children.Add(new TextBlock { Text = "🛡 FiveM & Online Oyunlar İçin Anti-Cheat'siz Frame Generation (0 Ban Riski!)", FontSize = 12.8, FontWeight = FontWeights.Bold, Foreground = H("#FFB800"), Margin = new Thickness(0, 0, 0, 4) });
            spOnlineFg.Children.Add(new TextBlock
            {
                Text = "FiveM (Cfx.re), Valorant, CS2, GTA Online gibi Anti-Cheat kullanan oyunlar klasör içine atılan DLL (version.dll / dxgi.dll) dosyalarını anında engeller. Online oyunlarda 0 ban riskiyle 2X–4X FPS için aşağıdakilerden birini kullan (oyun penceresi Çerçevesiz / Borderless olmalı):",
                FontSize = 10.6, Foreground = H("#CBD5E1"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
            });
            WrapPanel onFgBtns = new WrapPanel();
            Button bNvSmooth = new Button { Content = "🟢 NVIDIA App (Smooth Motion 2X — RTX 40/50)", Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 6, 4), Background = H("#102822"), Foreground = H("#10E88A"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bNvSmooth.Click += (s, e) => { try { Process.Start("https://www.nvidia.com/tr-tr/software/nvidia-app/"); } catch { } };
            Button bLsfg = new Button { Content = "🚀 Lossless Scaling (LSFG 3.0 — 2X/3X/4X Tüm GPU'lar)", Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 6, 4), Background = H("#1E3A5F"), Foreground = H("#7DD3FC"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bLsfg.Click += (s, e) => { try { Process.Start("https://store.steampowered.com/app/993090/Lossless_Scaling/"); } catch { } };
            Button bAmdAfmf = new Button { Content = "🔴 AMD Adrenalin (AFMF 2 — RX 6000/7000/9000)", Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 4), Background = H("#3B1520"), Foreground = H("#FF6B81"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bAmdAfmf.Click += (s, e) => { try { Process.Start("https://www.amd.com/en/products/software/adrenalin.html"); } catch { } };
            onFgBtns.Children.Add(bNvSmooth); onFgBtns.Children.Add(bLsfg); onFgBtns.Children.Add(bAmdAfmf);
            spOnlineFg.Children.Add(onFgBtns);
        }

        private CheckBox AddSettingsToggleRow(StackPanel host, string title, string subtitle, bool initial, bool addDivider = true)
        {
            DockPanel row = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
            CheckBox sw = new CheckBox { IsChecked = initial, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            DockPanel.SetDock(sw, Dock.Right);
            row.Children.Add(sw);
            StackPanel txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            txt.Children.Add(new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = H("#EEF4FF") });
            txt.Children.Add(new TextBlock { Text = subtitle, FontSize = 10.4, Foreground = H("#8B9BB8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) });
            row.Children.Add(txt);
            host.Children.Add(row);
            if (addDivider) host.Children.Add(new Border { Height = 1, Background = H("#1A2336"), Margin = new Thickness(0, 2, 0, 2) });
            return sw;
        }

        private void BuildSettingsTab(StackPanel p)
        {
            TextBlock lblSetStatus = new TextBlock { Text = "Tüm değişiklikler anında kaydedilir.", FontSize = 10.8, Foreground = H("#10E88A"), Margin = new Thickness(2, 0, 0, 10), TextWrapping = TextWrapping.Wrap };
            p.Children.Add(lblSetStatus);

            // 1) System & Startup Card (Clean Bento Settings Rows with Pill Toggle Switches)
            StackPanel spStart;
            p.Children.Add(MinimalRow(out spStart));
            spStart.Children.Add(new TextBlock { Text = "SİSTEM & BAŞLANGIÇ", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = H("#38BDF8"), Margin = new Thickness(0, 0, 0, 4) });

            CheckBox chkAutoStart = AddSettingsToggleRow(spStart, "Windows Açılışında Otomatik Başlat", "Görev Zamanlayıcı ile yönetici yetkili, UAC penceresi çıkmadan otomatik başlar.", false);
            CheckBox chkStartMin  = AddSettingsToggleRow(spStart, "Sistem Tepsisinde Gizli Başlat", "Açılışta pencere açmadan sağ alt sistem tepsisinde sessizce çalışır.", AppSettings.StartMinimized);
            CheckBox chkMinTray   = AddSettingsToggleRow(spStart, "Kapatınca Sistem Tepsisine Küçült", "FPS HUD ve otomatik oyun profilleri arka planda %0 GPU yüküyle çalışmaya devam eder.", AppSettings.MinimizeToTray);
            CheckBox chkTopmost   = AddSettingsToggleRow(spStart, "Pencereyi Her Zaman Üstte Tut", "Diğer pencerelerin önünde sabit kalır.", AppSettings.AlwaysOnTop, false);

            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool on = AppSettings.IsAutoStartEnabled();
                Dispatcher.BeginInvoke(new Action(() => chkAutoStart.IsChecked = on));
            });

            chkAutoStart.Click += (s, e) =>
            {
                bool en = chkAutoStart.IsChecked == true;
                bool min = chkStartMin.IsChecked == true;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string r = AppSettings.SetAutoStart(en, min);
                    Dispatcher.BeginInvoke(new Action(() => { lblSetStatus.Text = r; ShowQuickToast(en ? "Otomatik Başlatma AÇIK ✓" : "Otomatik Başlatma KAPALI"); }));
                });
            };
            chkStartMin.Click += (s, e) =>
            {
                AppSettings.StartMinimized = chkStartMin.IsChecked == true;
                AppSettings.Save();
                if (chkAutoStart.IsChecked == true)
                    ThreadPool.QueueUserWorkItem(_ => { string r = AppSettings.SetAutoStart(true, AppSettings.StartMinimized); Dispatcher.BeginInvoke(new Action(() => lblSetStatus.Text = r)); });
            };
            chkMinTray.Click += (s, e) => { AppSettings.MinimizeToTray = chkMinTray.IsChecked == true; AppSettings.Save(); lblSetStatus.Text = "Kapatma davranışı kaydedildi ✓"; };
            chkTopmost.Click += (s, e) => { AppSettings.AlwaysOnTop = chkTopmost.IsChecked == true; Topmost = AppSettings.AlwaysOnTop; AppSettings.Save(); lblSetStatus.Text = "Üstte tutma ayarı kaydedildi ✓"; };

            // 2) Telemetry, Updates & Safety Card
            StackPanel spAuto;
            p.Children.Add(MinimalRow(out spAuto));
            spAuto.Children.Add(new TextBlock { Text = "TELEMETRİ, GÜNCELLEME & GÜVENLİK", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = H("#A855F7"), Margin = new Thickness(0, 0, 0, 4) });

            CheckBox chkAutoUpd = AddSettingsToggleRow(spAuto, "Otomatik Sürüm Kontrolü", "Açılışta GitHub Releases üzerinden yeni sürümü sessizce kontrol eder.", AppSettings.AutoCheckUpdates);
            chkAutoUpd.Click += (s, e) => { AppSettings.AutoCheckUpdates = chkAutoUpd.IsChecked == true; AppSettings.Save(); ShowQuickToast("Güncelleme tercihi kaydedildi ✓"); };

            CheckBox chkAutoRp = AddSettingsToggleRow(spAuto, "24 Saatte Bir Geri Yükleme Noktası", "Sistem güvenliği için günde 1 kez otomatik Windows geri yükleme yedeği alır.", AppSettings.AutoRestorePoint24h);
            chkAutoRp.Click += (s, e) => { AppSettings.AutoRestorePoint24h = chkAutoRp.IsChecked == true; AppSettings.Save(); ShowQuickToast("Geri yükleme tercihi kaydedildi ✓"); };

            // Segmented Control for Sensor Polling Speed
            DockPanel pollRow = new DockPanel { Margin = new Thickness(0, 8, 0, 2) };
            Border segHost = new Border { Background = H("#0B101D"), BorderBrush = H("#23304A"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(3) };
            StackPanel segPanel = new StackPanel { Orientation = Orientation.Horizontal };
            segHost.Child = segPanel;
            DockPanel.SetDock(segHost, Dock.Right);
            pollRow.Children.Add(segHost);
            StackPanel pollTxt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            pollTxt.Children.Add(new TextBlock { Text = "Sensör Yenileme Hızı", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = H("#EEF4FF") });
            pollTxt.Children.Add(new TextBlock { Text = "Dengeli (1000 ms) hem akıcı hem minimum CPU kullanımı sunar.", FontSize = 10.4, Foreground = H("#8B9BB8") });
            pollRow.Children.Add(pollTxt);

            int[] pollVals = { 500, 1000, 2000 };
            string[] pollNames = { "500 ms", "1000 ms", "2000 ms" };
            Button[] pollBtns = new Button[3];
            Action refreshPollUi = () =>
            {
                for (int i = 0; i < 3; i++)
                {
                    bool act = (AppSettings.PollIntervalMs == pollVals[i]);
                    pollBtns[i].Background = act ? H("#00D2FF") : MediaBrushes.Transparent;
                    pollBtns[i].Foreground = act ? H("#06101B") : H("#94A3B8");
                }
            };
            for (int pi = 0; pi < 3; pi++)
            {
                int capMs = pollVals[pi];
                Button bp = new Button { Content = pollNames[pi], Padding = new Thickness(12, 5, 12, 5), BorderThickness = new Thickness(0), FontSize = 10.6, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
                bp.Click += (s, e) => { AppSettings.PollIntervalMs = capMs; AppSettings.Save(); refreshPollUi(); ShowQuickToast("Sensör hızı: " + capMs + " ms ✓"); };
                pollBtns[pi] = bp;
                segPanel.Children.Add(bp);
            }
            refreshPollUi();
            spAuto.Children.Add(pollRow);

            // 3) 2-Column Bento Quick Actions Card
            StackPanel spUiQ;
            p.Children.Add(MinimalRow(out spUiQ));
            spUiQ.Children.Add(new TextBlock { Text = "YEDEKLEME, GÖRÜNÜM & BAKIM", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = H("#10E88A"), Margin = new Thickness(0, 0, 0, 8) });

            Grid actGrid = new Grid();
            actGrid.ColumnDefinitions.Add(new ColumnDefinition());
            actGrid.ColumnDefinitions.Add(new ColumnDefinition());
            actGrid.RowDefinitions.Add(new RowDefinition());
            actGrid.RowDefinitions.Add(new RowDefinition());
            actGrid.RowDefinitions.Add(new RowDefinition());

            Action<int, int, string, string, string, Action> addActionTile = (r, c, title, desc, accent, onClick) =>
            {
                Border tile = new Border { Background = H("#0D1322"), BorderBrush = H("#1F2C47"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(c == 0 ? 0 : 4, 0, c == 1 ? 0 : 4, 7), Cursor = Cursors.Hand };
                StackPanel tsp = new StackPanel();
                tsp.Children.Add(new TextBlock { Text = title, FontSize = 11.6, FontWeight = FontWeights.Bold, Foreground = H(accent) });
                tsp.Children.Add(new TextBlock { Text = desc, FontSize = 10.2, Foreground = H("#8B9BB8"), Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
                tile.Child = tsp;
                tile.MouseEnter += (s, e) => tile.BorderBrush = H(accent);
                tile.MouseLeave += (s, e) => tile.BorderBrush = H("#1F2C47");
                tile.MouseLeftButtonUp += (s, e) => onClick();
                Grid.SetRow(tile, r); Grid.SetColumn(tile, c);
                actGrid.Children.Add(tile);
            };

            addActionTile(0, 0, "Tema & RGB Çerçeve Stüdyosu", "Renk paleti, saydamlık ve kenar ışığı", "#38BDF8", () => SelectTab(16));
            addActionTile(0, 1, "Ayarları Masaüstüne Yedekle", "Tüm konfigürasyonları tek tıkla dışa aktar", "#10E88A", () => { lblSetStatus.Text = AppSettings.ExportSettingsToDesktop(); ShowQuickToast("Yedeklendi ✓"); });
            addActionTile(1, 0, "Ayarlar Klasörünü Aç", "Yerel AppData yapılandırma dosyaları", "#E2E8F0", () => { try { Process.Start("explorer.exe", AppSettings.SettingsDir); } catch { } });
            addActionTile(1, 1, "Hata Günlüklerini Temizle", "Biriken teşhis loglarını sıfırla", "#FFB800", () => { lblSetStatus.Text = AppSettings.ClearLogs(); ShowQuickToast("Günlükler temizlendi ✓"); });
            addActionTile(2, 0, "Güncellemeleri Kontrol Et", "Mevcut sürüm: v" + AutoUpdater.CurrentVersion + " (GitHub Releases)", "#00E5FF", () => OnUpdateButtonClicked());
            addActionTile(2, 1, "Tüm Ayarları Sıfırla", "Tema, HUD ve tercihleri fabrika ayarlarına döndür", "#FF6B8B", () =>
            {
                if (MessageBox.Show("Tema, HUD ve tüm uygulama ayarları varsayılana sıfırlansın mı?", "Ayarları Sıfırla", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                {
                    lblSetStatus.Text = AppSettings.ResetAllSettings();
                    ApplyTheme(0, false);
                    ShowQuickToast("Ayarlar sıfırlandı ✓");
                }
            });
            spUiQ.Children.Add(actGrid);

            // 4) Minimal Footer Info
            StackPanel spAbout;
            p.Children.Add(MinimalRow(out spAbout));
            DockPanel abRow = new DockPanel();
            Button bGh = new Button { Content = "GitHub Deposu", Padding = new Thickness(12, 5, 12, 5), Background = H("#1A2338"), Foreground = H("#7DD3FC"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            bGh.Click += (s, e) => { try { Process.Start(new ProcessStartInfo("https://github.com/mehnes29/Mehnex-FPS-Boost-Center") { UseShellExecute = true }); } catch { } };
            DockPanel.SetDock(bGh, Dock.Right);
            abRow.Children.Add(bGh);
            StackPanel abTxt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            abTxt.Children.Add(new TextBlock { Text = "Mehnex FPS Boost Center  v" + AutoUpdater.CurrentVersion, FontSize = 12, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF") });
            abTxt.Children.Add(new TextBlock { Text = "mehnes_2917  •  MIT Açık Kaynak  •  Sıfır Telemetri  •  Sıfır API Key", FontSize = 10.3, Foreground = H("#8B9BB8") });
            abRow.Children.Add(abTxt);
            spAbout.Children.Add(abRow);
        }

        private void BuildProFpsVaultTab(StackPanel p)
        {
            // 1) HERO ACTION BAR — One-Click Safe Pro FPS Pack + Backup + Bloatware + Format Runtimes
            StackPanel spHero;
            p.Children.Add(MinimalRow(out spHero));
            spHero.Children.Add(new TextBlock
            {
                Text = "🏆 PRO FPS KASASI — Piyasadaki Tüm Gerçek FPS & Gecikme Ayarları (%100 Ücretsiz & Açık Kaynak)",
                FontSize = 13.8, FontWeight = FontWeights.Bold, Foreground = H("#00E5FF"), Margin = new Thickness(0, 0, 0, 4)
            });
            spHero.Children.Add(new TextBlock
            {
                Text = "Her ayarın ne işe yaradığı altında sade Türkçe ile yazar. 'Tüm Önerilenleri Uygula' butonuna bastığında önce otomatik Sistem Geri Yükleme Noktası alınır — istediğin an tek tıkla eski haline dönebilirsin.",
                FontSize = 11.2, Foreground = H("#CBD5E1"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10)
            });

            TextBlock lblVaultStatus = new TextBlock
            {
                Text = "Durum: Hazır — Yukarıdaki butonlarla tek tıkla uygula veya aşağıdan tek tek seç.",
                FontSize = 11.2, FontWeight = FontWeights.SemiBold, Foreground = H("#10E88A"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0)
            };

            Dictionary<string, TextBlock> statusBadges = new Dictionary<string, TextBlock>();
            Action refreshAllStatuses = () =>
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    Dictionary<string, bool> states = new Dictionary<string, bool>();
                    foreach (var t in ProFpsVaultV6.AllTweaks) states[t.Id] = ProFpsVaultV6.IsTweakApplied(t.Id);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        foreach (var kv in states)
                        {
                            TextBlock tb;
                            if (statusBadges.TryGetValue(kv.Key, out tb))
                            {
                                tb.Text = kv.Value ? "🟢 AKTİF" : "⚪ KAPALI";
                                tb.Foreground = kv.Value ? H("#10E88A") : H("#94A3B8");
                            }
                        }
                    }));
                });
            };

            WrapPanel heroBtns = new WrapPanel();
            Button btnApplyAll = new Button { Content = "🚀 Tüm Önerilen Pro Ayarları Uygula (Yedekli)", Padding = new Thickness(14, 9, 14, 9), Margin = new Thickness(0, 0, 8, 6), Background = H("#00A86B"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11.6, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnApplyAll.Click += (s, e) =>
            {
                btnApplyAll.IsEnabled = false;
                lblVaultStatus.Text = "⏳ 1/2: Güvenlik için Sistem Geri Yükleme Noktası alınıyor ve Pro FPS ayarları uygulanıyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try { SystemOptimizer.CreateSystemRestorePoint("Mehnex Pro FPS Kasası Yedeği"); } catch { }
                    string res = ProFpsVaultV6.ApplyAllRecommended(true);
                    Dispatcher.BeginInvoke(new Action(() => { btnApplyAll.IsEnabled = true; lblVaultStatus.Text = res; refreshAllStatuses(); ShowQuickToast("Pro FPS Ayarları Aktif 🚀"); }));
                });
            };

            Button btnRevertAll = new Button { Content = "↩ Tümünü Varsayılana Geri Al", Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 8, 6), Background = H("#2B1A24"), Foreground = H("#FF6B8B"), BorderThickness = new Thickness(0), FontSize = 11.2, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnRevertAll.Click += (s, e) =>
            {
                btnRevertAll.IsEnabled = false;
                lblVaultStatus.Text = "⏳ Tüm Pro FPS ayarları Windows varsayılanına döndürülüyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = ProFpsVaultV6.ApplyAllRecommended(false);
                    Dispatcher.BeginInvoke(new Action(() => { btnRevertAll.IsEnabled = true; lblVaultStatus.Text = res; refreshAllStatuses(); ShowQuickToast("Varsayılana dönüldü ✓"); }));
                });
            };

            Button btnBloat = new Button { Content = "🧹 Gereksiz Windows Uygulamalarını Sil", Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 8, 6), Background = H("#1B2844"), Foreground = H("#38BDF8"), BorderThickness = new Thickness(0), FontSize = 11.2, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnBloat.Click += (s, e) =>
            {
                btnBloat.IsEnabled = false;
                lblVaultStatus.Text = "⏳ Clipchamp, Haberler, Hava Durumu, Solitaire gibi gereksiz bloatware temizleniyor (Store & Defender korunur)...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = ProFpsVaultV6.RemoveSafeBloatwareApps();
                    Dispatcher.BeginInvoke(new Action(() => { btnBloat.IsEnabled = true; lblVaultStatus.Text = res; ShowQuickToast("Bloatware temizlendi ✓"); }));
                });
            };

            Button btnRuntimes = new Button { Content = "📦 Format Sonrası Oyun Kütüphaneleri (VC++/DX/.NET)", Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 0, 6), Background = H("#231D3B"), Foreground = H("#C48BFF"), BorderThickness = new Thickness(0), FontSize = 11.2, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnRuntimes.Click += (s, e) =>
            {
                btnRuntimes.IsEnabled = false;
                lblVaultStatus.Text = "⏳ Resmi Microsoft kaynaklarından Visual C++ 2015-2022, DirectX ve .NET 8 kontrol ediliyor / kuruluyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string res = ProFpsVaultV6.InstallAllInOneGameRuntimes();
                    Dispatcher.BeginInvoke(new Action(() => { btnRuntimes.IsEnabled = true; lblVaultStatus.Text = res; ShowQuickToast("Oyun paketleri hazır ✓"); }));
                });
            };

            heroBtns.Children.Add(btnApplyAll);
            heroBtns.Children.Add(btnRevertAll);
            heroBtns.Children.Add(btnBloat);
            heroBtns.Children.Add(btnRuntimes);
            spHero.Children.Add(heroBtns);
            spHero.Children.Add(lblVaultStatus);

            // 2) 3-CARD LIVE DIAGNOSTICS BENTO (FACEIT/Valorant 4-Check + Post-Format 4 Mistakes + Black Screen/Bufferbloat)
            Grid diagGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            diagGrid.ColumnDefinitions.Add(new ColumnDefinition());
            diagGrid.ColumnDefinitions.Add(new ColumnDefinition());
            diagGrid.ColumnDefinitions.Add(new ColumnDefinition());

            StackPanel spAc, spFmt, spTdr;
            Border bAc = MinimalRow(out spAc); bAc.Margin = new Thickness(0, 0, 6, 0); Grid.SetColumn(bAc, 0);
            Border bFmt = MinimalRow(out spFmt); bFmt.Margin = new Thickness(4, 0, 4, 0); Grid.SetColumn(bFmt, 1);
            Border bTdr = MinimalRow(out spTdr); bTdr.Margin = new Thickness(6, 0, 0, 0); Grid.SetColumn(bTdr, 2);

            spAc.Children.Add(new TextBlock { Text = "🛡 FACEIT & VALORANT 4'LÜ KONTROL", FontSize = 11.4, FontWeight = FontWeights.Bold, Foreground = H("#10E88A") });
            spAc.Children.Add(new TextBlock { Text = "TPM 2.0, Secure Boot, SVM/VT-x ve Bellek Bütünlüğü hazır mı?", FontSize = 10.3, Foreground = H("#94A3B8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8) });
            StackPanel acResults = new StackPanel();
            Button btnAcCheck = new Button { Content = "🔍 4 Ayarı Denetle", Height = 28, Background = H("#152A26"), Foreground = H("#10E88A"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 0, 6) };
            btnAcCheck.Click += (s, e) =>
            {
                acResults.Children.Clear();
                acResults.Children.Add(new TextBlock { Text = "Denetleniyor...", FontSize = 10.5, Foreground = H("#94A3B8") });
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    var items = ProFpsVaultV6.CheckAntiCheatReadiness();
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        acResults.Children.Clear();
                        foreach (var it in items)
                        {
                            acResults.Children.Add(new TextBlock { Text = it.Name + ": " + it.StatusText, FontSize = 10.4, FontWeight = FontWeights.SemiBold, Foreground = it.Passed ? H("#10E88A") : H("#FFB800"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
                            if (!it.Passed) acResults.Children.Add(new TextBlock { Text = "  → " + it.HowToFix, FontSize = 9.8, Foreground = H("#94A3B8"), TextWrapping = TextWrapping.Wrap });
                        }
                    }));
                });
            };
            spAc.Children.Add(btnAcCheck); spAc.Children.Add(acResults);

            spFmt.Children.Add(new TextBlock { Text = "⚠ FORMAT SONRASI 4 KRİTİK HATA", FontSize = 11.4, FontWeight = FontWeights.Bold, Foreground = H("#FFB800") });
            spFmt.Children.Add(new TextBlock { Text = "GPU sürücü tarihi, 60 Hz monitör tuzağı, Güç planı ve VC++ kontrolü.", FontSize = 10.3, Foreground = H("#94A3B8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8) });
            StackPanel fmtResults = new StackPanel();
            Button btnFmtCheck = new Button { Content = "🔍 Hataları Tara", Height = 28, Background = H("#2B2314"), Foreground = H("#FFB800"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 0, 6) };
            btnFmtCheck.Click += (s, e) =>
            {
                fmtResults.Children.Clear();
                fmtResults.Children.Add(new TextBlock { Text = "Taranıyor...", FontSize = 10.5, Foreground = H("#94A3B8") });
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    var items = ProFpsVaultV6.CheckPostFormatMistakes();
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        fmtResults.Children.Clear();
                        foreach (var it in items)
                        {
                            fmtResults.Children.Add(new TextBlock { Text = it.Name + ": " + it.StatusText, FontSize = 10.4, FontWeight = FontWeights.SemiBold, Foreground = it.Passed ? H("#10E88A") : H("#FF6B8B"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
                            if (!it.Passed) fmtResults.Children.Add(new TextBlock { Text = "  → " + it.HowToFix, FontSize = 9.8, Foreground = H("#94A3B8"), TextWrapping = TextWrapping.Wrap });
                        }
                    }));
                });
            };
            spFmt.Children.Add(btnFmtCheck); spFmt.Children.Add(fmtResults);

            spTdr.Children.Add(new TextBlock { Text = "🖥 SİYAH EKRAN & BUFFERBLOAT", FontSize = 11.4, FontWeight = FontWeights.Bold, Foreground = H("#38BDF8") });
            spTdr.Children.Add(new TextBlock { Text = "4101/153 GPU çökme olaylarını tara ve yük altında ping artışını ölç.", FontSize = 10.3, Foreground = H("#94A3B8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8) });
            TextBlock lblTdrOut = new TextBlock { Text = "", FontSize = 10.2, Foreground = H("#CBD5E1"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
            WrapPanel tdrBtns = new WrapPanel();
            Button btnTdrScan = new Button { Content = "🔍 4101/153 Tara", Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 5, 4), Background = H("#16253D"), Foreground = H("#38BDF8"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnTdrScan.Click += (s, e) => { lblTdrOut.Text = "Olay günlüğü taranıyor..."; ThreadPool.QueueUserWorkItem(_ => { string r = ProFpsVaultV6.DiagnoseBlackScreenTdrEvents(); Dispatcher.BeginInvoke(new Action(() => lblTdrOut.Text = r)); }); };
            Button btnBbloat = new Button { Content = "📡 Bufferbloat Ölç", Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 0, 4), Background = H("#16253D"), Foreground = H("#00E5FF"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnBbloat.Click += (s, e) => { lblTdrOut.Text = "Boşta & yük altında ping ölçülüyor (~4 sn)..."; ThreadPool.QueueUserWorkItem(_ => { string r = ProFpsVaultV6.RunBufferbloatPingTest(); Dispatcher.BeginInvoke(new Action(() => lblTdrOut.Text = r)); }); };
            tdrBtns.Children.Add(btnTdrScan); tdrBtns.Children.Add(btnBbloat);
            spTdr.Children.Add(tdrBtns); spTdr.Children.Add(lblTdrOut);

            diagGrid.Children.Add(bAc); diagGrid.Children.Add(bFmt); diagGrid.Children.Add(bTdr);
            p.Children.Add(diagGrid);

            // 3) SMART GPU SERIES DRIVER & PANEL GUIDE (AUTO-DETECTED!)
            StackPanel spGpuG;
            p.Children.Add(MinimalRow(out spGpuG));
            string detGpu = (LastSnapshot != null && !string.IsNullOrEmpty(LastSnapshot.GpuName)) ? LastSnapshot.GpuName : "NVIDIA / AMD Ekran Kartı";
            GpuGuideInfo gInfo = ProFpsVaultV6.GetSmartGpuDriverRecommendation(detGpu);
            DockPanel gpuHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button btnGpuSite = new Button { Content = "📥 Resmi Sürücü Sayfası", Padding = new Thickness(10, 4, 10, 4), Background = H("#162A3E"), Foreground = H("#00E5FF"), BorderThickness = new Thickness(0), FontSize = 10.6, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnGpuSite.Click += (s, e) => { try { Process.Start(new ProcessStartInfo(gInfo.DownloadUrl) { UseShellExecute = true }); } catch { } };
            DockPanel.SetDock(btnGpuSite, Dock.Right);
            gpuHdr.Children.Add(btnGpuSite);
            gpuHdr.Children.Add(new TextBlock { Text = "🎮 Akıllı Ekran Kartı Sürücü & Panel Rehberi (" + gInfo.Vendor + ")", FontSize = 12.6, FontWeight = FontWeights.Bold, Foreground = H("#10E88A"), VerticalAlignment = VerticalAlignment.Center });
            spGpuG.Children.Add(gpuHdr);
            spGpuG.Children.Add(new TextBlock { Text = "Önerilen En Stabil WHQL Sürücü: " + gInfo.RecommendedDriver, FontSize = 11.2, FontWeight = FontWeights.SemiBold, Foreground = H("#F8FAFC"), Margin = new Thickness(0, 0, 0, 4) });
            foreach (string line in gInfo.MustDoSettings)
                spGpuG.Children.Add(new TextBlock { Text = line, FontSize = 10.6, Foreground = H("#CBD5E1"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) });

            // 4) ALL 14 INDIVIDUAL PRO FPS & LATENCY TWEAKS WITH PLAIN-TURKISH EXPLANATIONS
            StackPanel spListHdr;
            p.Children.Add(MinimalRow(out spListHdr));
            spListHdr.Children.Add(new TextBlock { Text = "⚡ 14 ADET DOĞRULANMIŞ PRO FPS & GECİKME AYARI (TEK TEK SEÇ & GERİ AL)", FontSize = 12.4, FontWeight = FontWeights.Bold, Foreground = H("#00E5FF"), Margin = new Thickness(0, 0, 0, 8) });

            foreach (ProTweakDef tw in ProFpsVaultV6.AllTweaks)
            {
                ProTweakDef capTw = tw;
                Border rowCard = new Border { Background = H("#0C1220"), BorderBrush = H("#1D2A44"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 0, 7) };
                DockPanel rowDp = new DockPanel();

                StackPanel rightBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
                TextBlock tbState = new TextBlock { Text = "⚪ KAPALI", FontSize = 10.4, FontWeight = FontWeights.Bold, Foreground = H("#94A3B8"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), MinWidth = 64 };
                statusBadges[capTw.Id] = tbState;

                Button bOn = new Button { Content = "Uygula", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 5, 0), Background = H("#0E3A2B"), Foreground = H("#10E88A"), BorderThickness = new Thickness(0), FontSize = 10.6, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
                bOn.Click += (s, e) =>
                {
                    bOn.IsEnabled = false;
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        string res = ProFpsVaultV6.ApplyTweak(capTw.Id, true);
                        Dispatcher.BeginInvoke(new Action(() => { bOn.IsEnabled = true; lblVaultStatus.Text = res; refreshAllStatuses(); ShowQuickToast(capTw.ImpactBadge + " Uygulandı ✓"); }));
                    });
                };

                Button bOff = new Button { Content = "Geri Al", Padding = new Thickness(9, 5, 9, 5), Background = H("#231924"), Foreground = H("#FDA4AF"), BorderThickness = new Thickness(0), FontSize = 10.4, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
                bOff.Click += (s, e) =>
                {
                    bOff.IsEnabled = false;
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        string res = ProFpsVaultV6.ApplyTweak(capTw.Id, false);
                        Dispatcher.BeginInvoke(new Action(() => { bOff.IsEnabled = true; lblVaultStatus.Text = res; refreshAllStatuses(); ShowQuickToast("Geri alındı ✓"); }));
                    });
                };

                rightBtns.Children.Add(tbState); rightBtns.Children.Add(bOn); rightBtns.Children.Add(bOff);
                DockPanel.SetDock(rightBtns, Dock.Right);
                rowDp.Children.Add(rightBtns);

                StackPanel leftTxt = new StackPanel();
                WrapPanel titleLine = new WrapPanel { Margin = new Thickness(0, 0, 0, 3) };
                titleLine.Children.Add(new TextBlock { Text = capTw.Title, FontSize = 11.8, FontWeight = FontWeights.Bold, Foreground = H("#F1F5F9"), Margin = new Thickness(0, 0, 8, 0) });
                Border bImp = new Border { Background = H("#122B3A"), CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(0, 0, 5, 0) };
                bImp.Child = new TextBlock { Text = capTw.ImpactBadge, FontSize = 9.6, FontWeight = FontWeights.Bold, Foreground = H("#38BDF8") };
                Border bSaf = new Border { Background = H("#112922"), CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 1, 6, 1) };
                bSaf.Child = new TextBlock { Text = capTw.SafetyBadge, FontSize = 9.6, FontWeight = FontWeights.SemiBold, Foreground = H("#10E88A") };
                titleLine.Children.Add(bImp); titleLine.Children.Add(bSaf);
                leftTxt.Children.Add(titleLine);
                leftTxt.Children.Add(new TextBlock { Text = capTw.SimpleDesc, FontSize = 10.6, Foreground = H("#94A3B8"), TextWrapping = TextWrapping.Wrap });
                rowDp.Children.Add(leftTxt);

                rowCard.Child = rowDp;
                spListHdr.Children.Add(rowCard);
            }

            // 5) HIDDEN WINDOWS SYSTEM TOOLS QUICK BAR (resmon, shell:startup, perfmon /rel, mrt, osk)
            StackPanel spHid;
            p.Children.Add(MinimalRow(out spHid));
            spHid.Children.Add(new TextBlock { Text = "🧰 Windows Gizli Sistem & Güvenlik Araçları (Tek Tıkla Aç)", FontSize = 12, FontWeight = FontWeights.Bold, Foreground = H("#C48BFF"), Margin = new Thickness(0, 0, 0, 6) });
            WrapPanel wpHid = new WrapPanel();
            Action<string, string, string, string> addWinTool = (label, tip, exe, args) =>
            {
                Button bt = new Button { Content = label, ToolTip = tip, Padding = new Thickness(11, 6, 11, 6), Margin = new Thickness(0, 0, 6, 5), Background = H("#162035"), Foreground = H("#E2E8F0"), BorderThickness = new Thickness(0), FontSize = 10.8, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
                bt.Click += (s, e) => { try { Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true }); } catch (Exception ex) { lblVaultStatus.Text = "Açılamadı: " + ex.Message; } };
                wpHid.Children.Add(bt);
            };
            addWinTool("📊 Kaynak İzleyici (resmon)", "İnterneti ve diski hangi programın yediğini canlı gör", "resmon.exe", "");
            addWinTool("🚀 Başlangıç Klasörü", "Windows ile birlikte açılan program kısayollarını yönet", "explorer.exe", "shell:startup");
            addWinTool("📈 Güvenilirlik İzleyici", "Hangi gün hangi oyun veya uygulama çökmüş grafikle gör", "perfmon.exe", "/rel");
            addWinTool("🛡 Microsoft Virüs Temizleyici (MRT)", "Windows'un gizli kötü amaçlı yazılım temizleme aracını başlat", "mrt.exe", "");
            addWinTool("⌨ Ekran Klavyesi (osk)", "Acil durum ekran klavyesini aç", "osk.exe", "");
            addWinTool("⚙ Gelişmiş Sistem (sysdm.cpl)", "Donanım aygıt yükleme ayarlarını aç", "sysdm.cpl", "");
            spHid.Children.Add(wpHid);

            refreshAllStatuses();
        }

        private void BuildBugReportTab(StackPanel p)
        {
            // 1) Bug & Feature Feedback Form (Direct to GitHub Issues!)
            StackPanel spForm;
            p.Children.Add(MinimalRow(out spForm));
            spForm.Children.Add(new TextBlock { Text = "🐛 Hata Bildirimi & Özellik İsteği (Doğrudan Geliştiriciye İletilir)", FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = H("#38BDF8"), Margin = new Thickness(0, 0, 0, 4) });
            spForm.Children.Add(new TextBlock { Text = "Yaşadığın herhangi bir çökme, FPS drop, ping/fan/RGB hatası veya yeni özellik fikrini buradan bildir. Gönderdiğin bildirim doğrudan GitHub Issues listesine düşer, düzeltilip yeni sürümle tüm bilgisayarlara otomatik gönderilir!", FontSize = 10.8, Foreground = H("#94A3B8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });

            Grid row1 = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
            row1.ColumnDefinitions.Add(new ColumnDefinition());

            StackPanel cCat = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            cCat.Children.Add(new TextBlock { Text = "Konu / Kategori", FontSize = 10.5, Foreground = H("#94A3B8"), Margin = new Thickness(0, 0, 0, 3) });
            ComboBox cmbCat = new ComboBox { Height = 28 };
            cmbCat.Items.Add("Çökme / Donma");
            cmbCat.Items.Add("Düşük FPS / Drop");
            cmbCat.Items.Add("Ping / Jitter / PL");
            cmbCat.Items.Add("Fan / Sıcaklık Sensörü");
            cmbCat.Items.Add("Klavye / Mouse / RGB");
            cmbCat.Items.Add("Ses / EQ / Kayıt");
            cmbCat.Items.Add("Yeni Özellik İsteği");
            cmbCat.SelectedIndex = 0;
            cCat.Children.Add(cmbCat); Grid.SetColumn(cCat, 0); row1.Children.Add(cCat);

            StackPanel cTit = new StackPanel();
            cTit.Children.Add(new TextBlock { Text = "Kısa Başlık", FontSize = 10.5, Foreground = H("#94A3B8"), Margin = new Thickness(0, 0, 0, 3) });
            TextBox txtBugTitle = new TextBox { Height = 28, ToolTip = "Örn: CS2 oynarken FPS HUD 0 gösteriyor" };
            cTit.Children.Add(txtBugTitle); Grid.SetColumn(cTit, 1); row1.Children.Add(cTit);
            spForm.Children.Add(row1);

            spForm.Children.Add(new TextBlock { Text = "Detaylı Açıklama (Ne oldu, hangi oyun/ekranda oldu?)", FontSize = 10.5, Foreground = H("#94A3B8"), Margin = new Thickness(0, 0, 0, 3) });
            TextBox txtBugDesc = new TextBox { Height = 78, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, 0, 8) };
            spForm.Children.Add(txtBugDesc);

            CheckBox chkIncDiag = new CheckBox { Content = "Anonim donanım özeti (CPU/GPU/RAM) + son çökme/FPS drop kayıtlarını ekle (Kişisel veri içermez)", IsChecked = true, Foreground = H("#CBD5E1"), FontSize = 10.8, Margin = new Thickness(0, 0, 0, 10) };
            spForm.Children.Add(chkIncDiag);

            TextBlock lblBugStatus = new TextBlock { Text = "", FontSize = 10.8, Foreground = H("#10E88A"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
            WrapPanel bugBtns = new WrapPanel();
            Button btnSendBug = new Button { Content = "📤 Hata Bildirimini GitHub'a Gönder", Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 8, 4), Background = H("#00B870"), Foreground = MediaBrushes.White, BorderThickness = new Thickness(0), FontSize = 11.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand };
            btnSendBug.Click += (s, e) =>
            {
                string cat = cmbCat.SelectedItem != null ? cmbCat.SelectedItem.ToString() : "Hata";
                string url = CrashAndFeedbackTracker.BuildGitHubIssueUrl(cat, txtBugTitle.Text, txtBugDesc.Text, chkIncDiag.IsChecked == true, LastSnapshot);
                try
                {
                    Process.Start(url);
                    lblBugStatus.Text = "✓ Hazır hata raporu GitHub sayfasında açıldı — 'Submit new issue' butonuna basman yeterli!";
                    ShowQuickToast("Hata raporu hazırlandı 🐛");
                }
                catch (Exception ex) { lblBugStatus.Text = "Açılamadı: " + ex.Message; }
            };
            Button btnViewIssues = new Button { Content = "📋 Bildirilen Hataları & Çözümleri Gör", Padding = new Thickness(11, 8, 11, 8), Margin = new Thickness(0, 0, 0, 4), Background = H("#1B2844"), Foreground = H("#38BDF8"), BorderThickness = new Thickness(0), FontSize = 11, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            btnViewIssues.Click += (s, e) => { try { Process.Start("https://github.com/" + AutoUpdater.GetConfiguredRepo() + "/issues"); } catch { } };
            bugBtns.Children.Add(btnSendBug); bugBtns.Children.Add(btnViewIssues);
            spForm.Children.Add(bugBtns);
            spForm.Children.Add(lblBugStatus);

            // 2) Live Local Crash & FPS Drop Telemetry Viewer
            StackPanel spLog;
            p.Children.Add(MinimalRow(out spLog));
            DockPanel logHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            TextBox txtDiagView = new TextBox { Height = 125, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new System.Windows.Media.FontFamily("Consolas"), FontSize = 10.5 };
            Action loadLogs = () =>
            {
                txtDiagView.Text = "Taranıyor...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("--- UYGULAMA ÇÖKME & FPS DROP KAYITLARI ---");
                    sb.AppendLine(CrashAndFeedbackTracker.ReadRecentLogs(15));
                    sb.AppendLine();
                    sb.AppendLine("--- WINDOWS SON OYUN / UYGULAMA ÇÖKMELERİ (EventLog) ---");
                    var wins = CrashAndFeedbackTracker.ReadRecentWindowsCrashEvents(5);
                    if (wins.Count == 0) sb.AppendLine("Son dönemde Windows uygulama çökmesi bulunamadı ✓");
                    else foreach (string w in wins) sb.AppendLine(w);
                    Dispatcher.BeginInvoke(new Action(() => txtDiagView.Text = sb.ToString()));
                });
            };
            Button btnClrLog = new Button { Content = "🧹 Logu Temizle", Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(6, 0, 0, 0), Background = H("#2A1B2E"), Foreground = H("#FF6B81"), BorderThickness = new Thickness(0), FontSize = 10.5, Cursor = Cursors.Hand };
            btnClrLog.Click += (s, e) => { CrashAndFeedbackTracker.ClearLogs(); loadLogs(); ShowQuickToast("Log temizlendi ✓"); };
            Button btnRefLog = new Button { Content = "↻ Tara & Yenile", Padding = new Thickness(9, 4, 9, 4), Background = H("#1B2844"), Foreground = H("#38BDF8"), BorderThickness = new Thickness(0), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            btnRefLog.Click += (s, e) => loadLogs();
            DockPanel.SetDock(btnClrLog, Dock.Right); DockPanel.SetDock(btnRefLog, Dock.Right);
            logHdr.Children.Add(btnClrLog); logHdr.Children.Add(btnRefLog);
            logHdr.Children.Add(new TextBlock { Text = "🔍 Otomatik Çökme & FPS Drop İzleyici (Son Kayıtlar)", FontSize = 12.8, FontWeight = FontWeights.Bold, Foreground = H("#EEF4FF"), VerticalAlignment = VerticalAlignment.Center });
            spLog.Children.Add(logHdr);
            spLog.Children.Add(txtDiagView);
            loadLogs();
        }

        internal void RunLiveVideoTour(string timingFile, Snapshot snap)
        {
            if (!File.Exists(timingFile)) return;
            string[] lines = File.ReadAllLines(timingFile, Encoding.UTF8);
            Width = 1440;
            Height = 860;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;
            if (snap != null) Render(snap);
            UpdateRgbEdgeFrame();
            Show();
            Activate();
            UpdateLayout();

            // Write window rect so FFmpeg gdigrab captures exact live app pixels cleanly!
            string rectFile = timingFile + ".rect";
            try
            {
                var src = PresentationSource.FromVisual(this);
                double sx = (src != null && src.CompositionTarget != null) ? src.CompositionTarget.TransformToDevice.M11 : 1.0;
                double sy = (src != null && src.CompositionTarget != null) ? src.CompositionTarget.TransformToDevice.M22 : 1.0;
                int rx = (int)Math.Round(Left * sx);
                int ry = (int)Math.Round(Top * sy);
                int rw = ((int)Math.Round(ActualWidth * sx)) & ~1;
                int rh = ((int)Math.Round(ActualHeight * sy)) & ~1;
                File.WriteAllText(rectFile, rx + "," + ry + "," + rw + "," + rh);
            }
            catch { }

            // Wait for FFmpeg ready signal (or 1.5s)
            Thread.Sleep(1500);

            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("#")) continue;
                string[] parts = line.Split(',');
                int tabIdx; double durSec;
                if (parts.Length < 2 || !int.TryParse(parts[0].Trim(), out tabIdx) || !double.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out durSec))
                    continue;

                SelectTab(tabIdx);
                if (snap != null) Render(snap);
                UpdateLayout();

                // Locate parent ScrollViewer of active tab
                ScrollViewer sv = null;
                DependencyObject cur = TabPages[tabIdx];
                while (cur != null && sv == null)
                {
                    cur = VisualTreeHelper.GetParent(cur);
                    sv = cur as ScrollViewer;
                }
                if (sv != null) sv.ScrollToVerticalOffset(0);
                Dispatcher.Invoke(DispatcherPriority.Render, new Action(() => { }));
                UpdateLayout();

                double maxScroll = (sv != null) ? sv.ScrollableHeight : 0;
                Stopwatch sw = Stopwatch.StartNew();
                double holdTop = Math.Min(1.6, durSec * 0.22);
                double holdBot = Math.Min(1.6, durSec * 0.18);
                double scrollSpan = Math.Max(0.5, durSec - holdTop - holdBot);

                while (sw.Elapsed.TotalSeconds < durSec)
                {
                    double t = sw.Elapsed.TotalSeconds;
                    if (sv != null && maxScroll > 5)
                    {
                        double prog = (t <= holdTop) ? 0.0 : ((t >= holdTop + scrollSpan) ? 1.0 : ((t - holdTop) / scrollSpan));
                        // Smooth ease-in-out curve
                        double eased = prog < 0.5 ? (2 * prog * prog) : (1 - Math.Pow(-2 * prog + 2, 2) / 2.0);
                        sv.ScrollToVerticalOffset(maxScroll * eased);
                    }
                    UpdateRgbEdgeFrame();
                    Dispatcher.Invoke(DispatcherPriority.Render, new Action(() => { }));
                    Thread.Sleep(25);
                }
            }
            Close();
        }

        internal void CaptureShowcaseScreenshots(string outDir, Snapshot snap)
        {
            Directory.CreateDirectory(outDir);
            if (snap != null) Render(snap);
            UpdateRgbEdgeFrame();
            Show();
            UpdateLayout();
            var pages = new[] {
                new KeyValuePair<int, string>(14, "01_hizlandirma_merkezi.png"),
                new KeyValuePair<int, string>(0,  "02_isi_ve_sensorler.png"),
                new KeyValuePair<int, string>(1,  "03_fan_kontrolu.png"),
                new KeyValuePair<int, string>(3,  "04_klavye_ve_rgb.png"),
                new KeyValuePair<int, string>(16, "05_tema_ve_rgb_cerceve.png"),
                new KeyValuePair<int, string>(5,  "06_kulaklik_ve_mikrofon_eq.png"),
                new KeyValuePair<int, string>(13, "07_fps_hud_studyosu.png"),
                new KeyValuePair<int, string>(15, "08_bios_ve_pro_araclar.png"),
                new KeyValuePair<int, string>(21, "09_ayarlar_studyosu.png"),
                new KeyValuePair<int, string>(17, "10_cpu_ve_gpu_pro.png")
            };
            foreach (var kv in pages)
            {
                SelectTab(kv.Key);
                if (snap != null) Render(snap);
                UpdateRgbEdgeFrame();
                UpdateLayout();
                Dispatcher.Invoke(DispatcherPriority.Render, new Action(() => { }));
                Thread.Sleep(250);
                int w = (int)Math.Max(1120, Math.Round(ActualWidth));
                int h = (int)Math.Max(760, Math.Round(ActualHeight));
                var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(this);
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
                using (var fs = File.Create(Path.Combine(outDir, kv.Value))) enc.Save(fs);
            }
        }

        internal string RunUiSelfTestSmoke(Snapshot snap)
        {
            int tabsOk = 0, themesOk = 0, presetsOk = 0;
            for (int t = 0; t < TotalPageCount; t++) { SelectTab(t); tabsOk++; }
            FilterSidebarMenus("x3d");
            FilterSidebarMenus("fan");
            FilterSidebarMenus("");
            for (int th = 0; th < ThemeNames.Length; th++) { ApplyTheme(th, false); themesOk++; }
            ApplyTheme(CurrentThemeIdx, false);
            if (snap != null) Render(snap);
            HudConfig hc = new HudConfig();
            FpsOverlayWindow hud = new FpsOverlayWindow(hc);
            if (snap != null) hud.PushSnapshot(snap);
            for (int pr = 0; pr < 4; pr++)
            {
                hc.Scale = 0.8 + pr * 0.2;
                hud.ApplyConfig(hc);
                hud.MoveToPreset(pr);
                hud.OnTick();
                presetsOk++;
            }
            hud.Close();
            return string.Format("Tabs={0}/{1}, MenuSearch=OK, Themes={2}/{3}, HudPresets={4}/4, SnapshotApplied={5}", tabsOk, TotalPageCount, themesOk, ThemeNames.Length, presetsOk, snap != null);
        }
    }

    internal static class Program
    {
        private static Mutex M;
        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Length > 1 && args[0] == "--live-tour")
            {
                HardwareEngine eng = new HardwareEngine();
                Snapshot snap = eng.Sample(true);
                Application tourApp = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                MinimalWindow win = new MinimalWindow(false);
                win.RunLiveVideoTour(args[1], snap);
                eng.Close();
                Environment.Exit(0);
                return;
            }
            if (args.Length > 1 && args[0] == "--capture-shots")
            {
                HardwareEngine eng = new HardwareEngine();
                Snapshot snap = eng.Sample(true);
                Application capApp = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                MinimalWindow win = new MinimalWindow(false);
                win.CaptureShowcaseScreenshots(args[1], snap);
                win.Close();
                eng.Close();
                capApp.Shutdown();
                return;
            }
            if (args.Length > 0 && args[0] == "--self-test")
            {
                RunFullSelfTest();
                return;
            }
            if (args.Length > 0 && args[0] == "--diag")
            {
                HardwareEngine eng = new HardwareEngine();
                Snapshot s = eng.Sample(true);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("CPU: " + s.CpuTemp + "C / Load=" + s.CpuLoad + "%");
                sb.AppendLine("GPU: " + s.GpuTemp + "C / Load=" + s.GpuLoad + "% / HotSpot=" + s.GpuHotSpot + "C / VRAM=" + s.GpuMemTemp + "C");
                sb.AppendLine("RAM: " + s.RamUsed + "/" + s.RamTotal + "GB / Temps=" + string.Join(", ", s.RamTemps.ConvertAll(x => x + "C").ToArray()));
                sb.AppendLine("MoboTemps (" + s.MoboTemps.Count + "): " + string.Join(", ", s.MoboTemps.ConvertAll(x => x.Name + "=" + x.Temp + "C").ToArray()));
                sb.AppendLine("Disks (" + s.DiskTemps.Count + "): " + string.Join(", ", s.DiskTemps.ConvertAll(x => x.Name + "=" + x.Temp + "C").ToArray()));
                sb.AppendLine("Fans (" + s.Fans.Count + "): " + string.Join(", ", s.Fans.ConvertAll(x => x.Name + "=" + x.Rpm + "RPM/" + x.Pct + "%").ToArray()));
                sb.AppendLine("Monitors (" + s.Monitors.Count + "): " + string.Join(", ", s.Monitors.ConvertAll(m => m.Name + "=" + m.Width + "x" + m.Height + "@" + m.RefreshHz + "Hz").ToArray()));
                sb.AppendLine("Batts: " + string.Join(", ", s.Batteries.ConvertAll(x => x.Name + "=" + (x.Online ? x.Percent + "%" : "Off")).ToArray()));
                var drvRep = DriverScanner.ScanHardwareAndDrivers();
                sb.AppendLine("DrvScanned: " + drvRep.TotalScanned + " / Problems=" + drvRep.ProblemDevices.Count + " / Outdated=" + drvRep.OutdatedCount);
                sb.AppendLine("RecApps: " + string.Join(", ", drvRep.RecommendedApps.ConvertAll(x => x.Title).ToArray()));
                sb.AppendLine("Adapter: " + FpsBooster.GetActiveAdapterName());
                sb.AppendLine("Games (" + FpsBooster.ScanInstalledGames().Count + "): " + string.Join(", ", FpsBooster.ScanInstalledGames().ConvertAll(x => x.Name).ToArray()));
                sb.AppendLine("Ping:\n" + FpsBooster.MeasureLivePing());
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "diag.txt"), sb.ToString());
                eng.Close();
                return;
            }
            bool created;
            M = new Mutex(true, "Sistem_Monitoru_Minimal_WPF_Mutex", out created);
            if (!created)
            {
                try
                {
                    using (EventWaitHandle showEvt = EventWaitHandle.OpenExisting("MehnexFPSBoostCenter_ShowWindowEvent"))
                        showEvt.Set();
                }
                catch { }
                return;
            }
            bool startMin = args.Length > 0 && args[0] == "--minimized";
            Application app = new Application();
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                Exception ex = e.ExceptionObject as Exception;
                CrashAndFeedbackTracker.LogEvent("CRASH", ex != null ? (ex.GetType().Name + ": " + ex.Message) : "Unknown unhandled exception");
            };
            app.DispatcherUnhandledException += (s, e) =>
            {
                CrashAndFeedbackTracker.LogEvent("UI_ERROR", e.Exception.GetType().Name + ": " + e.Exception.Message);
                e.Handled = true;
            };
            app.Run(new MinimalWindow(startMin));
        }

        private static void RunFullSelfTest()
        {
            StringBuilder sb = new StringBuilder();
            int passed = 0, failed = 0;
            Action<string, Func<string>> check = (name, fn) =>
            {
                Stopwatch sw = Stopwatch.StartNew();
                try
                {
                    string res = fn();
                    sw.Stop();
                    passed++;
                    sb.AppendLine(string.Format("[PASS] {0} ({1}ms): {2}", name, sw.ElapsedMilliseconds, res));
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    failed++;
                    sb.AppendLine(string.Format("[FAIL] {0} ({1}ms): {2}", name, sw.ElapsedMilliseconds, ex.Message));
                }
            };

            sb.AppendLine("=== MEHNEX FPS BOOST CENTER KAPSAMLI SELF-TEST ===");
            sb.AppendLine("Tarih: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));

            HardwareEngine eng = new HardwareEngine();
            Snapshot snap = null;
            check("1. HardwareEngine.Sample", () =>
            {
                snap = eng.Sample(true);
                if (snap == null || snap.RamTotal <= 0) throw new Exception("Snapshot bos!");
                return string.Format("CPU={0} ({1}C/{2}%/{3}MHz/{4}W, Cores={5}), GPU={6} ({7}C/HS={8}C/VRAM={9}C/{10}MHz/{11:0.0}/{12:0.0}GB/{13}W), RAM={14}/{15}GB, Fans={16}, Disks={17}, Mon={18}",
                    snap.CpuName, snap.CpuTemp, snap.CpuLoad, snap.CpuClockMhz, snap.CpuPower, snap.CpuCoreClocks.Count,
                    snap.GpuName, snap.GpuTemp, snap.GpuHotSpot, snap.GpuMemTemp, snap.GpuClockMhz, snap.GpuVramUsedMb / 1024.0, snap.GpuVramTotalMb / 1024.0, snap.GpuPower,
                    snap.RamUsed, snap.RamTotal, snap.Fans.Count, snap.DiskTemps.Count, snap.Monitors.Count);
            });

            check("2. MemoryEngine (Details + DeepPurge)", () =>
            {
                var d = MemoryEngine.GetRamDetails();
                string purge = MemoryEngine.DeepPurgeRam(true, true, true);
                return string.Format("Total={0:0.0}GB Used={1:0.0}GB Cache={2:0.0}GB Avail={3:0.0}GB | {4}", d.TotalGb, d.UsedGb, d.SystemCacheGb, d.AvailGb, purge.Replace("\n", " "));
            });

            check("3. BoostAndDiagnostics (Audit + Bench + Lag + Cleaner)", () =>
            {
                bool lap = BoostAndDiagnostics.IsLaptopPc();
                double ramPct = snap != null ? (snap.RamUsed / Math.Max(1, snap.RamTotal) * 100.0) : 40;
                var aud = BoostAndDiagnostics.RunSystemScoreAudit(snap != null ? snap.CpuTemp : 45, snap != null ? snap.GpuTemp : 40, ramPct);
                string bench = BoostAndDiagnostics.RunQuickPerformanceBench();
                string lag = BoostAndDiagnostics.DiagnoseLagSource().Replace("\n", " | ");
                double cleanMb = BoostAndDiagnostics.MeasureCleanableMb();
                return string.Format("Laptop={0}, Score={1}/100 ({2}, Issues={3}), {4}, Cleanable={5}MB, FastBoot={6}, WinUpdBlk={7} | {8}",
                    lap, aud.Score, aud.Grade, aud.Issues.Count, bench, cleanMb,
                    BoostAndDiagnostics.IsFastStartupEnabled(), BoostAndDiagnostics.IsWinUpdateDriverBlocked(), lag);
            });

            check("4. X3dOptimizer.Inspect", () =>
            {
                var x = X3dOptimizer.Inspect();
                return string.Format("CPU={0}, IsX3D={1}, DualCCD={2}, VCacheSvc={3}, VBS={4}, GameMode={5}, PowerPlan={6}",
                    x.CpuName, x.IsX3d, x.IsDualCcd, x.VCacheServiceStatus, x.VbsEnabled, x.GameModeEnabled, x.ActivePowerPlan);
            });

            check("5. SystemInsight (Net + TopProcs + Drives)", () =>
            {
                var net = SystemInsight.SampleNetwork();
                var procs = SystemInsight.GetTopMemoryProcesses(10);
                var drives = SystemInsight.GetDrives();
                return string.Format("Adapter={0} (IP={1}, GW={2}, Down={3:0.00}Mbps, Up={4:0.00}Mbps), TopProcs={5}, Drives={6}",
                    net.AdapterName, net.LocalIp, net.Gateway, net.DownMbps, net.UpMbps, procs.Count, drives.Count);
            });

            check("6. AppLimiter.GetRunningApps", () =>
            {
                var apps = AppLimiter.GetRunningApps();
                if (apps.Count == 0) throw new Exception("Hic uygulama listelenmedi");
                return "RunningApps=" + apps.Count + " (Ornek: " + apps[0].Name + ")";
            });

            check("7. ScreenRecorder.TakeScreenshot", () =>
            {
                string ssPath;
                string msg = ScreenRecorder.TakeScreenshot(false, out ssPath);
                if (string.IsNullOrEmpty(ssPath) || !File.Exists(ssPath)) throw new Exception("SS dosyasi olusmadi: " + msg);
                long sz = new FileInfo(ssPath).Length;
                try { File.Delete(ssPath); } catch { }
                if (sz < 5000) throw new Exception("SS dosyasi cok kucuk: " + sz);
                return string.Format("PNG OK ({0} KB), FFmpeg={1}", sz / 1024, ScreenRecorder.FindFfmpegExe() ?? "Kurulu Degil");
            });

            check("8. AudioControl (Endpoints + EQ Presets)", () =>
            {
                var outs = AudioControl.GetEndpoints(false);
                var ins = AudioControl.GetEndpoints(true);
                var eqs = AudioControl.GetGameEqPresets();
                return string.Format("Outputs={0}, Inputs={1}, EqPresets={2}", outs.Count, ins.Count, eqs.Count);
            });

            check("9. DriverScanner.ScanHardwareAndDrivers", () =>
            {
                var rep = DriverScanner.ScanHardwareAndDrivers();
                if (rep.TotalScanned <= 0) throw new Exception("Surucu taranamadi");
                return string.Format("Total={0}, Problems={1}, Outdated={2}, RecApps={3}", rep.TotalScanned, rep.ProblemDevices.Count, rep.OutdatedCount, rep.RecommendedApps.Count);
            });

            check("10. HardwareSpecsScanner (CPU-Z/GPU-Z + BIOS Security)", () =>
            {
                var sp = HardwareSpecsScanner.ScanAll();
                string bsec = HardwareSpecsScanner.ReadBiosSecuritySummary();
                return string.Format("CPU={0}, Mobo={1}, RAM={2}, GPU={3}, Disk={4} | {5}",
                    sp.CpuSpecs.Count, sp.MoboSpecs.Count, sp.RamSpecs.Count, sp.GpuSpecs.Count, sp.DiskSpecs.Count, bsec);
            });

            check("11. FpsBooster (Games + LivePing)", () =>
            {
                var games = FpsBooster.ScanInstalledGames();
                string ping = FpsBooster.MeasureLivePing().Replace("\r", "").Replace("\n", " | ");
                return string.Format("Games={0}, Adapter={1} | {2}", games.Count, FpsBooster.GetActiveAdapterName(), ping);
            });

            check("12. RGB & Shortcuts Libraries", () =>
            {
                int rgbCount = TirusRgbLibrary.All.Count;
                int scCount = WindowsShortcutsLibrary.All.Count;
                var openRgbDevs = OpenRgbSdkClient.ListAllDevices();
                return string.Format("RgbEffects={0}, WindowsShortcuts={1}, OpenRgbDevices={2}", rgbCount, scCount, openRgbDevs.Count);
            });

            check("13. WPF UI Smoke (20 Tabs + 16 Themes + HUD 4 Presets)", () =>
            {
                Application app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                MinimalWindow win = new MinimalWindow(true);
                string uiRes = win.RunUiSelfTestSmoke(snap);
                win.Close();
                app.Shutdown();
                return uiRes;
            });

            check("14. RamSpdScanner (DRAM IC & Die Detection)", () =>
            {
                var mods = RamSpdScanner.ScanModules(true);
                if (mods.Count == 0) return "SPD okunamadi (SMBus/PawnIO yok)";
                List<string> items = new List<string>();
                foreach (var m in mods)
                    items.Add(string.Format("Slot{0}[0x{1:X2}]: {2} {3} ({4}GB {5}) -> {6} | Step={7} | Mfg={8}",
                        m.SlotIndex, m.SmbusAddr, m.ModuleBrand, m.PartNumber, m.CapacityGb, m.DdrType, m.SummaryLine, m.SteppingHex, m.MfgDate));
                return string.Join(" || ", items.ToArray());
            });

            check("15. GameAutoProfileEngine (75+ Auto Game Profiles)", () =>
            {
                int cnt = GameAutoProfileEngine.TotalSupportedGameCount;
                int pid; string exe;
                var active = GameAutoProfileEngine.DetectRunningGame(out pid, out exe);
                return string.Format("SupportedGames={0}, RunningGame={1}", cnt, active != null ? active.DisplayName : "Yok (Hazir)");
            });

            check("16. CrashAndFeedbackTracker & AutoUpdater", () =>
            {
                var upd = AutoUpdater.CheckForUpdate();
                string issueUrl = CrashAndFeedbackTracker.BuildGitHubIssueUrl("Test", "Smoke", "OK", true, snap);
                var crashes = CrashAndFeedbackTracker.ReadRecentWindowsCrashEvents(3);
                return string.Format("Repo={0}, Latest=v{1}, IssueUrlLen={2}, WinCrashEvents={3}",
                    AutoUpdater.GetConfiguredRepo(), upd.LatestVersion, issueUrl.Length, crashes.Count);
            });

            eng.Close();
            sb.AppendLine(string.Format("=== SONUC: {0} PASS / {1} FAIL ===", passed, failed));
            string outPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "selftest_report.txt");
            File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
        }
    }
    #endregion
}
