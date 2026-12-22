using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;

namespace SistemMonitoru
{
    internal class DeviceDriverInfo
    {
        public string Name;
        public string Category;
        public string Manufacturer;
        public string DriverVersion;
        public string DriverDate;
        public int ErrorCode;
        public string StatusText;
        public bool HasProblem;
        public bool IsOld;
    }

    internal class DriverUpdateItem
    {
        public string Title;
        public string Description;
        public string WingetId;
        public bool IsWindowsUpdate;
        public object ComUpdateObj;
    }

    internal class FullDriverReport
    {
        public List<DeviceDriverInfo> ProblemDevices = new List<DeviceDriverInfo>();
        public List<DeviceDriverInfo> ConnectedDevices = new List<DeviceDriverInfo>();
        public List<DriverUpdateItem> RecommendedApps = new List<DriverUpdateItem>();
        public int TotalScanned = 0;
        public int OutdatedCount = 0;
    }

    internal static class DriverScanner
    {
        public static FullDriverReport ScanHardwareAndDrivers()
        {
            FullDriverReport rep = new FullDriverReport();
            Dictionary<string, ManagementObject> driverMap = new Dictionary<string, ManagementObject>(StringComparer.OrdinalIgnoreCase);

            try
            {
                using (ManagementObjectSearcher ds = new ManagementObjectSearcher("SELECT DeviceID, DeviceName, DriverVersion, DriverDate, Manufacturer, DeviceClass FROM Win32_PnPSignedDriver"))
                {
                    foreach (ManagementObject o in ds.Get())
                    {
                        string id = o["DeviceID"] != null ? o["DeviceID"].ToString() : "";
                        if (!string.IsNullOrEmpty(id) && !driverMap.ContainsKey(id))
                            driverMap[id] = o;
                    }
                }
            }
            catch { }

            HashSet<string> brandTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Check exact Motherboard & GPU vendors first (NO loose substring matching like "rog"!)
            try
            {
                using (ManagementObjectSearcher mb = new ManagementObjectSearcher("SELECT Manufacturer, Product FROM Win32_BaseBoard"))
                {
                    foreach (ManagementObject o in mb.Get())
                    {
                        string m = ((o["Manufacturer"] ?? "") + " " + (o["Product"] ?? "")).ToLowerInvariant();
                        if (m.Contains("asustek") || m.Contains("asus ")) brandTags.Add("asus");
                        if (m.Contains("micro-star") || m.StartsWith("msi ") || m.Contains(" msi ")) brandTags.Add("msi");
                    }
                }
                using (ManagementObjectSearcher gpu = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController"))
                {
                    foreach (ManagementObject o in gpu.Get())
                    {
                        string g = (o["Name"] ?? "").ToString().ToLowerInvariant();
                        if (g.Contains("nvidia")) brandTags.Add("nvidia");
                        if (g.Contains("radeon") || g.Contains("amd")) brandTags.Add("amd");
                        if (g.Contains("intel(r)")) brandTags.Add("intel_gpu");
                    }
                }
            }
            catch { }

            Action<string> tagPeripheralBrands = (txt) =>
            {
                if (string.IsNullOrEmpty(txt)) return;
                string l = txt.ToLowerInvariant();
                if (l.Contains("logitech") || l.Contains("vid_046d")) brandTags.Add("logitech");
                if (l.Contains("razer") || l.Contains("vid_1532")) brandTags.Add("razer");
                if (l.Contains("steelseries") || l.Contains("vid_1038")) brandTags.Add("steelseries");
                if (l.Contains("corsair") || l.Contains("vid_1b1c")) brandTags.Add("corsair");
                if (l.Contains("hyperx") || l.Contains("vid_03f0&pid_0995") || l.Contains("vid_03f0&pid_0795") || l.Contains("vid_0951")) brandTags.Add("hyperx");
                if (l.Contains("vid_0b05") || l.Contains("asus rog")) brandTags.Add("asus");
                if (l.Contains("glorious")) brandTags.Add("glorious");
                if (l.Contains("wooting")) brandTags.Add("wooting");
                if (l.Contains("jbl quantum")) brandTags.Add("jbl");
                if (l.Contains("elgato")) brandTags.Add("elgato");
                if (l.Contains("epos") || l.Contains("sennheiser")) brandTags.Add("epos");
            };

            // Scan ALL connected HID & Audio peripherals so we get REAL model names
            try
            {
                int dummyHz; string dummyNm;
                var periphs = UniversalBatteryScanner.ScanAll(out dummyHz, out dummyNm);
                foreach (var p in periphs)
                {
                    tagPeripheralBrands(p.Name + " " + p.Type);
                    if (!seenNames.Contains(p.Name))
                    {
                        seenNames.Add(p.Name);
                        rep.ConnectedDevices.Add(new DeviceDriverInfo
                        {
                            Name = p.Name, Category = p.Type, Manufacturer = "",
                            DriverVersion = p.Percent >= 0 ? ("Pil %" + p.Percent) : "USB/Kablosuz",
                            DriverDate = "-", ErrorCode = 0, HasProblem = false, IsOld = false,
                            StatusText = p.Online ? "Bağlı ✓" : "Kapalı"
                        });
                    }
                }
            }
            catch { }

            try
            {
                using (ManagementObjectSearcher es = new ManagementObjectSearcher("SELECT Name, DeviceID, PNPClass, Manufacturer, ConfigManagerErrorCode, Status FROM Win32_PnPEntity"))
                {
                    foreach (ManagementObject o in es.Get())
                    {
                        rep.TotalScanned++;
                        string name = o["Name"] != null ? o["Name"].ToString().Trim() : "Bilinmeyen Aygıt";
                        string devId = o["DeviceID"] != null ? o["DeviceID"].ToString() : "";
                        string cls = o["PNPClass"] != null ? o["PNPClass"].ToString() : "Diğer";
                        string mfg = o["Manufacturer"] != null ? o["Manufacturer"].ToString() : "";
                        int err = o["ConfigManagerErrorCode"] != null ? Convert.ToInt32(o["ConfigManagerErrorCode"]) : 0;

                        string lowAll = (name + " " + mfg + " " + devId).ToLowerInvariant();
                        tagPeripheralBrands(lowAll);
                        if (lowAll.Contains("intel(r) wi-fi") || lowAll.Contains("intel(r) ethernet") || lowAll.Contains("intel(r) wireless")) brandTags.Add("intel_net");

                        string ver = "-";
                        string dtStr = "-";
                        bool isOld = false;
                        ManagementObject drv;
                        if (driverMap.TryGetValue(devId, out drv))
                        {
                            if (drv["DriverVersion"] != null) ver = drv["DriverVersion"].ToString();
                            if (drv["DriverDate"] != null)
                            {
                                string rawD = drv["DriverDate"].ToString();
                                if (rawD.Length >= 8)
                                {
                                    dtStr = rawD.Substring(6, 2) + "." + rawD.Substring(4, 2) + "." + rawD.Substring(0, 4);
                                    int yr;
                                    if (int.TryParse(rawD.Substring(0, 4), out yr) && yr > 1990 && yr <= DateTime.Now.Year - 3)
                                        isOld = true;
                                }
                            }
                        }

                        if (err != 0)
                        {
                            rep.ProblemDevices.Add(new DeviceDriverInfo
                            {
                                Name = name, Category = cls, Manufacturer = mfg,
                                DriverVersion = ver, DriverDate = dtStr, ErrorCode = err,
                                HasProblem = true,
                                StatusText = err == 28 ? "Sürücü Eksik (Kod 28)" : (err == 1 ? "Yapılandırılmamış (Kod 1)" : ("Hata Kodu " + err))
                            });
                            continue;
                        }

                        bool interesting = cls.Equals("Display", StringComparison.OrdinalIgnoreCase)
                            || cls.Equals("MEDIA", StringComparison.OrdinalIgnoreCase)
                            || cls.Equals("Net", StringComparison.OrdinalIgnoreCase)
                            || cls.Equals("Bluetooth", StringComparison.OrdinalIgnoreCase)
                            || cls.Equals("DiskDrive", StringComparison.OrdinalIgnoreCase);

                        if (!interesting) continue;
                        if (lowAll.Contains("wan miniport") || lowAll.Contains("root hub") || lowAll.Contains("avrcp") || lowAll.Contains("microsoft kernel") || lowAll.Contains("virtual"))
                            continue;
                        if (seenNames.Contains(name)) continue;
                        seenNames.Add(name);

                        if (isOld) rep.OutdatedCount++;
                        rep.ConnectedDevices.Add(new DeviceDriverInfo
                        {
                            Name = name, Category = cls, Manufacturer = mfg,
                            DriverVersion = ver, DriverDate = dtStr, ErrorCode = 0,
                            HasProblem = false, IsOld = isOld,
                            StatusText = isOld ? ("Eski (" + dtStr + ")") : "Güncel ✓"
                        });
                    }
                }
            }
            catch { }

            // Build ACCURATE Brand-Specific Recommendations (ONLY brands actually present on THIS PC!)
            if (brandTags.Contains("nvidia"))
                rep.RecommendedApps.Add(new DriverUpdateItem { Title = "NVIDIA App (Ekran Kartı Sürücüsü)", Description = "NVIDIA GPU algılandı — en güncel Game Ready sürücüleri", WingetId = "Nvidia.NVIDIAApp" });
            if (brandTags.Contains("intel_gpu") || brandTags.Contains("intel_net"))
                rep.RecommendedApps.Add(new DriverUpdateItem { Title = "Intel Driver & Support Assistant", Description = "Intel donanım algılandı — Chipset, Wi-Fi & Bluetooth sürücüleri", WingetId = "Intel.IntelDriverAndSupportAssistant" });
            if (brandTags.Contains("logitech"))
                rep.RecommendedApps.Add(new DriverUpdateItem { Title = "Logitech G HUB", Description = "Logitech aygıt algılandı — DPI, RGB, EQ ve pil", WingetId = "Logitech.GHUB" });
            if (brandTags.Contains("razer"))
                rep.RecommendedApps.Add(new DriverUpdateItem { Title = "Razer Synapse", Description = "Razer aygıt algılandı — Chroma RGB, DPI ve Ses", WingetId = "RazerInc.RazerInstaller" });
            if (brandTags.Contains("steelseries"))
                rep.RecommendedApps.Add(new DriverUpdateItem { Title = "SteelSeries GG", Description = "SteelSeries aygıt algılandı — Sonar EQ ve sürücü", WingetId = "SteelSeries.GG" });
            if (brandTags.Contains("corsair"))
                rep.RecommendedApps.Add(new DriverUpdateItem { Title = "Corsair iCUE", Description = "Corsair aygıt algılandı — RGB, fan, EQ ve pil", WingetId = "Corsair.iCUE.5" });
            if (brandTags.Contains("hyperx"))
                rep.RecommendedApps.Add(new DriverUpdateItem { Title = "HyperX NGENUITY", Description = "HyperX kulaklık/aygıt algılandı — resmi sürücü ve EQ", WingetId = "9NBLGGH53240" });
            if (brandTags.Contains("asus"))
                rep.RecommendedApps.Add(new DriverUpdateItem { Title = "ASUS Armoury Crate", Description = "ASUS donanım algılandı — sürücü, fan ve Aura Sync", WingetId = "ASUS.ArmouryCrate" });
            if (brandTags.Contains("glorious"))
                rep.RecommendedApps.Add(new DriverUpdateItem { Title = "Glorious CORE", Description = "Glorious aygıt algılandı — DPI, debounce ve RGB", WingetId = "Glorious.Core" });
            if (brandTags.Contains("wooting"))
                rep.RecommendedApps.Add(new DriverUpdateItem { Title = "Wootility (Wooting Klavye)", Description = "Wooting klavye algılandı — Rapid Trigger ve RGB", WingetId = "Wooting.Wootility" });
            if (brandTags.Contains("jbl"))
                rep.RecommendedApps.Add(new DriverUpdateItem { Title = "JBL QuantumENGINE", Description = "JBL kulaklık algılandı — Surround ses ve EQ", WingetId = "Harman.JBLQuantumENGINE" });
            if (brandTags.Contains("elgato"))
                rep.RecommendedApps.Add(new DriverUpdateItem { Title = "Elgato Control Center", Description = "Elgato cihazı algılandı", WingetId = "Elgato.ControlCenter" });
            if (brandTags.Contains("epos"))
                rep.RecommendedApps.Add(new DriverUpdateItem { Title = "EPOS Gaming Suite", Description = "EPOS / Sennheiser kulaklık algılandı — 7.1 ve EQ", WingetId = "EPOS.GamingSuite" });

            rep.RecommendedApps.Add(new DriverUpdateItem { Title = "Equalizer APO (Evrensel Kulaklık EQ)", Description = "Tüm kulaklıklar (USB, 2.4GHz, Bluetooth) için canlı 10-bant EQ", WingetId = "jthedering.EqualizerAPO" });
            rep.RecommendedApps.Add(new DriverUpdateItem { Title = "Microsoft Visual C++ 2015–2022 (x64 Oyun Bileşeni)", Description = "Oyunların eksiksiz ve hatasız çalışması için resmi C++ çalışma zamanı", WingetId = "Microsoft.VCRedist.2015+.x64" });
            rep.RecommendedApps.Add(new DriverUpdateItem { Title = "DirectX Oyun Bileşenleri (Runtime)", Description = "Eski ve yeni tüm oyunlar için resmi Microsoft DirectX kütüphaneleri", WingetId = "Microsoft.DirectX" });

            return rep;
        }

        public static List<DriverUpdateItem> SearchWindowsDriverUpdates(Action<string> onProgress)
        {
            List<DriverUpdateItem> list = new List<DriverUpdateItem>();
            try
            {
                if (onProgress != null) onProgress("PnP donanımları yenileniyor ve Windows Update sürücü kataloğu taranıyor...");
                try { Process p = Process.Start(new ProcessStartInfo("pnputil.exe", "/scan-devices") { UseShellExecute = false, CreateNoWindow = true }); if (p != null) p.WaitForExit(5000); } catch { }

                Type t = Type.GetTypeFromProgID("Microsoft.Update.Session");
                if (t == null) return list;
                dynamic session = Activator.CreateInstance(t);
                dynamic searcher = session.CreateUpdateSearcher();
                dynamic res = searcher.Search("IsInstalled=0 and Type='Driver' and IsHidden=0");
                int cnt = (int)res.Updates.Count;
                for (int i = 0; i < cnt; i++)
                {
                    dynamic u = res.Updates.Item(i);
                    string title = (string)u.Title;
                    string desc = "";
                    try { desc = (string)u.DriverManufacturer + " • " + (string)u.DriverClass; } catch { }
                    list.Add(new DriverUpdateItem
                    {
                        Title = title,
                        Description = string.IsNullOrEmpty(desc) ? "Resmi Windows İmzalı Sürücü Güncellemesi" : desc,
                        IsWindowsUpdate = true,
                        ComUpdateObj = u
                    });
                }
            }
            catch (Exception ex)
            {
                if (onProgress != null) onProgress("Windows Update tarama notu: " + ex.Message);
            }
            return list;
        }

        public static string InstallWindowsDriverUpdates(List<DriverUpdateItem> items, Action<string> onProgress)
        {
            if (items == null || items.Count == 0) return "Yüklenecek Windows sürücüsü bulunamadı.";
            try
            {
                Type sessType = Type.GetTypeFromProgID("Microsoft.Update.Session");
                Type collType = Type.GetTypeFromProgID("Microsoft.Update.UpdateColl");
                dynamic session = Activator.CreateInstance(sessType);
                dynamic toDownload = Activator.CreateInstance(collType);
                foreach (var it in items)
                    if (it.IsWindowsUpdate && it.ComUpdateObj != null) toDownload.Add(it.ComUpdateObj);

                if ((int)toDownload.Count == 0) return "Yüklenecek sürücü seçilmedi.";

                if (onProgress != null) onProgress(toDownload.Count + " adet resmi sürücü indiriliyor...");
                dynamic downloader = session.CreateUpdateDownloader();
                downloader.Updates = toDownload;
                downloader.Download();

                dynamic toInstall = Activator.CreateInstance(collType);
                for (int i = 0; i < (int)toDownload.Count; i++)
                {
                    dynamic u = toDownload.Item(i);
                    if ((bool)u.IsDownloaded) toInstall.Add(u);
                }
                if ((int)toInstall.Count == 0) return "Sürücüler indirilemedi (İnternet/Windows Update servisini kontrol et).";

                if (onProgress != null) onProgress(toInstall.Count + " adet sürücü sisteme kuruluyor...");
                dynamic installer = session.CreateUpdateInstaller();
                installer.Updates = toInstall;
                dynamic res = installer.Install();
                bool reboot = false;
                try { reboot = (bool)res.RebootRequired; } catch { }
                return reboot
                    ? ("✓ " + toInstall.Count + " sürücü kuruldu! (Yeniden başlatma önerilir)")
                    : ("✓ " + toInstall.Count + " sürücü başarıyla kuruldu!");
            }
            catch (Exception ex) { return "Sürücü kurulum hatası: " + ex.Message; }
        }

        public static string InstallOrUpgradeViaWinget(string wingetId, Action<string> onLine)
        {
            try
            {
                string allOut = "";
                ProcessStartInfo psi = new ProcessStartInfo("winget.exe",
                    "install -e --id " + wingetId + " --silent --accept-package-agreements --accept-source-agreements")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return "winget başlatılamadı";
                    p.OutputDataReceived += (s, e) =>
                    {
                        if (string.IsNullOrWhiteSpace(e.Data)) return;
                        string cl = e.Data.Trim();
                        allOut += " " + cl;
                        if (onLine != null && cl.Length > 2) onLine(cl);
                    };
                    p.BeginOutputReadLine();
                    p.WaitForExit(180000);
                    string low = allOut.ToLowerInvariant();
                    if (p.ExitCode == 0) return "Kuruldu / Güncellendi ✓";
                    if (low.Contains("already installed") || low.Contains("no available upgrade") || low.Contains("zaten yüklü"))
                        return "Zaten Güncel ✓";
                    return "Tamamlandı (Kod: " + p.ExitCode + ")";
                }
            }
            catch (Exception ex) { return "Hata: " + ex.Message; }
        }
    }
}
