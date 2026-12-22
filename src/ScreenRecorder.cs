using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using WinForms = System.Windows.Forms;

namespace SistemMonitoru
{
    internal static class ScreenRecorder
    {
        public static readonly string BaseOutDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "KontrolPanel_Kayitlar");
        public static readonly string SsDir = Path.Combine(BaseOutDir, "SS");
        public static readonly string VideoDir = Path.Combine(BaseOutDir, "Video");
        public static readonly string ReplayDir = Path.Combine(BaseOutDir, "Replay");
        private static readonly string ReplayTempDir = Path.Combine(Path.GetTempPath(), "KontrolPanel_ReplayBuf");
        private static readonly string LocalFfmpegDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KontrolPanel", "ffmpeg");

        private static Process _liveRecProc = null;
        private static Process _replayProc = null;
        private static string _currentLiveOutFile = "";
        public static bool IsLiveRecording { get { return _liveRecProc != null && !_liveRecProc.HasExited; } }
        public static bool IsReplayRunning { get { return _replayProc != null && !_replayProc.HasExited; } }
        public static int ReplayMinutes { get; private set; }
        public static DateTime LiveStartTime { get; private set; }

        public static void EnsureDirs()
        {
            try
            {
                Directory.CreateDirectory(SsDir);
                Directory.CreateDirectory(VideoDir);
                Directory.CreateDirectory(ReplayDir);
                Directory.CreateDirectory(ReplayTempDir);
            }
            catch { }
        }

        public static string FindFfmpegExe()
        {
            string local = Path.Combine(LocalFfmpegDir, "ffmpeg.exe");
            if (File.Exists(local)) return local;

            string[] common = {
                @"C:\ffmpeg\bin\ffmpeg.exe",
                @"C:\Program Files\ffmpeg\bin\ffmpeg.exe",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WinGet\Links\ffmpeg.exe")
            };
            foreach (string c in common) if (File.Exists(c)) return c;

            // Search PATH
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string p in pathEnv.Split(';'))
            {
                try
                {
                    string f = Path.Combine(p.Trim(), "ffmpeg.exe");
                    if (File.Exists(f)) return f;
                }
                catch { }
            }
            return null;
        }

        public static string InstallFfmpeg(Action<string> onProgress)
        {
            string existing = FindFfmpegExe();
            if (!string.IsNullOrEmpty(existing)) return "FFmpeg zaten kurulu ✓ (" + existing + ")";
            try
            {
                Directory.CreateDirectory(LocalFfmpegDir);
                if (onProgress != null) onProgress("FFmpeg indiriliyor (Resmi Gyan.dev Essentials)...");

                // Try winget first (fast & official)
                try
                {
                    ProcessStartInfo wg = new ProcessStartInfo("winget.exe",
                        "install -e --id Gyan.FFmpeg.Essentials --silent --accept-package-agreements --accept-source-agreements")
                    {
                        UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
                    };
                    using (Process p = Process.Start(wg)) { if (p != null) p.WaitForExit(90000); }
                    string foundAfterWg = FindFfmpegExe();
                    if (!string.IsNullOrEmpty(foundAfterWg)) return "FFmpeg başarıyla kuruldu ✓ (" + foundAfterWg + ")";
                }
                catch { }

                // Fallback: Direct zip download to LocalAppData\KontrolPanel\ffmpeg
                string zip = Path.Combine(Path.GetTempPath(), "ffmpeg_essentials.zip");
                System.Net.ServicePointManager.SecurityProtocol = (System.Net.SecurityProtocolType)3072;
                using (System.Net.WebClient wc = new System.Net.WebClient())
                {
                    wc.Headers.Add("User-Agent", "KontrolPanel/2.0");
                    wc.DownloadFile("https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip", zip);
                }
                if (onProgress != null) onProgress("FFmpeg arşivden çıkarılıyor...");
                string extDir = Path.Combine(Path.GetTempPath(), "kp_ff_ext");
                if (Directory.Exists(extDir)) try { Directory.Delete(extDir, true); } catch { }
                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                    "-NoProfile -Command \"Expand-Archive -LiteralPath '" + zip + "' -DestinationPath '" + extDir + "' -Force\"")
                {
                    UseShellExecute = false, CreateNoWindow = true
                };
                using (Process p = Process.Start(psi)) { if (p != null) p.WaitForExit(60000); }

                foreach (string f in Directory.GetFiles(extDir, "ffmpeg.exe", SearchOption.AllDirectories))
                {
                    File.Copy(f, Path.Combine(LocalFfmpegDir, "ffmpeg.exe"), true);
                    break;
                }
                try { File.Delete(zip); Directory.Delete(extDir, true); } catch { }

                string finalExe = FindFfmpegExe();
                return !string.IsNullOrEmpty(finalExe)
                    ? "FFmpeg başarıyla kuruldu ✓ — Canlı kayıt ve 20 dk Geçmişe Dönük Kayıt hazır!"
                    : "FFmpeg indirilemedi, internet bağlantını kontrol et.";
            }
            catch (Exception ex) { return "FFmpeg kurulum hatası: " + ex.Message; }
        }

        public static string TakeScreenshot(bool allMonitors, out string savedPath)
        {
            savedPath = "";
            EnsureDirs();
            try
            {
                Rectangle bounds = allMonitors
                    ? WinForms.SystemInformation.VirtualScreen
                    : WinForms.Screen.PrimaryScreen.Bounds;

                using (Bitmap bmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
                    }
                    string fname = "SS_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".png";
                    savedPath = Path.Combine(SsDir, fname);
                    bmp.Save(savedPath, ImageFormat.Png);

                    // Also copy to Windows Clipboard on STA thread so Ctrl+V works immediately!
                    try
                    {
                        Bitmap clipBmp = (Bitmap)bmp.Clone();
                        Thread sta = new Thread(() =>
                        {
                            try { WinForms.Clipboard.SetImage(clipBmp); } catch { }
                            finally { clipBmp.Dispose(); }
                        });
                        sta.SetApartmentState(ApartmentState.STA);
                        sta.Start();
                        sta.Join(800);
                    }
                    catch { }
                }
                return "📸 Ekran görüntüsü kaydedildi & panoya kopyalandı ✓ -> " + Path.GetFileName(savedPath);
            }
            catch (Exception ex) { return "SS hatası: " + ex.Message; }
        }

        public static string StartLiveRecording(int fps)
        {
            if (IsLiveRecording) return "Kayıt zaten devam ediyor!";
            string ff = FindFfmpegExe();
            if (string.IsNullOrEmpty(ff)) return "Önce '📥 Video Motoru (FFmpeg) Kur' butonuna tıkla!";
            EnsureDirs();
            try
            {
                _currentLiveOutFile = Path.Combine(VideoDir, "Kayit_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".mp4");
                int f = (fps == 60) ? 60 : 30;
                // High speed H.264 desktop capture (gdigrab)
                string args = string.Format(
                    "-y -f gdigrab -framerate {0} -i desktop -c:v libx264 -preset ultrafast -crf 22 -pix_fmt yuv420p \"{1}\"",
                    f, _currentLiveOutFile);

                ProcessStartInfo psi = new ProcessStartInfo(ff, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                _liveRecProc = Process.Start(psi);
                LiveStartTime = DateTime.Now;
                return "🔴 Canlı Ekran Kaydı Başladı (" + f + " FPS) -> " + Path.GetFileName(_currentLiveOutFile);
            }
            catch (Exception ex) { return "Kayıt başlatma hatası: " + ex.Message; }
        }

        public static string StopLiveRecording()
        {
            if (!IsLiveRecording) return "Aktif canlı kayıt yok.";
            try
            {
                // Graceful stop by sending 'q' to ffmpeg stdin so MP4 moov atom finalizes cleanly!
                try { _liveRecProc.StandardInput.WriteLine("q"); _liveRecProc.StandardInput.Flush(); } catch { }
                if (!_liveRecProc.WaitForExit(5000))
                {
                    try { _liveRecProc.Kill(); } catch { }
                }
                _liveRecProc.Dispose();
                _liveRecProc = null;
                return "⏹ Kayıt tamamlandı ✓ -> " + Path.GetFileName(_currentLiveOutFile);
            }
            catch (Exception ex) { return "Kayıt durdurma hatası: " + ex.Message; }
        }

        public static string StartInstantReplay(int minutes, int fps)
        {
            if (IsReplayRunning) StopInstantReplay();
            string ff = FindFfmpegExe();
            if (string.IsNullOrEmpty(ff)) return "Önce '📥 Video Motoru (FFmpeg) Kur' butonuna tıkla!";
            EnsureDirs();
            try
            {
                // Clean old temp segments
                foreach (string old in Directory.GetFiles(ReplayTempDir, "seg_*.ts"))
                {
                    try { File.Delete(old); } catch { }
                }

                if (minutes < 1) minutes = 1;
                if (minutes > 30) minutes = 30;
                ReplayMinutes = minutes;

                // 30-second MPEG-TS rolling ring buffer segments (zero disk bloat, 1-second lossless concat!)
                // e.g. 20 mins = 40 segments of 30s (+2 buffer)
                int segSec = 30;
                int wrapCount = (minutes * 60 / segSec) + 2;
                int f = (fps == 60) ? 60 : 30;
                string segPattern = Path.Combine(ReplayTempDir, "seg_%03d.ts");

                string args = string.Format(
                    "-y -f gdigrab -framerate {0} -i desktop -c:v libx264 -preset ultrafast -crf 24 -g {1} -pix_fmt yuv420p -f segment -segment_time {2} -segment_wrap {3} -reset_timestamps 1 \"{4}\"",
                    f, f * 2, segSec, wrapCount, segPattern);

                ProcessStartInfo psi = new ProcessStartInfo(ff, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                _replayProc = Process.Start(psi);
                return string.Format("⏪ Geçmişe Dönük Kayıt (Instant Replay) AKTİF — Son {0} dakika ({1} FPS) bellekte tutuluyor ✓", minutes, f);
            }
            catch (Exception ex) { return "Replay başlatma hatası: " + ex.Message; }
        }

        public static string StopInstantReplay()
        {
            if (!IsReplayRunning) return "Geçmişe dönük kayıt zaten kapalı.";
            try
            {
                try { _replayProc.StandardInput.WriteLine("q"); _replayProc.StandardInput.Flush(); } catch { }
                if (!_replayProc.WaitForExit(3000)) { try { _replayProc.Kill(); } catch { } }
                _replayProc.Dispose();
                _replayProc = null;
                return "Geçmişe dönük kayıt (Instant Replay) durduruldu.";
            }
            catch (Exception ex) { return "Durdurma hatası: " + ex.Message; }
        }

        public static string SaveInstantReplayNow()
        {
            string ff = FindFfmpegExe();
            if (string.IsNullOrEmpty(ff)) return "FFmpeg bulunamadı!";
            if (!Directory.Exists(ReplayTempDir)) return "Önce Geçmişe Dönük Kayıt'ı (Instant Replay) başlat!";
            try
            {
                // Pick completed segments sorted chronologically by LastWriteTime
                FileInfo[] segs = new DirectoryInfo(ReplayTempDir).GetFiles("seg_*.ts")
                    .Where(x => x.Length > 1024)
                    .OrderBy(x => x.LastWriteTimeUtc)
                    .ToArray();

                if (segs.Length == 0) return "Henüz kaydedilecek segment birikmedi (en az ~30 sn bekle).";

                // Skip the very newest segment if ffmpeg is actively writing to it (unless only 1 exists)
                List<FileInfo> toUse = segs.Length > 1 ? segs.Take(segs.Length - 1).ToList() : segs.ToList();
                int maxSegs = Math.Max(1, (ReplayMinutes > 0 ? ReplayMinutes : 20) * 2);
                if (toUse.Count > maxSegs) toUse = toUse.Skip(toUse.Count - maxSegs).ToList();

                string listFile = Path.Combine(ReplayTempDir, "concat_list.txt");
                StringBuilder sb = new StringBuilder();
                foreach (FileInfo fi in toUse)
                {
                    sb.AppendLine("file '" + fi.FullName.Replace("'", "'\\''") + "'");
                }
                File.WriteAllText(listFile, sb.ToString(), new UTF8Encoding(false));

                EnsureDirs();
                string outMp4 = Path.Combine(ReplayDir, string.Format("Replay_Son{0}dk_{1}.mp4",
                    ReplayMinutes > 0 ? ReplayMinutes : 20, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss")));

                ProcessStartInfo psi = new ProcessStartInfo(ff,
                    string.Format("-y -f concat -safe 0 -i \"{0}\" -c copy -movflags +faststart \"{1}\"", listFile, outMp4))
                {
                    UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
                };
                using (Process p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(30000);
                }

                if (File.Exists(outMp4) && new FileInfo(outMp4).Length > 1024)
                {
                    double mb = Math.Round(new FileInfo(outMp4).Length / 1048576.0, 1);
                    return string.Format("⏪ Son ~{0} dk kaydedildi! ({1} MB) -> {2}", Math.Max(1, toUse.Count / 2), mb, Path.GetFileName(outMp4));
                }
                return "Replay birleştirilemedi (segment henüz tamamlanmamış olabilir).";
            }
            catch (Exception ex) { return "Replay kayıt hatası: " + ex.Message; }
        }

        public static void ShutdownAll()
        {
            if (IsLiveRecording) StopLiveRecording();
            if (IsReplayRunning) StopInstantReplay();
        }
    }
}
