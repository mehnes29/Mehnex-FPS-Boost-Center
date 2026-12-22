using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace SistemMonitoru
{
    internal class NetLiveStats
    {
        public string AdapterName = "Ağ Adaptörü";
        public string LocalIp = "-";
        public string Gateway = "-";
        public string DnsList = "-";
        public double DownMbps = 0;
        public double UpMbps = 0;
        public long LinkSpeedMbps = 0;
        public int ActiveTcpCount = 0;
    }

    internal class TopProcessInfo
    {
        public int Pid;
        public string Name;
        public double MemoryMb;
        public int Threads;
        public string Priority;
    }

    internal class DiskDriveInfo
    {
        public string Name;
        public string Label;
        public string Format;
        public double TotalGb;
        public double UsedGb;
        public double FreeGb;
        public double UsedPct;
    }

    internal class LargeFileEntry
    {
        public string FullPath;
        public string FileName;
        public double SizeMb;
    }

    internal static class SystemInsight
    {
        private static long _lastRecvBytes = -1;
        private static long _lastSentBytes = -1;
        private static long _lastTickMs = 0;

        public static NetLiveStats SampleNetwork()
        {
            NetLiveStats stats = new NetLiveStats();
            try
            {
                long totalRecv = 0;
                long totalSent = 0;
                NetworkInterface primary = null;

                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                    IPv4InterfaceStatistics s4 = ni.GetIPv4Statistics();
                    totalRecv += s4.BytesReceived;
                    totalSent += s4.BytesSent;

                    IPInterfaceProperties props = ni.GetIPProperties();
                    bool hasGw = props.GatewayAddresses != null && props.GatewayAddresses.Count > 0;
                    if (primary == null || (hasGw && primary.GetIPProperties().GatewayAddresses.Count == 0))
                    {
                        primary = ni;
                    }
                }

                long nowMs = Environment.TickCount & 0x7FFFFFFF;
                if (_lastRecvBytes >= 0 && _lastTickMs > 0)
                {
                    double dtSec = (nowMs - _lastTickMs) / 1000.0;
                    if (dtSec > 0.1 && dtSec < 30.0)
                    {
                        long dRecv = Math.Max(0, totalRecv - _lastRecvBytes);
                        long dSent = Math.Max(0, totalSent - _lastSentBytes);
                        stats.DownMbps = Math.Round((dRecv * 8.0) / (dtSec * 1000000.0), 2);
                        stats.UpMbps = Math.Round((dSent * 8.0) / (dtSec * 1000000.0), 2);
                    }
                }
                _lastRecvBytes = totalRecv;
                _lastSentBytes = totalSent;
                _lastTickMs = nowMs;

                if (primary != null)
                {
                    stats.AdapterName = primary.Name + " (" + primary.Description + ")";
                    stats.LinkSpeedMbps = primary.Speed > 0 ? (primary.Speed / 1000000) : 0;
                    IPInterfaceProperties ipProps = primary.GetIPProperties();
                    foreach (UnicastIPAddressInformation ua in ipProps.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            stats.LocalIp = ua.Address.ToString();
                            break;
                        }
                    }
                    foreach (GatewayIPAddressInformation gw in ipProps.GatewayAddresses)
                    {
                        if (gw.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            stats.Gateway = gw.Address.ToString();
                            break;
                        }
                    }
                    List<string> dns = new List<string>();
                    foreach (var d in ipProps.DnsAddresses)
                    {
                        if (d.AddressFamily == AddressFamily.InterNetwork) dns.Add(d.ToString());
                    }
                    if (dns.Count > 0) stats.DnsList = string.Join(", ", dns.ToArray());
                }

                try
                {
                    stats.ActiveTcpCount = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections().Length;
                }
                catch { }
            }
            catch { }
            return stats;
        }

        public static List<TopProcessInfo> GetTopMemoryProcesses(int maxCount)
        {
            List<TopProcessInfo> list = new List<TopProcessInfo>();
            try
            {
                Process[] all = Process.GetProcesses();
                foreach (Process p in all)
                {
                    try
                    {
                        if (p.Id <= 4) continue;
                        double mb = Math.Round(p.WorkingSet64 / 1048576.0, 1);
                        if (mb < 10) continue;
                        string prio = "Normal";
                        try { prio = p.PriorityClass.ToString(); } catch { }
                        list.Add(new TopProcessInfo
                        {
                            Pid = p.Id,
                            Name = p.ProcessName,
                            MemoryMb = mb,
                            Threads = p.Threads.Count,
                            Priority = prio
                        });
                    }
                    catch { }
                    finally { try { p.Dispose(); } catch { } }
                }
            }
            catch { }
            return list.OrderByDescending(x => x.MemoryMb).Take(maxCount).ToList();
        }

        public static string KillProcessById(int pid, string name)
        {
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    p.Kill();
                }
                return name + " (PID " + pid + ") sonlandırıldı ✓";
            }
            catch (Exception ex) { return "Sonlandırılamadı: " + ex.Message; }
        }

        public static string BoostProcessPriority(int pid, string name)
        {
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    p.PriorityClass = ProcessPriorityClass.High;
                }
                return name + " Yüksek Öncelik (High) yapıldı ✓";
            }
            catch (Exception ex) { return "Öncelik değiştirilemedi: " + ex.Message; }
        }

        public static List<DiskDriveInfo> GetDrives()
        {
            List<DiskDriveInfo> list = new List<DiskDriveInfo>();
            try
            {
                foreach (DriveInfo di in DriveInfo.GetDrives())
                {
                    if (!di.IsReady || di.TotalSize <= 0) continue;
                    double total = Math.Round(di.TotalSize / 1073741824.0, 1);
                    double free = Math.Round(di.AvailableFreeSpace / 1073741824.0, 1);
                    double used = Math.Round(total - free, 1);
                    double pct = Math.Round((used / Math.Max(0.1, total)) * 100.0, 1);
                    list.Add(new DiskDriveInfo
                    {
                        Name = di.Name,
                        Label = string.IsNullOrEmpty(di.VolumeLabel) ? "Yerel Disk" : di.VolumeLabel,
                        Format = di.DriveFormat,
                        TotalGb = total,
                        UsedGb = used,
                        FreeGb = free,
                        UsedPct = pct
                    });
                }
            }
            catch { }
            return list;
        }

        public static List<LargeFileEntry> FindLargeFiles(string rootDir, int minMb, int maxResults)
        {
            List<LargeFileEntry> found = new List<LargeFileEntry>();
            if (string.IsNullOrEmpty(rootDir) || !Directory.Exists(rootDir)) return found;
            long minBytes = (long)minMb * 1048576L;
            Stack<string> dirs = new Stack<string>();
            dirs.Push(rootDir);
            int scannedDirs = 0;

            while (dirs.Count > 0 && scannedDirs < 4000)
            {
                string cur = dirs.Pop();
                scannedDirs++;
                try
                {
                    string[] files = Directory.GetFiles(cur);
                    foreach (string f in files)
                    {
                        try
                        {
                            FileInfo fi = new FileInfo(f);
                            if (fi.Length >= minBytes)
                            {
                                found.Add(new LargeFileEntry
                                {
                                    FullPath = f,
                                    FileName = fi.Name,
                                    SizeMb = Math.Round(fi.Length / 1048576.0, 1)
                                });
                            }
                        }
                        catch { }
                    }
                }
                catch { }

                try
                {
                    foreach (string sub in Directory.GetDirectories(cur))
                    {
                        string low = sub.ToLowerInvariant();
                        if (low.EndsWith("\\windows") || low.EndsWith("\\$recycle.bin") || low.EndsWith("\\system volume information")) continue;
                        dirs.Push(sub);
                    }
                }
                catch { }
            }

            return found.OrderByDescending(x => x.SizeMb).Take(maxResults).ToList();
        }

        public static string FlushDnsAndRenew()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = "/c ipconfig /flushdns && netsh winsock reset catalog",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (Process p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(5000);
                }
                return "DNS önbelleği temizlendi ve Winsock kataloğu yenilendi ✓";
            }
            catch (Exception ex) { return "Ağ yenileme hatası: " + ex.Message; }
        }
    }
}
