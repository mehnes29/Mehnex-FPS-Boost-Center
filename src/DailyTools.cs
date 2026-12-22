using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SistemMonitoru
{
    internal static class DailyTools
    {
        private const uint ES_CONTINUOUS = 0x80000000;
        private const uint ES_SYSTEM_REQUIRED = 0x00000001;
        private const uint ES_DISPLAY_REQUIRED = 0x00000002;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint SetThreadExecutionState(uint esFlags);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint SHEmptyRecycleBin(IntPtr hwnd, string pszRootPath, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        public static bool KeepAwakeEnabled { get; private set; }
        public static DateTime? ShutdownTargetTime { get; private set; }
        public static string ShutdownActionLabel { get; private set; }

        public static string NotesFilePath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KontrolPanel");
                try { Directory.CreateDirectory(dir); } catch { }
                return Path.Combine(dir, "quick_notes.txt");
            }
        }

        public static string ThemeFilePath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KontrolPanel");
                try { Directory.CreateDirectory(dir); } catch { }
                return Path.Combine(dir, "theme.txt");
            }
        }

        public static bool ToggleKeepAwake(bool enable)
        {
            try
            {
                if (enable)
                {
                    SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED);
                    KeepAwakeEnabled = true;
                }
                else
                {
                    SetThreadExecutionState(ES_CONTINUOUS);
                    KeepAwakeEnabled = false;
                }
            }
            catch { }
            return KeepAwakeEnabled;
        }

        public static string SchedulePowerAction(string mode, int minutes)
        {
            if (minutes < 1) minutes = 1;
            if (minutes > 1440) minutes = 1440;
            int seconds = minutes * 60;
            try
            {
                // Cancel any existing timer first
                RunHidden("shutdown.exe", "/a");
                if (mode == "restart")
                {
                    RunHidden("shutdown.exe", "/r /t " + seconds);
                    ShutdownTargetTime = DateTime.Now.AddMinutes(minutes);
                    ShutdownActionLabel = "Yeniden Başlatma";
                }
                else
                {
                    RunHidden("shutdown.exe", "/s /t " + seconds);
                    ShutdownTargetTime = DateTime.Now.AddMinutes(minutes);
                    ShutdownActionLabel = "Kapatma";
                }
                return ShutdownActionLabel + " zamanlandı: " + ShutdownTargetTime.Value.ToString("HH:mm:ss") + " (" + minutes + " dk sonra)";
            }
            catch (Exception ex) { return "Zamanlayıcı hatası: " + ex.Message; }
        }

        public static string CancelPowerAction()
        {
            try
            {
                RunHidden("shutdown.exe", "/a");
                ShutdownTargetTime = null;
                ShutdownActionLabel = null;
                return "Zamanlanmış kapatma/yeniden başlatma iptal edildi.";
            }
            catch (Exception ex) { return "İptal hatası: " + ex.Message; }
        }

        public static string GetShutdownCountdown()
        {
            if (!ShutdownTargetTime.HasValue) return "Aktif zamanlayıcı yok";
            TimeSpan rem = ShutdownTargetTime.Value - DateTime.Now;
            if (rem.TotalSeconds <= 0) { ShutdownTargetTime = null; return "İşlem başlatılıyor..."; }
            return (ShutdownActionLabel ?? "Kapatma") + " için kalan: " +
                   string.Format("{0:D2}:{1:D2}:{2:D2}", (int)rem.TotalHours, rem.Minutes, rem.Seconds);
        }

        public static string EmptyRecycleBin()
        {
            try
            {
                // SHERB_NOCONFIRMATION = 1, SHERB_NOPROGRESSUI = 2, SHERB_NOSOUND = 4
                SHEmptyRecycleBin(IntPtr.Zero, null, 7);
                return "Geri Dönüşüm Kutusu başarıyla boşaltıldı ✓";
            }
            catch (Exception ex) { return "Hata: " + ex.Message; }
        }

        public static string RestartExplorer()
        {
            try
            {
                foreach (Process p in Process.GetProcessesByName("explorer"))
                {
                    try { p.Kill(); } catch { }
                }
                System.Threading.Thread.Sleep(400);
                Process.Start("explorer.exe");
                return "Windows Masaüstü (explorer.exe) yenilendi ✓";
            }
            catch (Exception ex) { return "Hata: " + ex.Message; }
        }

        public static void OpenSystemTool(string cmd, string args)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = cmd,
                    Arguments = args ?? "",
                    UseShellExecute = true
                });
            }
            catch { }
        }

        public static string PickColorUnderCursor(out string hexOut, out string rgbOut)
        {
            hexOut = "#000000";
            rgbOut = "rgb(0, 0, 0)";
            try
            {
                POINT pt;
                if (!GetCursorPos(out pt)) return "İmleç konumu alınamadı.";
                using (Bitmap bmp = new Bitmap(1, 1))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.CopyFromScreen(pt.X, pt.Y, 0, 0, new Size(1, 1));
                    }
                    Color c = bmp.GetPixel(0, 0);
                    hexOut = string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
                    rgbOut = string.Format("rgb({0}, {1}, {2})", c.R, c.G, c.B);
                    return hexOut + "  |  " + rgbOut + "  (X:" + pt.X + ", Y:" + pt.Y + ")";
                }
            }
            catch (Exception ex) { return "Renk okuma hatası: " + ex.Message; }
        }

        public static string LoadNotes()
        {
            try
            {
                if (File.Exists(NotesFilePath)) return File.ReadAllText(NotesFilePath, Encoding.UTF8);
            }
            catch { }
            return "";
        }

        public static void SaveNotes(string text)
        {
            try { File.WriteAllText(NotesFilePath, text ?? "", Encoding.UTF8); } catch { }
        }

        public static int LoadSavedThemeIndex()
        {
            try
            {
                if (File.Exists(ThemeFilePath))
                {
                    int idx;
                    if (int.TryParse(File.ReadAllText(ThemeFilePath).Trim(), out idx) && idx >= 0 && idx <= 15)
                        return idx;
                }
            }
            catch { }
            return 0;
        }

        public static void SaveThemeIndex(int idx)
        {
            try { File.WriteAllText(ThemeFilePath, idx.ToString()); } catch { }
        }

        private static void RunHidden(string file, string args)
        {
            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = file,
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using (Process p = Process.Start(psi))
            {
                if (p != null) p.WaitForExit(3000);
            }
        }
    }
}
