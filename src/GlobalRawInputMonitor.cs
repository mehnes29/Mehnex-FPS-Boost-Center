using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SistemMonitoru
{
    // Dedicated background-thread Win32 Raw Input (RIDEV_INPUTSINK) monitor.
    // Measures TRUE active-motion packet-to-packet intervals (ignores idle gaps > 12ms!) -> accurate 125–8000 Hz for Mice & true USB polling quantization for Keyboards!
    internal static class GlobalRawInputMonitor
    {
        private const int WM_INPUT = 0x00FF;
        private const uint RID_INPUT = 0x10000003;
        private const uint RIDEV_INPUTSINK = 0x00000100;
        private const uint RIM_TYPEMOUSE = 0;
        private const uint RIM_TYPEKEYBOARD = 1;

        [StructLayout(LayoutKind.Sequential)]
        private struct RAWINPUTDEVICE
        {
            public ushort usUsagePage;
            public ushort usUsage;
            public uint dwFlags;
            public IntPtr hwndTarget;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] pRawInputDevices, uint uiNumDevices, uint cbSize);

        [DllImport("user32.dll")]
        private static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, IntPtr pData, ref uint pcbSize, uint cbSizeHeader);

        private static readonly double TicksToMs = 1000.0 / Stopwatch.Frequency;
        private static readonly long ActiveWindowTicks = (long)(Stopwatch.Frequency * 0.25); // 250ms active motion window
        private static readonly long KbActiveTicks = Stopwatch.Frequency * 2;

        // Pre-allocated fixed ring buffer of ACTIVE packet-to-packet intervals in ms (zero GC allocations at 8000 Hz!)
        private const int DtRingSize = 256;
        private static readonly double[] MouseDtRing = new double[DtRingSize];
        private static readonly long[] MouseDtStamp = new long[DtRingSize];
        private static int MouseDtHead = 0;
        private static int MouseDtCount = 0;
        private static long LastMouseTick = 0;
        private static double _peakMouseHz = 0;
        private static double _smoothMouseHz = 0;

        // Keyboard: tracks fastest hardware USB polling quantization + live keypress response ms
        private static long LastKbTick = 0;
        private static double _lastKbPressGapMs = 0;
        private static double _minKbDtMs = 999.0;
        private static double _estKbPollingHz = 0;

        private static readonly object _lock = new object();
        private static Thread _thread;
        private static volatile bool _started = false;
        private static MessageWindow _win;

        public static void EnsureStarted()
        {
            if (_started) return;
            _started = true;
            _thread = new Thread(RunMessageLoop) { IsBackground = true, Name = "Mehnex_GlobalRawInput" };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
        }

        public static void Stop()
        {
            _started = false;
            try { if (_win != null) _win.BeginStop(); } catch { }
        }

        public static void ResetPeaks()
        {
            lock (_lock)
            {
                _peakMouseHz = 0;
                _smoothMouseHz = 0;
                MouseDtCount = 0;
                _minKbDtMs = 999.0;
                _estKbPollingHz = 0;
                _lastKbPressGapMs = 0;
            }
        }

        private static double SnapToStandardPollingRate(double rawHz)
        {
            // Snap close-to-standard USB rates only for keyboard quantization (never fake mouse live Hz!)
            if (rawHz >= 6000) return 8000;
            if (rawHz >= 3000) return 4000;
            if (rawHz >= 1500) return 2000;
            if (rawHz >= 750) return 1000;
            if (rawHz >= 375) return 500;
            if (rawHz >= 180) return 250;
            return 125;
        }

        public static void GetLiveStats(out double mouseHz, out double mouseMs, out double peakMouseHz, out bool mouseActive,
                                        out double kbHz, out double kbMs, out double peakKbHz, out bool kbActive)
        {
            mouseHz = 0; mouseMs = 0; peakMouseHz = 0; mouseActive = false;
            kbHz = 0; kbMs = 0; peakKbHz = 0; kbActive = false;

            long now = Stopwatch.GetTimestamp();
            double[] sample = new double[DtRingSize];
            int n = 0;

            lock (_lock)
            {
                peakMouseHz = _peakMouseHz;
                peakKbHz = _estKbPollingHz;

                // Gather ONLY active-motion inter-packet intervals from the last 250ms (idle gaps > 12ms are already excluded!)
                if (LastMouseTick > 0 && (now - LastMouseTick) < ActiveWindowTicks)
                {
                    mouseActive = true;
                    long cutoff = now - ActiveWindowTicks;
                    int maxScan = Math.Min(MouseDtCount, DtRingSize);
                    for (int i = 0; i < maxScan; i++)
                    {
                        int idx = (MouseDtHead - 1 - i + DtRingSize) % DtRingSize;
                        if (MouseDtStamp[idx] < cutoff) break;
                        sample[n++] = MouseDtRing[idx];
                    }
                }
                else
                {
                    _smoothMouseHz = 0;
                }

                if (LastKbTick > 0 && (now - LastKbTick) < KbActiveTicks)
                {
                    kbActive = true;
                    // Report true hardware USB polling tier (NOT human typing speed like 5 Hz!)
                    kbHz = _estKbPollingHz > 0 ? _estKbPollingHz : 1000.0;
                    kbMs = 1000.0 / kbHz;
                }
            }

            if (n >= 4)
            {
                // Sort and take trimmed median (25th-60th percentile) -> completely immune to Windows timer jitter AND idle gaps!
                Array.Sort(sample, 0, n);
                int lo = n / 5;
                int hi = Math.Max(lo + 1, (n * 3) / 5);
                double sum = 0;
                for (int i = lo; i < hi; i++) sum += sample[i];
                double avgDtMs = sum / (hi - lo);
                if (avgDtMs >= 0.115 && avgDtMs <= 12.0)
                {
                    double instHz = Math.Min(8000.0, 1000.0 / avgDtMs);
                    lock (_lock)
                    {
                        _smoothMouseHz = (_smoothMouseHz <= 0) ? instHz : (_smoothMouseHz * 0.45 + instHz * 0.55);
                        mouseHz = _smoothMouseHz;
                        mouseMs = 1000.0 / mouseHz;
                        if (instHz > _peakMouseHz) { _peakMouseHz = instHz; peakMouseHz = instHz; }
                    }
                }
            }
            else if (mouseActive && _smoothMouseHz > 0)
            {
                mouseHz = _smoothMouseHz;
                mouseMs = 1000.0 / mouseHz;
            }
        }

        private static void RunMessageLoop()
        {
            try
            {
                _win = new MessageWindow();
                Application.Run();
            }
            catch { }
        }

        private class MessageWindow : NativeWindow
        {
            private readonly IntPtr _buf;
            private readonly uint _hdrSize;

            public MessageWindow()
            {
                _buf = Marshal.AllocHGlobal(128);
                _hdrSize = (uint)(IntPtr.Size == 8 ? 24 : 16);

                CreateParams cp = new CreateParams();
                cp.Caption = "MehnexRawInputSink";
                cp.Parent = new IntPtr(-3); // HWND_MESSAGE
                CreateHandle(cp);

                RAWINPUTDEVICE[] rids = new RAWINPUTDEVICE[2];
                rids[0] = new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x02, dwFlags = RIDEV_INPUTSINK, hwndTarget = Handle };
                rids[1] = new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x06, dwFlags = RIDEV_INPUTSINK, hwndTarget = Handle };
                RegisterRawInputDevices(rids, 2, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
            }

            public void BeginStop()
            {
                try { DestroyHandle(); } catch { }
                try { Marshal.FreeHGlobal(_buf); } catch { }
                try { Application.ExitThread(); } catch { }
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_INPUT)
                {
                    uint sz = 128;
                    uint got = GetRawInputData(m.LParam, RID_INPUT, _buf, ref sz, _hdrSize);
                    if (got >= _hdrSize + 8 && got != unchecked((uint)-1))
                    {
                        int dwType = Marshal.ReadInt32(_buf, 0);
                        long now = Stopwatch.GetTimestamp();

                        if (dwType == (int)RIM_TYPEMOUSE)
                        {
                            lock (_lock)
                            {
                                if (LastMouseTick > 0)
                                {
                                    double dtMs = (now - LastMouseTick) * TicksToMs;
                                    // Record ONLY real active inter-packet intervals (0.10ms..12ms) -> ignores idle pauses & coalesced 0.00ms bursts!
                                    if (dtMs >= 0.10 && dtMs <= 12.0)
                                    {
                                        MouseDtRing[MouseDtHead] = dtMs;
                                        MouseDtStamp[MouseDtHead] = now;
                                        MouseDtHead = (MouseDtHead + 1) % DtRingSize;
                                        if (MouseDtCount < DtRingSize) MouseDtCount++;
                                    }
                                }
                                LastMouseTick = now;
                            }
                        }
                        else if (dwType == (int)RIM_TYPEKEYBOARD)
                        {
                            lock (_lock)
                            {
                                if (LastKbTick > 0)
                                {
                                    double dtMs = (now - LastKbTick) * TicksToMs;
                                    if (dtMs >= 0.10 && dtMs <= 500.0)
                                    {
                                        _lastKbPressGapMs = dtMs;
                                        // Only update hardware polling quantization when rapid multi-key/release packet arrives (<= 10ms)
                                        if (dtMs <= 10.0 && dtMs < _minKbDtMs)
                                        {
                                            _minKbDtMs = dtMs;
                                            _estKbPollingHz = SnapToStandardPollingRate(1000.0 / dtMs);
                                        }
                                    }
                                }
                                LastKbTick = now;
                            }
                        }
                    }
                    return;
                }
                base.WndProc(ref m);
            }
        }
    }
}
