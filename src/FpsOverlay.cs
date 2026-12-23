using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using MediaColor = System.Windows.Media.Color;
using MediaBrush = System.Windows.Media.SolidColorBrush;
using MediaBrushes = System.Windows.Media.Brushes;

namespace SistemMonitoru
{
    internal class HudConfig
    {
        public bool Horizontal = false;
        public double BgOpacityPct = 82;   // 0 = fully transparent RTSS text-only, 100 = solid dark card
        public double Scale = 1.0;         // 0.60 .. 2.00
        public bool ShowBorder = true;
        public bool Locked = false;
        public string FontName = "Consolas"; // Consolas, Segoe UI, Bahnschrift
        public string AccentHex = "#00E5FF";

        // Granular RTSS / Steam / NVIDIA per-metric toggles (every single one independent!)
        public bool ShowFps = true;
        public bool ShowFrametime = true;
        public bool ShowAvgFps = true;
        public bool ShowLow1Fps = true;
        public bool ShowFpsGraph = true;

        public bool ShowCpuTemp = true;
        public bool ShowCpuLoad = true;
        public bool ShowCpuClock = true;
        public bool ShowCpuPower = false;

        public bool ShowGpuTemp = true;
        public bool ShowGpuHotSpot = true;
        public bool ShowGpuVramTemp = false;
        public bool ShowGpuLoad = true;
        public bool ShowGpuClock = true;
        public bool ShowGpuPower = true;

        public bool ShowRam = true;
        public bool ShowRamTemp = false;
        public bool ShowDisk = false;
        public bool ShowFans = false;
        public bool ShowMouseHz = true;
        public bool ShowKbHz = true;
        public bool ShowClockTime = false;

        public double SavedLeft = -1;
        public double SavedTop = -1;

        public static string CfgFilePath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KontrolPanel");
                try { Directory.CreateDirectory(dir); } catch { }
                return Path.Combine(dir, "hud_studio_cfg.txt");
            }
        }

        public void Save()
        {
            try
            {
                string[] lines = {
                    "Horizontal=" + Horizontal,
                    "BgOpacityPct=" + Math.Round(BgOpacityPct),
                    "Scale=" + Scale.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    "ShowBorder=" + ShowBorder,
                    "FontName=" + FontName,
                    "AccentHex=" + AccentHex,
                    "ShowFps=" + ShowFps,
                    "ShowFrametime=" + ShowFrametime,
                    "ShowAvgFps=" + ShowAvgFps,
                    "ShowLow1Fps=" + ShowLow1Fps,
                    "ShowFpsGraph=" + ShowFpsGraph,
                    "ShowCpuTemp=" + ShowCpuTemp,
                    "ShowCpuLoad=" + ShowCpuLoad,
                    "ShowCpuClock=" + ShowCpuClock,
                    "ShowCpuPower=" + ShowCpuPower,
                    "ShowGpuTemp=" + ShowGpuTemp,
                    "ShowGpuHotSpot=" + ShowGpuHotSpot,
                    "ShowGpuVramTemp=" + ShowGpuVramTemp,
                    "ShowGpuLoad=" + ShowGpuLoad,
                    "ShowGpuClock=" + ShowGpuClock,
                    "ShowGpuPower=" + ShowGpuPower,
                    "ShowRam=" + ShowRam,
                    "ShowRamTemp=" + ShowRamTemp,
                    "ShowDisk=" + ShowDisk,
                    "ShowFans=" + ShowFans,
                    "ShowMouseHz=" + ShowMouseHz,
                    "ShowKbHz=" + ShowKbHz,
                    "ShowClockTime=" + ShowClockTime,
                    "SavedLeft=" + Math.Round(SavedLeft),
                    "SavedTop=" + Math.Round(SavedTop)
                };
                File.WriteAllLines(CfgFilePath, lines);
            }
            catch { }
        }

        public void Load()
        {
            try
            {
                if (!File.Exists(CfgFilePath)) return;
                foreach (string line in File.ReadAllLines(CfgFilePath))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    bool bv; double dv;
                    if (k == "Horizontal" && bool.TryParse(v, out bv)) Horizontal = bv;
                    else if (k == "BgOpacityPct" && double.TryParse(v, out dv)) BgOpacityPct = Math.Max(0, Math.Min(100, dv));
                    else if (k == "Scale" && double.TryParse(v, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out dv)) Scale = Math.Max(0.6, Math.Min(2.0, dv));
                    else if (k == "ShowBorder" && bool.TryParse(v, out bv)) ShowBorder = bv;
                    else if (k == "FontName" && !string.IsNullOrEmpty(v)) FontName = v;
                    else if (k == "AccentHex" && v.StartsWith("#")) AccentHex = v;
                    else if (k == "ShowFps" && bool.TryParse(v, out bv)) ShowFps = bv;
                    else if (k == "ShowFrametime" && bool.TryParse(v, out bv)) ShowFrametime = bv;
                    else if (k == "ShowAvgFps" && bool.TryParse(v, out bv)) ShowAvgFps = bv;
                    else if (k == "ShowLow1Fps" && bool.TryParse(v, out bv)) ShowLow1Fps = bv;
                    else if (k == "ShowFpsGraph" && bool.TryParse(v, out bv)) ShowFpsGraph = bv;
                    else if (k == "ShowCpuTemp" && bool.TryParse(v, out bv)) ShowCpuTemp = bv;
                    else if (k == "ShowCpuLoad" && bool.TryParse(v, out bv)) ShowCpuLoad = bv;
                    else if (k == "ShowCpuClock" && bool.TryParse(v, out bv)) ShowCpuClock = bv;
                    else if (k == "ShowCpuPower" && bool.TryParse(v, out bv)) ShowCpuPower = bv;
                    else if (k == "ShowGpuTemp" && bool.TryParse(v, out bv)) ShowGpuTemp = bv;
                    else if (k == "ShowGpuHotSpot" && bool.TryParse(v, out bv)) ShowGpuHotSpot = bv;
                    else if (k == "ShowGpuVramTemp" && bool.TryParse(v, out bv)) ShowGpuVramTemp = bv;
                    else if (k == "ShowGpuLoad" && bool.TryParse(v, out bv)) ShowGpuLoad = bv;
                    else if (k == "ShowGpuClock" && bool.TryParse(v, out bv)) ShowGpuClock = bv;
                    else if (k == "ShowGpuPower" && bool.TryParse(v, out bv)) ShowGpuPower = bv;
                    else if (k == "ShowRam" && bool.TryParse(v, out bv)) ShowRam = bv;
                    else if (k == "ShowRamTemp" && bool.TryParse(v, out bv)) ShowRamTemp = bv;
                    else if (k == "ShowDisk" && bool.TryParse(v, out bv)) ShowDisk = bv;
                    else if (k == "ShowFans" && bool.TryParse(v, out bv)) ShowFans = bv;
                    else if (k == "ShowMouseHz" && bool.TryParse(v, out bv)) ShowMouseHz = bv;
                    else if (k == "ShowKbHz" && bool.TryParse(v, out bv)) ShowKbHz = bv;
                    else if (k == "ShowClockTime" && bool.TryParse(v, out bv)) ShowClockTime = bv;
                    else if (k == "SavedLeft" && double.TryParse(v, out dv)) SavedLeft = dv;
                    else if (k == "SavedTop" && double.TryParse(v, out dv)) SavedTop = dv;
                }
            }
            catch { }
        }
    }

    internal class FpsOverlayWindow : Window
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_FRAMECHANGED = 0x0020;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private int TopmostTick = 0;

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [StructLayout(LayoutKind.Sequential)]
        private struct UNSIGNED_RATIO { public uint uiNumerator; public uint uiDenominator; }

        [StructLayout(LayoutKind.Sequential)]
        private struct DWM_TIMING_INFO
        {
            public uint cbSize;
            public UNSIGNED_RATIO rateRefresh;
            public ulong qpcRefreshPeriod;
            public UNSIGNED_RATIO rateCompose;
            public ulong qpcVBlank;
            public ulong cRefresh;
            public uint cDXRefresh;
            public ulong qpcCompose;
            public ulong cFrame;
            public uint cDXPresent;
            public ulong cRefreshFrame;
            public ulong cFrameSubmitted;
            public uint cDXPresentSubmitted;
            public ulong cFrameConfirmed;
            public uint cDXPresentConfirmed;
            public ulong cRefreshConfirmed;
            public uint cDXRefreshConfirmed;
            public ulong cFramesLate;
            public ulong cFramesOutstanding;
            public ulong cFrameDisplayed;
            public ulong qpcFrameDisplayed;
            public ulong cRefreshFrameDisplayed;
            public ulong cFrameComplete;
            public ulong qpcFrameComplete;
            public ulong cFramePending;
            public ulong qpcFramePending;
            public ulong cFramesDisplayed;
            public ulong cFramesComplete;
            public ulong cFramesPending;
            public ulong cFramesAvailable;
            public ulong cFramesDropped;
            public ulong cFramesMissed;
            public ulong cRefreshNextDisplayed;
            public ulong cRefreshNextPresented;
            public ulong cRefreshesDisplayed;
            public ulong cRefreshesPresented;
            public ulong cRefreshStarted;
            public ulong cPixelsReceived;
            public ulong cPixelsDrawn;
            public ulong cBuffersEmpty;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetCompositionTimingInfo(IntPtr hwnd, ref DWM_TIMING_INFO pTimingInfo);

        private readonly HudConfig Cfg;
        private Border RootBox;
        private TextBlock LblDragHint;
        private TextBlock ValFps, ValAvgLow, ValCpu, ValGpu, ValHotSpot, ValRam, ValDisk, ValFans, ValMouse, ValKb, ValTime;
        private Canvas GraphCanvas;
        private DispatcherTimer FpsTimer;
        private DxgiEtwFpsMonitor EtwFps;

        private ulong LastDwmFrame = 0;
        private long LastSampleTicks = 0;
        private readonly Queue<double> FpsSamples = new Queue<double>();
        private readonly Queue<double> FrameMsGraph = new Queue<double>();
        private double CurFps = 0, CurFrameMs = 0, AvgFps = 0, Low1Fps = 0;
        private string CurGameProc = "";
        private double FpsSum = 0;
        private int FpsCount = 0;
        private long LastDropLogTick = 0;

        // Live telemetry pushed from MinimalWindow
        public double CpuTemp = -1, CpuLoad = 0, CpuClockMhz = 0, CpuPower = 0;
        public double GpuTemp = 0, GpuHotSpot = -1, GpuMemTemp = -1, GpuLoad = 0, GpuClockMhz = 0, GpuPower = 0;
        public double RamUsed = 0, RamTotal = 16, RamTemp = -1;
        public double MaxDiskTemp = -1, CpuFanRpm = 0, GpuFanRpm = 0;
        public double MouseHz = 0, MouseMs = 0, PeakMouseHz = 0;
        public int HwMouseHz = 0, HwKbHz = 0;
        public bool MouseMovingBg = false;
        public double KbHz = 0, KbMs = 0, PeakKbHz = 0;

        private static MediaBrush H(string hex) { return new MediaBrush((MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(hex)); }

        public FpsOverlayWindow(HudConfig cfg)
        {
            Cfg = cfg ?? new HudConfig();
            Title = "Mehnex FPS Boost HUD";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = MediaBrushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            SizeToContent = SizeToContent.WidthAndHeight;

            BuildUi();
            EtwFps = new DxgiEtwFpsMonitor();
            EtwFps.Start();
            GlobalRawInputMonitor.EnsureStarted();
            SourceInitialized += (s, e) => ApplyLockState();
            Loaded += (s, e) => { ApplyInitialPosition(); ApplyLockState(); OnTick(); };
            SizeChanged += (s, e) =>
            {
                try
                {
                    Rect wa = SystemParameters.WorkArea;
                    if (ActualHeight > 20 && Top + ActualHeight > wa.Bottom - 4) Top = Math.Max(wa.Top + 4, wa.Bottom - ActualHeight - 8);
                    if (ActualWidth > 20 && Left + ActualWidth > wa.Right - 4) Left = Math.Max(wa.Left + 4, wa.Right - ActualWidth - 8);
                }
                catch { }
            };
            Closed += (s, e) => { try { if (FpsTimer != null) FpsTimer.Stop(); if (EtwFps != null) EtwFps.Stop(); } catch { } };

            FpsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            FpsTimer.Tick += (s, e) => OnTick();
            FpsTimer.Start();
        }

        public void ResetFpsStats()
        {
            FpsSamples.Clear();
            FrameMsGraph.Clear();
            FpsSum = 0;
            FpsCount = 0;
            AvgFps = 0;
            Low1Fps = 0;
        }

        public void SavePosition()
        {
            Cfg.SavedLeft = Left;
            Cfg.SavedTop = Top;
            Cfg.Save();
        }

        public void MoveToPreset(int pos)
        {
            // 0=TopLeft, 1=TopCenter (NVIDIA), 2=TopRight, 3=BottomLeft, 4=BottomRight
            Rect wa = SystemParameters.WorkArea;
            UpdateLayout();
            double w = ActualWidth > 20 ? ActualWidth : 280;
            double h = ActualHeight > 20 ? ActualHeight : 140;
            const double pad = 16;
            if (pos == 0) { Left = wa.Left + pad; Top = wa.Top + pad; }
            else if (pos == 1) { Left = wa.Left + (wa.Width - w) / 2.0; Top = wa.Top + 10; }
            else if (pos == 2) { Left = wa.Right - w - pad; Top = wa.Top + pad; }
            else if (pos == 3) { Left = wa.Left + pad; Top = wa.Bottom - h - pad; }
            else { Left = wa.Right - w - pad; Top = wa.Bottom - h - pad; }
            SavePosition();
        }

        private void ApplyInitialPosition()
        {
            Rect wa = SystemParameters.WorkArea;
            if (Cfg.SavedLeft >= wa.Left && Cfg.SavedTop >= wa.Top && Cfg.SavedLeft < wa.Right - 80 && Cfg.SavedTop < wa.Bottom - 50)
            {
                Left = Cfg.SavedLeft;
                Top = Cfg.SavedTop;
            }
            else
            {
                Left = wa.Left + 18;
                Top = wa.Top + 18;
            }
        }

        public void ApplyLockState()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;
                int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
                if (Cfg.Locked)
                {
                    Focusable = false;
                    SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
                    Cursor = Cursors.Arrow;
                }
                else
                {
                    Focusable = true;
                    SetWindowLong(hwnd, GWL_EXSTYLE, (ex & ~WS_EX_TRANSPARENT & ~WS_EX_NOACTIVATE) | WS_EX_TOOLWINDOW);
                    Cursor = Cursors.SizeAll;
                }
                SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_FRAMECHANGED);

                if (LblDragHint != null) LblDragHint.Visibility = Cfg.Locked ? Visibility.Collapsed : Visibility.Visible;
                if (RootBox != null)
                    RootBox.BorderThickness = new Thickness(!Cfg.Locked ? 2.0 : (Cfg.ShowBorder ? 1.2 : 0));
            }
            catch { }
        }

        private void BuildUi()
        {
            double sc = Math.Max(0.60, Math.Min(2.00, Cfg.Scale));
            FontFamily = new System.Windows.Media.FontFamily(string.IsNullOrEmpty(Cfg.FontName) ? "Consolas" : Cfg.FontName);

            byte bgAlpha = (byte)Math.Max(0, Math.Min(255, Math.Round((Cfg.BgOpacityPct / 100.0) * 245.0)));
            MediaBrush bgBrush = new MediaBrush(MediaColor.FromArgb(bgAlpha, 7, 11, 18));

            RootBox = new Border
            {
                Background = bgBrush,
                BorderBrush = H(Cfg.AccentHex),
                BorderThickness = new Thickness(!Cfg.Locked ? 2.0 : (Cfg.ShowBorder ? 1.2 : 0)),
                CornerRadius = new CornerRadius(9 * sc),
                Padding = new Thickness(11 * sc, 7 * sc, 11 * sc, 7 * sc)
            };

            RootBox.MouseLeftButtonDown += (s, e) =>
            {
                if (!Cfg.Locked && e.ButtonState == MouseButtonState.Pressed)
                {
                    try { DragMove(); SavePosition(); } catch { }
                }
            };

            DropShadowEffect textShadow = new DropShadowEffect { Color = Colors.Black, BlurRadius = 4, ShadowDepth = 1, Opacity = 0.95 };

            StackPanel outer = new StackPanel();
            LblDragHint = new TextBlock
            {
                Text = "✥ SÜRÜKLE — İstediğin yere koy, sonra 'Sabitle'ye bas",
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                FontSize = Math.Max(8.5, 9.5 * sc), FontWeight = FontWeights.Bold, Foreground = H("#FFB800"),
                Margin = new Thickness(0, 0, 0, 5 * sc),
                Visibility = Cfg.Locked ? Visibility.Collapsed : Visibility.Visible
            };
            outer.Children.Add(LblDragHint);

            StackPanel rows = new StackPanel { Orientation = Cfg.Horizontal ? Orientation.Horizontal : Orientation.Vertical };

            Action<string, string, string, bool, Action<TextBlock>> addRow = (tag, tagHex, valHex, visible, bindVal) =>
            {
                StackPanel r = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Visibility = visible ? Visibility.Visible : Visibility.Collapsed,
                    Margin = Cfg.Horizontal ? new Thickness(0, 0, 12 * sc, 0) : new Thickness(0, 1.5 * sc, 0, 1.5 * sc)
                };
                TextBlock lbl = new TextBlock
                {
                    Text = tag,
                    FontSize = 11.2 * sc, FontWeight = FontWeights.Bold,
                    Foreground = H(tagHex),
                    Width = Cfg.Horizontal ? double.NaN : (68 * sc),
                    Margin = new Thickness(0, 0, 6 * sc, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Effect = textShadow
                };
                TextBlock val = new TextBlock
                {
                    Text = "--",
                    FontSize = (tag == "FPS" ? 15.0 : 11.6) * sc,
                    FontWeight = tag == "FPS" ? FontWeights.ExtraBold : FontWeights.SemiBold,
                    Foreground = H(valHex),
                    VerticalAlignment = VerticalAlignment.Center,
                    Effect = textShadow
                };
                r.Children.Add(lbl);
                r.Children.Add(val);
                rows.Children.Add(r);
                bindVal(val);
            };

            bool anyFps = Cfg.ShowFps || Cfg.ShowFrametime;
            bool anyAvg = Cfg.ShowAvgFps || Cfg.ShowLow1Fps;
            bool anyCpu = Cfg.ShowCpuTemp || Cfg.ShowCpuLoad || Cfg.ShowCpuClock || Cfg.ShowCpuPower;
            bool anyGpu = Cfg.ShowGpuTemp || Cfg.ShowGpuLoad || Cfg.ShowGpuClock || Cfg.ShowGpuPower;
            bool anyHs = Cfg.ShowGpuHotSpot || Cfg.ShowGpuVramTemp;
            bool anyRam = Cfg.ShowRam || Cfg.ShowRamTemp;

            addRow("FPS", Cfg.AccentHex, Cfg.AccentHex, anyFps, v => ValFps = v);
            addRow("AVG/1%", "#94A3B8", "#FFB800", anyAvg, v => ValAvgLow = v);
            addRow("CPU", "#38BDF8", "#EEF4FF", anyCpu, v => ValCpu = v);
            addRow("GPU", "#10E88A", "#EEF4FF", anyGpu, v => ValGpu = v);
            addRow("HOTSPOT", "#FB7185", "#FDA4AF", anyHs, v => ValHotSpot = v);
            addRow("RAM", "#C48BFF", "#E9D5FF", anyRam, v => ValRam = v);
            addRow("SSD", "#7DD3FC", "#BAE6FD", Cfg.ShowDisk, v => ValDisk = v);
            addRow("FAN", "#94A3B8", "#CBD5E1", Cfg.ShowFans, v => ValFans = v);
            addRow("MOUSE", "#FFB800", "#FDE68A", Cfg.ShowMouseHz, v => ValMouse = v);
            addRow("KLAVYE", "#F472B6", "#FBCFE8", Cfg.ShowKbHz, v => ValKb = v);
            addRow("SAAT", "#94A3B8", "#E2E8F0", Cfg.ShowClockTime, v => ValTime = v);

            outer.Children.Add(rows);

            // Live RTSS Frametime Sparkline Graph!
            if (Cfg.ShowFpsGraph)
            {
                Border gWrap = new Border
                {
                    Background = new MediaBrush(MediaColor.FromArgb((byte)(bgAlpha > 40 ? 140 : 60), 4, 7, 12)),
                    BorderBrush = H("#1E2942"), BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(5 * sc),
                    Height = 28 * sc, Width = Math.Max(140, 210 * sc),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(0, 5 * sc, 0, 0),
                    ClipToBounds = true
                };
                GraphCanvas = new Canvas { Background = MediaBrushes.Transparent };
                gWrap.Child = GraphCanvas;
                outer.Children.Add(gWrap);
            }
            else GraphCanvas = null;

            RootBox.Child = outer;
            Content = RootBox;

            // Force immediate window resize cleanly without collapsing to 0
            RootBox.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            InvalidateMeasure();
            UpdateLayout();
        }

        public void ApplyConfig(HudConfig cfg)
        {
            if (cfg == null) return;
            BuildUi();
            ApplyLockState();
            OnTick();
        }

        public void PushSnapshot(Snapshot s)
        {
            if (s == null) return;
            CpuTemp = s.CpuTemp; CpuLoad = s.CpuLoad; CpuClockMhz = s.CpuClockMhz; CpuPower = s.CpuPower;
            GpuTemp = s.GpuTemp; GpuHotSpot = s.GpuHotSpot; GpuMemTemp = s.GpuMemTemp; GpuLoad = s.GpuLoad; GpuClockMhz = s.GpuClockMhz; GpuPower = s.GpuPower;
            RamUsed = s.RamUsed; RamTotal = s.RamTotal;
            double rMax = -1; foreach (double rt in s.RamTemps) if (rt > rMax) rMax = rt;
            RamTemp = rMax;
            double dMax = -1; foreach (var d in s.DiskTemps) if (d.Temp > dMax) dMax = d.Temp;
            MaxDiskTemp = dMax;
            CpuFanRpm = 0; GpuFanRpm = 0;
            foreach (var f in s.Fans)
            {
                string fn = (f.Name ?? "").ToLowerInvariant();
                if (fn.Contains("cpu") && f.Rpm > 0) CpuFanRpm = f.Rpm;
                else if (fn.Contains("gpu") && f.Rpm > 0 && GpuFanRpm <= 0) GpuFanRpm = f.Rpm;
            }
        }

        private void SampleDwmFps()
        {
            // 1) Primary: Multi-Provider Kernel ETW Present Counter (DXGI + D3D9 + DxgKrnl — measures TRUE game FPS & real frametime ms in CS2/Valorant/Fortnite/LoL/Vulkan/OpenGL!)
            double etwFps, etwMs;
            string etwProc;
            if (EtwFps != null && EtwFps.TryGetLiveFps(out etwFps, out etwMs, out etwProc) && etwFps >= 1 && etwFps < 3000)
            {
                CurGameProc = etwProc;
                RecordFpsSample(etwFps, etwMs);
                return;
            }
            CurGameProc = "";

            // 2) Fallback (Desktop / static window): DWM Composition Timing
            try
            {
                DWM_TIMING_INFO info = new DWM_TIMING_INFO();
                info.cbSize = (uint)Marshal.SizeOf(typeof(DWM_TIMING_INFO));
                if (DwmGetCompositionTimingInfo(IntPtr.Zero, ref info) == 0)
                {
                    long now = Stopwatch.GetTimestamp();
                    ulong curFrame = info.cFrameComplete > 0 ? info.cFrameComplete
                        : (info.cRefreshesPresented > 0 ? info.cRefreshesPresented : info.cRefresh);

                    if (LastSampleTicks > 0 && curFrame > LastDwmFrame)
                    {
                        double dt = (now - LastSampleTicks) / (double)Stopwatch.Frequency;
                        if (dt >= 0.25)
                        {
                            ulong df = curFrame - LastDwmFrame;
                            double fps = df / dt;
                            if (fps >= 5 && fps < 1000) RecordFpsSample(fps, 1000.0 / fps);
                            LastDwmFrame = curFrame;
                            LastSampleTicks = now;
                        }
                    }
                    else
                    {
                        if (LastSampleTicks == 0) { LastDwmFrame = curFrame; LastSampleTicks = now; }
                        if (CurFps <= 0 && info.rateRefresh.uiDenominator > 0)
                        {
                            double refHz = (double)info.rateRefresh.uiNumerator / info.rateRefresh.uiDenominator;
                            if (refHz > 20) RecordFpsSample(refHz, 1000.0 / refHz);
                        }
                    }
                }
            }
            catch { }
        }

        private void RecordFpsSample(double fps, double frameMs)
        {
            CurFps = fps;
            CurFrameMs = (frameMs > 0.1 && frameMs < 500.0) ? frameMs : (1000.0 / fps);
            FpsSum += fps; FpsCount++;
            AvgFps = FpsSum / FpsCount;
            FpsSamples.Enqueue(fps);
            while (FpsSamples.Count > 60) FpsSamples.Dequeue();
            FrameMsGraph.Enqueue(CurFrameMs);
            while (FrameMsGraph.Count > 45) FrameMsGraph.Dequeue();
            double[] arr = FpsSamples.ToArray();
            Array.Sort(arr);
            Low1Fps = arr[Math.Max(0, (int)(arr.Length * 0.03))];

            // Track sudden severe FPS drops (e.g. >45ms frame spike while avg > 60 FPS, throttled to once per 30s)
            if (AvgFps >= 60 && CurFrameMs >= 45.0)
            {
                long now = Stopwatch.GetTimestamp();
                if (LastDropLogTick == 0 || (now - LastDropLogTick) > Stopwatch.Frequency * 30)
                {
                    LastDropLogTick = now;
                    CrashAndFeedbackTracker.LogEvent("FPS_DROP", string.Format("Anlik={0:0} FPS ({1:0.0} ms) | Ort={2:0} | %1Low={3:0} | CPU={4:0}°C | GPU={5:0}°C", CurFps, CurFrameMs, AvgFps, Low1Fps, CpuTemp, GpuTemp));
                }
            }
        }

        private void DrawFrametimeGraph()
        {
            if (GraphCanvas == null || FrameMsGraph.Count < 2) return;
            double w = GraphCanvas.ActualWidth > 20 ? GraphCanvas.ActualWidth : 200;
            double h = GraphCanvas.ActualHeight > 10 ? GraphCanvas.ActualHeight : 26;
            GraphCanvas.Children.Clear();
            double[] arr = FrameMsGraph.ToArray();
            double maxMs = 25.0;
            foreach (double v in arr) if (v > maxMs) maxMs = v;
            System.Windows.Shapes.Polyline line = new System.Windows.Shapes.Polyline
            {
                Stroke = H(Cfg.AccentHex), StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round
            };
            PointCollection pts = new PointCollection();
            double stepX = w / Math.Max(1, arr.Length - 1);
            for (int i = 0; i < arr.Length; i++)
            {
                double norm = Math.Max(0, Math.Min(1, arr[i] / maxMs));
                pts.Add(new System.Windows.Point(i * stepX, h - 2 - (norm * (h - 4))));
            }
            line.Points = pts;
            GraphCanvas.Children.Add(line);
        }

        public void OnTick()
        {
            // Keep HUD strictly above borderless games & apps every 1s
            if (++TopmostTick % 10 == 0)
            {
                try
                {
                    IntPtr hwnd = new WindowInteropHelper(this).Handle;
                    if (hwnd != IntPtr.Zero)
                        SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                }
                catch { }
            }

            SampleDwmFps();
            DrawFrametimeGraph();

            if (ValFps != null)
            {
                List<string> fp = new List<string>();
                if (Cfg.ShowFps) fp.Add(CurFps > 0 ? string.Format("{0:0} FPS", CurFps) : "-- FPS");
                if (Cfg.ShowFrametime) fp.Add(CurFrameMs > 0 ? string.Format("{0:0.0} ms", CurFrameMs) : "-- ms");
                if (!string.IsNullOrEmpty(CurGameProc)) fp.Add("🎮 " + CurGameProc);
                ValFps.Text = string.Join("  •  ", fp.ToArray());
                ValFps.Foreground = CurFps >= 100 ? H(Cfg.AccentHex) : (CurFps >= 55 ? H("#FFB800") : H("#FF3B5C"));
            }
            if (ValAvgLow != null)
            {
                List<string> ap = new List<string>();
                if (Cfg.ShowAvgFps) ap.Add(AvgFps > 0 ? string.Format("Ort: {0:0}", AvgFps) : "Ort: --");
                if (Cfg.ShowLow1Fps) ap.Add(Low1Fps > 0 ? string.Format("%1 Low: {0:0}", Low1Fps) : "%1 Low: --");
                ValAvgLow.Text = string.Join("  •  ", ap.ToArray());
            }
            if (ValCpu != null)
            {
                List<string> parts = new List<string>();
                if (Cfg.ShowCpuTemp) parts.Add(CpuTemp > 0 ? string.Format("{0:0.0}°C", CpuTemp) : "--°C");
                if (Cfg.ShowCpuLoad) parts.Add(string.Format("%{0:0}", CpuLoad));
                if (Cfg.ShowCpuClock && CpuClockMhz > 100) parts.Add(string.Format("{0:0} MHz", CpuClockMhz));
                if (Cfg.ShowCpuPower && CpuPower > 1) parts.Add(string.Format("{0:0}W", CpuPower));
                ValCpu.Text = parts.Count > 0 ? string.Join("  •  ", parts.ToArray()) : "--";
            }
            if (ValGpu != null)
            {
                List<string> parts = new List<string>();
                if (Cfg.ShowGpuTemp) parts.Add(string.Format("{0:0}°C", GpuTemp));
                if (Cfg.ShowGpuLoad) parts.Add(string.Format("%{0:0}", GpuLoad));
                if (Cfg.ShowGpuClock && GpuClockMhz > 100) parts.Add(string.Format("{0:0} MHz", GpuClockMhz));
                if (Cfg.ShowGpuPower && GpuPower > 0) parts.Add(string.Format("{0:0}W", GpuPower));
                ValGpu.Text = parts.Count > 0 ? string.Join("  •  ", parts.ToArray()) : "--";
            }
            if (ValHotSpot != null)
            {
                List<string> parts = new List<string>();
                if (Cfg.ShowGpuHotSpot) parts.Add(GpuHotSpot > 5 ? string.Format("HotSpot: {0:0.0}°C", GpuHotSpot) : "HotSpot: --");
                if (Cfg.ShowGpuVramTemp) parts.Add(GpuMemTemp > 5 ? string.Format("VRAM: {0:0}°C", GpuMemTemp) : "VRAM: --");
                ValHotSpot.Text = string.Join("  •  ", parts.ToArray());
            }
            if (ValRam != null)
            {
                List<string> parts = new List<string>();
                if (Cfg.ShowRam)
                {
                    double pct = (RamUsed / Math.Max(1, RamTotal)) * 100.0;
                    parts.Add(string.Format("{0:0.0}/{1:0} GB (%{2:0})", RamUsed, RamTotal, pct));
                }
                if (Cfg.ShowRamTemp && RamTemp > 10) parts.Add(string.Format("{0:0.0}°C", RamTemp));
                ValRam.Text = parts.Count > 0 ? string.Join("  •  ", parts.ToArray()) : "--";
            }
            if (ValDisk != null)
                ValDisk.Text = MaxDiskTemp > 5 ? string.Format("{0:0}°C", MaxDiskTemp) : "--°C";
            if (ValFans != null)
            {
                string cf = CpuFanRpm > 0 ? string.Format("CPU {0:0} RPM", CpuFanRpm) : "CPU --";
                string gf = GpuFanRpm > 0 ? string.Format("  •  GPU {0:0} RPM", GpuFanRpm) : "";
                ValFans.Text = cf + gf;
            }
            // Pull live in-game Mouse & Keyboard Hz/ms directly from background GlobalRawInputMonitor (works in ALL fullscreen/borderless games, 0% UI freeze!)
            double gMsHz, gMsMs, gMsPeak, gKbHz, gKbMs, gKbPeak;
            bool gMsAct, gKbAct;
            GlobalRawInputMonitor.GetLiveStats(out gMsHz, out gMsMs, out gMsPeak, out gMsAct, out gKbHz, out gKbMs, out gKbPeak, out gKbAct);
            if (gMsHz > 0) { MouseHz = gMsHz; MouseMs = gMsMs; }
            else if (!gMsAct) { MouseHz = 0; }
            if (gMsPeak > PeakMouseHz) PeakMouseHz = gMsPeak;
            MouseMovingBg = gMsAct;

            if (gKbHz > 0) { KbHz = gKbHz; KbMs = gKbMs; }
            else if (!gKbAct) { KbHz = 0; }
            if (gKbPeak > PeakKbHz) PeakKbHz = gKbPeak;

            if (ValMouse != null)
            {
                if (MouseHz > 0)
                    ValMouse.Text = string.Format("{0:0} Hz  ({1:0.00} ms)  [Zirve: {2:0}]", MouseHz, MouseMs, PeakMouseHz);
                else if (MouseMovingBg && (HwMouseHz > 0 || PeakMouseHz > 0))
                {
                    double refHz = HwMouseHz > 0 ? HwMouseHz : PeakMouseHz;
                    ValMouse.Text = string.Format("{0:0} Hz ({1:0.00} ms) • Aktif", refHz, 1000.0 / refHz);
                }
                else if (PeakMouseHz > 0)
                    ValMouse.Text = string.Format("Zirve: {0:0} Hz ({1:0.00} ms)", PeakMouseHz, 1000.0 / PeakMouseHz);
                else if (HwMouseHz > 0)
                    ValMouse.Text = string.Format("{0} Hz ({1:0.00} ms)", HwMouseHz, 1000.0 / HwMouseHz);
                else
                    ValMouse.Text = "Hazır (Fareyi Oynat)";
            }
            if (ValKb != null)
            {
                if (KbHz > 0)
                    ValKb.Text = string.Format("{0:0} Hz  ({1:0.0} ms)  [Zirve: {2:0}]", KbHz, KbMs, PeakKbHz);
                else if (PeakKbHz > 0)
                    ValKb.Text = string.Format("Zirve: {0:0} Hz ({1:0.0} ms)", PeakKbHz, 1000.0 / PeakKbHz);
                else if (HwKbHz > 0)
                    ValKb.Text = string.Format("{0} Hz ({1:0.00} ms)", HwKbHz, 1000.0 / HwKbHz);
                else
                    ValKb.Text = "Hazır (Tuşa Bas)";
            }
            if (ValTime != null)
                ValTime.Text = DateTime.Now.ToString("HH:mm:ss");
        }

        protected override void OnClosed(EventArgs e)
        {
            if (FpsTimer != null) FpsTimer.Stop();
            base.OnClosed(e);
        }
    }
}
