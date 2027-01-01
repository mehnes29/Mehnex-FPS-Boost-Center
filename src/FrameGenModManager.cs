using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace SistemMonitoru
{
    internal class DetectedGameEntry
    {
        public string Name;
        public string RootDir;
        public string BinDir;
        public bool HasAntiCheat;
        public string AntiCheatReason;
        public bool HasInstalledMod;
        public override string ToString()
        {
            string tag = HasAntiCheat ? " [🚫 Anti-Cheat]" : (HasInstalledMod ? " [✓ Mod Kurulu]" : "");
            return Name + tag;
        }
    }

    internal static class FrameGenModManager
    {
        private const string ManifestFile = "mehnex_fg_manifest.txt";
        private const string BackupDirName = "_mehnex_fg_backup";

        private static readonly string[] BlockedGameKeywords = {
            "valorant", "counter-strike", "cs2", "csgo", "fortnite", "pubg", "apex legends",
            "call of duty", "warzone", "rainbow six", "r6siege", "rust", "tarkov", "escape from tarkov",
            "league of legends", "riot games", "destiny 2", "ea sports fc", "fifa", "fivem",
            "battlefield", "overwatch", "helldivers", "dead by daylight", "the finals", "lost ark",
            "genshin", "honkai", "war thunder", "world of tanks", "robocraft", "roblox", "paladins", "smite"
        };

        private static readonly string[] AntiCheatFileMarkers = {
            "easyanticheat", "beservice", "beclient", "battleye", "vgc.exe", "vgk.sys",
            "ricochet", "anticheat", "eac_launcher", "start_protected_game", "eaanticheat"
        };

        public static List<DetectedGameEntry> ScanInstalledSinglePlayerAndAllGames()
        {
            List<DetectedGameEntry> list = new List<DetectedGameEntry>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            List<string> searchRoots = new List<string>();
            string[] drives = { "C", "D", "E", "F", "G" };
            foreach (string d in drives)
            {
                string[] cands = {
                    d + @":\Program Files (x86)\Steam\steamapps\common",
                    d + @":\Program Files\Steam\steamapps\common",
                    d + @":\SteamLibrary\steamapps\common",
                    d + @":\Program Files\Epic Games",
                    d + @":\Epic Games",
                    d + @":\GOG Games",
                    d + @":\Games",
                    d + @":\Oyunlar"
                };
                foreach (string c in cands)
                    if (Directory.Exists(c)) searchRoots.Add(c);
            }

            foreach (string root in searchRoots)
            {
                try
                {
                    foreach (string gdir in Directory.GetDirectories(root))
                    {
                        string name = Path.GetFileName(gdir);
                        if (string.IsNullOrEmpty(name) || name.StartsWith("Steamworks") || name.StartsWith("Proton") || name.StartsWith("DirectX")) continue;
                        if (seen.Contains(gdir)) continue;
                        seen.Add(gdir);

                        DetectedGameEntry ent = InspectGameDirectory(name, gdir);
                        if (ent != null) list.Add(ent);
                    }
                }
                catch { }
            }

            list.Sort((a, b) =>
            {
                int c = a.HasAntiCheat.CompareTo(b.HasAntiCheat);
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        public static DetectedGameEntry InspectGameDirectory(string name, string rootDir)
        {
            if (string.IsNullOrEmpty(rootDir) || !Directory.Exists(rootDir)) return null;
            string binDir = ResolveBestBinaryDir(rootDir);
            string acReason;
            bool hasAc = DetectAntiCheat(name, rootDir, out acReason);
            bool hasMod = File.Exists(Path.Combine(binDir, ManifestFile));
            return new DetectedGameEntry
            {
                Name = name,
                RootDir = rootDir,
                BinDir = binDir,
                HasAntiCheat = hasAc,
                AntiCheatReason = acReason,
                HasInstalledMod = hasMod
            };
        }

        public static DetectedGameEntry InspectFromExePath(string exePath)
        {
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return null;
            string binDir = Path.GetDirectoryName(exePath) ?? "";
            string rootDir = binDir;
            try
            {
                string low = binDir.ToLowerInvariant();
                if (low.EndsWith(@"\bin\x64") || low.EndsWith(@"\binaries\win64"))
                {
                    DirectoryInfo p1 = Directory.GetParent(binDir);
                    if (p1 != null && p1.Parent != null) rootDir = p1.Parent.FullName;
                }
            }
            catch { }
            string name = Path.GetFileNameWithoutExtension(exePath);
            if (!string.IsNullOrEmpty(rootDir))
            {
                string folderName = Path.GetFileName(rootDir);
                if (!string.IsNullOrEmpty(folderName) && folderName.Length > 2) name = folderName;
            }
            string acReason;
            bool hasAc = DetectAntiCheat(name, rootDir, out acReason);
            return new DetectedGameEntry
            {
                Name = name,
                RootDir = rootDir,
                BinDir = binDir,
                HasAntiCheat = hasAc,
                AntiCheatReason = acReason,
                HasInstalledMod = File.Exists(Path.Combine(binDir, ManifestFile))
            };
        }

        private static string ResolveBestBinaryDir(string rootDir)
        {
            // Cyberpunk 2077 / REDengine: bin\x64
            string p1 = Path.Combine(rootDir, @"bin\x64");
            if (Directory.Exists(p1)) return p1;

            // Unreal Engine 4/5: *\Binaries\Win64
            try
            {
                string directUe = Path.Combine(rootDir, @"Binaries\Win64");
                if (Directory.Exists(directUe)) return directUe;
                foreach (string sub in Directory.GetDirectories(rootDir))
                {
                    string ue = Path.Combine(sub, @"Binaries\Win64");
                    if (Directory.Exists(ue)) return ue;
                }
            }
            catch { }

            string p2 = Path.Combine(rootDir, "x64");
            if (Directory.Exists(p2)) return p2;
            return rootDir;
        }

        private static bool DetectAntiCheat(string name, string rootDir, out string reason)
        {
            reason = "";
            string nl = (name ?? "").ToLowerInvariant();
            foreach (string kw in BlockedGameKeywords)
            {
                if (nl.Contains(kw))
                {
                    reason = "Online / Rekabetçi Oyun (" + kw + ")";
                    return true;
                }
            }
            try
            {
                foreach (string d in Directory.GetDirectories(rootDir))
                {
                    string dn = Path.GetFileName(d).ToLowerInvariant();
                    if (dn.Contains("easyanticheat") || dn.Contains("battleye") || dn.Contains("anticheat"))
                    {
                        reason = "Anti-Cheat Klasörü (" + Path.GetFileName(d) + ")";
                        return true;
                    }
                }
                foreach (string f in Directory.GetFiles(rootDir))
                {
                    string fn = Path.GetFileName(f).ToLowerInvariant();
                    foreach (string mk in AntiCheatFileMarkers)
                    {
                        if (fn.Contains(mk))
                        {
                            reason = "Anti-Cheat Dosyası (" + Path.GetFileName(f) + ")";
                            return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        public static string InstallModFolderIntoGame(DetectedGameEntry game, string modFolder)
        {
            if (game == null || string.IsNullOrEmpty(game.BinDir) || !Directory.Exists(game.BinDir))
                return "Önce hedef bir oyun seç.";
            if (game.HasAntiCheat)
                return "🚫 ENGELLENDİ (" + game.AntiCheatReason + "): Online / Anti-Cheat korumalı oyunlara DLL enjeksiyonu ban riski taşır! Sadece tek oyunculu (hikayeli) oyunlarda kullan.";
            if (string.IsNullOrEmpty(modFolder) || !Directory.Exists(modFolder))
                return "Geçerli bir mod klasörü seçilmedi.";

            try
            {
                string backupDir = Path.Combine(game.BinDir, BackupDirName);
                Directory.CreateDirectory(backupDir);
                List<string> installedFiles = new List<string>();
                string manifestPath = Path.Combine(game.BinDir, ManifestFile);
                if (File.Exists(manifestPath))
                {
                    foreach (string l in File.ReadAllLines(manifestPath, Encoding.UTF8))
                        if (!string.IsNullOrWhiteSpace(l)) installedFiles.Add(l.Trim());
                }

                int copied = 0;
                string[] allowedExts = { ".dll", ".ini", ".asi", ".json", ".toml", ".cfg", ".txt" };
                foreach (string src in Directory.GetFiles(modFolder))
                {
                    string ext = (Path.GetExtension(src) ?? "").ToLowerInvariant();
                    bool okExt = false;
                    foreach (string ae in allowedExts) if (ext == ae) { okExt = true; break; }
                    if (!okExt) continue;

                    string fn = Path.GetFileName(src);
                    if (fn.Equals("README.txt", StringComparison.OrdinalIgnoreCase)) continue;
                    // CRITICAL FIX: OptiScaler ships as "OptiScaler.dll" and MUST be renamed to "dxgi.dll" for games to load it!
                    string targetName = fn.Equals("OptiScaler.dll", StringComparison.OrdinalIgnoreCase) ? "dxgi.dll" : fn;
                    string dst = Path.Combine(game.BinDir, targetName);

                    // Backup any original file before overwriting
                    if (File.Exists(dst) && !installedFiles.Contains(targetName))
                    {
                        string bk = Path.Combine(backupDir, targetName);
                        if (!File.Exists(bk)) File.Copy(dst, bk, false);
                    }
                    File.Copy(src, dst, true);
                    if (!installedFiles.Contains(targetName)) installedFiles.Add(targetName);
                    copied++;
                }

                if (copied == 0)
                    return "Seçilen klasörde kurulacak .dll / .ini mod dosyası bulunamadı.";

                File.WriteAllLines(manifestPath, installedFiles.ToArray(), Encoding.UTF8);
                game.HasInstalledMod = true;
                bool hasOpti = installedFiles.Contains("dxgi.dll");
                string hint = hasOpti ? " (Oyun içinde 'Insert' tuşuna basarak OptiScaler Frame Gen menüsünü açabilirsin!)" : "";
                return "✓ " + game.Name + " içine " + copied + " mod dosyası güvenle kuruldu!" + hint + " [Hedef: " + game.BinDir + "]";
            }
            catch (Exception ex) { return "Mod kurulum hatası: " + ex.Message; }
        }

        public static string UninstallModFromGame(DetectedGameEntry game)
        {
            if (game == null || string.IsNullOrEmpty(game.BinDir)) return "Önce bir oyun seç.";
            string manifestPath = Path.Combine(game.BinDir, ManifestFile);
            string backupDir = Path.Combine(game.BinDir, BackupDirName);
            if (!File.Exists(manifestPath))
                return game.Name + " içinde Mehnex tarafından kurulmuş bir Frame Gen modu bulunamadı.";

            try
            {
                int removed = 0, restored = 0;
                foreach (string fn in File.ReadAllLines(manifestPath, Encoding.UTF8))
                {
                    if (string.IsNullOrWhiteSpace(fn)) continue;
                    string target = Path.Combine(game.BinDir, fn.Trim());
                    string bk = Path.Combine(backupDir, fn.Trim());
                    if (File.Exists(bk))
                    {
                        File.Copy(bk, target, true);
                        File.Delete(bk);
                        restored++;
                    }
                    else if (File.Exists(target))
                    {
                        File.Delete(target);
                        removed++;
                    }
                }
                File.Delete(manifestPath);
                try { if (Directory.Exists(backupDir) && Directory.GetFiles(backupDir).Length == 0) Directory.Delete(backupDir, false); } catch { }
                game.HasInstalledMod = false;
                return "✓ " + game.Name + " temizlendi (" + removed + " mod dosyası silindi, " + restored + " orijinal dosya geri yüklendi).";
            }
            catch (Exception ex) { return "Kaldırma hatası: " + ex.Message; }
        }

        public static string DownloadOfficialOptiScalerAndInstall(DetectedGameEntry game)
        {
            if (game == null) return "Önce listeden tek oyunculu bir oyun seç.";
            if (game.HasAntiCheat)
                return "🚫 ENGELLENDİ (" + game.AntiCheatReason + "): Online / Anti-Cheat oyunlara OptiScaler kurulamaz!";

            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
                string json;
                using (WebClient wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "MehnexFPSBoostCenter/4.2");
                    json = wc.DownloadString("https://api.github.com/repos/optiscaler/OptiScaler/releases/latest");
                }
                Match m = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+\\.(?:zip|7z))\"", RegexOptions.IgnoreCase);
                if (!m.Success)
                {
                    Process.Start("https://github.com/optiscaler/OptiScaler/releases/latest");
                    return "Resmi OptiScaler GitHub sayfası açıldı — arşivi indirip 'Kendi Klasöründen Kur' ile oyuna aktarabilirsin.";
                }

                string dlUrl = m.Groups[1].Value;
                bool is7z = dlUrl.EndsWith(".7z", StringComparison.OrdinalIgnoreCase);
                string tmpArch = Path.Combine(Path.GetTempPath(), is7z ? "Mehnex_OptiScaler_Latest.7z" : "Mehnex_OptiScaler_Latest.zip");
                string tmpExt = Path.Combine(Path.GetTempPath(), "Mehnex_OptiScaler_Extract");
                if (Directory.Exists(tmpExt)) Directory.Delete(tmpExt, true);
                Directory.CreateDirectory(tmpExt);

                using (WebClient wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "MehnexFPSBoostCenter/5.0");
                    wc.DownloadFile(dlUrl, tmpArch);
                }

                bool extracted = false;
                if (is7z)
                {
                    // Windows 11 built-in tar.exe natively extracts .7z archives!
                    try
                    {
                        ProcessStartInfo tPsi = new ProcessStartInfo("tar.exe", "-xf \"" + tmpArch + "\" -C \"" + tmpExt + "\"")
                        { UseShellExecute = false, CreateNoWindow = true };
                        using (Process p = Process.Start(tPsi)) { if (p != null) { p.WaitForExit(30000); extracted = (p.ExitCode == 0); } }
                    }
                    catch { }
                    if (!extracted)
                    {
                        string z7 = @"C:\Program Files\7-Zip\7z.exe";
                        if (File.Exists(z7))
                        {
                            try
                            {
                                ProcessStartInfo zPsi = new ProcessStartInfo(z7, "x -y -o\"" + tmpExt + "\" \"" + tmpArch + "\"")
                                { UseShellExecute = false, CreateNoWindow = true };
                                using (Process p = Process.Start(zPsi)) { if (p != null) { p.WaitForExit(30000); extracted = (p.ExitCode == 0); } }
                            }
                            catch { }
                        }
                    }
                    if (!extracted)
                    {
                        Process.Start("https://github.com/optiscaler/OptiScaler/releases/latest");
                        return "OptiScaler .7z arşivi indirildi ama sistemde 7-Zip/Win11 tar bulunamadı — resmi sayfa açıldı, çıkarıp 'Kendi Klasöründen Kur' kullanabilirsin.";
                    }
                }
                else
                {
                    ProcessStartInfo psi = new ProcessStartInfo("powershell.exe", "-NoProfile -Command \"Expand-Archive -LiteralPath '" + tmpArch + "' -DestinationPath '" + tmpExt + "' -Force\"")
                    { UseShellExecute = false, CreateNoWindow = true };
                    using (Process p = Process.Start(psi)) { if (p != null) p.WaitForExit(30000); }
                }

                // Locate folder containing the extracted DLLs (in case archive has a nested root folder)
                string modDir = tmpExt;
                if (Directory.GetFiles(tmpExt, "*.dll").Length == 0)
                {
                    foreach (string sub in Directory.GetDirectories(tmpExt))
                    {
                        if (Directory.GetFiles(sub, "*.dll").Length > 0) { modDir = sub; break; }
                    }
                }

                string res = InstallModFolderIntoGame(game, modDir);
                try { File.Delete(tmpArch); Directory.Delete(tmpExt, true); } catch { }
                return "OptiScaler (Resmi GitHub) → " + res;
            }
            catch (Exception ex)
            {
                try { Process.Start("https://github.com/optiscaler/OptiScaler/releases/latest"); } catch { }
                return "OptiScaler indirilemedi (" + ex.Message + ") — resmi GitHub sayfası açıldı.";
            }
        }
    }
}
