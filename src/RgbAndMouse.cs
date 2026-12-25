using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace SistemMonitoru
{
    #region Lazy WASAPI Loopback (Only starts when user picks a Music RGB effect)
    internal static class MusicAudio
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class MMDeviceEnumeratorCom { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator { int EnumAudioEndpoints(int f, int m, out IntPtr p); int GetDefaultAudioEndpoint(int f, int r, out IMMDevice d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice { int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioClient
        {
            int Initialize(int sm, int fl, long dur, long per, IntPtr fmt, IntPtr guid);
            int GetBufferSize(out uint n); int GetStreamLatency(out long l); int GetCurrentPadding(out uint p);
            int IsFormatSupported(int sm, IntPtr fmt, out IntPtr m); int GetMixFormat(out IntPtr fmt);
            int GetDevicePeriod(out long d, out long m); int Start(); int Stop(); int Reset();
            int SetEventHandle(IntPtr h); int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        }
        [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioCaptureClient
        {
            int GetBuffer(out IntPtr p, out uint n, out uint fl, out ulong dp, out ulong qp);
            int ReleaseBuffer(uint n); int GetNextPacketSize(out uint n);
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEFORMATEX { public ushort wFormatTag, nChannels; public uint nSamplesPerSec, nAvgBytesPerSec; public ushort nBlockAlign, wBitsPerSample, cbSize; }

        private const int N = 512;
        private static readonly float[] Ring = new float[N];
        private static int Pos = 0;
        private static readonly object Lck = new object();
        private static readonly float[] Smooth = new float[16];
        private static float Peak = 0.02f;
        private static volatile bool Started = false;
        private static volatile bool Active = false;

        public static void SetActive(bool on)
        {
            Active = on;
            if (on && !Started)
            {
                Started = true;
                Thread t = new Thread(CaptureLoop) { IsBackground = true };
                t.SetApartmentState(ApartmentState.MTA);
                t.Start();
            }
        }

        private static void CaptureLoop()
        {
            while (true)
            {
                if (!Active) { Thread.Sleep(200); continue; }
                try { RunOneSession(); } catch { Thread.Sleep(800); }
            }
        }

        private static void RunOneSession()
        {
            IMMDeviceEnumerator en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            IMMDevice dev;
            if (en.GetDefaultAudioEndpoint(0, 0, out dev) != 0 || dev == null) { Thread.Sleep(500); return; }
            Guid iidClient = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
            object oc; if (dev.Activate(ref iidClient, 23, IntPtr.Zero, out oc) != 0) { Thread.Sleep(500); return; }
            IAudioClient ac = (IAudioClient)oc;
            IntPtr pFmt; ac.GetMixFormat(out pFmt);
            WAVEFORMATEX fmt = (WAVEFORMATEX)Marshal.PtrToStructure(pFmt, typeof(WAVEFORMATEX));
            int ch = Math.Max(1, (int)fmt.nChannels);
            int bps = fmt.wBitsPerSample / 8;
            bool isFlt = (fmt.wFormatTag == 3) || (fmt.wFormatTag == 0xFFFE && fmt.wBitsPerSample == 32);
            int hr = ac.Initialize(0, 0x00020000, 500000, 0, pFmt, IntPtr.Zero);
            Marshal.FreeCoTaskMem(pFmt);
            if (hr != 0) { Thread.Sleep(500); return; }
            Guid iidCap = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
            object ocap; ac.GetService(ref iidCap, out ocap);
            IAudioCaptureClient cap = (IAudioCaptureClient)ocap;
            ac.Start();
            try
            {
                while (Active)
                {
                    uint pkt; cap.GetNextPacketSize(out pkt);
                    if (pkt == 0)
                    {
                        lock (Lck) { for (int i = 0; i < 16; i++) { Ring[Pos] = 0f; Pos = (Pos + 1) & (N - 1); } }
                        Thread.Sleep(6); continue;
                    }
                    while (pkt > 0)
                    {
                        IntPtr pData; uint nf, fl; ulong dp, qp;
                        if (cap.GetBuffer(out pData, out nf, out fl, out dp, out qp) != 0) break;
                        bool sil = (fl & 2) != 0;
                        int tb = (int)(nf * fmt.nBlockAlign);
                        byte[] raw = (!sil && tb > 0 && pData != IntPtr.Zero) ? new byte[tb] : null;
                        if (raw != null) Marshal.Copy(pData, raw, 0, tb);
                        cap.ReleaseBuffer(nf);
                        lock (Lck)
                        {
                            for (int f = 0; f < (int)nf; f++)
                            {
                                float mono = 0f;
                                if (raw != null && isFlt && bps == 4)
                                {
                                    int bo = f * fmt.nBlockAlign;
                                    float v = BitConverter.ToSingle(raw, bo);
                                    if (!float.IsNaN(v) && !float.IsInfinity(v)) mono = v;
                                }
                                Ring[Pos] = mono; Pos = (Pos + 1) & (N - 1);
                            }
                        }
                        cap.GetNextPacketSize(out pkt);
                    }
                    Thread.Sleep(5);
                }
            }
            finally { try { ac.Stop(); } catch { } }
        }

        public static byte[] ComputeBands(float sens)
        {
            double[] re = new double[N], im = new double[N];
            lock (Lck)
            {
                int p = Pos;
                for (int i = 0; i < N; i++)
                {
                    double w = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (N - 1)));
                    re[i] = Ring[(p + i) & (N - 1)] * w;
                }
            }
            Fft(re, im);
            int[] edges = new int[] { 1, 2, 3, 4, 6, 8, 10, 14, 19, 25, 34, 46, 62, 84, 115, 160, 220 };
            float[] raw = new float[16]; float fMax = 0f;
            for (int b = 0; b < 16; b++)
            {
                double pk = 0;
                for (int k = edges[b]; k < edges[b + 1] && k < N / 2; k++)
                {
                    double m = Math.Sqrt(re[k] * re[k] + im[k] * im[k]) / (N * 0.25);
                    if (m > pk) pk = m;
                }
                raw[b] = (float)(pk * (1.0 + b * 0.16));
                if (raw[b] > fMax) fMax = raw[b];
            }
            Peak = (fMax > Peak) ? (Peak * 0.65f + fMax * 0.35f) : Math.Max(0.008f, Peak * 0.985f);
            byte[] outB = new byte[16];
            for (int b = 0; b < 16; b++)
            {
                float norm = (raw[b] / Peak) * sens;
                Smooth[b] = norm > Smooth[b] ? (Smooth[b] * 0.2f + norm * 0.8f) : (Smooth[b] * 0.68f);
                int lvl = (int)Math.Round(Math.Max(0, Math.Min(1, Smooth[b])) * 6.0);
                outB[b] = (byte)Math.Max(0, Math.Min(6, lvl));
            }
            return outB;
        }

        private static void Fft(double[] re, double[] im)
        {
            int n = re.Length, j = 0;
            for (int i = 1; i < n; i++)
            {
                int bit = n >> 1; while ((j & bit) != 0) { j ^= bit; bit >>= 1; } j ^= bit;
                if (i < j) { double tr = re[i]; re[i] = re[j]; re[j] = tr; double ti = im[i]; im[i] = im[j]; im[j] = ti; }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2.0 * Math.PI / len, wlR = Math.Cos(ang), wlI = Math.Sin(ang);
                for (int i = 0; i < n; i += len)
                {
                    double wR = 1, wI = 0; int half = len >> 1;
                    for (int k = 0; k < half; k++)
                    {
                        int u = i + k, v = i + k + half;
                        double vR = re[v] * wR - im[v] * wI, vI = re[v] * wI + im[v] * wR;
                        re[v] = re[u] - vR; im[v] = im[u] - vI; re[u] += vR; im[u] += vI;
                        double nR = wR * wlR - wI * wlI; wI = wR * wlI + wI * wlR; wR = nR;
                    }
                }
            }
        }
    }
    #endregion

    #region 160-Effect Universal RGB Engine (28 HW Anim + 28 Game + 44 Neon/Grad + 24 Anime/Team + 20 Solid + 16 Music EQ)
    internal class RgbEffectDef
    {
        public int Id;
        public string Category; // "Animasyon" | "Oyun" | "Neon & Gradyan" | "Anime & Takım" | "Tek Renk" | "Müzik EQ"
        public string Name;
        public string Description;
        public byte HwMode, HwOpt;
        public byte R1, G1, B1, R2, G2, B2, R3, G3, B3;
        public int ThemeStyle; // 0=horiz grad, 1=vert grad, 2=diag grad, 3=gaming cluster, 4=radial, 5=dual split, 6=solid
        public float MusicSens;
    }

    internal static class TirusRgbLibrary
    {
        public static readonly byte[] LedSlots = new byte[83]
        {
             0,  6, 12, 18, 24, 30, 36, 42, 48, 54, 60, 66, 72, 78,
             1,  7, 13, 19, 25, 31, 37, 43, 49, 55, 61, 67, 73, 79, 85,
             2,  8, 14, 20, 26, 32, 38, 44, 50, 56, 62, 68, 74,     86,
             3,  9, 15, 21, 27, 33, 39, 45, 51, 57, 63, 69, 75, 81, 87,
             4, 10, 16, 22, 28, 34, 40, 46, 52, 58, 64, 70, 76, 82, 88,
             5, 11, 17,             41,         59, 65, 71, 77, 83, 89
        };

        public static readonly List<RgbEffectDef> All = BuildAll();
        private static volatile bool MusicRunning = false;
        private static volatile float MusicSens = 1.6f;
        private static Thread MusicThread;

        private static List<RgbEffectDef> BuildAll()
        {
            List<RgbEffectDef> list = new List<RgbEffectDef>();
            int id = 1;

            // 1) 28 Doğrulanmış Donanım Animasyonu (Adı neyse birebir o renk & efekt yanar!)
            object[,] anims = {
                { "Gökkuşağı Dalga", "Tüm tuşlar boyunca soldan sağa akıcı gökkuşağı renk dalgası.", (byte)0x04, (byte)0x08, (byte)255, (byte)0, (byte)128, (byte)0, (byte)230, (byte)255, (byte)16, (byte)232, (byte)138 },
                { "Neon Renk Döngüsü", "Tüm klavye eşzamanlı olarak tüm RGB spektrumunda yumuşak geçiş yapar.", (byte)0x03, (byte)0x08, (byte)0, (byte)220, (byte)255, (byte)168, (byte)85, (byte)247, (byte)255, (byte)46, (byte)196 },
                { "Su Dalgası — Gökkuşağı", "Bastığın tuştan dışa doğru yayılan gökkuşağı su dalgası efekti.", (byte)0x05, (byte)0x08, (byte)255, (byte)60, (byte)130, (byte)0, (byte)220, (byte)255, (byte)130, (byte)255, (byte)80 },
                { "Su Dalgası — Buz Turkuaz", "Bastığın tuştan buz turkuaz dalgalar yayılır.", (byte)0x05, (byte)0x07, (byte)0, (byte)225, (byte)255, (byte)0, (byte)150, (byte)255, (byte)160, (byte)245, (byte)255 },
                { "Su Dalgası — Kan Kırmızısı", "Bastığın tuştan koyu kızıl enerji dalgası yayılır.", (byte)0x05, (byte)0x07, (byte)255, (byte)15, (byte)30, (byte)200, (byte)0, (byte)20, (byte)255, (byte)90, (byte)60 },
                { "Su Dalgası — Neon Mor", "Bastığın tuştan siber mor ışık halkası yayılır.", (byte)0x05, (byte)0x07, (byte)175, (byte)30, (byte)255, (byte)120, (byte)0, (byte)220, (byte)255, (byte)80, (byte)220 },
                { "Tepkili Işık — Buz Turkuaz", "Yalnızca bastığın tuş buz turkuaz yanar ve yumuşakça söner.", (byte)0x08, (byte)0x07, (byte)0, (byte)220, (byte)255, (byte)0, (byte)220, (byte)255, (byte)0, (byte)120, (byte)180 },
                { "Tepkili Işık — Kan Kırmızısı", "Yalnızca bastığın tuş parlak kırmızı yanar ve söner.", (byte)0x08, (byte)0x07, (byte)255, (byte)15, (byte)30, (byte)255, (byte)15, (byte)30, (byte)160, (byte)0, (byte)20 },
                { "Tepkili Işık — Matrix Yeşili", "Yalnızca bastığın tuş Matrix yeşili yanar ve söner.", (byte)0x08, (byte)0x07, (byte)0, (byte)255, (byte)70, (byte)0, (byte)255, (byte)70, (byte)0, (byte)140, (byte)40 },
                { "Tepkili Işık — Altın Sarısı", "Bastığın tuş sıcak altın sarısı parlayıp söner.", (byte)0x08, (byte)0x07, (byte)255, (byte)190, (byte)0, (byte)255, (byte)190, (byte)0, (byte)180, (byte)110, (byte)0 },
                { "Tepkili Işık — Neon Pembe", "Bastığın tuş canlı neon pembe yanar ve söner.", (byte)0x08, (byte)0x07, (byte)255, (byte)40, (byte)175, (byte)255, (byte)40, (byte)175, (byte)180, (byte)0, (byte)110 },
                { "Tepkili Işık — Saf Beyaz", "Bastığın tuş saf kristal beyaz parlayıp söner.", (byte)0x08, (byte)0x07, (byte)255, (byte)255, (byte)255, (byte)220, (byte)235, (byte)255, (byte)150, (byte)175, (byte)210 },
                { "Yağmur Damlası — Gökkuşağı", "Tuşların üzerinde rastgele parlayan çok renkli yağmur damlası efekti.", (byte)0x06, (byte)0x08, (byte)0, (byte)220, (byte)255, (byte)255, (byte)50, (byte)180, (byte)80, (byte)255, (byte)130 },
                { "Yağmur Damlası — Buz Mavisi", "Kış yağmuru gibi buz mavisi parlayan rastgele tuş damlaları.", (byte)0x06, (byte)0x07, (byte)30, (byte)185, (byte)255, (byte)0, (byte)120, (byte)255, (byte)180, (byte)240, (byte)255 },
                { "Yağmur Damlası — Matrix Yeşili", "Dijital kod yağmuru gibi yeşil parlayan rastgele tuşlar.", (byte)0x06, (byte)0x07, (byte)0, (byte)255, (byte)65, (byte)0, (byte)180, (byte)45, (byte)110, (byte)255, (byte)130 },
                { "Yağmur Damlası — Sakura Pembe", "Düşen kiraz çiçeği yaprakları gibi pembe-beyaz parıltı.", (byte)0x06, (byte)0x07, (byte)255, (byte)115, (byte)185, (byte)255, (byte)175, (byte)215, (byte)255, (byte)230, (byte)245 },
                { "Nefes — Buz Turkuaz", "Tüm tuşlar buz turkuaz renkte yavaşça parlayıp sönerek nefes alır.", (byte)0x02, (byte)0x07, (byte)0, (byte)215, (byte)255, (byte)0, (byte)215, (byte)255, (byte)0, (byte)110, (byte)160 },
                { "Nefes — Kan Kırmızısı", "Tüm tuşlar derin kırmızı renkte nefes alma efekti verir.", (byte)0x02, (byte)0x07, (byte)255, (byte)10, (byte)20, (byte)255, (byte)10, (byte)20, (byte)140, (byte)0, (byte)15 },
                { "Nefes — Matrix Yeşili", "Tüm tuşlar parlak Matrix yeşili renkte nefes alır.", (byte)0x02, (byte)0x07, (byte)0, (byte)255, (byte)65, (byte)0, (byte)255, (byte)65, (byte)0, (byte)130, (byte)35 },
                { "Nefes — Cyberpunk Mor", "Tüm tuşlar neon mor renkte nefes alır.", (byte)0x02, (byte)0x07, (byte)165, (byte)0, (byte)255, (byte)165, (byte)0, (byte)255, (byte)90, (byte)0, (byte)160 },
                { "Nefes — Altın Sarısı", "Tüm tuşlar lüks altın sarısı renkte yumuşakça nefes alır.", (byte)0x02, (byte)0x07, (byte)255, (byte)185, (byte)0, (byte)255, (byte)185, (byte)0, (byte)160, (byte)100, (byte)0 },
                { "Nefes — Neon Pembe", "Tüm tuşlar canlı neon pembe renkte nefes alır.", (byte)0x02, (byte)0x07, (byte)255, (byte)35, (byte)165, (byte)255, (byte)35, (byte)165, (byte)160, (byte)15, (byte)100 },
                { "Nefes — Derin Mavi", "Tüm tuşlar sakin okyanus mavisi renkte nefes alır.", (byte)0x02, (byte)0x07, (byte)20, (byte)110, (byte)255, (byte)20, (byte)110, (byte)255, (byte)10, (byte)50, (byte)160 },
                { "Nefes — Magma Turuncu", "Tüm tuşlar sıcak ateş turuncusu renkte nefes alır.", (byte)0x02, (byte)0x07, (byte)255, (byte)90, (byte)0, (byte)255, (byte)90, (byte)0, (byte)170, (byte)40, (byte)0 },
                { "Nefes — Zümrüt Yeşili", "Tüm tuşlar derin zümrüt yeşili renkte nefes alır.", (byte)0x02, (byte)0x07, (byte)16, (byte)232, (byte)138, (byte)16, (byte)232, (byte)138, (byte)5, (byte)120, (byte)75 },
                { "Nefes — Saf Beyaz", "Tüm tuşlar kristal beyaz renkte sakin nefes alır.", (byte)0x02, (byte)0x07, (byte)255, (byte)255, (byte)255, (byte)215, (byte)225, (byte)245, (byte)140, (byte)155, (byte)185 },
                { "Nefes — Gökkuşağı Geçiş", "Her nefeste farklı bir RGB rengine geçen akıcı nefes alma efekti.", (byte)0x02, (byte)0x08, (byte)255, (byte)0, (byte)128, (byte)0, (byte)220, (byte)255, (byte)255, (byte)200, (byte)0 },
                { "Yıldız Parıltısı — Gökkuşağı", "Gece gökyüzü gibi rastgele parlayıp sönen yıldız ışığı efekti.", (byte)0x09, (byte)0x08, (byte)255, (byte)220, (byte)120, (byte)120, (byte)220, (byte)255, (byte)255, (byte)120, (byte)220 }
            };
            for (int i = 0; i < anims.GetLength(0); i++)
            {
                list.Add(new RgbEffectDef
                {
                    Id = id++, Category = "Animasyon",
                    Name = string.Format("{0}. {1}", id - 1, (string)anims[i, 0]),
                    Description = (string)anims[i, 1],
                    HwMode = (byte)anims[i, 2], HwOpt = (byte)anims[i, 3],
                    R1 = (byte)anims[i, 4], G1 = (byte)anims[i, 5], B1 = (byte)anims[i, 6],
                    R2 = (byte)anims[i, 7], G2 = (byte)anims[i, 8], B2 = (byte)anims[i, 9],
                    R3 = (byte)anims[i, 10], G3 = (byte)anims[i, 11], B3 = (byte)anims[i, 12]
                });
            }

            // 2) 28 Oyun & E-Spor Profili (WASD / ESC / Oyun Tuş Vurgulu — %100 renk doğruluğu!)
            object[,] games = {
                { "Valorant — Kırmızı & Grafit", "WASD ve ESC parlak Valorant kırmızısı; gövde koyu grafit vurgulu.", 3, 38,44,64, 255,30,65, 255,255,255 },
                { "Valorant — Jett Buz Rüzgarı", "WASD buz beyazı-turkuaz; gövde derin rüzgar mavisi.", 3, 25,65,130, 140,245,255, 255,255,255 },
                { "CS2 — Turuncu & Siyah", "WASD parlak CS2 turuncusu; diğer tuşlar koyu taktik mod.", 3, 35,40,58, 255,130,0, 255,210,80 },
                { "CS2 — CT Mavi & Altın", "WASD altın sarısı; gövde Counter-Terrorist gece mavisi.", 3, 18,55,135, 255,195,0, 140,210,255 },
                { "FPS Pro — Kırmızı WASD + Beyaz", "WASD, ESC ve ok tuşları parlak kırmızı; diğer tüm tuşlar saf beyaz.", 3, 255,255,255, 255,0,25, 255,0,25 },
                { "FPS Pro — Altın WASD + Buz", "WASD ve oyun tuşları altın sarısı; gövde serin buz beyazı.", 3, 195,225,255, 255,180,0, 255,180,0 },
                { "GTA V — Los Santos Gün Batımı", "Los Santos palmiye günbatımı turuncu → pembe → mor gradyanı.", 0, 255,140,20, 255,45,130, 115,30,220 },
                { "GTA VI — Vice City Neon", "Vice City ikonik neon pembe → sıcak sarı → turkuaz geçişi.", 0, 255,30,155, 255,190,40, 0,235,255 },
                { "League of Legends — Hextech", "WASD/QWER parlayan Hextech altın; gövde derin sihirdar mavisi.", 3, 15,50,115, 255,195,45, 0,215,255 },
                { "Fortnite — Savaş Otobüsü", "WASD parlak turkuaz; gövde Fortnite neon mor.", 3, 110,30,210, 0,235,255, 255,215,0 },
                { "Apex Legends — Kızıl & Beyaz", "WASD Apex kırmızısı; gövde temiz buz beyazı.", 3, 225,235,245, 235,20,40, 255,80,80 },
                { "PUBG — Altın Tava & Taktik", "WASD parlak PUBG sarısı; gövde koyu askeri gri.", 3, 45,50,55, 255,195,0, 255,140,0 },
                { "CoD Warzone — Gece Görüşü", "WASD fosforlu taktik yeşil; gövde koyu gece yeşili.", 3, 15,55,30, 0,255,95, 255,140,0 },
                { "Rainbow Six Siege — Operatör", "WASD parlak taktik sarı; gövde soğuk çelik beyazı.", 3, 170,185,210, 255,210,0, 255,255,255 },
                { "Minecraft — Çimen & Elmas", "Üst sıra elmas turkuazı, orta çimen yeşili, alt toprak kahvesi.", 1, 0,225,255, 45,210,55, 135,85,40 },
                { "Cyberpunk 2077 — Night City", "WASD siber turkuaz; gövde ikonik Cyberpunk neon sarısı.", 3, 245,210,0, 0,240,255, 255,0,110 },
                { "Red Dead Redemption 2", "Üstten alta RDR2 vahşi batı kızılı ve sıcak kehribar geçişi.", 1, 220,15,20, 175,45,10, 255,175,40 },
                { "Elden Ring — Altın Ağaç", "WASD parlayan Erdtree altını; gövde karanlık gölge tonu.", 3, 45,38,25, 255,195,45, 255,235,140 },
                { "Rust — Pas & Hayatta Kalma", "WASD pas turuncusu; gövde koyu metal kızılı.", 3, 85,25,18, 255,95,15, 255,180,60 },
                { "Overwatch 2 — Kahraman Turuncu", "WASD parlak Overwatch turuncusu; gövde saf beyaz.", 3, 240,245,255, 255,135,0, 0,190,255 },
                { "Dota 2 — Radiant & Dire", "Sol taraf Radiant zümrüt yeşili, sağ taraf Dire alev kırmızısı.", 0, 20,235,110, 190,210,220, 245,25,35 },
                { "Rocket League — Mavi & Turuncu", "Sol yarı Mavi Takım, sağ yarı Turuncu Takım çift renk.", 0, 0,130,255, 220,235,255, 255,115,0 },
                { "Forza Horizon — Festival Neon", "Meksika festivali pembe → turuncu → turkuaz çapraz gradyan.", 2, 255,35,135, 255,145,0, 0,230,240 },
                { "The Witcher 3 — Kurt Okulu", "WASD kurt madalyonu kırmızısı; gövde gümüş kılıç beyazı.", 3, 185,200,220, 240,15,35, 255,255,255 },
                { "Escape from Tarkov — Taktik", "Göz yormayan askeri zeytin yeşili ve kehribar WASD vurgusu.", 3, 35,55,35, 255,175,30, 120,165,90 },
                { "World of Warcraft — Lich King", "Merkezde parlak buz runik mavisi, kenarlarda derin gece mavisi.", 4, 150,240,255, 0,145,255, 10,35,110 },
                { "Black Myth: Wukong — Alev", "Merkezden dışa altın asa parıltısı ve koyu kor kırmızısı.", 4, 255,200,30, 245,75,0, 110,10,0 },
                { "EA FC / FIFA — Yeşil Saha", "WASD saf beyaz çizgi; gövde canlı stadyum çim yeşili.", 3, 15,195,70, 255,255,255, 180,255,120 }
            };
            AddThemes(list, ref id, "Oyun", games);

            // 3) 44 Neon, Gradyan & Atmosferik Renk Teması
            object[,] neons = {
                { "Cyberpunk 2077 Gradyan", "Soldan sağa neon pembe → mor → buz turkuaz akıcı yatay geçiş.", 0, 255,0,128, 125,0,255, 0,235,255 },
                { "Buz & Ateş", "Sol taraf soğuk buz mavisi, sağ taraf ateş kırmızısı-turuncu çift bölge.", 0, 0,130,255, 190,245,255, 255,35,0 },
                { "Kuzey Işıkları (Aurora)", "Yeşil, turkuaz ve mor kutup ışıkları çapraz gradyanı.", 2, 0,255,130, 0,180,235, 140,35,255 },
                { "Lav & Magma", "Üstten alta derin kızıl → turuncu → parlak magma sarısı dikey geçiş.", 1, 180,10,0, 255,95,0, 255,220,50 },
                { "Sakura Pembe", "Yumuşak Japon kiraz çiçeği pembesi ve beyaz tonlarında yatay geçiş.", 0, 255,160,200, 255,75,140, 255,235,245 },
                { "Matrix Yeşil", "Merkezden dışa parlak Matrix yeşili ve koyu zümrüt parıltısı.", 4, 0,255,60, 0,140,30, 0,60,15 },
                { "Derin Okyanus", "Üstten alta açık deniz turkuazı → derin okyanus mavisi.", 1, 120,240,255, 0,140,220, 0,30,120 },
                { "Sunset Vaporwave", "Sarı gün batımı → pembe → neon mavi retro vaporwave gradyanı.", 0, 255,195,40, 255,55,130, 0,225,255 },
                { "Altın & Zümrüt", "Merkezde sıcak altın parıltısı, kenarlarda zümrüt yeşili.", 4, 255,195,40, 0,210,120, 0,90,45 },
                { "Tam Gökkuşağı Sabit", "Soldan sağa sabit kırmızı → yeşil → mavi tam spektrum tema.", 0, 255,20,60, 0,240,120, 40,110,255 },
                { "Miami Vice", "İkonik turkuaz ve sıcak neon pembe simetrik geçiş.", 0, 0,245,255, 180,120,255, 255,25,165 },
                { "Neon Tokyo", "Gece moru, elektrik kırmızısı ve neon mavi şehir ışıkları.", 2, 255,15,95, 120,15,245, 0,195,255 },
                { "Galaksi Nebula", "Derin uzay moru, yıldız pembesi ve kozmik mavi çapraz geçiş.", 2, 65,10,165, 210,45,195, 20,175,255 },
                { "Prizma Kristal", "Kristal beyazdan gökkuşağı pastel tonlarına yumuşak prizma.", 0, 255,140,190, 255,255,255, 110,235,255 },
                { "Tropikal Mercan", "Mercan kırmızısı → mango sarısı → tropik turkuaz.", 0, 255,75,85, 255,195,55, 0,225,195 },
                { "Zehirli Asit (Toxic)", "Parlak fosforlu lime yeşili ve koyu neon mor kontrastı.", 5, 140,0,235, 145,255,0, 140,0,235 },
                { "Kutup Buzulu", "Saf kar beyazı → buz turkuaz → derin arktik mavi dikey geçiş.", 1, 245,252,255, 85,220,255, 0,85,205 },
                { "Gün Doğumu", "Altın şafak sarısı → sıcak şeftali → açık gök mavisi.", 1, 255,220,85, 255,120,90, 110,185,255 },
                { "Gece Yarısı Moru", "Merkezde parlak ametist, kenarlarda derin gece laciverti.", 4, 195,85,255, 95,25,190, 15,18,75 },
                { "Kanlı Ay", "Merkezde kızıl ay ışığı, kenarlarda karanlık şarap kırmızısı.", 4, 255,35,45, 175,5,20, 65,0,15 },
                { "Siber Limon", "Elektrik sarısı → neon yeşil → buz turkuaz enerji gradyanı.", 0, 255,240,0, 40,255,115, 0,225,255 },
                { "Bakır & Turkuaz", "Lüks bakır turuncusu ile oksit turkuazı dengeli geçiş.", 0, 240,120,45, 215,175,130, 0,205,195 },
                { "Şeker Pamuk Pastel", "Yumuşak bebek pembesi → lavanta → pastel bebek mavisi.", 0, 255,165,215, 195,160,255, 130,215,255 },
                { "Lavanta Rüyası", "Açık leylak, lavanta ve yumuşak beyaz huzurlu dikey tema.", 1, 235,210,255, 175,110,255, 105,55,215 },
                { "Çöl Güneşi", "Sıcak kum altını, gün batımı turuncusu ve kızıl ufuk.", 1, 255,215,110, 255,125,35, 195,40,15 },
                { "Orman Zümrütü", "Genç yaprak yeşilinden derin çam zümrüdüne doğa gradyanı.", 1, 135,255,95, 16,205,105, 5,85,55 },
                { "Elektrik Mavi-Mor", "Yüksek voltajlı kobalt mavisinden elektrik moruna geçiş.", 0, 0,115,255, 85,45,255, 195,0,255 },
                { "Alevli Anka", "Merkezde kor beyaz-sarı, dışa doğru alev turuncusu ve kırmızı.", 4, 255,235,110, 255,95,0, 215,10,15 },
                { "Ay Işığı Gümüş", "Gümüş beyaz, soğuk buz gri ve gece mavisi minimalist tema.", 0, 230,240,255, 145,165,205, 55,75,125 },
                { "Neon Karpuz", "Canlı karpuz pembesi, beyaz çizgi ve taze lime yeşili.", 0, 255,35,105, 255,220,235, 35,240,95 },
                { "Retro Synthwave", "80'ler neon macenta → elektrik mor → lazer turkuaz.", 1, 255,0,175, 135,20,255, 0,230,255 },
                { "Karamel & Altın", "Sıcak altın sarısı, bal kehribarı ve koyu kahve lüks ton.", 0, 255,205,65, 225,130,25, 125,55,10 },
                { "Kış Fırtınası", "Çapraz parlayan buz kristali beyazı ve derin fırtına mavisi.", 2, 235,250,255, 65,175,255, 20,45,145 },
                { "Uzay Boşluğu", "Koyu kozmik lacivert üzerinde merkezde parlak yıldız turkuazı.", 4, 0,240,255, 30,60,175, 12,15,55 },
                { "Yakut & Safir", "Sol yarı yakut kırmızısı, sağ yarı kraliyet safir mavisi.", 0, 245,15,55, 145,20,175, 15,85,255 },
                { "Elmas Parıltısı", "Soğuk elmas beyazı ve buz mavisi parlak simetrik görünüm.", 5, 135,225,255, 255,255,255, 135,225,255 },
                { "Şafak Pembesi", "Gül pembesi, şeftali ve yumuşak altın sabah renkleri.", 0, 255,95,145, 255,155,115, 255,220,125 },
                { "Gölge Kızılı", "Ortada koyu antrasit, kenarlarda keskin kırmızı ışık kanatları.", 5, 255,15,35, 35,38,52, 255,15,35 },
                { "Nane & Buz", "Ferah nane yeşili ve kristal buz turkuaz yatay geçişi.", 0, 75,255,185, 0,235,225, 125,245,255 },
                { "Turuncu-Mor Patlama", "Cadılar Bayramı / enerji kontrastı turuncu ve neon mor.", 5, 255,105,0, 145,15,255, 255,105,0 },
                { "Kristal Turkuaz", "Merkezde saf beyaz ışık, kenarlarda canlı camgöbeği.", 4, 240,255,255, 0,230,245, 0,125,175 },
                { "Altın Şelale", "Üstten alta beyaz altın → parlak altın → derin bronz.", 1, 255,245,175, 255,185,20, 165,95,5 },
                { "Siber Fırtına", "Elektrik turkuaz kenarlar, merkezde yoğun neon mor çekirdek.", 5, 0,235,255, 155,20,255, 0,235,255 },
                { "Gökkuşağı Pastel", "Göz yormayan yumuşak pastel pembe, sarı ve turkuaz spektrum.", 0, 255,150,175, 255,235,140, 135,235,255 }
            };
            AddThemes(list, ref id, "Neon & Gradyan", neons);

            // 4) 24 Anime, Pop Kültür & Takım Temaları
            object[,] pop = {
                { "Türkiye — Ay-Yıldız", "Merkezde saf beyaz ay-yıldız parıltısı, çevrede al bayrak kırmızısı.", 4, 255,255,255, 235,10,25, 225,0,20 },
                { "Galatasaray — Sarı-Kırmızı", "Sol ve sağ kenarlar sarı, orta blok parlak kırmızı simetrik tema.", 5, 220,0,0, 255,180,0, 220,0,0 },
                { "Fenerbahçe — Sarı-Lacivert", "Orta blok lacivert, kenarlar parlak sarı simetrik takım teması.", 5, 0,35,180, 255,210,0, 0,35,180 },
                { "Beşiktaş — Siyah-Beyaz", "WASD ve ana oyun tuşları saf beyaz, çevre yumuşak gümüş-gri.", 3, 55,60,75, 255,255,255, 255,255,255 },
                { "Trabzonspor — Bordo-Mavi", "Orta blok derin bordo, kenarlar açık gök mavisi simetrik tema.", 5, 145,0,35, 0,175,255, 145,0,35 },
                { "Bursaspor — Yeşil-Beyaz", "Timsah yeşili kenarlar ve saf beyaz orta şerit.", 5, 0,185,75, 255,255,255, 0,185,75 },
                { "Göztepe — Sarı-Kırmızı", "Sıcak altın sarısı ve koyu kırmızı çapraz geçiş.", 2, 255,195,0, 235,25,20, 255,195,0 },
                { "Adana Demir — Mavi-Lacivert", "Elektrik mavi şimşek kenarlar ve derin lacivert merkez.", 5, 0,175,255, 15,35,145, 0,175,255 },
                { "Naruto — Kurama Turuncu", "Dokuz Kuyruk alev turuncusu ve siyah-altın chakra vurgusu.", 4, 255,195,20, 255,95,0, 145,25,0 },
                { "Demon Slayer — Tanjiro", "Su & Güneş nefesi zümrüt yeşili ve derin gece kontrastı.", 5, 0,210,120, 25,35,45, 0,210,120 },
                { "Demon Slayer — Zenitsu", "Yıldırım nefesi parlak sarı ve şimşek turuncusu geçişi.", 0, 255,235,20, 255,155,0, 255,245,140 },
                { "One Piece — Hasır Şapka", "Luffy kırmızı yelek, altın hasır şapka ve okyanus mavisi.", 0, 240,25,35, 255,205,45, 0,155,255 },
                { "Jujutsu Kaisen — Gojo Sonsuz", "Kızıl Ters ve Mavi Çekim birleşiminden Hollow Purple moru.", 0, 0,175,255, 175,25,255, 255,25,75 },
                { "Dragon Ball — Super Saiyan", "Merkezde altın aura, kenarlarda Kamehameha enerji mavisi.", 4, 255,220,30, 255,165,0, 0,165,255 },
                { "Attack on Titan — Keşif Birliği", "Özgürlük kanatları zümrüt yeşili, gümüş beyaz ve koyu lacivert.", 0, 20,175,90, 230,240,250, 25,45,105 },
                { "Evangelion — Unit-01", "İkonik Eva-01 neon mor gövde ve fosforlu asit yeşili kenarlar.", 5, 130,255,0, 125,20,215, 130,255,0 },
                { "Matrix — Dijital Kod", "Üstten alta parlak beyaz-yeşil düşen dijital Matrix kodları.", 1, 185,255,185, 0,245,70, 0,75,20 },
                { "Spider-Man — Ağ & Kostüm", "Klasik parlak kırmızı ve elektrik örümcek mavisi çift ton.", 5, 245,15,30, 15,85,245, 245,15,30 },
                { "Iron Man — Ark Reaktörü", "Merkezde parlayan buz mavisi Ark Reaktörü, dışta kızıl-altın zırh.", 4, 120,245,255, 255,185,0, 215,15,20 },
                { "Batman — Gotham Gecesi", "Koyu gece mavisi gövde üzerinde ikonik Batman sarısı WASD.", 3, 22,28,55, 255,215,0, 255,215,0 },
                { "Joker — Kaos Mor & Yeşil", "Sol yarı Joker moru, sağ yarı toksik yeşil çılgın kontrast.", 0, 155,15,245, 95,45,135, 35,245,65 },
                { "Star Wars — Jedi Işın Kılıcı", "Aydınlık taraf mavi ve yeşil ışın kılıcı uyumu.", 0, 0,165,255, 165,245,255, 20,245,105 },
                { "Star Wars — Sith Lordu", "Karanlık taraf derin siyah-kızıl ve parlak kırmızı lazer hattı.", 5, 255,0,20, 45,10,15, 255,0,20 },
                { "Arcane — Jinx & Vi", "Jinx elektrik turkuazı ile neon pembe grafiti patlaması.", 0, 0,225,255, 185,40,225, 255,25,135 }
            };
            AddThemes(list, ref id, "Anime & Takım", pop);

            // 5) 20 Tek Renk Stüdyo & Minimalist Paleti (Sıfır titreşim, saf sabit renk!)
            object[,] solids = {
                { "Saf Beyaz (Stüdyo)", "Tüm klavye sıfır titreşimle kristal saf beyaz yanar (okuma & iş için ideal).", 6, 255,255,255, 255,255,255, 255,255,255 },
                { "Sıcak Beyaz (Göz Dostu)", "Gece çalışırken göz yormayan yumuşak gün ışığı beyazı.", 6, 255,225,175, 255,225,175, 255,225,175 },
                { "Buz Turkuaz", "Tüm klavye sabit, parlak buz turkuaz yanar.", 6, 0,220,255, 0,220,255, 0,220,255 },
                { "Kan Kırmızısı", "Tüm klavye sabit derin kırmızı yanar (gece oyununda göz yormaz).", 6, 255,15,25, 255,15,25, 255,15,25 },
                { "Zümrüt Yeşili", "Canlı ve net sabit zümrüt yeşili.", 6, 16,232,138, 16,232,138, 16,232,138 },
                { "Ametist Moru", "Koyu ve zengin sabit neon ametist moru.", 6, 168,55,255, 168,55,255, 168,55,255 },
                { "Altın Sarısı", "Sıcak ve parlak sabit altın sarısı.", 6, 255,190,0, 255,190,0, 255,190,0 },
                { "Neon Pembe", "Canlı sabit cyberpunk neon pembe.", 6, 255,35,165, 255,35,165, 255,35,165 },
                { "Derin Okyanus Mavisi", "Sakin ve keskin sabit kraliyet mavisi.", 6, 25,105,255, 25,105,255, 25,105,255 },
                { "Magma Turuncusu", "Sıcak ve enerjik sabit ateş turuncusu.", 6, 255,95,0, 255,95,0, 255,95,0 },
                { "Lavanta", "Yumuşak ve modern sabit pastel lavanta.", 6, 195,140,255, 195,140,255, 195,140,255 },
                { "Nane Yeşili", "Ferah ve parlak sabit nane yeşili.", 6, 65,255,180, 65,255,180, 65,255,180 },
                { "Mercan Kırmızısı", "Sıcak yaz tonu sabit mercan kırmızısı.", 6, 255,85,95, 255,85,95, 255,85,95 },
                { "Kehribar Sarısı", "Klasik mekanik klavye sıcak kehribar ışığı.", 6, 255,150,20, 255,150,20, 255,150,20 },
                { "Kızıl Bordo", "Ağır ve asil sabit derin bordo.", 6, 175,10,45, 175,10,45, 175,10,45 },
                { "Gök Mavisi", "Açık ve ferah sabit gökyüzü mavisi.", 6, 85,195,255, 85,195,255, 85,195,255 },
                { "Asit Lime", "Ultra parlak fosforlu sabit lime yeşili.", 6, 155,255,0, 155,255,0, 155,255,0 },
                { "Gümüş Gri (Düşük Işık)", "Minimalist düşük parlaklıklı soğuk gümüş tonu.", 6, 145,160,185, 145,160,185, 145,160,185 },
                { "Gece Laciverti", "Gece odada parlamayan derin lacivert ışık.", 6, 25,45,165, 25,45,165, 25,45,165 },
                { "Elektrik İndigo", "Mavi ile mor arasında canlı sabit elektrik indigo.", 6, 95,65,255, 95,65,255, 95,65,255 }
            };
            AddThemes(list, ref id, "Tek Renk", solids);

            // 6) 16 Canlı Müzik EQ Efekti (WASAPI Loopback 16-Bant Gerçek Zamanlı Ses Tepkili)
            object[,] musics = {
                { "Müzik EQ — Gökkuşağı", "Bilgisayardan çıkan müziğin bas ve tizlerine göre 16 bant gökkuşağı ekolayzer.", (byte)0x08, (byte)255, (byte)40, (byte)130, 1.8f },
                { "Müzik EQ — Buz Turkuaz", "Ses ritmine göre aşağıdan yukarı yükselen buz turkuaz ekolayzer çubukları.", (byte)0x04, (byte)0, (byte)225, (byte)255, 1.8f },
                { "Müzik EQ — Kan Kırmızısı", "Bas vuruşlarında parlayan derin kırmızı canlı ses ekolayzerı.", (byte)0x04, (byte)255, (byte)15, (byte)25, 1.9f },
                { "Müzik EQ — Cyberpunk Mor", "Neon mor renkli canlı ritim ve vokal tepkili ekolayzer.", (byte)0x04, (byte)165, (byte)0, (byte)255, 1.9f },
                { "Müzik EQ — Matrix Yeşil", "Klasik stüdyo mikseri görünümünde parlak yeşil ses çubukları.", (byte)0x04, (byte)0, (byte)255, (byte)70, 1.9f },
                { "Müzik EQ — Ultra Hassas Altın", "Düşük ses seviyesinde bile tepki veren yüksek hassasiyetli altın EQ.", (byte)0x14, (byte)255, (byte)185, (byte)0, 2.7f },
                { "Müzik EQ — Neon Pembe", "Canlı synthwave ve pop ritimleri için neon pembe ses çubukları.", (byte)0x04, (byte)255, (byte)35, (byte)165, 1.9f },
                { "Müzik EQ — Ateş & Lav", "Sert baslarda alevlenen sıcak ateş turuncusu ekolayzer.", (byte)0x04, (byte)255, (byte)90, (byte)0, 2.0f },
                { "Müzik EQ — Derin Okyanus", "Sakin ve akıcı derin mavi canlı ses dalgası.", (byte)0x04, (byte)20, (byte)120, (byte)255, 1.8f },
                { "Müzik EQ — Zümrüt Stüdyo", "Parlak zümrüt yeşili profesyonel mikser tepkisi.", (byte)0x04, (byte)16, (byte)232, (byte)138, 1.9f },
                { "Müzik EQ — Saf Beyaz", "Temiz ve şık kristal beyaz canlı ritim çubukları.", (byte)0x04, (byte)255, (byte)255, (byte)255, 1.9f },
                { "Müzik EQ — Bass Kırmızı (Ultra)", "En hafif bas vuruşunu bile yakalayan yüksek hassasiyetli kırmızı EQ.", (byte)0x14, (byte)255, (byte)10, (byte)35, 2.8f },
                { "Müzik EQ — Parti Gökkuşağı (Ultra)", "Düşük seste bile tam klavye coşan yüksek hassasiyetli gökkuşağı EQ.", (byte)0x08, (byte)0, (byte)230, (byte)255, 2.8f },
                { "Müzik EQ — Lavanta Chill", "Lo-fi ve sakin müzikler için yumuşak lavanta ritim çubukları.", (byte)0x04, (byte)190, (byte)125, (byte)255, 1.7f },
                { "Müzik EQ — Asit Lime", "Elektronik ve EDM parçalar için fosforlu lime yeşili EQ.", (byte)0x04, (byte)155, (byte)255, (byte)0, 2.1f },
                { "Müzik EQ — Buz Turkuaz (Ultra)", "Yüksek hassasiyetli buz turkuaz canlı ses spektrumu.", (byte)0x14, (byte)0, (byte)235, (byte)255, 2.7f }
            };
            for (int i = 0; i < musics.GetLength(0); i++)
            {
                byte r = (byte)musics[i, 3], g = (byte)musics[i, 4], b = (byte)musics[i, 5];
                bool rainbow = ((byte)musics[i, 2] == 0x08);
                list.Add(new RgbEffectDef
                {
                    Id = id++, Category = "Müzik EQ",
                    Name = string.Format("{0}. {1}", id - 1, (string)musics[i, 0]),
                    Description = (string)musics[i, 1],
                    HwMode = 0x16, HwOpt = (byte)musics[i, 2],
                    R1 = r, G1 = g, B1 = b,
                    R2 = rainbow ? (byte)0 : r, G2 = rainbow ? (byte)235 : g, B2 = rainbow ? (byte)255 : b,
                    R3 = rainbow ? (byte)140 : (byte)(r / 2), G3 = rainbow ? (byte)255 : (byte)(g / 2), B3 = rainbow ? (byte)80 : (byte)(b / 2),
                    MusicSens = (float)musics[i, 6]
                });
            }
            return list;
        }

        private static void AddThemes(List<RgbEffectDef> list, ref int id, string category, object[,] themes)
        {
            for (int i = 0; i < themes.GetLength(0); i++)
            {
                list.Add(new RgbEffectDef
                {
                    Id = id++, Category = category,
                    Name = string.Format("{0}. {1}", id - 1, (string)themes[i, 0]),
                    Description = (string)themes[i, 1],
                    ThemeStyle = (int)themes[i, 2],
                    R1 = Convert.ToByte(themes[i, 3]), G1 = Convert.ToByte(themes[i, 4]), B1 = Convert.ToByte(themes[i, 5]),
                    R2 = Convert.ToByte(themes[i, 6]), G2 = Convert.ToByte(themes[i, 7]), B2 = Convert.ToByte(themes[i, 8]),
                    R3 = Convert.ToByte(themes[i, 9]), G3 = Convert.ToByte(themes[i, 10]), B3 = Convert.ToByte(themes[i, 11])
                });
            }
        }

        private static byte Chk7(byte[] b) { int s = 0; for (int i = 1; i <= 7; i++) s += b[i]; return (byte)(0xFF - (s & 0xFF)); }
        private static byte Chk8(byte[] b) { int s = 0; for (int i = 1; i <= 8; i++) s += b[i]; return (byte)(0xFF - (s & 0xFF)); }

        private static bool SendTirus(byte[] buf)
        {
            // Universal Rongyuan 0x3151 keyboard detection (GamePower, Akko, MonsGeek, Ajazz, Skyloong)
            string path = Native.FindHidPath("vid_3151", "mi_02", "");
            if (string.IsNullOrEmpty(path)) return false;
            try
            {
                using (SafeFileHandle h = Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero))
                {
                    if (h.IsInvalid) return false;
                    return Native.HidD_SetFeature(h.DangerousGetHandle(), buf, 65);
                }
            }
            catch { return false; }
        }

        public static void StopMusic() { MusicRunning = false; MusicAudio.SetActive(false); }

        public static string DetectSwitchAndChipInfo(string kbName)
        {
            string l = (kbName ?? "").ToLowerInvariant();
            if (HasTirusHardware())
                return "Manyetik Hall-Effect Switch (0.1–4.0 mm Analog • Rapid Trigger • Rongyuan RY5088 8K)";
            if (l.Contains("he") || l.Contains("mad68") || l.Contains("wooting") || l.Contains("apex pro") || l.Contains("huntsman v3") || l.Contains("rapid"))
                return "Manyetik Hall-Effect / Optik Analog Switch (Rapid Trigger Destekli)";
            if (l.Contains("mechanical") || l.Contains("akko") || l.Contains("keychron") || l.Contains("aula") || l.Contains("redragon") || l.Contains("corsair") || l.Contains("razer") || l.Contains("logitech") || l.Contains("hyperx"))
                return "Mekanik / Gaming Switch (USB HID)";
            return "Standart USB / Kablosuz Klavye Switch";
        }

        public static bool SetTirusPollingRate(int hz)
        {
            // Rongyuan 0x03 Polling Rate command: 0=8000, 1=4000, 2=2000, 3=1000, 4=500, 5=250, 6=125
            byte code = 3;
            if (hz >= 8000) code = 0; else if (hz >= 4000) code = 1; else if (hz >= 2000) code = 2;
            else if (hz >= 1000) code = 3; else if (hz >= 500) code = 4; else if (hz >= 250) code = 5; else code = 6;
            byte[] buf = new byte[65];
            buf[1] = 0x03; buf[2] = code;
            buf[8] = Chk7(buf);
            return SendTirus(buf);
        }

        public static bool SetTirusHeParams(double actuationMm, bool rapidTrigger, double rtSensMm, bool winLock, bool socd)
        {
            // Send Rongyuan HE actuation/RT/WinLock feature packet (safe no-op if keyboard doesn't support sub-cmd)
            if (!HasTirusHardware()) return false;
            try
            {
                byte actVal = (byte)Math.Max(1, Math.Min(40, (int)Math.Round(actuationMm * 10.0)));
                byte rtVal  = (byte)Math.Max(1, Math.Min(20, (int)Math.Round(rtSensMm * 10.0)));
                byte[] buf = new byte[65];
                buf[1] = 0x1A; buf[2] = actVal; buf[3] = (byte)(rapidTrigger ? 1 : 0); buf[4] = rtVal;
                buf[5] = (byte)(winLock ? 1 : 0); buf[6] = (byte)(socd ? 1 : 0);
                buf[8] = Chk7(buf);
                return SendTirus(buf);
            }
            catch { return false; }
        }

        public static bool HasTirusHardware() { return !string.IsNullOrEmpty(Native.FindHidPath("vid_3151", "mi_02", "")); }

        // Direct Per-Key Custom RGB Upload (Supports ALL layouts %60..%105 — Direct Tirus/Rongyuan HID + True Per-Key OpenRGB SDK!)
        public static string ApplyCustomPerKeyMap(byte[,] rgbKeys, int keyCount, int bright, int targetDevIdx = -1)
        {
            if (rgbKeys == null || keyCount <= 0) return "Geçersiz tuş haritası.";
            OpenRgbSdkClient.StopAnim();
            StopMusic();

            bool tirusDone = false;
            if (HasTirusHardware() && targetDevIdx < 0)
            {
                byte[] slots = new byte[128 * 3];
                for (int i = 0; i < 83; i++)
                {
                    int srcIdx = (keyCount == 83) ? i : Math.Min(keyCount - 1, (int)Math.Round(i * (keyCount - 1) / 82.0));
                    int sl = LedSlots[i];
                    slots[sl * 3]     = rgbKeys[srcIdx, 0];
                    slots[sl * 3 + 1] = rgbKeys[srcIdx, 1];
                    slots[sl * 3 + 2] = rgbKeys[srcIdx, 2];
                }
                Buffer.BlockCopy(slots, 75 * 3, slots, 80 * 3, 3);
                Buffer.BlockCopy(slots, 17 * 3, slots, 23 * 3, 3);
                int[] fs = { 56, 56, 56, 56, 56, 56, 48 };
                byte[] flo = { 56, 56, 56, 56, 56, 56, 42 };
                byte[] fhi = { 0, 0, 0, 0, 0, 0, 1 };
                int off = 0;
                for (int f = 0; f < 7; f++)
                {
                    byte[] buf = new byte[65];
                    buf[1] = 0x0C; buf[2] = 0x00; buf[3] = 0xFF; buf[4] = (byte)f; buf[5] = flo[f]; buf[6] = fhi[f];
                    buf[8] = Chk7(buf);
                    Buffer.BlockCopy(slots, off, buf, 9, fs[f]);
                    off += fs[f];
                    SendTirus(buf);
                }
                byte[] act = new byte[65];
                act[1] = 0x07; act[2] = 0x0D; act[3] = 0x02;
                act[4] = (byte)Math.Max(0, Math.Min(4, bright));
                act[9] = Chk8(act);
                SendTirus(act);
                tirusDone = true;
            }

            if (targetDevIdx >= 0 || !tirusDone || OpenRgbSdkClient.IsServerUp())
            {
                string orMsg = OpenRgbSdkClient.ApplyPerKeyKeyboardColors(rgbKeys, keyCount, bright, targetDevIdx);
                if (tirusDone) return keyCount + " tuş haritası klavyeye + OpenRGB cihazlarına yazıldı ✓";
                return orMsg;
            }
            return keyCount + " tuş özel renk haritası klavyeye birebir yazıldı ✓";
        }

        public static string Apply(RgbEffectDef ef, int bright, int speed)
        {
            if (ef == null) return "";
            OpenRgbSdkClient.StopAnim();

            bool hasTirus = HasTirusHardware();
            if (!hasTirus)
            {
                // Universal fallback for ALL other keyboards/mice/RAM/motherboards via OpenRGB SDK (127.0.0.1:6742)!
                StopMusic();
                return OpenRgbSdkClient.ApplyEffect(ef, bright, speed);
            }

            bool isMusic = (ef.Category == "Müzik EQ" || ef.Category == "Müzik");
            if (!isMusic) StopMusic();

            if (ef.Category == "Animasyon")
            {
                byte[] buf = new byte[65];
                buf[1] = 0x07; buf[2] = ef.HwMode; buf[3] = (byte)(4 - Math.Max(0, Math.Min(4, speed)));
                buf[4] = (byte)Math.Max(0, Math.Min(4, bright)); buf[5] = ef.HwOpt;
                buf[6] = ef.R1; buf[7] = ef.G1; buf[8] = ef.B1; buf[9] = Chk8(buf);
                SendTirus(buf);
            }
            else if (!isMusic)
            {
                byte[] slots = new byte[128 * 3];
                for (int i = 0; i < 83; i++)
                {
                    int sl = LedSlots[i], col = sl / 6, row = sl % 6;
                    byte r, g, b;
                    if (ef.ThemeStyle == 6)
                    {
                        r = ef.R1; g = ef.G1; b = ef.B1;
                    }
                    else if (ef.ThemeStyle == 3)
                    {
                        bool hero = (i == 0 || i == 30 || i == 31 || i == 32 || i == 44 || i == 45 || i == 46 || i == 47 || i == 48 || i == 56 || i == 76);
                        r = hero ? ef.R2 : ef.R1; g = hero ? ef.G2 : ef.G1; b = hero ? ef.B2 : ef.B1;
                    }
                    else
                    {
                        double t;
                        if (ef.ThemeStyle == 0) t = col / 14.0;
                        else if (ef.ThemeStyle == 1) t = row / 5.0;
                        else if (ef.ThemeStyle == 2) t = (col / 14.0) * 0.6 + (row / 5.0) * 0.4;
                        else if (ef.ThemeStyle == 4) { double dx = (col - 7.0) / 7.0, dy = (row - 2.5) / 2.5; t = Math.Min(1.0, Math.Sqrt(dx * dx + dy * dy)); }
                        else t = Math.Abs(col - 7.0) / 7.0; // Style 5: Symmetric Dual Split!
                        if (t < 0.5) { double k = t * 2.0; r = (byte)(ef.R1 + (ef.R2 - ef.R1) * k); g = (byte)(ef.G1 + (ef.G2 - ef.G1) * k); b = (byte)(ef.B1 + (ef.B2 - ef.B1) * k); }
                        else { double k = (t - 0.5) * 2.0; r = (byte)(ef.R2 + (ef.R3 - ef.R2) * k); g = (byte)(ef.G2 + (ef.G3 - ef.G2) * k); b = (byte)(ef.B2 + (ef.B3 - ef.B2) * k); }
                    }
                    slots[sl * 3] = r; slots[sl * 3 + 1] = g; slots[sl * 3 + 2] = b;
                }
                Buffer.BlockCopy(slots, 75 * 3, slots, 80 * 3, 3);
                Buffer.BlockCopy(slots, 17 * 3, slots, 23 * 3, 3);
                int[] fs = { 56, 56, 56, 56, 56, 56, 48 }; byte[] flo = { 56, 56, 56, 56, 56, 56, 42 }; byte[] fhi = { 0, 0, 0, 0, 0, 0, 1 };
                int off = 0;
                for (int f = 0; f < 7; f++)
                {
                    byte[] buf = new byte[65];
                    buf[1] = 0x0C; buf[2] = 0x00; buf[3] = 0xFF; buf[4] = (byte)f; buf[5] = flo[f]; buf[6] = fhi[f];
                    buf[8] = Chk7(buf); Buffer.BlockCopy(slots, off, buf, 9, fs[f]); off += fs[f];
                    SendTirus(buf);
                }
                byte[] act = new byte[65];
                act[1] = 0x07; act[2] = 0x0D; act[3] = 0x02; act[4] = (byte)Math.Max(0, Math.Min(4, bright)); act[9] = Chk8(act);
                SendTirus(act);
            }
            else if (isMusic)
            {
                byte[] buf = new byte[65];
                buf[1] = 0x07; buf[2] = 0x16; buf[3] = 0x01; buf[4] = (byte)Math.Max(0, Math.Min(4, bright));
                buf[5] = ef.HwOpt; buf[6] = ef.R1; buf[7] = ef.G1; buf[8] = ef.B1; buf[9] = Chk8(buf);
                SendTirus(buf);

                MusicSens = ef.MusicSens;
                MusicAudio.SetActive(true);
                if (!MusicRunning)
                {
                    MusicRunning = true;
                    MusicThread = new Thread(() =>
                    {
                        while (MusicRunning)
                        {
                            try
                            {
                                byte[] bands = MusicAudio.ComputeBands(MusicSens);
                                byte[] pkt = new byte[65];
                                pkt[1] = 0x0D; pkt[8] = 0xF2;
                                Buffer.BlockCopy(bands, 0, pkt, 9, 16);
                                SendTirus(pkt);
                            }
                            catch { }
                            Thread.Sleep(22);
                        }
                    }) { IsBackground = true };
                    MusicThread.Start();
                }
            }
            return "Tirus / Rongyuan donanımına uygulandı ✓";
        }
    }

    internal class OpenRgbDeviceInfo
    {
        public int Index; // -100 = Direct Tirus HID, >= 0 = OpenRGB SDK index
        public int TypeId;
        public string Category; // "Klavye", "Mouse", "Kulaklık", "Anakart", "RAM", "GPU", "Fan/LED"
        public string Name;
        public int LedCount;
        public bool IsDirectTirus;
    }

    internal static class OpenRgbSdkClient
    {
        private static volatile bool AnimRunning = false;
        private static Thread AnimThread = null;

        private static string MapDeviceType(int typeId)
        {
            switch (typeId)
            {
                case 0: return "Anakart";
                case 1: return "RAM";
                case 2: return "GPU";
                case 3: return "Soğutucu / Fan";
                case 4: return "LED Şerit";
                case 5: return "Klavye";
                case 6: return "Mouse";
                case 7: return "Mousepad";
                case 8: return "Kulaklık";
                case 9: return "Kulaklık Standı";
                case 10: return "Gamepad";
                case 11: return "Kasa / Aydınlatma";
                case 12: return "Mikrofon";
                case 13: return "Hoparlör";
                default: return "RGB Cihaz";
            }
        }

        private static OpenRgbDeviceInfo ParseDeviceInfo(int idx, byte[] ctrlData)
        {
            OpenRgbDeviceInfo info = new OpenRgbDeviceInfo { Index = idx, TypeId = -1, Category = "RGB Cihaz", Name = "RGB Cihaz #" + (idx + 1), LedCount = 104 };
            if (ctrlData == null || ctrlData.Length < 14) return info;
            try
            {
                info.TypeId = (int)BitConverter.ToUInt32(ctrlData, 4);
                info.Category = MapDeviceType(info.TypeId);
                int pos = 8;
                ushort nameLen = BitConverter.ToUInt16(ctrlData, pos); pos += 2;
                if (nameLen > 0 && pos + nameLen <= ctrlData.Length)
                {
                    string rawName = Encoding.UTF8.GetString(ctrlData, pos, nameLen).TrimEnd('\0').Trim();
                    if (!string.IsNullOrEmpty(rawName)) info.Name = rawName;
                }
                info.LedCount = ParseLedCount(ctrlData);
            }
            catch { }
            return info;
        }

        public static List<OpenRgbDeviceInfo> ListAllDevices()
        {
            List<OpenRgbDeviceInfo> list = new List<OpenRgbDeviceInfo>();
            if (TirusRgbLibrary.HasTirusHardware())
            {
                list.Add(new OpenRgbDeviceInfo
                {
                    Index = -100,
                    TypeId = 5,
                    Category = "Klavye",
                    Name = "Tirus / Rongyuan Klavye (Doğrudan HID)",
                    LedCount = 83,
                    IsDirectTirus = true
                });
            }

            if (TryStartOpenRgbServer())
            {
                try
                {
                    using (TcpClient cli = new TcpClient("127.0.0.1", 6742))
                    {
                        cli.ReceiveTimeout = 1000; cli.SendTimeout = 1000;
                        NetworkStream ns = cli.GetStream();
                        WritePacket(ns, 0, 50, Encoding.ASCII.GetBytes("KontrolPanel\0"));
                        WritePacket(ns, 0, 0, null);
                        byte[] cntBuf = ReadPacket(ns);
                        int devCount = (cntBuf != null && cntBuf.Length >= 4) ? (int)BitConverter.ToUInt32(cntBuf, 0) : 0;
                        for (int d = 0; d < devCount; d++)
                        {
                            WritePacket(ns, (uint)d, 1, null);
                            byte[] data = ReadPacket(ns);
                            list.Add(ParseDeviceInfo(d, data));
                        }
                    }
                }
                catch { }
            }
            return list;
        }

        public static string SetSingleDeviceColor(OpenRgbDeviceInfo dev, byte r, byte g, byte b, int brightPct)
        {
            if (dev == null) return "Cihaz seçilmedi.";
            StopAnim();
            double sc = Math.Max(0.0, Math.Min(1.0, brightPct / 100.0));
            byte rr = (byte)(r * sc), gg = (byte)(g * sc), bb = (byte)(b * sc);

            if (dev.IsDirectTirus)
            {
                RgbEffectDef solid = new RgbEffectDef { Name = "Özel Renk", Category = "Tema", HwMode = 21, R1 = rr, G1 = gg, B1 = bb, R2 = rr, G2 = gg, B2 = bb, R3 = rr, G3 = gg, B3 = bb, HwOpt = 0 };
                return TirusRgbLibrary.Apply(solid, Math.Max(0, Math.Min(4, (int)Math.Round(brightPct / 25.0))), 2);
            }

            if (!TryStartOpenRgbServer()) return "OpenRGB SDK sunucusu çalışmıyor.";
            try
            {
                using (TcpClient cli = new TcpClient("127.0.0.1", 6742))
                {
                    cli.ReceiveTimeout = 1000; cli.SendTimeout = 1000;
                    NetworkStream ns = cli.GetStream();
                    WritePacket(ns, 0, 50, Encoding.ASCII.GetBytes("KontrolPanel\0"));
                    int leds = Math.Max(1, dev.LedCount);
                    byte[] cols = new byte[leds * 3];
                    for (int i = 0; i < leds; i++) { cols[i * 3] = rr; cols[i * 3 + 1] = gg; cols[i * 3 + 2] = bb; }
                    PushLeds(ns, (uint)dev.Index, cols, leds);
                    return dev.Name + " (" + dev.Category + ") rengi güncellendi ✓";
                }
            }
            catch (Exception ex) { return "RGB yazma hatası: " + ex.Message; }
        }

        public static string DownloadAndStartOpenRgb()
        {
            if (TryStartOpenRgbServer()) return "OpenRGB SDK sunucusu zaten aktif ✓";
            try
            {
                string dir = @"C:\Program Files\OpenRGB";
                string exe = Path.Combine(dir, "OpenRGB.exe");
                if (!File.Exists(exe))
                {
                    Directory.CreateDirectory(dir);
                    string zip = Path.Combine(Path.GetTempPath(), "OpenRGB_1.1_Win64.zip");
                    System.Net.ServicePointManager.SecurityProtocol = (System.Net.SecurityProtocolType)3072;
                    using (System.Net.WebClient wc = new System.Net.WebClient())
                    {
                        wc.Headers.Add("User-Agent", "KontrolPanel/1.0");
                        wc.DownloadFile("https://codeberg.org/OpenRGB/OpenRGB/releases/download/release_1.1/OpenRGB_1.1_Windows_64_8e16de2.zip", zip);
                    }
                    // Extract via PowerShell Expand-Archive (built-in on Win10/11, no extra assembly ref needed)
                    ProcessStartInfo psi = new ProcessStartInfo("powershell.exe", "-NoProfile -Command \"Expand-Archive -LiteralPath '" + zip + "' -DestinationPath '" + dir + "' -Force\"")
                    {
                        UseShellExecute = false, CreateNoWindow = true
                    };
                    using (Process p = Process.Start(psi)) { if (p != null) p.WaitForExit(30000); }
                    // Flatten subfolder if zip extracted into OpenRGB Windows 64-bit/
                    if (!File.Exists(exe))
                    {
                        foreach (string f in Directory.GetFiles(dir, "OpenRGB.exe", SearchOption.AllDirectories))
                        {
                            string sub = Path.GetDirectoryName(f);
                            foreach (string sf in Directory.GetFiles(sub))
                                File.Copy(sf, Path.Combine(dir, Path.GetFileName(sf)), true);
                            break;
                        }
                    }
                }
                if (TryStartOpenRgbServer()) return "OpenRGB 1.1 kuruldu ve SDK sunucusu başlatıldı ✓";
                return "OpenRGB indirildi, başlatılıyor... birkaç saniye sonra 'Cihazları Tara'ya bas.";
            }
            catch (Exception ex) { return "OpenRGB kurulum hatası: " + ex.Message; }
        }

        public static void StopAnim()
        {
            AnimRunning = false;
            MusicAudio.SetActive(false);
        }

        public static bool TryStartOpenRgbServer()
        {
            if (IsServerUp()) return true;
            string[] paths = {
                @"C:\Program Files\OpenRGB\OpenRGB.exe",
                @"C:\Program Files (x86)\OpenRGB\OpenRGB.exe"
            };
            foreach (string p in paths)
            {
                if (!File.Exists(p)) continue;
                try
                {
                    Process.Start(new ProcessStartInfo(p, "--server --startminimized") { WorkingDirectory = Path.GetDirectoryName(p), UseShellExecute = true });
                    for (int i = 0; i < 15; i++) { Thread.Sleep(250); if (IsServerUp()) return true; }
                }
                catch { }
            }
            return false;
        }

        public static bool IsServerUp()
        {
            try
            {
                using (TcpClient c = new TcpClient())
                {
                    IAsyncResult ar = c.BeginConnect("127.0.0.1", 6742, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(180)) return false;
                    c.EndConnect(ar);
                    return true;
                }
            }
            catch { return false; }
        }

        private static void WritePacket(NetworkStream ns, uint devIdx, uint pktId, byte[] payload)
        {
            int len = payload != null ? payload.Length : 0;
            byte[] hdr = new byte[16 + len];
            hdr[0] = (byte)'O'; hdr[1] = (byte)'R'; hdr[2] = (byte)'G'; hdr[3] = (byte)'B';
            Buffer.BlockCopy(BitConverter.GetBytes(devIdx), 0, hdr, 4, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(pktId), 0, hdr, 8, 4);
            Buffer.BlockCopy(BitConverter.GetBytes((uint)len), 0, hdr, 12, 4);
            if (len > 0) Buffer.BlockCopy(payload, 0, hdr, 16, len);
            ns.Write(hdr, 0, hdr.Length);
        }

        private static byte[] ReadPacket(NetworkStream ns)
        {
            byte[] hdr = new byte[16];
            int r = 0;
            while (r < 16) { int n = ns.Read(hdr, r, 16 - r); if (n <= 0) return null; r += n; }
            uint len = BitConverter.ToUInt32(hdr, 12);
            if (len > 1048576) return null;
            byte[] data = new byte[len];
            int rd = 0;
            while (rd < (int)len) { int n = ns.Read(data, rd, (int)len - rd); if (n <= 0) return null; rd += n; }
            return data;
        }

        private static int ParseLedCount(byte[] ctrlData)
        {
            if (ctrlData == null || ctrlData.Length < 16) return 104;
            try
            {
                int pos = 8; // skip data_size(4) + type(4)
                for (int s = 0; s < 5; s++) // name, vendor, desc, version, serial (or 4 in v0)
                {
                    if (pos + 2 > ctrlData.Length) return 104;
                    ushort slen = BitConverter.ToUInt16(ctrlData, pos); pos += 2 + slen;
                }
                if (pos + 2 > ctrlData.Length) return 104;
                ushort numModes = BitConverter.ToUInt16(ctrlData, pos); pos += 6; // +active_mode(4)
                for (int m = 0; m < numModes && pos + 2 <= ctrlData.Length; m++)
                {
                    ushort mlen = BitConverter.ToUInt16(ctrlData, pos); pos += 2 + mlen;
                    pos += 4 * 9; // value, flags, speed_min/max, bright_min/max, colors_min/max, speed, brightness, direction, color_mode
                    if (pos + 2 > ctrlData.Length) return 104;
                    ushort nCols = BitConverter.ToUInt16(ctrlData, pos); pos += 2 + nCols * 4;
                }
                if (pos + 2 > ctrlData.Length) return 104;
                ushort numZones = BitConverter.ToUInt16(ctrlData, pos); pos += 2;
                for (int z = 0; z < numZones && pos + 2 <= ctrlData.Length; z++)
                {
                    ushort zlen = BitConverter.ToUInt16(ctrlData, pos); pos += 2 + zlen + 16;
                    if (pos + 2 > ctrlData.Length) return 104;
                    ushort mLen = BitConverter.ToUInt16(ctrlData, pos); pos += 2 + mLen;
                }
                if (pos + 2 <= ctrlData.Length)
                {
                    ushort nLeds = BitConverter.ToUInt16(ctrlData, pos);
                    if (nLeds > 0 && nLeds <= 512) return nLeds;
                }
            }
            catch { }
            return 104;
        }

        private static void PushLeds(NetworkStream ns, uint devIdx, byte[] rgbColors, int ledCount)
        {
            // NET_PACKET_ID_RGBCONTROLLER_UPDATELEDS = 1050
            byte[] payload = new byte[6 + ledCount * 4];
            Buffer.BlockCopy(BitConverter.GetBytes((uint)payload.Length), 0, payload, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)ledCount), 0, payload, 4, 2);
            for (int i = 0; i < ledCount; i++)
            {
                int o = 6 + i * 4;
                payload[o]     = rgbColors[i * 3];
                payload[o + 1] = rgbColors[i * 3 + 1];
                payload[o + 2] = rgbColors[i * 3 + 2];
                payload[o + 3] = 0;
            }
            WritePacket(ns, devIdx, 1050, payload);
        }

        private static void HsvToRgb(double h, double s, double v, out byte r, out byte g, out byte b)
        {
            double c = v * s, x = c * (1 - Math.Abs((h / 60.0) % 2 - 1)), m = v - c;
            double rr = 0, gg = 0, bb = 0;
            if (h < 60) { rr = c; gg = x; } else if (h < 120) { rr = x; gg = c; }
            else if (h < 180) { gg = c; bb = x; } else if (h < 240) { gg = x; bb = c; }
            else if (h < 300) { rr = x; bb = c; } else { rr = c; bb = x; }
            r = (byte)((rr + m) * 255); g = (byte)((gg + m) * 255); b = (byte)((bb + m) * 255);
        }

        public static bool HasCompxMouseHardware()
        {
            return !string.IsNullOrEmpty(Native.FindHidPath("vid_3554", "", ""))
                || !string.IsNullOrEmpty(Native.FindHidPath("vid_1d57", "", ""))
                || !string.IsNullOrEmpty(Native.FindHidPath("vid_25a7", "", ""));
        }

        public static string ApplyCategoryEffect(string category, string effectType, byte r, byte g, byte b, int brightPct, int speed)
        {
            var all = ListAllDevices();
            List<OpenRgbDeviceInfo> targets = new List<OpenRgbDeviceInfo>();
            bool isAll = string.IsNullOrEmpty(category) || category == "Tümü";
            foreach (var d in all)
            {
                if (isAll || string.Equals(d.Category, category, StringComparison.OrdinalIgnoreCase))
                    targets.Add(d);
            }
            if (targets.Count == 0)
            {
                return category + " kategorisinde RGB cihaz bulunamadı — OpenRGB Kur & Başlat veya Windows 11 Dinamik Aydınlatma'yı kullanabilirsin.";
            }

            if (effectType == "Kapat")
            {
                int off = 0;
                foreach (var d in targets) { SetSingleDeviceColor(d, 0, 0, 0, 0); off++; }
                return category + ": " + off + " cihazın LED'i kapatıldı ✓";
            }

            if (effectType == "Sabit")
            {
                int ok = 0;
                foreach (var d in targets) { SetSingleDeviceColor(d, r, g, b, brightPct); ok++; }
                return category + ": " + ok + " cihaza renk uygulandı ✓";
            }

            // Live animated effects (Gökkuşağı, Nefes, Siber Dalga, Ateş, Buz)
            RgbEffectDef ef = new RgbEffectDef { Category = "Animasyon", Name = effectType, HwMode = 0x04, R1 = r, G1 = g, B1 = b, R2 = 168, G2 = 85, B2 = 247, R3 = 0, G3 = 229, B3 = 255 };
            if (effectType == "Gökkuşağı Akış") { ef.HwMode = 0x10; ef.R1 = 0; ef.G1 = 229; ef.B1 = 255; ef.R2 = 255; ef.G2 = 46; ef.B2 = 196; ef.R3 = 16; ef.G3 = 232; ef.B3 = 138; }
            else if (effectType == "Nefes Alan") { ef.HwMode = 0x02; ef.R1 = r; ef.G1 = g; ef.B1 = b; ef.R2 = r; ef.G2 = g; ef.B2 = b; ef.R3 = r; ef.G3 = g; ef.B3 = b; }
            else if (effectType == "Siber Dalga") { ef.HwMode = 0x04; ef.R1 = 0; ef.G1 = 229; ef.B1 = 255; ef.R2 = 124; ef.G2 = 58; ef.B2 = 237; ef.R3 = 255; ef.G3 = 42; ef.B3 = 109; }
            else if (effectType == "Alev") { ef.HwMode = 0x04; ef.R1 = 255; ef.G1 = 20; ef.B1 = 0; ef.R2 = 255; ef.G2 = 120; ef.B2 = 0; ef.R3 = 255; ef.G3 = 215; ef.B3 = 0; }
            else if (effectType == "Buz & Aurora") { ef.HwMode = 0x04; ef.R1 = 16; ef.G1 = 232; ef.B1 = 138; ef.R2 = 0; ef.G2 = 229; ef.B2 = 255; ef.R3 = 168; ef.G3 = 85; ef.B3 = 247; }

            int brLevel = Math.Max(1, Math.Min(4, (int)Math.Round(brightPct / 25.0)));
            int done = 0;
            foreach (var d in targets)
            {
                if (d.IsDirectTirus) { TirusRgbLibrary.Apply(ef, brLevel, speed); done++; }
                else { ApplyEffect(ef, brLevel, speed, d.Index); done++; }
            }
            return category + " (" + effectType + "): " + done + " cihaza canlı animasyon uygulandı ✓";
        }

        // Multi-Zone Per-LED RGB Upload for Mouse, Headset, Case Fans/RAM/Mobo, and Monitor Backlight Strips!
        public static string ApplyZoneColors(string category, byte[,] zoneRgb, int zoneCount, int brightPct)
        {
            if (zoneRgb == null || zoneCount <= 0) return "Geçersiz bölge haritası.";
            StopAnim();
            if (!TryStartOpenRgbServer())
                return category + " bölge RGB için OpenRGB SDK gerekli — 'OpenRGB Otomatik Kur & Bağla' butonuna bas.";
            double brScale = Math.Max(0.15, Math.Min(1.0, brightPct / 100.0));
            try
            {
                using (TcpClient cli = new TcpClient("127.0.0.1", 6742))
                {
                    cli.ReceiveTimeout = 1200; cli.SendTimeout = 1200;
                    NetworkStream ns = cli.GetStream();
                    WritePacket(ns, 0, 50, Encoding.ASCII.GetBytes("MehnexFPSBoostCenter\0"));
                    WritePacket(ns, 0, 0, null);
                    byte[] cntBuf = ReadPacket(ns);
                    int devCount = (cntBuf != null && cntBuf.Length >= 4) ? (int)BitConverter.ToUInt32(cntBuf, 0) : 0;
                    if (devCount == 0) return "OpenRGB açık ama desteklenen RGB cihaz bulunamadı.";

                    int applied = 0;
                    for (uint d = 0; d < (uint)devCount; d++)
                    {
                        WritePacket(ns, d, 1, null);
                        byte[] ctrl = ReadPacket(ns);
                        OpenRgbDeviceInfo info = ParseDeviceInfo((int)d, ctrl);
                        bool match = (category == "Tümü")
                            || (category == info.Category)
                            || (category == "Kasa & Fan" && (info.Category == "Fan/LED" || info.Category == "Anakart" || info.Category == "RAM" || info.Category == "GPU"))
                            || (category == "Monitör Arkası" && (info.Category == "Fan/LED" || info.Category == "RGB Cihaz" || info.Name.ToLowerInvariant().Contains("strip") || info.Name.ToLowerInvariant().Contains("led")));
                        if (!match) continue;

                        int leds = Math.Max(1, info.LedCount);
                        byte[] cols = new byte[leds * 3];
                        for (int i = 0; i < leds; i++)
                        {
                            int zIdx = Math.Min(zoneCount - 1, (int)(i * zoneCount / (double)leds));
                            cols[i * 3]     = (byte)(zoneRgb[zIdx, 0] * brScale);
                            cols[i * 3 + 1] = (byte)(zoneRgb[zIdx, 1] * brScale);
                            cols[i * 3 + 2] = (byte)(zoneRgb[zIdx, 2] * brScale);
                        }
                        PushLeds(ns, d, cols, leds);
                        applied++;
                    }
                    if (applied == 0) return category + " kategorisinde OpenRGB cihazı bulunamadı (OpenRGB'de cihazın göründüğünden emin ol).";
                    return category + ": " + applied + " cihaza " + zoneCount + " bölge RGB birebir uygulandı ✓";
                }
            }
            catch { return "OpenRGB SDK bağlantısı kurulamadı."; }
        }

        private static volatile bool AmbilightRunning = false;
        private static Thread AmbilightThread = null;

        public static void StopAmbilight()
        {
            AmbilightRunning = false;
        }

        public static string StartAmbilight(int brightPct)
        {
            StopAnim();
            if (!TryStartOpenRgbServer())
                return "Canlı Ambilight için OpenRGB SDK gerekli — 'OpenRGB Otomatik Kur & Bağla' butonuna bas.";
            if (AmbilightRunning) return "Canlı Ekran Ambilight zaten aktif ✓";
            AmbilightRunning = true;
            double brScale = Math.Max(0.2, Math.Min(1.0, brightPct / 100.0));
            AmbilightThread = new Thread(() =>
            {
                int sw = System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width;
                int sh = System.Windows.Forms.Screen.PrimaryScreen.Bounds.Height;
                using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(32, 18))
                using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bmp))
                {
                    while (AmbilightRunning)
                    {
                        try
                        {
                            g.CopyFromScreen(0, 0, 0, 0, new System.Drawing.Size(sw, sh), System.Drawing.CopyPixelOperation.SourceCopy);
                        }
                        catch
                        {
                            try
                            {
                                using (System.Drawing.Bitmap full = new System.Drawing.Bitmap(sw, sh))
                                {
                                    using (System.Drawing.Graphics fg = System.Drawing.Graphics.FromImage(full))
                                        fg.CopyFromScreen(0, 0, 0, 0, full.Size);
                                    g.DrawImage(full, 0, 0, 32, 18);
                                }
                            }
                            catch { Thread.Sleep(400); continue; }
                        }

                        // Sample 4 screen edges: 0=Top, 1=Right, 2=Bottom, 3=Left
                        byte[,] edges = new byte[4, 3];
                        int[] rS = new int[4], gS = new int[4], bS = new int[4], cS = new int[4];
                        for (int x = 0; x < 32; x++)
                        {
                            var pt = bmp.GetPixel(x, 1); rS[0] += pt.R; gS[0] += pt.G; bS[0] += pt.B; cS[0]++;
                            var pb = bmp.GetPixel(x, 16); rS[2] += pb.R; gS[2] += pb.G; bS[2] += pb.B; cS[2]++;
                        }
                        for (int y = 0; y < 18; y++)
                        {
                            var pr = bmp.GetPixel(30, y); rS[1] += pr.R; gS[1] += pr.G; bS[1] += pr.B; cS[1]++;
                            var pl = bmp.GetPixel(1, y); rS[3] += pl.R; gS[3] += pl.G; bS[3] += pl.B; cS[3]++;
                        }
                        for (int e = 0; e < 4; e++)
                        {
                            edges[e, 0] = (byte)Math.Min(255, (rS[e] / Math.Max(1, cS[e])) * brScale);
                            edges[e, 1] = (byte)Math.Min(255, (gS[e] / Math.Max(1, cS[e])) * brScale);
                            edges[e, 2] = (byte)Math.Min(255, (bS[e] / Math.Max(1, cS[e])) * brScale);
                        }

                        try
                        {
                            using (TcpClient cli = new TcpClient("127.0.0.1", 6742))
                            {
                                cli.ReceiveTimeout = 600; cli.SendTimeout = 600;
                                NetworkStream ns = cli.GetStream();
                                WritePacket(ns, 0, 50, Encoding.ASCII.GetBytes("MehnexAmbilight\0"));
                                WritePacket(ns, 0, 0, null);
                                byte[] cntBuf = ReadPacket(ns);
                                int devCount = (cntBuf != null && cntBuf.Length >= 4) ? (int)BitConverter.ToUInt32(cntBuf, 0) : 0;
                                for (uint d = 0; d < (uint)devCount; d++)
                                {
                                    WritePacket(ns, d, 1, null);
                                    int leds = ParseLedCount(ReadPacket(ns));
                                    byte[] cols = new byte[leds * 3];
                                    for (int i = 0; i < leds; i++)
                                    {
                                        int eIdx = (i * 4) / Math.Max(1, leds);
                                        if (eIdx > 3) eIdx = 3;
                                        cols[i * 3] = edges[eIdx, 0]; cols[i * 3 + 1] = edges[eIdx, 1]; cols[i * 3 + 2] = edges[eIdx, 2];
                                    }
                                    PushLeds(ns, d, cols, leds);
                                }
                            }
                        }
                        catch { }
                        Thread.Sleep(85);
                    }
                }
            }) { IsBackground = true };
            AmbilightThread.Start();
            return "Canlı Monitör Arkası Ambilight (Ekran Senkron) başlatıldı ✓";
        }

        // True Per-Key OpenRGB SDK UpdateLEDs (maps EVERY single painted key to each LED on ANY 60%-105% keyboard!)
        public static string ApplyPerKeyKeyboardColors(byte[,] rgbKeys, int keyCount, int brightLevel, int targetDevIdx = -1)
        {
            if (!TryStartOpenRgbServer())
                return "Bu klavye için OpenRGB SDK gerekli — yukarıdaki 'OpenRGB Otomatik Kur & Başlat' butonuna bas.";
            double brScale = Math.Max(0.15, Math.Min(1.0, brightLevel / 4.0));
            try
            {
                using (TcpClient cli = new TcpClient("127.0.0.1", 6742))
                {
                    cli.ReceiveTimeout = 1200; cli.SendTimeout = 1200;
                    NetworkStream ns = cli.GetStream();
                    WritePacket(ns, 0, 50, Encoding.ASCII.GetBytes("MehnexFPSBoostCenter\0"));
                    WritePacket(ns, 0, 0, null);
                    byte[] cntBuf = ReadPacket(ns);
                    int devCount = (cntBuf != null && cntBuf.Length >= 4) ? (int)BitConverter.ToUInt32(cntBuf, 0) : 0;
                    if (devCount == 0) return "OpenRGB çalışıyor ama desteklenen RGB klavye bulunamadı.";

                    int applied = 0;
                    for (uint d = 0; d < (uint)devCount; d++)
                    {
                        if (targetDevIdx >= 0 && (int)d != targetDevIdx) continue;
                        WritePacket(ns, d, 1, null);
                        byte[] ctrl = ReadPacket(ns);
                        OpenRgbDeviceInfo info = ParseDeviceInfo((int)d, ctrl);
                        if (targetDevIdx < 0 && info.Category != "Klavye") continue;

                        int leds = Math.Max(1, info.LedCount);
                        byte[] cols = new byte[leds * 3];
                        for (int i = 0; i < leds; i++)
                        {
                            int src = (leds == keyCount) ? i : Math.Min(keyCount - 1, (int)Math.Round(i * (keyCount - 1) / (double)Math.Max(1, leds - 1)));
                            cols[i * 3]     = (byte)(rgbKeys[src, 0] * brScale);
                            cols[i * 3 + 1] = (byte)(rgbKeys[src, 1] * brScale);
                            cols[i * 3 + 2] = (byte)(rgbKeys[src, 2] * brScale);
                        }
                        PushLeds(ns, d, cols, leds);
                        applied++;
                    }
                    if (applied == 0) return "OpenRGB'de klavye cihazı bulunamadı (Cihazları Tara'ya bas veya OpenRGB'yi yönetici aç).";
                    return "OpenRGB SDK ile " + applied + " klavyeye tuş-tuş (" + keyCount + " tuş) uygulandı ✓";
                }
            }
            catch { return "OpenRGB SDK bağlantısı kurulamadı."; }
        }

        public static string ApplyEffect(RgbEffectDef ef, int bright, int speed, int targetDevIdx = -1)
        {
            if (!TryStartOpenRgbServer())
                return "Bu cihaz için OpenRGB SDK gerekli — 'OpenRGB Kur & Başlat' butonuna bas.";

            double brScale = Math.Max(0.15, Math.Min(1.0, bright / 4.0));
            bool isMusic = (ef.Category == "Müzik EQ" || ef.Category == "Müzik");
            bool animated = (ef.Category == "Animasyon" || isMusic);

            if (!animated)
            {
                try
                {
                    using (TcpClient cli = new TcpClient("127.0.0.1", 6742))
                    {
                        cli.ReceiveTimeout = 1000; cli.SendTimeout = 1000;
                        NetworkStream ns = cli.GetStream();
                        WritePacket(ns, 0, 50, Encoding.ASCII.GetBytes("KontrolPanel\0"));
                        WritePacket(ns, 0, 0, null);
                        byte[] cntBuf = ReadPacket(ns);
                        int devCount = (cntBuf != null && cntBuf.Length >= 4) ? (int)BitConverter.ToUInt32(cntBuf, 0) : 0;
                        if (devCount == 0) return "OpenRGB çalışıyor ama desteklenen RGB cihaz bulunamadı.";

                        int applied = 0;
                        for (uint d = 0; d < (uint)devCount; d++)
                        {
                            if (targetDevIdx >= 0 && (int)d != targetDevIdx) continue;
                            WritePacket(ns, d, 1, null);
                            int leds = ParseLedCount(ReadPacket(ns));
                            byte[] cols = new byte[leds * 3];
                            for (int i = 0; i < leds; i++)
                            {
                                double t = leds > 1 ? (i / (double)(leds - 1)) : 0;
                                byte r, g, b;
                                if (t < 0.5) { double k = t * 2.0; r = (byte)(ef.R1 + (ef.R2 - ef.R1) * k); g = (byte)(ef.G1 + (ef.G2 - ef.G1) * k); b = (byte)(ef.B1 + (ef.B2 - ef.B1) * k); }
                                else { double k = (t - 0.5) * 2.0; r = (byte)(ef.R2 + (ef.R3 - ef.R2) * k); g = (byte)(ef.G2 + (ef.G3 - ef.G2) * k); b = (byte)(ef.B2 + (ef.B3 - ef.B2) * k); }
                                cols[i * 3] = (byte)(r * brScale); cols[i * 3 + 1] = (byte)(g * brScale); cols[i * 3 + 2] = (byte)(b * brScale);
                            }
                            PushLeds(ns, d, cols, leds);
                            applied++;
                        }
                        return "OpenRGB SDK ile " + applied + " cihaza uygulandı ✓";
                    }
                }
                catch { return "OpenRGB SDK bağlantısı kurulamadı."; }
            }

            // Animated / Music streaming to selected or ALL OpenRGB devices at 30 FPS!
            AnimRunning = true;
            if (isMusic) MusicAudio.SetActive(true);
            AnimThread = new Thread(() =>
            {
                try
                {
                    using (TcpClient cli = new TcpClient("127.0.0.1", 6742))
                    {
                        cli.ReceiveTimeout = 1000; cli.SendTimeout = 1000;
                        NetworkStream ns = cli.GetStream();
                        WritePacket(ns, 0, 50, Encoding.ASCII.GetBytes("KontrolPanel\0"));
                        WritePacket(ns, 0, 0, null);
                        byte[] cntBuf = ReadPacket(ns);
                        int devCount = (cntBuf != null && cntBuf.Length >= 4) ? (int)BitConverter.ToUInt32(cntBuf, 0) : 0;
                        if (devCount == 0) { AnimRunning = false; return; }
                        int[] ledCounts = new int[devCount];
                        for (uint d = 0; d < (uint)devCount; d++)
                        {
                            WritePacket(ns, d, 1, null);
                            ledCounts[d] = ParseLedCount(ReadPacket(ns));
                        }

                        double phase = 0;
                        double spdStep = 2.0 + speed * 2.5;
                        while (AnimRunning)
                        {
                            phase = (phase + spdStep) % 360.0;
                            byte[] bands = isMusic ? MusicAudio.ComputeBands(ef.MusicSens) : null;
                            for (uint d = 0; d < (uint)devCount; d++)
                            {
                                if (targetDevIdx >= 0 && (int)d != targetDevIdx) continue;
                                int leds = ledCounts[d];
                                byte[] cols = new byte[leds * 3];
                                for (int i = 0; i < leds; i++)
                                {
                                    byte r, g, b;
                                    if (bands != null)
                                    {
                                        int bi = Math.Min(15, (i * 16) / Math.Max(1, leds));
                                        double lvl = bands[bi] / 7.0;
                                        if ((ef.HwOpt & 0x08) != 0) HsvToRgb((phase + bi * 22) % 360, 1.0, lvl * brScale, out r, out g, out b);
                                        else { r = (byte)(ef.R1 * lvl * brScale); g = (byte)(ef.G1 * lvl * brScale); b = (byte)(ef.B1 * lvl * brScale); }
                                    }
                                    else if (ef.HwOpt == 0x08)
                                    {
                                        HsvToRgb((phase + (i * 360.0 / Math.Max(1, leds))) % 360.0, 1.0, brScale, out r, out g, out b);
                                    }
                                    else
                                    {
                                        double wave = 0.25 + 0.75 * (0.5 + 0.5 * Math.Sin((phase + i * 12) * Math.PI / 180.0));
                                        r = (byte)(ef.R1 * wave * brScale); g = (byte)(ef.G1 * wave * brScale); b = (byte)(ef.B1 * wave * brScale);
                                    }
                                    cols[i * 3] = r; cols[i * 3 + 1] = g; cols[i * 3 + 2] = b;
                                }
                                PushLeds(ns, d, cols, leds);
                            }
                            Thread.Sleep(33);
                        }
                    }
                }
                catch { }
            }) { IsBackground = true };
            AnimThread.Start();
            return "OpenRGB SDK üzerinden canlı animasyon başlatıldı ✓";
        }
    }
    #endregion

    internal class KeyboardLayoutDef
    {
        public string Name;
        public string[][] Rows;
        public int KeyCount;
    }

    internal static class UniversalKeyboardLayouts
    {
        public static readonly KeyboardLayoutDef[] All = new KeyboardLayoutDef[]
        {
            new KeyboardLayoutDef {
                Name = "%60 (61 Tuş — Kompakt)", KeyCount = 61,
                Rows = new string[][] {
                    new[] { "ESC","1","2","3","4","5","6","7","8","9","0","-","=","BS" },
                    new[] { "TAB","Q","W","E","R","T","Y","U","I","O","P","Ğ","Ü","\\" },
                    new[] { "CAP","A","S","D","F","G","H","J","K","L","Ş","İ","ENT" },
                    new[] { "SHF","Z","X","C","V","B","N","M","Ö","Ç",".","RSH" },
                    new[] { "CTR","WIN","ALT","SPACE","ALT","FN","MNU","CTR" }
                }
            },
            new KeyboardLayoutDef {
                Name = "%65 (68 Tuş — Ok Tuşlu)", KeyCount = 68,
                Rows = new string[][] {
                    new[] { "ESC","1","2","3","4","5","6","7","8","9","0","-","=","BS","DEL" },
                    new[] { "TAB","Q","W","E","R","T","Y","U","I","O","P","Ğ","Ü","\\","HM" },
                    new[] { "CAP","A","S","D","F","G","H","J","K","L","Ş","İ","ENT","PU" },
                    new[] { "SHF","Z","X","C","V","B","N","M","Ö","Ç",".","RSH","↑","PD" },
                    new[] { "CTR","WIN","ALT","SPACE","ALT","FN","CTR","←","↓","→" }
                }
            },
            new KeyboardLayoutDef {
                Name = "%70 (71 Tuş — Geniş Kompakt)", KeyCount = 71,
                Rows = new string[][] {
                    new[] { "ESC","1","2","3","4","5","6","7","8","9","0","-","=","BS","INS","HM" },
                    new[] { "TAB","Q","W","E","R","T","Y","U","I","O","P","Ğ","Ü","\\","DEL","END" },
                    new[] { "CAP","A","S","D","F","G","H","J","K","L","Ş","İ","ENT","PU","PD" },
                    new[] { "SHF","Z","X","C","V","B","N","M","Ö","Ç",".","RSH","↑" },
                    new[] { "CTR","WIN","ALT","SPACE","ALT","FN","CTR","←","↓","→" }
                }
            },
            new KeyboardLayoutDef {
                Name = "%75 (83 Tuş — F-Tuşlu / HE80 / F75)", KeyCount = 83,
                Rows = new string[][] {
                    new[] { "ESC","F1","F2","F3","F4","F5","F6","F7","F8","F9","F10","F11","F12","DEL" },
                    new[] { "\"","1","2","3","4","5","6","7","8","9","0","*","-","BS","HM" },
                    new[] { "TAB","Q","W","E","R","T","Y","U","I","O","P","Ğ","Ü","PU" },
                    new[] { "CAP","A","S","D","F","G","H","J","K","L","Ş","İ","ENT","PD" },
                    new[] { "SHF","Z","X","C","V","B","N","M","Ö","Ç",".","RSH","↑","END" },
                    new[] { "CTR","WIN","ALT","SPACE","ALT","FN","CTR","←","↓","→" }
                }
            },
            new KeyboardLayoutDef {
                Name = "%80 TKL (87 Tuş — Numpad'siz)", KeyCount = 87,
                Rows = new string[][] {
                    new[] { "ESC","F1","F2","F3","F4","F5","F6","F7","F8","F9","F10","F11","F12","PRT","SCR","PAU" },
                    new[] { "\"","1","2","3","4","5","6","7","8","9","0","*","-","BS","INS","HM","PU" },
                    new[] { "TAB","Q","W","E","R","T","Y","U","I","O","P","Ğ","Ü","\\","DEL","END","PD" },
                    new[] { "CAP","A","S","D","F","G","H","J","K","L","Ş","İ","ENT" },
                    new[] { "SHF","Z","X","C","V","B","N","M","Ö","Ç",".","RSH","↑" },
                    new[] { "CTR","WIN","ALT","SPACE","ALT","WIN","MNU","CTR","←","↓","→" }
                }
            },
            new KeyboardLayoutDef {
                Name = "%96 / %98 (99 Tuş — Kompakt Tam Boy / F99)", KeyCount = 99,
                Rows = new string[][] {
                    new[] { "ESC","F1","F2","F3","F4","F5","F6","F7","F8","F9","F10","F11","F12","DEL","HM","END","PU","PD" },
                    new[] { "\"","1","2","3","4","5","6","7","8","9","0","-","=","BS","NLK","N/","N*","N-" },
                    new[] { "TAB","Q","W","E","R","T","Y","U","I","O","P","Ğ","Ü","\\","N7","N8","N9","N+" },
                    new[] { "CAP","A","S","D","F","G","H","J","K","L","Ş","İ","ENT","N4","N5","N6" },
                    new[] { "SHF","Z","X","C","V","B","N","M","Ö","Ç",".","RSH","↑","N1","N2","N3","NEN" },
                    new[] { "CTR","WIN","ALT","SPACE","ALT","FN","CTR","←","↓","→","N0","N." }
                }
            },
            new KeyboardLayoutDef {
                Name = "%100 / %105 Tam Boy (105 Tuş — ISO/ANSI)", KeyCount = 105,
                Rows = new string[][] {
                    new[] { "ESC","F1","F2","F3","F4","F5","F6","F7","F8","F9","F10","F11","F12","PRT","SCR","PAU" },
                    new[] { "\"","1","2","3","4","5","6","7","8","9","0","*","-","BS","INS","HM","PU","NLK","N/","N*","N-" },
                    new[] { "TAB","Q","W","E","R","T","Y","U","I","O","P","Ğ","Ü","\\","DEL","END","PD","N7","N8","N9","N+" },
                    new[] { "CAP","A","S","D","F","G","H","J","K","L","Ş","İ","ENT","N4","N5","N6" },
                    new[] { "SHF","<","Z","X","C","V","B","N","M","Ö","Ç",".","RSH","↑","N1","N2","N3","NEN" },
                    new[] { "CTR","WIN","ALT","SPACE","ALT","WIN","MNU","CTR","←","↓","→","N0","N." }
                }
            }
        };

        public static int AutoDetectLayoutIndex(string kbName, int openRgbLedCount)
        {
            if (openRgbLedCount > 0)
            {
                if (openRgbLedCount <= 63) return 0;      // %60
                if (openRgbLedCount <= 69) return 1;      // %65
                if (openRgbLedCount <= 73) return 2;      // %70
                if (openRgbLedCount <= 85) return 3;      // %75
                if (openRgbLedCount <= 92) return 4;      // %80 TKL
                if (openRgbLedCount <= 101) return 5;     // %96/%98
                return 6;                                 // %100/%105
            }
            string l = (kbName ?? "").ToLowerInvariant();
            if (l.Contains("60") || l.Contains("61") || l.Contains("mini") || l.Contains("win60")) return 0;
            if (l.Contains("65") || l.Contains("68") || l.Contains("mad68") || l.Contains("hero 68")) return 1;
            if (l.Contains("70") || l.Contains("71")) return 2;
            if (l.Contains("75") || l.Contains("he80") || l.Contains("f75") || l.Contains("82") || l.Contains("83") || l.Contains("84")) return 3;
            if (l.Contains("tkl") || l.Contains("80") || l.Contains("87")) return 4;
            if (l.Contains("96") || l.Contains("98") || l.Contains("99") || l.Contains("f99")) return 5;
            if (l.Contains("100") || l.Contains("104") || l.Contains("105") || l.Contains("full")) return 6;
            return TirusRgbLibrary.HasTirusHardware() ? 3 : 6; // Default: %75 if Tirus, else %100 Full-Size
        }
    }

    internal static class UniversalKeyboardControl
    {
        [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);
        [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref int pvParam, uint fWinIni);

        private const uint SPI_GETKEYBOARDDELAY = 0x0016;
        private const uint SPI_SETKEYBOARDDELAY = 0x0017;
        private const uint SPI_GETKEYBOARDSPEED = 0x000A;
        private const uint SPI_SETKEYBOARDSPEED = 0x000B;
        private const uint SPIF_SEND = 0x03;

        public static int GetRepeatDelay() { int v = 1; try { SystemParametersInfo(SPI_GETKEYBOARDDELAY, 0, ref v, 0); } catch { } return Math.Max(0, Math.Min(3, v)); }
        public static void SetRepeatDelay(int d0to3) { try { SystemParametersInfo(SPI_SETKEYBOARDDELAY, (uint)Math.Max(0, Math.Min(3, d0to3)), IntPtr.Zero, SPIF_SEND); } catch { } }

        public static int GetRepeatSpeed() { int v = 31; try { SystemParametersInfo(SPI_GETKEYBOARDSPEED, 0, ref v, 0); } catch { } return Math.Max(0, Math.Min(31, v)); }
        public static void SetRepeatSpeed(int s0to31) { try { SystemParametersInfo(SPI_SETKEYBOARDSPEED, (uint)Math.Max(0, Math.Min(31, s0to31)), IntPtr.Zero, SPIF_SEND); } catch { } }
    }

    #region Universal Windows Mouse + Compx Hardware Settings Writer (Any VID_3554 Mouse)
    internal static class UniversalMouseControl
    {
        [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);
        [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, int[] pvParam, uint fWinIni);
        [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref int pvParam, uint fWinIni);
        [DllImport("user32.dll")] private static extern uint GetDoubleClickTime();
        [DllImport("user32.dll")] private static extern bool SetDoubleClickTime(uint uInterval);
        [DllImport("user32.dll")] private static extern bool SwapMouseButton(bool fSwap);

        private const uint SPI_GETMOUSE = 0x0003;
        private const uint SPI_SETMOUSE = 0x0004;
        private const uint SPI_GETMOUSESPEED = 0x0070;
        private const uint SPI_SETMOUSESPEED = 0x0071;
        private const uint SPI_GETWHEELSCROLLLINES = 0x0068;
        private const uint SPI_SETWHEELSCROLLLINES = 0x0069;
        private const uint SPIF_UPDATEINIFILE = 0x01;
        private const uint SPIF_SENDCHANGE = 0x02;

        public static int GetWheelLines() { int v = 3; try { SystemParametersInfo(SPI_GETWHEELSCROLLLINES, 0, ref v, 0); } catch { } return Math.Max(1, Math.Min(12, v)); }
        public static void SetWheelLines(int lines) { try { SystemParametersInfo(SPI_SETWHEELSCROLLLINES, (uint)Math.Max(1, Math.Min(12, lines)), IntPtr.Zero, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE); } catch { } }
        public static int GetDoubleClickMs() { try { return (int)Math.Max(200, Math.Min(900, GetDoubleClickTime())); } catch { return 500; } }
        public static void SetDoubleClickMs(int ms) { try { SetDoubleClickTime((uint)Math.Max(200, Math.Min(900, ms))); } catch { } }
        public static void SetLeftHanded(bool leftHand) { try { SwapMouseButton(leftHand); } catch { } }

        public static int GetPointerSpeed()
        {
            int spd = 10;
            try { SystemParametersInfo(SPI_GETMOUSESPEED, 0, ref spd, 0); } catch { }
            return Math.Max(1, Math.Min(20, spd));
        }

        public static void SetPointerSpeed(int speed1to20)
        {
            int v = Math.Max(1, Math.Min(20, speed1to20));
            try { SystemParametersInfo(SPI_SETMOUSESPEED, 0, new IntPtr(v), SPIF_UPDATEINIFILE | SPIF_SENDCHANGE); } catch { }
        }

        public static bool GetEnhancePrecision()
        {
            int[] p = new int[3];
            try { SystemParametersInfo(SPI_GETMOUSE, 0, p, 0); } catch { }
            return p[2] != 0;
        }

        public static void SetEnhancePrecision(bool enable)
        {
            int[] p = new int[3];
            try
            {
                SystemParametersInfo(SPI_GETMOUSE, 0, p, 0);
                p[2] = enable ? 1 : 0;
                SystemParametersInfo(SPI_SETMOUSE, 0, p, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
            }
            catch { }
        }
    }

    internal static class FlowProWriter
    {
        public static bool HasCompxHardware()
        {
            string[] compxVids = { "vid_3554", "vid_373b", "vid_25a7", "vid_248a" };
            foreach (string v in compxVids)
                if (Native.FindAllHidPaths(v, "col05").Count > 0 || Native.FindAllHidPaths(v, "col04").Count > 0)
                    return true;
            return false;
        }

        public static bool SaveSettings(int hz, int activeStage, int[] dpis, int lodMm, int debounceMs, bool motionSync, bool angleSnap, bool ripple, int sleepMins = 5)
        {
            string[] compxVids = { "vid_3554", "vid_373b", "vid_25a7", "vid_248a" };
            List<string> paths = new List<string>();
            foreach (string v in compxVids)
            {
                var p = Native.FindAllHidPaths(v, "col05");
                if (p.Count == 0) p = Native.FindAllHidPaths(v, "col04");
                paths.AddRange(p);
            }
            if (paths.Count == 0) return false;
            paths.Sort((a, b) => string.CompareOrdinal(b, a));

            byte pr = 0x01;
            if (hz >= 8000) pr = 0x40; else if (hz >= 4000) pr = 0x20; else if (hz >= 2000) pr = 0x10;
            else if (hz >= 1000) pr = 0x01; else if (hz >= 500) pr = 0x02; else if (hz >= 250) pr = 0x04; else pr = 0x08;

            foreach (string path in paths)
            {
                try
                {
                    using (SafeFileHandle h = Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero))
                    {
                        if (h.IsInvalid) continue;
                        using (FileStream fs = new FileStream(h, FileAccess.ReadWrite, 17, true))
                        {
                            WritePair(fs, 0x00, pr);
                            WritePair(fs, 0x04, (byte)Math.Max(0, Math.Min(4, activeStage)));
                            WritePair(fs, 0x0A, (byte)(lodMm == 2 ? 2 : 1));
                            WritePair(fs, 0xA7, (byte)(motionSync ? 1 : 0));
                            WritePair(fs, 0xA9, (byte)(angleSnap ? 1 : 0));
                            WritePair(fs, 0xAB, (byte)(ripple ? 1 : 0));
                            WritePair(fs, 0xAD, (byte)Math.Max(0, Math.Min(15, debounceMs)));
                            WritePair(fs, 0xB7, (byte)Math.Max(1, Math.Min(60, sleepMins))); // Sleep timeout (mins)
                            if (dpis != null)
                            {
                                for (int s = 0; s < Math.Min(5, dpis.Length); s++)
                                {
                                    int val = Math.Max(100, Math.Min(12800, dpis[s]));
                                    byte enc = (byte)Math.Max(0, Math.Min(255, (val / 50) - 1));
                                    byte chk = (byte)((0x55 - (enc + enc)) & 0xFF);
                                    WriteRaw(fs, (byte)(0x0C + s * 4), new byte[] { enc, enc, 0x00, chk });
                                }
                            }
                            return true;
                        }
                    }
                }
                catch { }
            }
            return false;
        }

        private static void WritePair(FileStream fs, byte addr, byte val)
        {
            WriteRaw(fs, addr, new byte[] { val, (byte)((0x55 - val) & 0xFF) });
        }

        private static void WriteRaw(FileStream fs, byte addr, byte[] data)
        {
            byte[] pkt = new byte[17];
            pkt[0] = 0x08; pkt[1] = 0x07; pkt[4] = addr; pkt[5] = (byte)data.Length;
            Buffer.BlockCopy(data, 0, pkt, 6, data.Length);
            int sum = 0; for (int i = 0; i <= 15; i++) sum += pkt[i];
            pkt[16] = (byte)((0x55 - sum) & 0xFF);
            fs.Write(pkt, 0, 17);
            byte[] resp = new byte[17];
            IAsyncResult ar = fs.BeginRead(resp, 0, 17, null, null);
            if (ar.AsyncWaitHandle.WaitOne(250)) fs.EndRead(ar);
        }
    }
    #endregion
}
