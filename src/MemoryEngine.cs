using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using Microsoft.Win32;

namespace SistemMonitoru
{
    internal class RamDetailSnapshot
    {
        public double TotalGb;
        public double UsedGb;
        public double AvailGb;
        public double UsedPct;
        public double CommitUsedGb;
        public double CommitLimitGb;
        public double SystemCacheGb;
    }

    internal static class MemoryEngine
    {
        private const int SystemMemoryListInformation = 80;
        private const int MemoryEmptyWorkingSets = 2;
        private const int MemoryFlushModifiedList = 3;
        private const int MemoryPurgeStandbyList = 4;
        private const int MemoryPurgeLowPriorityStandbyList = 5;

        private const uint TOKEN_ADJUST_PRIVILEGES = 0x0020;
        private const uint TOKEN_QUERY = 0x0008;
        private const uint SE_PRIVILEGE_ENABLED = 0x00000002;

        [StructLayout(LayoutKind.Sequential)]
        private struct LUID { public uint LowPart; public int HighPart; }

        [StructLayout(LayoutKind.Sequential)]
        private struct TOKEN_PRIVILEGES
        {
            public uint PrivilegeCount;
            public LUID Luid;
            public uint Attributes;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PERFORMANCE_INFORMATION
        {
            public uint cb;
            public UIntPtr CommitTotal;
            public UIntPtr CommitLimit;
            public UIntPtr CommitPeak;
            public UIntPtr PhysicalTotal;
            public UIntPtr PhysicalAvailable;
            public UIntPtr SystemCache;
            public UIntPtr KernelTotal;
            public UIntPtr KernelPaged;
            public UIntPtr KernelNonpaged;
            public UIntPtr PageSize;
            public uint HandleCount;
            public uint ProcessCount;
            public uint ThreadCount;
        }

        [DllImport("ntdll.dll")]
        private static extern uint NtSetSystemInformation(int SystemInformationClass, ref int SystemInformation, int SystemInformationLength);

        [DllImport("psapi.dll", SetLastError = true)]
        private static extern bool GetPerformanceInfo(out PERFORMANCE_INFORMATION pPerformanceInformation, uint cb);

        [DllImport("psapi.dll", SetLastError = true)]
        private static extern bool EmptyWorkingSet(IntPtr hProcess);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool LookupPrivilegeValue(string lpSystemName, string lpName, out LUID lpLuid);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool AdjustTokenPrivileges(IntPtr TokenHandle, bool DisableAllPrivileges, ref TOKEN_PRIVILEGES NewState, uint BufferLength, IntPtr PreviousState, IntPtr ReturnLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        private static bool _privsEnabled = false;

        private static void EnsurePrivileges()
        {
            if (_privsEnabled) return;
            EnablePrivilege("SeProfileSingleProcessPrivilege");
            EnablePrivilege("SeIncreaseQuotaPrivilege");
            _privsEnabled = true;
        }

        private static bool EnablePrivilege(string name)
        {
            IntPtr hTok = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(Process.GetCurrentProcess().Handle, TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out hTok))
                    return false;
                LUID luid;
                if (!LookupPrivilegeValue(null, name, out luid)) return false;
                TOKEN_PRIVILEGES tp = new TOKEN_PRIVILEGES
                {
                    PrivilegeCount = 1,
                    Luid = luid,
                    Attributes = SE_PRIVILEGE_ENABLED
                };
                return AdjustTokenPrivileges(hTok, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
            }
            catch { return false; }
            finally { if (hTok != IntPtr.Zero) CloseHandle(hTok); }
        }

        public static RamDetailSnapshot GetRamDetails()
        {
            RamDetailSnapshot s = new RamDetailSnapshot();
            try
            {
                PERFORMANCE_INFORMATION pi = new PERFORMANCE_INFORMATION();
                pi.cb = (uint)Marshal.SizeOf(typeof(PERFORMANCE_INFORMATION));
                if (GetPerformanceInfo(out pi, pi.cb))
                {
                    double pageGb = (double)pi.PageSize.ToUInt64() / 1073741824.0;
                    s.TotalGb = Math.Round(pi.PhysicalTotal.ToUInt64() * pageGb, 2);
                    s.AvailGb = Math.Round(pi.PhysicalAvailable.ToUInt64() * pageGb, 2);
                    s.UsedGb = Math.Round(Math.Max(0, s.TotalGb - s.AvailGb), 2);
                    s.UsedPct = s.TotalGb > 0 ? Math.Round((s.UsedGb / s.TotalGb) * 100.0, 1) : 0;
                    s.CommitUsedGb = Math.Round(pi.CommitTotal.ToUInt64() * pageGb, 2);
                    s.CommitLimitGb = Math.Round(pi.CommitLimit.ToUInt64() * pageGb, 2);
                    s.SystemCacheGb = Math.Round(pi.SystemCache.ToUInt64() * pageGb, 2);
                }
            }
            catch { }
            return s;
        }

        public static string DeepPurgeRam(bool purgeStandby, bool flushModified, bool emptyWorkingSets)
        {
            EnsurePrivileges();
            RamDetailSnapshot before = GetRamDetails();
            List<string> steps = new List<string>();

            if (emptyWorkingSets)
            {
                int cmd = MemoryEmptyWorkingSets;
                uint st = NtSetSystemInformation(SystemMemoryListInformation, ref cmd, sizeof(int));
                int trimmed = 0;
                int myPid = Process.GetCurrentProcess().Id;
                foreach (Process pr in Process.GetProcesses())
                {
                    try
                    {
                        if (pr.Id == myPid || pr.Id <= 4) continue;
                        if (EmptyWorkingSet(pr.Handle)) trimmed++;
                    }
                    catch { }
                    finally { try { pr.Dispose(); } catch { } }
                }
                steps.Add(st == 0 ? ("Kernel WorkingSet ✓ (" + trimmed + " süreç)") : ("WorkingSet ✓ (" + trimmed + " süreç)"));
            }

            if (flushModified)
            {
                int cmd = MemoryFlushModifiedList;
                if (NtSetSystemInformation(SystemMemoryListInformation, ref cmd, sizeof(int)) == 0)
                    steps.Add("Modified List ✓");
            }

            if (purgeStandby)
            {
                int cmdLow = MemoryPurgeLowPriorityStandbyList;
                NtSetSystemInformation(SystemMemoryListInformation, ref cmdLow, sizeof(int));
                int cmd = MemoryPurgeStandbyList;
                if (NtSetSystemInformation(SystemMemoryListInformation, ref cmd, sizeof(int)) == 0)
                    steps.Add("Standby Önbellek Boşaltıldı ✓");
            }

            try { GC.Collect(); GC.WaitForPendingFinalizers(); } catch { }

            RamDetailSnapshot after = GetRamDetails();
            double freedMb = Math.Max(0, Math.Round((after.AvailGb - before.AvailGb) * 1024.0, 0));
            double cacheFreedMb = Math.Max(0, Math.Round((before.SystemCacheGb - after.SystemCacheGb) * 1024.0, 0));

            string gain = freedMb >= 1024
                ? string.Format("+{0:0.00} GB RAM açıldı", freedMb / 1024.0)
                : (freedMb > 5 ? string.Format("+{0:0} MB RAM açıldı", freedMb) : (cacheFreedMb > 5 ? string.Format("+{0:0} MB önbellek temizlendi", cacheFreedMb) : "Bellek optimize edildi"));

            return gain + "  •  " + string.Join(" | ", steps.ToArray());
        }

        public static string FixWindowsRamManagement(bool disableMemCompression, bool stopSysMain, bool optimizeKernelPaging)
        {
            List<string> done = new List<string>();
            if (disableMemCompression)
            {
                RunPs("Disable-MMAgent -MemoryCompression -ErrorAction SilentlyContinue");
                done.Add("Memory Compression Kapatıldı");
            }
            if (stopSysMain)
            {
                try
                {
                    using (ServiceController sc = new ServiceController("SysMain"))
                    {
                        if (sc.Status == ServiceControllerStatus.Running)
                        {
                            sc.Stop();
                            sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(3));
                        }
                    }
                    RunPs("Set-Service -Name SysMain -StartupType Disabled -ErrorAction SilentlyContinue");
                    done.Add("SysMain (Superfetch) Devre Dışı");
                }
                catch { }
            }
            if (optimizeKernelPaging)
            {
                try
                {
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", true))
                    {
                        if (k != null)
                        {
                            k.SetValue("DisablePagingExecutive", 1, RegistryValueKind.DWord);
                            k.SetValue("LargeSystemCache", 0, RegistryValueKind.DWord);
                            k.SetValue("ClearPageFileAtShutdown", 0, RegistryValueKind.DWord);
                            k.SetValue("IoPageLockLimit", 0, RegistryValueKind.DWord);
                            done.Add("Kernel Paging & Cache Optimize Edildi");
                        }
                    }
                }
                catch { }
            }
            string purge = DeepPurgeRam(true, true, true);
            return "✓ Windows RAM Yönetimi Düzenlendi: " + string.Join(" • ", done.ToArray()) + "\n" + purge;
        }

        public static string RestoreWindowsRamDefaults()
        {
            try
            {
                RunPs("Enable-MMAgent -MemoryCompression -ErrorAction SilentlyContinue");
                RunPs("Set-Service -Name SysMain -StartupType Automatic -ErrorAction SilentlyContinue; Start-Service -Name SysMain -ErrorAction SilentlyContinue");
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", true))
                {
                    if (k != null)
                    {
                        k.SetValue("DisablePagingExecutive", 0, RegistryValueKind.DWord);
                        k.SetValue("LargeSystemCache", 0, RegistryValueKind.DWord);
                    }
                }
                return "✓ Windows RAM ayarları varsayılan haline döndürüldü.";
            }
            catch (Exception ex) { return "Geri alma hatası: " + ex.Message; }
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
