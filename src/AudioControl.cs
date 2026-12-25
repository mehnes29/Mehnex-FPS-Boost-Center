using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SistemMonitoru
{
    internal class AudioEndpointInfo
    {
        public string Id;
        public string Name;
        public bool IsDefault;
        public bool IsCapture;
        public override string ToString() { return IsDefault ? (Name + "  (Varsayılan)") : Name; }
    }

    internal static class AudioControl
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class MMDeviceEnumeratorCom { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IMMDeviceCollection ppDevices);
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
            int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            int GetCount(out uint pcDevices);
            int Item(uint nDevice, out IMMDevice ppDevice);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
            int OpenPropertyStore(int stgmAccess, out IPropertyStore ppProperties);
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
            int GetState(out int pdwState);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROPERTYKEY { public Guid fmtid; public uint pid; }

        [StructLayout(LayoutKind.Explicit)]
        private struct PROPVARIANT
        {
            [FieldOffset(0)] public ushort vt;
            [FieldOffset(8)] public IntPtr ptrVal;
        }

        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            int GetCount(out uint cProps);
            int GetAt(uint iProp, out PROPERTYKEY pkey);
            int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            int RegisterControlChangeNotify(IntPtr p); int UnregisterControlChangeNotify(IntPtr p);
            int GetChannelCount(out uint c); int SetMasterVolumeLevel(float l, ref Guid g);
            int SetMasterVolumeLevelScalar(float l, ref Guid g); int GetMasterVolumeLevel(out float l);
            int GetMasterVolumeLevelScalar(out float l); int SetChannelVolumeLevel(uint n, float l, ref Guid g);
            int SetChannelVolumeLevelScalar(uint n, float l, ref Guid g); int GetChannelVolumeLevel(uint n, out float l);
            int GetChannelVolumeLevelScalar(uint n, out float l); int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g);
            int GetMute(out bool m);
        }

        [DllImport("ole32.dll")]
        private static extern int PropVariantClear(ref PROPVARIANT pvar);

        private static readonly PROPERTYKEY PKEY_Device_FriendlyName = new PROPERTYKEY
        {
            fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
            pid = 14
        };

        private static string ReadFriendlyName(IMMDevice dev)
        {
            try
            {
                IPropertyStore store;
                if (dev.OpenPropertyStore(0, out store) != 0 || store == null) return "Ses Cihazı";
                PROPERTYKEY key = PKEY_Device_FriendlyName;
                PROPVARIANT pv;
                if (store.GetValue(ref key, out pv) == 0)
                {
                    try
                    {
                        if (pv.vt == 31 && pv.ptrVal != IntPtr.Zero) // VT_LPWSTR
                            return Marshal.PtrToStringUni(pv.ptrVal) ?? "Ses Cihazı";
                    }
                    finally { PropVariantClear(ref pv); }
                }
            }
            catch { }
            return "Ses Cihazı";
        }

        public static List<AudioEndpointInfo> GetEndpoints(bool isCapture)
        {
            List<AudioEndpointInfo> list = new List<AudioEndpointInfo>();
            try
            {
                int flow = isCapture ? 1 : 0;
                IMMDeviceEnumerator en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                string defId = "";
                try
                {
                    IMMDevice defDev;
                    if (en.GetDefaultAudioEndpoint(flow, 0, out defDev) == 0 && defDev != null)
                        defDev.GetId(out defId);
                }
                catch { }

                IMMDeviceCollection col;
                if (en.EnumAudioEndpoints(flow, 1 /*DEVICE_STATE_ACTIVE*/, out col) != 0 || col == null)
                    return list;

                uint count;
                col.GetCount(out count);
                for (uint i = 0; i < count; i++)
                {
                    IMMDevice dev;
                    if (col.Item(i, out dev) != 0 || dev == null) continue;
                    string id;
                    dev.GetId(out id);
                    string name = ReadFriendlyName(dev);
                    list.Add(new AudioEndpointInfo
                    {
                        Id = id,
                        Name = name,
                        IsDefault = string.Equals(id, defId, StringComparison.OrdinalIgnoreCase),
                        IsCapture = isCapture
                    });
                }
            }
            catch { }
            return list;
        }

        private static IAudioEndpointVolume GetVol(bool isMic, string deviceId = null)
        {
            try
            {
                IMMDeviceEnumerator en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                IMMDevice dev = null;
                if (!string.IsNullOrEmpty(deviceId))
                    en.GetDevice(deviceId, out dev);
                if (dev == null)
                    en.GetDefaultAudioEndpoint(isMic ? 1 : 0, 0, out dev);
                if (dev == null) return null;
                Guid iid = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
                object o;
                if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) return null;
                return (IAudioEndpointVolume)o;
            }
            catch { return null; }
        }

        public static int GetVolume(bool isMic, string deviceId = null)
        {
            try { var v = GetVol(isMic, deviceId); if (v == null) return 50; float f; v.GetMasterVolumeLevelScalar(out f); return (int)Math.Round(f * 100); }
            catch { return 50; }
        }

        public static void SetVolume(bool isMic, int pct, string deviceId = null)
        {
            try { var v = GetVol(isMic, deviceId); if (v == null) return; Guid g = Guid.Empty; v.SetMasterVolumeLevelScalar(Math.Max(0f, Math.Min(1f, pct / 100f)), ref g); }
            catch { }
        }

        public static bool GetMute(bool isMic, string deviceId = null)
        {
            try { var v = GetVol(isMic, deviceId); if (v == null) return false; bool m; v.GetMute(out m); return m; }
            catch { return false; }
        }

        public static void SetMute(bool isMic, bool mute, string deviceId = null)
        {
            try { var v = GetVol(isMic, deviceId); if (v == null) return; Guid g = Guid.Empty; v.SetMute(mute, ref g); }
            catch { }
        }

        private static string CustomEqFile
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KontrolPanel");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "custom_eq_profiles.txt");
            }
        }

        public static Dictionary<string, double[]> GetGameEqPresets()
        {
            var d = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
            d["Düz (0 dB — Referans)"]             = new double[] {  0,  0,  0,  0,  0,  0,  0,  0,  0,  0 };
            d["VALORANT (Ayak Sesi & Netlik)"]     = new double[] { -3, -2, -1,  1,  2,  4,  6,  6,  4,  2 };
            d["CS2 (Step & Flash Netliği)"]        = new double[] { -2, -1,  0,  1,  3,  4,  6,  5,  3,  1 };
            d["PUBG / Battle Royale (Uzak Step)"]  = new double[] { -3, -2,  0,  2,  3,  5,  6,  5,  4,  2 };
            d["Apex Legends (Yön Tayini)"]         = new double[] { -2, -1,  1,  2,  2,  4,  5,  5,  4,  3 };
            d["Call of Duty / Warzone"]            = new double[] { -2,  0,  1,  2,  3,  4,  6,  6,  3,  2 };
            d["Fortnite (İnşa & Ayak Sesi)"]       = new double[] { -1,  0,  1,  2,  3,  4,  5,  4,  3,  2 };
            d["Rainbow Six Siege (Duvar Arkası)"]  = new double[] { -4, -3, -1,  2,  4,  5,  6,  5,  3,  1 };
            d["Escape from Tarkov (Ultra Step)"]   = new double[] { -4, -3, -2,  1,  3,  5,  7,  6,  4,  2 };
            d["Rust / Hayatta Kalma"]              = new double[] { -2, -1,  0,  2,  3,  5,  5,  5,  3,  2 };
            d["League of Legends / MOBA"]          = new double[] {  0,  1,  1,  2,  3,  4,  3,  2,  1,  0 };
            d["GTA V / RP (Sinematik + Ses)"]      = new double[] {  3,  2,  1,  1,  2,  3,  2,  2,  2,  1 };
            d["FIFA / EA FC (Stadyum & Spiker)"]   = new double[] {  3,  2,  1,  2,  3,  3,  2,  2,  1,  1 };
            d["Minecraft / Rahat Oyun"]            = new double[] {  2,  2,  1,  0,  1,  1,  2,  2,  2,  1 };
            d["Hikaye / RPG (Geniş Sahne)"]        = new double[] {  4,  3,  2,  1,  0,  1,  2,  3,  4,  3 };
            d["Yarış / Simülasyon (Motor Bass)"]   = new double[] {  5,  4,  3,  2,  1,  1,  2,  3,  2,  1 };
            d["Sinema / Film (Derin Bass & Net)"]  = new double[] {  5,  4,  2,  1,  2,  3,  3,  2,  2,  1 };
            d["Müzik — Bass Boost"]                = new double[] {  6,  5,  4,  2,  0,  0,  1,  2,  2,  1 };
            d["Müzik — EDM / Elektronik"]          = new double[] {  5,  4,  2,  0,  0,  1,  3,  4,  4,  3 };
            d["Müzik — Rock / Metal"]              = new double[] {  4,  3,  1, -1,  0,  2,  4,  4,  3,  2 };
            d["Müzik — Vokal / Akustik"]           = new double[] { -2, -1,  0,  2,  4,  5,  4,  2,  1,  0 };
            d["Müzik — Lo-Fi / Chill"]             = new double[] {  3,  2,  1,  1,  0, -1, -1, -2, -2, -3 };
            d["Podcast / Yayıncı Netliği"]         = new double[] { -4, -2,  0,  3,  5,  5,  3,  1,  0, -1 };
            d["Discord / Sohbet (Net Konuşma)"]    = new double[] { -3, -2, -1,  2,  5,  5,  4,  2,  0, -1 };

            // Merge user's saved custom EQ profiles!
            try
            {
                if (File.Exists(CustomEqFile))
                {
                    foreach (string line in File.ReadAllLines(CustomEqFile))
                    {
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string nm = line.Substring(0, eq).Trim();
                        string[] parts = line.Substring(eq + 1).Split(',');
                        if (parts.Length == 10)
                        {
                            double[] arr = new double[10];
                            bool ok = true;
                            for (int i = 0; i < 10; i++)
                                if (!double.TryParse(parts[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out arr[i])) { ok = false; break; }
                            if (ok) d[nm] = arr;
                        }
                    }
                }
            }
            catch { }
            return d;
        }

        public static void SaveCustomEqProfile(string name, double[] gains)
        {
            if (string.IsNullOrWhiteSpace(name) || gains == null || gains.Length != 10) return;
            string cleanName = "★ " + name.Trim().Replace("=", "-").Replace("★", "").Trim();
            var lines = new List<string>();
            try
            {
                if (File.Exists(CustomEqFile))
                    foreach (string l in File.ReadAllLines(CustomEqFile))
                        if (!l.StartsWith(cleanName + "=", StringComparison.OrdinalIgnoreCase)) lines.Add(l);
                StringBuilder sb = new StringBuilder(cleanName + "=");
                for (int i = 0; i < 10; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "{0:0.0}", gains[i]);
                }
                lines.Add(sb.ToString());
                File.WriteAllLines(CustomEqFile, lines.ToArray());
            }
            catch { }
        }

        public static bool DeleteCustomEqProfile(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || !name.StartsWith("★")) return false;
            try
            {
                if (!File.Exists(CustomEqFile)) return false;
                var kept = new List<string>();
                bool removed = false;
                foreach (string l in File.ReadAllLines(CustomEqFile))
                {
                    if (l.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase)) removed = true;
                    else kept.Add(l);
                }
                File.WriteAllLines(CustomEqFile, kept.ToArray());
                return removed;
            }
            catch { return false; }
        }

        public static string SaveEq10Band(double[] gains)
        {
            int[] freqs = { 31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };
            StringBuilder sb = new StringBuilder("GraphicEQ: ");
            for (int i = 0; i < 10; i++)
            {
                if (i > 0) sb.Append("; ");
                sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "{0} {1:0.0}", freqs[i], gains[i]);
            }
            string eqLine = sb.ToString();
            try
            {
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "kontrolpanel_eq.txt"), eqLine + "\r\n", new UTF8Encoding(false));
                string apoDir = @"C:\Program Files\EqualizerAPO\config";
                if (Directory.Exists(apoDir))
                {
                    File.WriteAllText(Path.Combine(apoDir, "kontrolpanel_eq.txt"), eqLine + "\r\n", new UTF8Encoding(false));
                    string mainCfg = Path.Combine(apoDir, "config.txt");
                    string txt = File.Exists(mainCfg) ? File.ReadAllText(mainCfg) : "";
                    if (!txt.Contains("Include: kontrolpanel_eq.txt"))
                        File.AppendAllText(mainCfg, "\r\nInclude: kontrolpanel_eq.txt\r\n");
                    return "Equalizer APO'ya canlı uygulandı ✓ (Kulaklığın seçili değilse 'APO Cihaz Seç'e bas)";
                }
                return "EQ profili kaydedildi (Canlı EQ için Equalizer APO kurulu olmalı).";
            }
            catch (Exception ex) { return "EQ hatası: " + ex.Message; }
        }

        public static Dictionary<string, double[]> GetMicEqPresets()
        {
            var d = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
            d["Düz / Doğal (0 dB)"]                  = new double[] {  0,  0,  0,  0,  0,  0,  0,  0,  0,  0 };
            d["Yayıncı / Podcast (Sıcak & Tok)"]     = new double[] { -6, -2,  3,  2, -1,  1,  3,  4,  2,  0 };
            d["CS2 / Valorant (Net & Berrak İletişim)"] = new double[] { -10, -8, -3,  0,  1,  3,  5,  4,  2, -1 };
            d["Gürültü & Fan Filtresi (High-Pass)"]  = new double[] { -12, -10, -4,  0,  1,  2,  3,  3,  1, -2 };
            d["Derin Radyo / Bass Vokal"]            = new double[] { -4,  2,  5,  3, -1,  0,  2,  3,  2,  0 };
            d["Tiz & Kristal Netlik (Discord)"]      = new double[] { -8, -5, -1,  1,  2,  3,  5,  6,  4,  1 };
            return d;
        }

        public static string SaveMicEq10Band(double[] gains, double preampDb = 0.0)
        {
            int[] freqs = { 31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Stage: capture");
            if (Math.Abs(preampDb) > 0.05)
                sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "Preamp: {0:0.0} dB\r\n", preampDb);
            sb.Append("GraphicEQ: ");
            for (int i = 0; i < 10; i++)
            {
                if (i > 0) sb.Append("; ");
                sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "{0} {1:0.0}", freqs[i], gains[i]);
            }
            sb.AppendLine();
            string content = sb.ToString();
            try
            {
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "kontrolpanel_mic_eq.txt"), content, new UTF8Encoding(false));
                string apoDir = @"C:\Program Files\EqualizerAPO\config";
                if (Directory.Exists(apoDir))
                {
                    File.WriteAllText(Path.Combine(apoDir, "kontrolpanel_mic_eq.txt"), content, new UTF8Encoding(false));
                    string mainCfg = Path.Combine(apoDir, "config.txt");
                    string txt = File.Exists(mainCfg) ? File.ReadAllText(mainCfg) : "";
                    if (!txt.Contains("Include: kontrolpanel_mic_eq.txt"))
                        File.AppendAllText(mainCfg, "\r\nInclude: kontrolpanel_mic_eq.txt\r\n");
                    return "Mikrofon EQ Equalizer APO'ya canlı uygulandı ✓ (Capture cihazını APO Configurator'da işaretle)";
                }
                return "Mikrofon EQ kaydedildi (Canlı uygulama için Equalizer APO kurulu olmalı).";
            }
            catch (Exception ex) { return "Mikrofon EQ hatası: " + ex.Message; }
        }
    }
}
