using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace SistemMonitoru
{
    internal class AppLimitRule
    {
        public string ProcessName;
        public string ExePath;
        public int CpuCapPct;       // 0 = unlimited, 5..95 = hard cap via JobObject
        public int RamCapMb;        // 0 = unlimited, >=64 = hard working set cap
        public int NetCapKbps;      // 0 = unlimited, >0 = Windows QoS ThrottleRate
        public string GpuMode;      // "Varsayılan", "Güç Tasarrufu (iGPU / Düşük)", "Yüksek Performans (dGPU)"
        public bool EcoMode;        // Windows EcoQoS Efficiency Mode
        public IntPtr JobHandle;
    }

    internal class RunningAppItem
    {
        public int Pid;
        public string Name;
        public string ExePath;
        public double RamMb;
        public string Priority;
    }

    internal static class AppLimiter
    {
        private const uint PROCESS_SET_QUOTA = 0x0100;
        private const uint PROCESS_SET_INFORMATION = 0x0200;
        private const uint PROCESS_QUERY_INFORMATION = 0x0400;
        private const uint QUOTA_LIMITS_HARDWS_MAX_ENABLE = 0x00000004;
        private const uint QUOTA_LIMITS_HARDWS_MAX_DISABLE = 0x00000008;

        private const int JobObjectCpuRateControlInformation = 15;
        private const uint JOB_OBJECT_CPU_RATE_CONTROL_ENABLE = 0x1;
        private const uint JOB_OBJECT_CPU_RATE_CONTROL_HARD_CAP = 0x4;

        private const int ProcessPowerThrottling = 4;
        private const uint PROCESS_POWER_THROTTLING_CURRENT_VERSION = 1;
        private const uint PROCESS_POWER_THROTTLING_EXECUTION_SPEED = 0x1;

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_CPU_RATE_CONTROL_INFORMATION
        {
            public uint ControlFlags;
            public uint CpuRate; // 1..10000 (100 = 1%, 5000 = 50%)
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_POWER_THROTTLING_STATE
        {
            public uint Version;
            public uint ControlMask;
            public uint StateMask;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetProcessWorkingSetSizeEx(IntPtr hProcess, IntPtr dwMinimumWorkingSetSize, IntPtr dwMaximumWorkingSetSize, uint Flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetInformationJobObject(IntPtr hJob, int JobObjectInfoClass, IntPtr lpJobObjectInfo, uint cbJobObjectInfoLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetProcessInformation(IntPtr hProcess, int ProcessInformationClass, ref PROCESS_POWER_THROTTLING_STATE ProcessInformation, int ProcessInformationSize);

        [DllImport("psapi.dll", SetLastError = true)]
        private static extern bool EmptyWorkingSet(IntPtr hProcess);

        public static readonly Dictionary<string, AppLimitRule> ActiveRules = new Dictionary<string, AppLimitRule>(StringComparer.OrdinalIgnoreCase);

        public static List<RunningAppItem> GetRunningApps()
        {
            Dictionary<string, RunningAppItem> grouped = new Dictionary<string, RunningAppItem>(StringComparer.OrdinalIgnoreCase);
            int myPid = Process.GetCurrentProcess().Id;
            try
            {
                foreach (Process p in Process.GetProcesses())
                {
                    try
                    {
                        if (p.Id <= 4 || p.Id == myPid) continue;
                        double mb = Math.Round(p.WorkingSet64 / 1048576.0, 1);
                        if (mb < 15) continue;
                        string name = p.ProcessName;
                        string exePath = "";
                        try { exePath = p.MainModule.FileName; } catch { }
                        string prio = "Normal";
                        try { prio = p.PriorityClass.ToString(); } catch { }

                        RunningAppItem existing;
                        if (grouped.TryGetValue(name, out existing))
                        {
                            existing.RamMb = Math.Round(existing.RamMb + mb, 1);
                            if (string.IsNullOrEmpty(existing.ExePath) && !string.IsNullOrEmpty(exePath)) existing.ExePath = exePath;
                        }
                        else
                        {
                            grouped[name] = new RunningAppItem { Pid = p.Id, Name = name, ExePath = exePath, RamMb = mb, Priority = prio };
                        }
                    }
                    catch { }
                    finally { try { p.Dispose(); } catch { } }
                }
            }
            catch { }
            return grouped.Values.OrderByDescending(x => x.RamMb).Take(35).ToList();
        }

        public static string ApplyLimits(string procName, string exePath, int cpuCapPct, int ramCapMb, int netCapKbps, string gpuMode, bool ecoMode, int coreCountLimit)
        {
            if (string.IsNullOrWhiteSpace(procName)) return "Önce bir uygulama seç!";
            List<string> applied = new List<string>();
            Process[] procs = Process.GetProcessesByName(procName);
            int affected = 0;

            // Remove old job if exists
            AppLimitRule oldRule;
            if (ActiveRules.TryGetValue(procName, out oldRule) && oldRule.JobHandle != IntPtr.Zero)
            {
                try { CloseHandle(oldRule.JobHandle); } catch { }
                oldRule.JobHandle = IntPtr.Zero;
            }

            IntPtr job = IntPtr.Zero;
            if (cpuCapPct >= 5 && cpuCapPct <= 95)
            {
                job = CreateJobObject(IntPtr.Zero, null);
                if (job != IntPtr.Zero)
                {
                    JOBOBJECT_CPU_RATE_CONTROL_INFORMATION info = new JOBOBJECT_CPU_RATE_CONTROL_INFORMATION
                    {
                        ControlFlags = JOB_OBJECT_CPU_RATE_CONTROL_ENABLE | JOB_OBJECT_CPU_RATE_CONTROL_HARD_CAP,
                        CpuRate = (uint)(cpuCapPct * 100)
                    };
                    IntPtr ptr = Marshal.AllocHGlobal(Marshal.SizeOf(info));
                    try
                    {
                        Marshal.StructureToPtr(info, ptr, false);
                        SetInformationJobObject(job, JobObjectCpuRateControlInformation, ptr, (uint)Marshal.SizeOf(info));
                    }
                    finally { Marshal.FreeHGlobal(ptr); }
                }
            }

            int totalCores = Environment.ProcessorCount;
            long affMask = 0;
            if (coreCountLimit > 0 && coreCountLimit < totalCores)
            {
                // Pin limited background apps to the LAST N cores so game threads on Core 0..N stay clean!
                for (int c = totalCores - coreCountLimit; c < totalCores; c++)
                    affMask |= (1L << c);
            }

            foreach (Process p in procs)
            {
                try
                {
                    if (string.IsNullOrEmpty(exePath))
                    {
                        try { exePath = p.MainModule.FileName; } catch { }
                    }

                    IntPtr hProc = OpenProcess(PROCESS_SET_QUOTA | PROCESS_SET_INFORMATION | PROCESS_QUERY_INFORMATION, false, p.Id);
                    if (hProc != IntPtr.Zero)
                    {
                        try
                        {
                            // 1) CPU % Hard Cap (Job Object)
                            if (job != IntPtr.Zero)
                                AssignProcessToJobObject(job, hProc);

                            // 2) RAM Hard Working Set Cap (MB)
                            if (ramCapMb >= 64)
                            {
                                EmptyWorkingSet(hProc);
                                long maxBytes = (long)ramCapMb * 1048576L;
                                long minBytes = Math.Max(4L * 1048576L, maxBytes / 8);
                                SetProcessWorkingSetSizeEx(hProc, new IntPtr(minBytes), new IntPtr(maxBytes), QUOTA_LIMITS_HARDWS_MAX_ENABLE);
                            }

                            // 3) Windows EcoQoS Efficiency Mode (Lowers CPU/GPU power & heat)
                            PROCESS_POWER_THROTTLING_STATE pts = new PROCESS_POWER_THROTTLING_STATE
                            {
                                Version = PROCESS_POWER_THROTTLING_CURRENT_VERSION,
                                ControlMask = PROCESS_POWER_THROTTLING_EXECUTION_SPEED,
                                StateMask = ecoMode ? PROCESS_POWER_THROTTLING_EXECUTION_SPEED : 0
                            };
                            SetProcessInformation(hProc, ProcessPowerThrottling, ref pts, Marshal.SizeOf(pts));
                        }
                        finally { CloseHandle(hProc); }
                    }

                    // 4) CPU Core Affinity & Low Priority if Eco/CPU capped
                    if (affMask > 0)
                    {
                        try { p.ProcessorAffinity = new IntPtr(affMask); } catch { }
                    }
                    if (ecoMode || (cpuCapPct > 0 && cpuCapPct <= 35))
                    {
                        try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                    }
                    affected++;
                }
                catch { }
                finally { try { p.Dispose(); } catch { } }
            }

            if (cpuCapPct >= 5 && cpuCapPct <= 95) applied.Add("CPU <= %" + cpuCapPct);
            if (coreCountLimit > 0 && coreCountLimit < totalCores) applied.Add("Çekirdek: Son " + coreCountLimit);
            if (ramCapMb >= 64) applied.Add("RAM <= " + ramCapMb + " MB");
            if (ecoMode) applied.Add("EcoQoS Aktif");

            // 5) Internet Bandwidth Limit via Windows Policy-Based QoS (Real ThrottleRate!)
            string policyName = "KP_Limit_" + procName;
            string exeName = procName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? procName : (procName + ".exe");
            if (netCapKbps > 0)
            {
                long bitsPerSec = (long)netCapKbps * 8000L;
                RunPs("Remove-NetQosPolicy -Name '" + policyName + "' -Confirm:$false -ErrorAction SilentlyContinue; " +
                      "New-NetQosPolicy -Name '" + policyName + "' -AppPathNameMatchCondition '" + exeName + "' -ThrottleRateActionBitsPerSecond " + bitsPerSec + " -ErrorAction SilentlyContinue");
                applied.Add("İnternet <= " + (netCapKbps >= 1000 ? string.Format("{0:0.0} MB/s", netCapKbps / 1000.0) : (netCapKbps + " KB/s")));
            }
            else
            {
                RunPs("Remove-NetQosPolicy -Name '" + policyName + "' -Confirm:$false -ErrorAction SilentlyContinue");
            }

            // 6) GPU Preference (Power Saving / Integrated GPU vs High Performance dGPU)
            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath) && !string.IsNullOrEmpty(gpuMode))
            {
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences"))
                    {
                        if (k != null)
                        {
                            if (gpuMode.StartsWith("Güç"))
                            {
                                k.SetValue(exePath, "GpuPreference=1;", RegistryValueKind.String);
                                applied.Add("GPU: Güç Tasarrufu (iGPU)");
                            }
                            else if (gpuMode.StartsWith("Yüksek"))
                            {
                                k.SetValue(exePath, "GpuPreference=2;", RegistryValueKind.String);
                                applied.Add("GPU: Yüksek Performans (dGPU)");
                            }
                            else
                            {
                                k.DeleteValue(exePath, false);
                            }
                        }
                    }
                }
                catch { }
            }

            ActiveRules[procName] = new AppLimitRule
            {
                ProcessName = procName,
                ExePath = exePath,
                CpuCapPct = cpuCapPct,
                RamCapMb = ramCapMb,
                NetCapKbps = netCapKbps,
                GpuMode = gpuMode,
                EcoMode = ecoMode,
                JobHandle = job
            };

            return string.Format("✓ {0} ({1} işlem): {2}", procName, affected, applied.Count > 0 ? string.Join(" • ", applied.ToArray()) : "Sınır yok");
        }

        public static string RemoveLimit(string procName)
        {
            if (string.IsNullOrEmpty(procName)) return "";
            AppLimitRule rule;
            string exePath = "";
            if (ActiveRules.TryGetValue(procName, out rule))
            {
                exePath = rule.ExePath;
                if (rule.JobHandle != IntPtr.Zero)
                {
                    try { CloseHandle(rule.JobHandle); } catch { }
                }
                ActiveRules.Remove(procName);
            }

            // Reset process working set, affinity, priority & EcoQoS
            int totalCores = Environment.ProcessorCount;
            long allMask = totalCores >= 64 ? -1L : ((1L << totalCores) - 1L);
            foreach (Process p in Process.GetProcessesByName(procName))
            {
                try
                {
                    IntPtr hProc = OpenProcess(PROCESS_SET_QUOTA | PROCESS_SET_INFORMATION | PROCESS_QUERY_INFORMATION, false, p.Id);
                    if (hProc != IntPtr.Zero)
                    {
                        try
                        {
                            SetProcessWorkingSetSizeEx(hProc, new IntPtr(-1), new IntPtr(-1), QUOTA_LIMITS_HARDWS_MAX_DISABLE);
                            PROCESS_POWER_THROTTLING_STATE pts = new PROCESS_POWER_THROTTLING_STATE
                            {
                                Version = PROCESS_POWER_THROTTLING_CURRENT_VERSION,
                                ControlMask = PROCESS_POWER_THROTTLING_EXECUTION_SPEED,
                                StateMask = 0
                            };
                            SetProcessInformation(hProc, ProcessPowerThrottling, ref pts, Marshal.SizeOf(pts));
                        }
                        finally { CloseHandle(hProc); }
                    }
                    try { p.ProcessorAffinity = new IntPtr(allMask); } catch { }
                    try { p.PriorityClass = ProcessPriorityClass.Normal; } catch { }
                }
                catch { }
                finally { try { p.Dispose(); } catch { } }
            }

            // Remove QoS Internet Limit
            RunPs("Remove-NetQosPolicy -Name 'KP_Limit_" + procName + "' -Confirm:$false -ErrorAction SilentlyContinue");

            // Reset GPU Preference
            if (!string.IsNullOrEmpty(exePath))
            {
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences", true))
                        if (k != null) k.DeleteValue(exePath, false);
                }
                catch { }
            }

            return "✓ " + procName + " için tüm kaynak sınırları kaldırıldı.";
        }

        public static string RemoveAllLimits()
        {
            List<string> keys = ActiveRules.Keys.ToList();
            foreach (string k in keys) RemoveLimit(k);
            return "✓ Tüm uygulama sınırlamaları temizlendi.";
        }

        private static void RunPs(string cmd)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + cmd + "\"")
                {
                    UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
                };
                using (Process p = Process.Start(psi)) { if (p != null) p.WaitForExit(6000); }
            }
            catch { }
        }
    }
}
