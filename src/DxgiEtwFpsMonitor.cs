using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace SistemMonitoru
{
    // Official Windows ETW Multi-Provider Present Counter (DXGI + D3D9 + DxgKrnl — exact PresentMon/Xbox Game Bar architecture, 0 injection, 100% anti-cheat safe!)
    internal class DxgiEtwFpsMonitor
    {
        private const string SessionName = "Mehnex_DXGI_FPS_ETW";
        private static readonly Guid DxgiProvider    = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9"); // DX10/11/12 (ID 42, 55)
        private static readonly Guid D3d9Provider    = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9"); // DX9 (ID 1)
        private static readonly Guid DxgKrnlProvider = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D"); // Vulkan/OpenGL/DXGI Kernel Present (ID 184)

        private const uint WNODE_FLAG_TRACED_GUID = 0x00020000;
        private const uint EVENT_TRACE_REAL_TIME_MODE = 0x00000100;
        private const uint PROCESS_TRACE_MODE_REAL_TIME = 0x00000100;
        private const uint PROCESS_TRACE_MODE_EVENT_RECORD = 0x10000000;
        private const uint EVENT_CONTROL_CODE_ENABLE_PROVIDER = 1;
        private const uint EVENT_TRACE_CONTROL_STOP = 1;
        private const byte TRACE_LEVEL_VERBOSE = 5;

        [StructLayout(LayoutKind.Sequential)]
        private struct WNODE_HEADER
        {
            public uint BufferSize;
            public uint ProviderId;
            public ulong HistoricalContext;
            public long TimeStamp;
            public Guid Guid;
            public uint ClientContext;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct EVENT_TRACE_PROPERTIES
        {
            public WNODE_HEADER Wnode;
            public uint BufferSize;
            public uint MinimumBuffers;
            public uint MaximumBuffers;
            public uint MaximumFileSize;
            public uint LogFileMode;
            public uint FlushTimer;
            public uint EnableFlags;
            public int AgeLimit;
            public uint NumberOfBuffers;
            public uint FreeBuffers;
            public uint EventsLost;
            public uint BuffersWritten;
            public uint LogBuffersLost;
            public uint RealTimeBuffersLost;
            public IntPtr LoggerThreadId;
            public uint LogFileNameOffset;
            public uint LoggerNameOffset;
        }

        private delegate void EventRecordCallback(IntPtr eventRecord);

        [StructLayout(LayoutKind.Explicit, Size = 448, CharSet = CharSet.Unicode)]
        private struct EVENT_TRACE_LOGFILEW
        {
            [FieldOffset(0)]   public IntPtr LogFileName;
            [FieldOffset(8)]   public IntPtr LoggerName;
            [FieldOffset(16)]  public long CurrentTime;
            [FieldOffset(24)]  public uint BuffersRead;
            [FieldOffset(28)]  public uint ProcessTraceMode;
            [FieldOffset(400)] public IntPtr BufferCallback;
            [FieldOffset(408)] public uint BufferSize;
            [FieldOffset(412)] public uint Filled;
            [FieldOffset(416)] public uint EventsLost;
            [FieldOffset(424)] public IntPtr EventRecordCallback;
            [FieldOffset(432)] public uint IsKernelTrace;
            [FieldOffset(440)] public IntPtr Context;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern uint StartTraceW(out ulong sessionHandle, string sessionName, IntPtr properties);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern uint ControlTraceW(ulong sessionHandle, string sessionName, IntPtr properties, uint controlCode);

        [DllImport("advapi32.dll")]
        private static extern uint EnableTraceEx2(ulong traceHandle, ref Guid providerId, uint controlCode, byte level, ulong matchAnyKeyword, ulong matchAllKeyword, uint timeout, IntPtr enableParams);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern ulong OpenTraceW(ref EVENT_TRACE_LOGFILEW logfile);

        [DllImport("advapi32.dll")]
        private static extern uint ProcessTrace(ulong[] handleArray, uint handleCount, IntPtr startTime, IntPtr endTime);

        [DllImport("advapi32.dll")]
        private static extern uint CloseTrace(ulong traceHandle);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        private class PidFrames
        {
            public Queue<long> Ticks = new Queue<long>(512);
            public long LastTick;
            public long PrevTick;
            public double LastFrameMs;
            public bool UsesDxgi; // Prefer DXGI/D3D9 over DxgKrnl to avoid double-counting same frame!
        }

        private ulong _sessionHandle = 0;
        private ulong _traceHandle = 0;
        private Thread _worker;
        private volatile bool _running = false;
        private EventRecordCallback _cbDelegate;

        private readonly uint _selfPid = (uint)Process.GetCurrentProcess().Id;
        private readonly object _lock = new object();
        private readonly Dictionary<uint, PidFrames> _pidMap = new Dictionary<uint, PidFrames>();
        private readonly Dictionary<uint, string> _pidNames = new Dictionary<uint, string>();

        public long TotalEventsReceived = 0;
        public uint LastStartStatus = 0;
        public string ActiveProcessName = "";

        public void Start()
        {
            if (_running) return;
            _running = true;
            _worker = new Thread(RunLoop) { IsBackground = true, Name = "Mehnex_ETW_FPS" };
            _worker.Start();
        }

        public void Stop()
        {
            _running = false;
            try
            {
                if (_traceHandle != 0) { CloseTrace(_traceHandle); _traceHandle = 0; }
                StopExistingSession();
            }
            catch { }
        }

        private string GetProcNameCached(uint pid)
        {
            if (pid == 0) return "";
            string name;
            if (_pidNames.TryGetValue(pid, out name)) return name;
            try
            {
                using (Process p = Process.GetProcessById((int)pid))
                    name = p.ProcessName;
            }
            catch { name = ""; }
            if (_pidNames.Count > 256) _pidNames.Clear();
            _pidNames[pid] = name;
            return name;
        }

        private bool IsIgnoredSystemProc(uint pid)
        {
            if (pid == 0 || pid == 4 || pid == _selfPid) return true;
            string n = GetProcNameCached(pid).ToLowerInvariant();
            if (n == "dwm" || n == "csrss" || n == "explorer" || n == "shellexperiencehost" || n == "startmenuexperiencehost" || n == "textinputhost" || n == "searchhost") return true;
            return false;
        }

        public bool TryGetLiveFps(out double fps, out double frameMs, out string procName)
        {
            fps = 0;
            frameMs = 0;
            procName = "";

            uint fgPid = 0;
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg != IntPtr.Zero) GetWindowThreadProcessId(fg, out fgPid);
            }
            catch { }

            long now = Stopwatch.GetTimestamp();
            long cutoff = now - Stopwatch.Frequency; // 1.0 second sliding window
            long staleLimit = (long)(Stopwatch.Frequency * 1.5);

            lock (_lock)
            {
                // Prune stale PIDs periodically
                List<uint> dead = null;
                foreach (KeyValuePair<uint, PidFrames> kv in _pidMap)
                {
                    if ((now - kv.Value.LastTick) > staleLimit * 3)
                    {
                        if (dead == null) dead = new List<uint>();
                        dead.Add(kv.Key);
                    }
                }
                if (dead != null) foreach (uint dp in dead) _pidMap.Remove(dp);

                // 1) Try Foreground Window PID first (if not our own HUD/app)
                if (fgPid != 0 && fgPid != _selfPid && TryComputePid(fgPid, now, cutoff, staleLimit, out fps, out frameMs))
                {
                    procName = GetProcNameCached(fgPid);
                    ActiveProcessName = procName;
                    return true;
                }

                // 2) Fallback: pick the most active non-system 3D/game process currently rendering frames!
                uint bestPid = 0;
                double bestFps = 0;
                double bestMs = 0;
                foreach (KeyValuePair<uint, PidFrames> kv in _pidMap)
                {
                    if (IsIgnoredSystemProc(kv.Key)) continue;
                    double f, m;
                    if (TryComputePid(kv.Key, now, cutoff, staleLimit, out f, out m))
                    {
                        if (f > bestFps)
                        {
                            bestFps = f;
                            bestMs = m;
                            bestPid = kv.Key;
                        }
                    }
                }
                if (bestPid != 0)
                {
                    fps = bestFps;
                    frameMs = bestMs;
                    procName = GetProcNameCached(bestPid);
                    ActiveProcessName = procName;
                    return true;
                }
            }

            ActiveProcessName = "";
            return false;
        }

        private bool TryComputePid(uint pid, long now, long cutoff, long staleLimit, out double fps, out double frameMs)
        {
            fps = 0;
            frameMs = 0;
            PidFrames pf;
            if (!_pidMap.TryGetValue(pid, out pf)) return false;
            if ((now - pf.LastTick) > staleLimit) return false;

            while (pf.Ticks.Count > 0 && pf.Ticks.Peek() < cutoff) pf.Ticks.Dequeue();
            if (pf.Ticks.Count < 2) return false;

            double span = (pf.LastTick - pf.Ticks.Peek()) / (double)Stopwatch.Frequency;
            if (span < 0.05) return false;

            fps = (pf.Ticks.Count - 1) / span;
            if (fps < 1.0 || fps > 3000.0) return false;

            frameMs = (pf.LastFrameMs > 0.1 && pf.LastFrameMs < 500.0) ? pf.LastFrameMs : (1000.0 / fps);
            return true;
        }

        private void OnEventRecord(IntPtr recPtr)
        {
            if (!_running || recPtr == IntPtr.Zero) return;
            try
            {
                // EVENT_HEADER (x64): ProcessId @ 12, TimeStamp @ 16, ProviderId @ 24 (16 bytes), EventDescriptor.Id @ 40
                uint pid = (uint)Marshal.ReadInt32(recPtr, 12);
                if (pid == 0 || pid == 4 || pid == _selfPid) return;

                ushort evtId = (ushort)Marshal.ReadInt16(recPtr, 40);
                // Read first 4 bytes of ProviderId @ 24 to distinguish DXGI (0xCA11C036), D3D9 (0x783ACA0A), DxgKrnl (0x802EC45A) with ZERO allocation!
                uint provData1 = (uint)Marshal.ReadInt32(recPtr, 24);

                bool isDxgiOrD3d9 = false;
                if (provData1 == 0xCA11C036u)
                {
                    if (evtId != 42 && evtId != 55) return; // DXGI Present_Start / PresentMPO_Start
                    isDxgiOrD3d9 = true;
                }
                else if (provData1 == 0x783ACA0Au)
                {
                    if (evtId != 1) return; // D3D9 Present_Start
                    isDxgiOrD3d9 = true;
                }
                else if (provData1 == 0x802EC45Au)
                {
                    if (evtId != 184) return; // DxgKrnl Present_Start (Vulkan / OpenGL / Flip)
                }
                else
                {
                    return;
                }

                long now = Stopwatch.GetTimestamp();
                Interlocked.Increment(ref TotalEventsReceived);

                lock (_lock)
                {
                    PidFrames pf;
                    if (!_pidMap.TryGetValue(pid, out pf))
                    {
                        if (_pidMap.Count > 64) return;
                        pf = new PidFrames();
                        _pidMap[pid] = pf;
                    }

                    // Avoid double-counting when both DXGI and DxgKrnl fire for the exact same frame!
                    if (isDxgiOrD3d9)
                    {
                        pf.UsesDxgi = true;
                    }
                    else if (pf.UsesDxgi)
                    {
                        return;
                    }

                    // Deduplicate ultra-close sub-0.25ms duplicate events
                    if (pf.LastTick > 0)
                    {
                        double dtMs = (now - pf.LastTick) * 1000.0 / Stopwatch.Frequency;
                        if (dtMs < 0.25) return;
                        pf.LastFrameMs = dtMs;
                    }

                    pf.PrevTick = pf.LastTick;
                    pf.LastTick = now;
                    pf.Ticks.Enqueue(now);
                    if (pf.Ticks.Count > 1500) pf.Ticks.Dequeue();
                }
            }
            catch { }
        }

        private void RunLoop()
        {
            try
            {
                StopExistingSession();
                int propSize = Marshal.SizeOf(typeof(EVENT_TRACE_PROPERTIES));
                int totalSize = propSize + 256;
                IntPtr propBuf = Marshal.AllocHGlobal(totalSize);
                try
                {
                    for (int i = 0; i < totalSize; i++) Marshal.WriteByte(propBuf, i, 0);
                    EVENT_TRACE_PROPERTIES props = new EVENT_TRACE_PROPERTIES();
                    props.Wnode.BufferSize = (uint)totalSize;
                    props.Wnode.Flags = WNODE_FLAG_TRACED_GUID;
                    props.Wnode.ClientContext = 1; // QPC
                    props.LogFileMode = EVENT_TRACE_REAL_TIME_MODE;
                    props.BufferSize = 64;
                    props.MinimumBuffers = 4;
                    props.MaximumBuffers = 16;
                    props.FlushTimer = 1;
                    props.LoggerNameOffset = (uint)propSize;
                    Marshal.StructureToPtr(props, propBuf, false);

                    uint st = StartTraceW(out _sessionHandle, SessionName, propBuf);
                    LastStartStatus = st;
                    if (st != 0) return;

                    // Enable all 3 official Present providers at TRACE_LEVEL_VERBOSE (5)!
                    Guid g1 = DxgiProvider;
                    EnableTraceEx2(_sessionHandle, ref g1, EVENT_CONTROL_CODE_ENABLE_PROVIDER, TRACE_LEVEL_VERBOSE, 0xFFFFFFFFFFFFFFFFUL, 0, 0, IntPtr.Zero);

                    Guid g2 = D3d9Provider;
                    EnableTraceEx2(_sessionHandle, ref g2, EVENT_CONTROL_CODE_ENABLE_PROVIDER, TRACE_LEVEL_VERBOSE, 0xFFFFFFFFFFFFFFFFUL, 0, 0, IntPtr.Zero);

                    // DxgKrnl keyword 0x0000000000000001 (Base) + 0x10 (Present) — low overhead, catches Vulkan/OpenGL/DX11/DX12!
                    Guid g3 = DxgKrnlProvider;
                    EnableTraceEx2(_sessionHandle, ref g3, EVENT_CONTROL_CODE_ENABLE_PROVIDER, TRACE_LEVEL_VERBOSE, 0x0000000000000011UL, 0, 0, IntPtr.Zero);

                    _cbDelegate = new EventRecordCallback(OnEventRecord);
                    IntPtr loggerNamePtr = Marshal.StringToHGlobalUni(SessionName);
                    try
                    {
                        EVENT_TRACE_LOGFILEW log = new EVENT_TRACE_LOGFILEW
                        {
                            LoggerName = loggerNamePtr,
                            ProcessTraceMode = PROCESS_TRACE_MODE_REAL_TIME | PROCESS_TRACE_MODE_EVENT_RECORD,
                            EventRecordCallback = Marshal.GetFunctionPointerForDelegate(_cbDelegate)
                        };
                        _traceHandle = OpenTraceW(ref log);
                        if (_traceHandle == 0 || _traceHandle == unchecked((ulong)-1)) return;

                        ProcessTrace(new ulong[] { _traceHandle }, 1, IntPtr.Zero, IntPtr.Zero);
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(loggerNamePtr);
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(propBuf);
                }
            }
            catch { }
        }

        private static void StopExistingSession()
        {
            int propSize = Marshal.SizeOf(typeof(EVENT_TRACE_PROPERTIES));
            int totalSize = propSize + 256;
            IntPtr propBuf = Marshal.AllocHGlobal(totalSize);
            try
            {
                for (int i = 0; i < totalSize; i++) Marshal.WriteByte(propBuf, i, 0);
                Marshal.WriteInt32(propBuf, 0, totalSize);
                Marshal.WriteInt32(propBuf, propSize - 4, propSize);
                ControlTraceW(0, SessionName, propBuf, EVENT_TRACE_CONTROL_STOP);
                ControlTraceW(0, "KontrolPanel_DXGI_FPS_ETW", propBuf, EVENT_TRACE_CONTROL_STOP);
            }
            catch { }
            finally { Marshal.FreeHGlobal(propBuf); }
        }
    }
}
