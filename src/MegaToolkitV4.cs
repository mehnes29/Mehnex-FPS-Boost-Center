using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SistemMonitoru
{
    #region 1) Windows %20 CPU Reserve Unlocker (SystemResponsiveness + MMCSS Gaming)
    internal static class SystemResponsivenessEngine
    {
        private const string MmcssPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
        private const string GamesPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games";

        public static int GetCurrentResponsiveness()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(MmcssPath, false))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("SystemResponsiveness");
                        if (v != null) return Convert.ToInt32(v);
                    }
                }
            }
            catch { }
            return 20;
        }

        public static string ApplyUnlock(int targetVal)
        {
            try
            {
                int val = Math.Max(0, Math.Min(20, targetVal));
                using (RegistryKey k = Registry.LocalMachine.CreateSubKey(MmcssPath))
                {
                    if (k != null)
                    {
                        k.SetValue("SystemResponsiveness", val, RegistryValueKind.DWord);
                        k.SetValue("NetworkThrottlingIndex", unchecked((int)0xFFFFFFFF), RegistryValueKind.DWord);
                    }
                }
                using (RegistryKey g = Registry.LocalMachine.CreateSubKey(GamesPath))
                {
                    if (g != null)
                    {
                        g.SetValue("GPU Priority", 8, RegistryValueKind.DWord);
                        g.SetValue("Priority", 6, RegistryValueKind.DWord);
                        g.SetValue("Scheduling Category", "High", RegistryValueKind.String);
                        g.SetValue("SFIO Priority", "High", RegistryValueKind.String);
                    }
                }
                return "✓ Windows %20 CPU rezervi kaldırıldı (SystemResponsiveness=" + val + ", GPU Priority=8, NetworkThrottling=Kapalı)!";
            }
            catch (Exception ex) { return "Hata (Yönetici yetkisi gerekir): " + ex.Message; }
        }

        public static string RestoreDefault()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.CreateSubKey(MmcssPath))
                {
                    if (k != null)
                    {
                        k.SetValue("SystemResponsiveness", 20, RegistryValueKind.DWord);
                        k.SetValue("NetworkThrottlingIndex", 10, RegistryValueKind.DWord);
                    }
                }
                using (RegistryKey g = Registry.LocalMachine.CreateSubKey(GamesPath))
                {
                    if (g != null)
                    {
                        g.SetValue("GPU Priority", 8, RegistryValueKind.DWord);
                        g.SetValue("Priority", 2, RegistryValueKind.DWord);
                        g.SetValue("Scheduling Category", "Medium", RegistryValueKind.String);
                    }
                }
                return "✓ SystemResponsiveness Windows varsayılanına (20) geri döndürüldü.";
            }
            catch (Exception ex) { return "Geri alma hatası: " + ex.Message; }
        }
    }
    #endregion

    #region 2) Win11Debloat — Safe Ads, Tips, Bing Search, Widgets & Classic Context Menu
    internal static class Win11DebloatEngine
    {
        public static string ApplySafeDebloat(bool disableAds, bool disableBingSearch, bool disableWidgets, bool classicContextMenu)
        {
            int applied = 0;
            try
            {
                if (disableAds)
                {
                    string cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(cdm))
                    {
                        if (k != null)
                        {
                            string[] keys = {
                                "SystemPaneSuggestionsEnabled", "SilentInstalledAppsEnabled", "SoftLandingEnabled",
                                "SubscribedContent-338388Enabled", "SubscribedContent-338389Enabled",
                                "SubscribedContent-353694Enabled", "SubscribedContent-353696Enabled",
                                "SubscribedContent-310093Enabled", "RotatingLockScreenOverlayEnabled"
                            };
                            foreach (string kn in keys) k.SetValue(kn, 0, RegistryValueKind.DWord);
                            applied++;
                        }
                    }
                    using (RegistryKey k2 = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo"))
                    {
                        if (k2 != null) k2.SetValue("Enabled", 0, RegistryValueKind.DWord);
                    }
                }
                if (disableBingSearch)
                {
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Policies\Microsoft\Windows\Explorer"))
                    {
                        if (k != null) { k.SetValue("DisableSearchBoxSuggestions", 1, RegistryValueKind.DWord); applied++; }
                    }
                }
                if (disableWidgets)
                {
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"))
                    {
                        if (k != null) { k.SetValue("TaskbarDa", 0, RegistryValueKind.DWord); applied++; }
                    }
                }
                if (classicContextMenu)
                {
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32"))
                    {
                        if (k != null) { k.SetValue("", "", RegistryValueKind.String); applied++; }
                    }
                }
                return "✓ Win11 Sadeleştirme uygulandı (" + applied + " modül — reklamlar, öneriler & gereksiz yükler kapatıldı). Sağ tık menüsü için Explorer yenilenebilir.";
            }
            catch (Exception ex) { return "Debloat hatası: " + ex.Message; }
        }

        public static string RestoreDefaults()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager"))
                {
                    if (k != null) { k.SetValue("SystemPaneSuggestionsEnabled", 1, RegistryValueKind.DWord); k.SetValue("SubscribedContent-338389Enabled", 1, RegistryValueKind.DWord); }
                }
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Policies\Microsoft\Windows\Explorer", true))
                {
                    if (k != null) k.DeleteValue("DisableSearchBoxSuggestions", false);
                }
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"))
                {
                    if (k != null) k.SetValue("TaskbarDa", 1, RegistryValueKind.DWord);
                }
                try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}", false); } catch { }
                return "✓ Tüm Windows 11 görünüm, arama ve öneri ayarları orijinal varsayılanına geri döndürüldü.";
            }
            catch (Exception ex) { return "Geri alma hatası: " + ex.Message; }
        }
    }
    #endregion

    #region 3) Windows 10-Point Reliability Score (perfmon /rel) & Laptop Battery Health (powercfg /batteryreport)
    internal class ReliabilitySummary
    {
        public double Score = -1; // 1.0 - 10.0
        public string DateStr = "";
        public List<string> RecentEvents = new List<string>();
    }

    internal class BatteryHealthSummary
    {
        public bool HasBattery = false;
        public string BatteryName = "";
        public int DesignCapacityMwh = 0;
        public int FullChargeCapacityMwh = 0;
        public int CycleCount = 0;
        public double HealthPct = 0;
        public double WearPct = 0;
    }

    internal static class WindowsHealthAndBatteryEngine
    {
        public static ReliabilitySummary ReadReliabilityScore()
        {
            ReliabilitySummary res = new ReliabilitySummary();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\CIMV2", "SELECT SystemStabilityIndex, TimeGenerated FROM Win32_ReliabilityStabilityMetrics"))
                {
                    DateTime latest = DateTime.MinValue;
                    foreach (ManagementObject o in s.Get())
                    {
                        if (o["SystemStabilityIndex"] == null) continue;
                        DateTime dt = DateTime.MinValue;
                        try { dt = ManagementDateTimeConverter.ToDateTime(o["TimeGenerated"].ToString()); } catch { }
                        if (dt >= latest)
                        {
                            latest = dt;
                            res.Score = Math.Round(Convert.ToDouble(o["SystemStabilityIndex"]), 2);
                            res.DateStr = dt != DateTime.MinValue ? dt.ToString("dd.MM.yyyy HH:mm") : "";
                        }
                    }
                }
            }
            catch { }

            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\CIMV2", "SELECT SourceName, ProductName, Message, EventIdentifier, TimeGenerated FROM Win32_ReliabilityRecords"))
                {
                    int cnt = 0;
                    foreach (ManagementObject o in s.Get())
                    {
                        string src = o["SourceName"] != null ? o["SourceName"].ToString() : "";
                        string prod = o["ProductName"] != null ? o["ProductName"].ToString() : src;
                        string msg = o["Message"] != null ? o["Message"].ToString() : "";
                        string low = (src + " " + msg).ToLowerInvariant();
                        // Only show REAL crashes / hangs / unexpected shutdowns that actually drop the score (skip normal successful updates!)
                        bool isInfoInstall = low.Contains("yükleme başarılı") || low.Contains("successful") || low.Contains("başarıyla yüklendi") || low.Contains("windows update agent");
                        bool isCrash = low.Contains("çalışmayı durdurdu") || low.Contains("stopped working") || low.Contains("yanıt vermeyi") || low.Contains("düzgün kapatılmadı")
                            || low.Contains("unexpected") || low.Contains("bugcheck") || low.Contains("hata") || low.Contains("error") || low.Contains("application error") || low.Contains("hang");
                        if (isInfoInstall || !isCrash) continue;

                        if (msg.Length > 85) msg = msg.Substring(0, 85) + "...";
                        string dtStr = "";
                        try { dtStr = ManagementDateTimeConverter.ToDateTime(o["TimeGenerated"].ToString()).ToString("dd.MM HH:mm"); } catch { }
                        res.RecentEvents.Add("⚠ [" + dtStr + "] " + prod + " — " + msg);
                        if (++cnt >= 5) break;
                    }
                }
            }
            catch { }
            return res;
        }

        public static string RepairPcStabilityAndBoostScore(Action<string> onProgress)
        {
            StringBuilder log = new StringBuilder();
            try
            {
                if (onProgress != null) onProgress("1/4: Eski çökme dökümleri (WER) temizleniyor...");
                int werCleaned = 0;
                string[] werDirs = {
                    @"C:\ProgramData\Microsoft\Windows\WER\ReportQueue",
                    @"C:\ProgramData\Microsoft\Windows\WER\ReportArchive"
                };
                foreach (string wd in werDirs)
                {
                    if (!Directory.Exists(wd)) continue;
                    foreach (string sub in Directory.GetDirectories(wd))
                    {
                        try { Directory.Delete(sub, true); werCleaned++; } catch { }
                    }
                }
                log.Append("WER: " + werCleaned + " eski çökme kaydı temizlendi");

                if (onProgress != null) onProgress("2/4: Bozuk Windows sistem dosyaları taranıp onarılıyor (SFC)...");
                try
                {
                    ProcessStartInfo sfc = new ProcessStartInfo("sfc.exe", "/scannow") { UseShellExecute = false, CreateNoWindow = true };
                    using (Process p = Process.Start(sfc)) { if (p != null) p.WaitForExit(180000); }
                    log.Append(" • SFC sistem onarımı tamamlandı");
                }
                catch { }

                if (onProgress != null) onProgress("3/4: Windows imaj sağlığı onarılıyor (DISM RestoreHealth)...");
                try
                {
                    ProcessStartInfo dism = new ProcessStartInfo("dism.exe", "/Online /Cleanup-Image /RestoreHealth") { UseShellExecute = false, CreateNoWindow = true };
                    using (Process p = Process.Start(dism)) { if (p != null) p.WaitForExit(180000); }
                    log.Append(" • DISM imaj onarımı tamamlandı");
                }
                catch { }

                if (onProgress != null) onProgress("4/4: Windows Güvenilirlik İzleyicisi (RacTask) yenileniyor...");
                try
                {
                    ProcessStartInfo rac = new ProcessStartInfo("schtasks.exe", "/Run /TN \"\\Microsoft\\Windows\\RAC\\RacTask\"") { UseShellExecute = false, CreateNoWindow = true };
                    using (Process p = Process.Start(rac)) { if (p != null) p.WaitForExit(8000); }
                }
                catch { }

                return "✓ PC Sağlık Onarımı Bitti! (" + log.ToString() + "). Not: Windows puanı son 14 günün ortalamasıdır; hemen temiz başlangıç yapmak için 'Eski Geçmişi Sıfırla'ya basabilirsin.";
            }
            catch (Exception ex) { return "Onarım hatası: " + ex.Message; }
        }

        public static string ResetReliabilityHistory()
        {
            try
            {
                string[] racDirs = {
                    @"C:\ProgramData\Microsoft\RAC\PublishedData",
                    @"C:\ProgramData\Microsoft\RAC\StateData"
                };
                int cleared = 0;
                foreach (string d in racDirs)
                {
                    if (!Directory.Exists(d)) continue;
                    foreach (string f in Directory.GetFiles(d))
                    {
                        try { File.Delete(f); cleared++; } catch { }
                    }
                }
                try
                {
                    ProcessStartInfo rac = new ProcessStartInfo("schtasks.exe", "/Run /TN \"\\Microsoft\\Windows\\RAC\\RacTask\"") { UseShellExecute = false, CreateNoWindow = true };
                    using (Process p = Process.Start(rac)) { if (p != null) p.WaitForExit(8000); }
                }
                catch { }
                return "✓ Eski 14 günlük çökme geçmişi sıfırlandı (" + cleared + " RAC verisi temizlendi) ve Windows Güvenilirlik İzleyicisi temiz sayfadan başlatıldı! Bir sonraki Windows ölçümünde puanın 10/10'dan başlayacak.";
            }
            catch (Exception ex) { return "Sıfırlama hatası (Yönetici yetkisi gerekir): " + ex.Message; }
        }

        public static void OpenReliabilityMonitor()
        {
            try { Process.Start("perfmon.exe", "/rel"); } catch { }
        }

        public static BatteryHealthSummary ReadLaptopBatteryHealth()
        {
            BatteryHealthSummary b = new BatteryHealthSummary();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\WMI", "SELECT InstanceName, DesignedCapacity FROM BatteryStaticData"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        b.HasBattery = true;
                        b.BatteryName = o["InstanceName"] != null ? o["InstanceName"].ToString() : "Laptop Bataryası";
                        if (o["DesignedCapacity"] != null) b.DesignCapacityMwh = Convert.ToInt32(o["DesignedCapacity"]);
                        break;
                    }
                }
                if (b.HasBattery)
                {
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\WMI", "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity"))
                    {
                        foreach (ManagementObject o in s.Get())
                        {
                            if (o["FullChargedCapacity"] != null) b.FullChargeCapacityMwh = Convert.ToInt32(o["FullChargedCapacity"]);
                            break;
                        }
                    }
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\WMI", "SELECT CycleCount FROM BatteryCycleCount"))
                    {
                        foreach (ManagementObject o in s.Get())
                        {
                            if (o["CycleCount"] != null) b.CycleCount = Convert.ToInt32(o["CycleCount"]);
                            break;
                        }
                    }
                    if (b.DesignCapacityMwh > 0 && b.FullChargeCapacityMwh > 0)
                    {
                        b.HealthPct = Math.Min(100.0, Math.Round((b.FullChargeCapacityMwh * 100.0) / b.DesignCapacityMwh, 1));
                        b.WearPct = Math.Max(0.0, Math.Round(100.0 - b.HealthPct, 1));
                    }
                }
            }
            catch { }
            return b;
        }

        public static string GenerateAndOpenBatteryReport()
        {
            try
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string outHtml = System.IO.Path.Combine(desktop, "Mehnex_Pil_Sagligi_Raporu.html");
                ProcessStartInfo psi = new ProcessStartInfo("powercfg.exe", "/batteryreport /output \"" + outHtml + "\"")
                {
                    UseShellExecute = false, CreateNoWindow = true
                };
                using (Process p = Process.Start(psi)) { if (p != null) p.WaitForExit(10000); }
                if (File.Exists(outHtml))
                {
                    Process.Start(new ProcessStartInfo(outHtml) { UseShellExecute = true });
                    return "✓ Detaylı Windows Pil Sağlığı Raporu Masaüstüne oluşturuldu ve açıldı!";
                }
                return "Bu cihazda dahili batarya bulunamadı (Masaüstü PC).";
            }
            catch (Exception ex) { return "Pil raporu hatası: " + ex.Message; }
        }
    }
    #endregion

    #region 4) Offline File / Image Converter (FILEE Style — 100% Local, Zero Internet)
    internal static class OfflineFileConverter
    {
        public static string ConvertImage(string srcPath, string targetFormat, int maxWidthPx)
        {
            if (string.IsNullOrEmpty(srcPath) || !File.Exists(srcPath)) return "Kaynak dosya seçilmedi.";
            try
            {
                string dir = System.IO.Path.GetDirectoryName(srcPath) ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string baseName = System.IO.Path.GetFileNameWithoutExtension(srcPath);
                string ext = targetFormat.ToLowerInvariant();
                string dstPath = System.IO.Path.Combine(dir, baseName + "_converted." + ext);

                using (System.Drawing.Image img = System.Drawing.Image.FromFile(srcPath))
                {
                    int nw = img.Width, nh = img.Height;
                    if (maxWidthPx > 0 && img.Width > maxWidthPx)
                    {
                        nw = maxWidthPx;
                        nh = (int)Math.Round(img.Height * (maxWidthPx / (double)img.Width));
                    }
                    using (Bitmap bmp = new Bitmap(nw, nh))
                    {
                        using (Graphics g = Graphics.FromImage(bmp))
                        {
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.DrawImage(img, 0, 0, nw, nh);
                        }
                        if (ext == "png") bmp.Save(dstPath, ImageFormat.Png);
                        else if (ext == "jpg" || ext == "jpeg") bmp.Save(dstPath, ImageFormat.Jpeg);
                        else if (ext == "bmp") bmp.Save(dstPath, ImageFormat.Bmp);
                        else if (ext == "gif") bmp.Save(dstPath, ImageFormat.Gif);
                        else if (ext == "ico")
                        {
                            using (Bitmap icoBmp = new Bitmap(bmp, new System.Drawing.Size(256, 256)))
                            using (FileStream fs = new FileStream(dstPath, FileMode.Create))
                            {
                                IntPtr hIcon = icoBmp.GetHicon();
                                using (Icon ic = Icon.FromHandle(hIcon)) ic.Save(fs);
                            }
                        }
                    }
                }
                return "✓ İnternetsiz dönüştürüldü: " + System.IO.Path.GetFileName(dstPath);
            }
            catch (Exception ex) { return "Dönüştürme hatası: " + ex.Message; }
        }
    }
    #endregion

    #region 5) Live Screen Color Picker (PixelPerch Style Eyedropper — Global Click/ESC Close!)
    internal class LiveColorPickerWindow : Window
    {
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out PT pt);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
        [StructLayout(LayoutKind.Sequential)] private struct PT { public int X, Y; }

        private readonly DispatcherTimer Tmr;
        private readonly Border Swatch;
        private readonly TextBlock LblInfo;
        private readonly Action<string> OnPicked;
        private string LastHex = "#00E5FF";
        private int WarmupTicks = 0;
        private bool IsClosing = false;

        public LiveColorPickerWindow(Action<string> onPicked)
        {
            OnPicked = onPicked;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Topmost = true;
            ShowInTaskbar = false;
            Width = 248; Height = 76;
            Background = System.Windows.Media.Brushes.Transparent;
            Cursor = Cursors.Cross;

            Border root = new Border
            {
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(242, 11, 16, 29)),
                BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 229, 255)),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 8, 10, 8)
            };
            DockPanel dp = new DockPanel();
            Swatch = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 10, 0), BorderBrush = System.Windows.Media.Brushes.White, BorderThickness = new Thickness(1) };
            DockPanel.SetDock(Swatch, Dock.Left);
            dp.Children.Add(Swatch);
            LblInfo = new TextBlock { Text = "#00E5FF\nSol Tık = Kopyala • Sağ Tık/ESC = Kapat", Foreground = System.Windows.Media.Brushes.White, FontSize = 10.6, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            dp.Children.Add(LblInfo);
            root.Child = dp;
            Content = root;

            Tmr = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
            Tmr.Tick += (s, e) => SampleCursor();
            Tmr.Start();
            Closed += (s, e) => { IsClosing = true; Tmr.Stop(); };
        }

        private void SampleCursor()
        {
            if (IsClosing) return;
            try
            {
                WarmupTicks++;
                // After 10 ticks (~350ms so the launch button click is released), listen globally for Left-Click (pick), Right-Click or ESC (cancel)!
                if (WarmupTicks > 10)
                {
                    bool escDown = (GetAsyncKeyState(0x1B) & 0x8000) != 0;   // VK_ESCAPE
                    bool rbtnDown = (GetAsyncKeyState(0x02) & 0x8000) != 0;  // VK_RBUTTON
                    bool lbtnDown = (GetAsyncKeyState(0x01) & 0x8000) != 0;  // VK_LBUTTON
                    if (escDown || rbtnDown)
                    {
                        IsClosing = true;
                        Tmr.Stop();
                        Close();
                        return;
                    }
                    if (lbtnDown)
                    {
                        PickAndClose();
                        return;
                    }
                }

                PT pt;
                GetCursorPos(out pt);
                double sx = SystemParameters.PrimaryScreenWidth;
                double sy = SystemParameters.PrimaryScreenHeight;
                Left = (pt.X + 270 > sx) ? (pt.X - 266) : (pt.X + 18);
                Top = (pt.Y + 95 > sy) ? (pt.Y - 92) : (pt.Y + 18);
                using (Bitmap bmp = new Bitmap(1, 1))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(pt.X, pt.Y, 0, 0, new System.Drawing.Size(1, 1));
                    System.Drawing.Color c = bmp.GetPixel(0, 0);
                    LastHex = string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
                    Swatch.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(c.R, c.G, c.B));
                    LblInfo.Text = LastHex + "  RGB(" + c.R + "," + c.G + "," + c.B + ")\nSol Tık = Kopyala • Sağ Tık/ESC = Kapat";
                }
            }
            catch { }
        }

        private void PickAndClose()
        {
            if (IsClosing) return;
            IsClosing = true;
            Tmr.Stop();
            try { Clipboard.SetText(LastHex); } catch { }
            if (OnPicked != null) OnPicked(LastHex);
            Close();
        }
    }
    #endregion

    #region 6) Ultra-Light Click-Through Desktop Snowfall Overlay
    internal class DesktopSnowOverlay : Window
    {
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int idx);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int idx, int val);

        private readonly Canvas Canv = new Canvas();
        private readonly List<Ellipse> Flakes = new List<Ellipse>();
        private readonly List<double> Speeds = new List<double>();
        private readonly List<double> Drifts = new List<double>();
        private readonly Random Rnd = new Random();
        private readonly DispatcherTimer Tmr;

        public DesktopSnowOverlay()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = System.Windows.Media.Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            IsHitTestVisible = false;
            Left = 0; Top = 0;
            Width = SystemParameters.PrimaryScreenWidth;
            Height = SystemParameters.PrimaryScreenHeight;
            Content = Canv;

            for (int i = 0; i < 42; i++)
            {
                double sz = Rnd.Next(3, 8);
                Ellipse el = new Ellipse
                {
                    Width = sz, Height = sz,
                    Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb((byte)Rnd.Next(130, 235), 230, 245, 255))
                };
                Canvas.SetLeft(el, Rnd.NextDouble() * Width);
                Canvas.SetTop(el, Rnd.NextDouble() * Height);
                Canv.Children.Add(el);
                Flakes.Add(el);
                Speeds.Add(1.2 + Rnd.NextDouble() * 2.4);
                Drifts.Add((Rnd.NextDouble() - 0.5) * 1.1);
            }

            SourceInitialized += (s, e) =>
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                int ex = GetWindowLong(h, -20);
                SetWindowLong(h, -20, ex | 0x20 | 0x80); // WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW
            };

            Tmr = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
            Tmr.Tick += (s, e) =>
            {
                for (int i = 0; i < Flakes.Count; i++)
                {
                    double y = Canvas.GetTop(Flakes[i]) + Speeds[i];
                    double x = Canvas.GetLeft(Flakes[i]) + Drifts[i];
                    if (y > Height) { y = -8; x = Rnd.NextDouble() * Width; }
                    if (x < 0) x = Width; if (x > Width) x = 0;
                    Canvas.SetTop(Flakes[i], y);
                    Canvas.SetLeft(Flakes[i], x);
                }
            };
            Tmr.Start();
            Closed += (s, e) => Tmr.Stop();
        }
    }
    #endregion

    #region 7) Post-Format Bulk App Installer (OpenWin / Winget) & Curated Pro Ecosystem
    internal class WingetAppDef
    {
        public string Name;
        public string WingetId;
        public string Category;
        public string Desc;
        public string Url;
    }

    internal static class BulkAppInstallerEngine
    {
        public static readonly WingetAppDef[] EssentialApps = new WingetAppDef[]
        {
            new WingetAppDef { Name = "Discord", WingetId = "Discord.Discord", Category = "Oyun", Desc = "Sesli sohbet & topluluk" },
            new WingetAppDef { Name = "Steam", WingetId = "Valve.Steam", Category = "Oyun", Desc = "PC oyun platformu" },
            new WingetAppDef { Name = "OBS Studio", WingetId = "OBSProject.OBSStudio", Category = "Yayın", Desc = "Ücretsiz kayıt & yayın" },
            new WingetAppDef { Name = "7-Zip", WingetId = "7zip.7zip", Category = "Araç", Desc = "Hızlı ücretsiz arşivleyici" },
            new WingetAppDef { Name = "VLC Media Player", WingetId = "VideoLAN.VLC", Category = "Medya", Desc = "Tüm video formatları" },
            new WingetAppDef { Name = "Brave Tarayıcı", WingetId = "Brave.Brave", Category = "İnternet", Desc = "Reklamsız hızlı tarayıcı" },
            new WingetAppDef { Name = "Google Chrome", WingetId = "Google.Chrome", Category = "İnternet", Desc = "Standart web tarayıcı" },
            new WingetAppDef { Name = "Spotify", WingetId = "Spotify.Spotify", Category = "Medya", Desc = "Müzik & podcast" },
            new WingetAppDef { Name = "HWiNFO64", WingetId = "REALiX.HWiNFO", Category = "Donanım", Desc = "Derin donanım sensörleri" },
            new WingetAppDef { Name = "CPU-Z", WingetId = "CPUID.CPU-Z", Category = "Donanım", Desc = "İşlemci & RAM kimliği" },
            new WingetAppDef { Name = "Notepad++", WingetId = "Notepad++.Notepad++", Category = "Araç", Desc = "Hafif kod & metin editörü" },
            new WingetAppDef { Name = "VC++ Redist (All)", WingetId = "Microsoft.VCRedist.2015+.x64", Category = "Oyun", Desc = "Oyunlar için gerekli DLL" }
        };

        public static readonly WingetAppDef[] ProEcosystemApps = new WingetAppDef[]
        {
            new WingetAppDef { Name = "Sandboxie Plus", WingetId = "Sandboxie.Plus", Desc = "Şüpheli programları PC'ye bulaştırmadan izole kutuda çalıştır", Url = "https://sandboxie-plus.com/" },
            new WingetAppDef { Name = "AltSnap", WingetId = "RamonUnch.AltSnap", Desc = "Alt + sol tıkla herhangi bir pencereyi anında sürükle ve boyutlandır", Url = "https://github.com/RamonUnch/AltSnap" },
            new WingetAppDef { Name = "Windhawk", WingetId = "RamenSoftware.Windhawk", Desc = "Windows 11 görev çubuğu ve arayüz modları mağazası", Url = "https://windhawk.net/" },
            new WingetAppDef { Name = "Files (Modern Gezgin)", WingetId = "FilesCommunity.Files", Desc = "Sekmeli, modern Windows Dosya Gezgini alternatifi", Url = "https://files.community/" },
            new WingetAppDef { Name = "LocalSend / PhoneBox", WingetId = "LocalSend.LocalSend", Desc = "Telefondan bilgisayara kablosuz hızlı dosya aktarımı", Url = "https://localsend.org/" }
        };

        public static string InstallSelectedWinget(List<string> ids)
        {
            if (ids == null || ids.Count == 0) return "Kurulacak en az 1 program seç.";
            try
            {
                StringBuilder cmd = new StringBuilder();
                foreach (string id in ids)
                {
                    cmd.Append("winget install --id ").Append(id).Append(" -e --accept-package-agreements --accept-source-agreements & ");
                }
                cmd.Append("echo TAMAMLANDI! & pause");
                Process.Start(new ProcessStartInfo("cmd.exe", "/k \"" + cmd.ToString() + "\"") { UseShellExecute = true });
                return "✓ " + ids.Count + " program için sessiz winget kurulum penceresi başlatıldı!";
            }
            catch (Exception ex) { return "Winget başlatma hatası: " + ex.Message; }
        }
    }
    #endregion

    #region 8) Argus-Style Ultra-Fast Process Inspector (<50ms Top RAM/CPU Hogs)
    internal class FastProcItem
    {
        public int Pid;
        public string Name;
        public double RamMb;
        public string Priority;
    }

    internal static class FastProcessInspector
    {
        public static List<FastProcItem> GetTopProcesses(int topN)
        {
            List<FastProcItem> list = new List<FastProcItem>();
            try
            {
                Process[] all = Process.GetProcesses();
                foreach (Process p in all)
                {
                    try
                    {
                        if (p.Id <= 4) continue;
                        double mb = Math.Round(p.WorkingSet64 / 1048576.0, 1);
                        if (mb < 25) continue;
                        string pri = "Normal";
                        try { pri = p.PriorityClass.ToString(); } catch { }
                        list.Add(new FastProcItem { Pid = p.Id, Name = p.ProcessName, RamMb = mb, Priority = pri });
                    }
                    catch { }
                }
                list.Sort((a, b) => b.RamMb.CompareTo(a.RamMb));
                if (list.Count > topN) list.RemoveRange(topN, list.Count - topN);
            }
            catch { }
            return list;
        }
    }
    #endregion
}
