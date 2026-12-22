using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace SistemMonitoru
{
    // Official Windows ETW Microsoft-Windows-DXGI Present counter (same read-only kernel event used by PresentMon & Xbox Game Bar — 0 injection, 100% anti-cheat safe!)
    internal class DxgiEtwFpsMonitor
    {
        private const string SessionName = "KontrolPanel_DXGI_FPS_ETW";
        private static readonly Guid DxgiProvider = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
        private const uint WNODE_FLAG_TRACED_GUID = 0x00020000;
        private const uint EVENT_TRACE_REAL_TIME_MODE = 0x00000100;
        private const uint PROCESS_TRACE_MODE_REAL_TIME = 0x00000100;
        private const uint PROCESS_TRACE_MODE_EVENT_RECORD = 0x10000000;
        private const uint EVENT_CONTROL_CODE_ENABLE_PROVIDER = 1;
        private const uint EVENT_TRACE_CONTROL_STOP = 1;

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

        [StructLayout(LayoutKind.Sequential)]
        private struct EVENT_DESCRIPTOR
        {
            public ushort Id;
            public byte Version;
            public byte Channel;
            public byte Level;
            public byte Opcode;
            public ushort Task;
            public ulong Keyword;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EVENT_HEADER
        {
            public ushort Size;
            public ushort HeaderType;
            public ushort Flags;
            public ushort EventProperty;
            public uint ThreadId;
            public uint ProcessId;
            public long TimeStamp;
            public Guid ProviderId;
            public EVENT_DESCRIPTOR EventDescriptor;
            public ulong ProcessorTime;
            public Guid ActivityId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EVENT_RECORD
        {
            public EVENT_HEADER EventHeader;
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

        private ulong _sessionHandle = 0;
        private ulong _traceHandle = 0;
        private Thread _worker;
        private volatile bool _running = false;
        private EventRecordCallback _cbDelegate;

        private readonly object _lock = new object();
        private readonly Queue<long> _frameTicks = new Queue<long>(512);
        private uint _trackedPid = 0;
        private long _lastEventTick = 0;

        public void Start()
        {
            if (_running) return;
            _running = true;
            _worker = new Thread(RunLoop) { IsBackground = true, Name = "DXGI_ETW_FPS" };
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

        public bool TryGetLiveFps(out double fps)
        {
            fps = 0;
            uint fgPid = 0;
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg != IntPtr.Zero) GetWindowThreadProcessId(fg, out fgPid);
            }
            catch { }

            lock (_lock)
            {
                if (fgPid != 0 && fgPid != _trackedPid)
                {
                    _trackedPid = fgPid;
                    _frameTicks.Clear();
                }
                long now = Stopwatch.GetTimestamp();
                if (_lastEventTick == 0 || (now - _lastEventTick) > Stopwatch.Frequency) return false;
                long cutoff = now - Stopwatch.Frequency;
                while (_frameTicks.Count > 0 && _frameTicks.Peek() < cutoff) _frameTicks.Dequeue();
                if (_frameTicks.Count < 4) return false;
                double span = (now - _frameTicks.Peek()) / (double)Stopwatch.Frequency;
                if (span < 0.15) return false;
                fps = (_frameTicks.Count - 1) / span;
                return fps >= 5 && fps < 2000;
            }
        }

        private void OnEventRecord(IntPtr recPtr)
        {
            if (!_running || recPtr == IntPtr.Zero) return;
            try
            {
                // EVENT_HEADER: ProcessId at offset 12, EventDescriptor.Id at offset 40 (x64)
                uint pid = (uint)Marshal.ReadInt32(recPtr, 12);
                ushort evtId = (ushort)Marshal.ReadInt16(recPtr, 40);
                // DXGI Present_Start = 42, PresentMultiplaneOverlay_Start = 55
                if (evtId != 42 && evtId != 55) return;

                long now = Stopwatch.GetTimestamp();
                lock (_lock)
                {
                    if (_trackedPid == 0 || pid == _trackedPid)
                    {
                        _frameTicks.Enqueue(now);
                        if (_frameTicks.Count > 1200) _frameTicks.Dequeue();
                        _lastEventTick = now;
                    }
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
                    props.MinimumBuffers = 2;
                    props.MaximumBuffers = 8;
                    props.FlushTimer = 1;
                    props.LoggerNameOffset = (uint)propSize;
                    Marshal.StructureToPtr(props, propBuf, false);

                    uint st = StartTraceW(out _sessionHandle, SessionName, propBuf);
                    if (st != 0) return;

                    Guid prov = DxgiProvider;
                    EnableTraceEx2(_sessionHandle, ref prov, EVENT_CONTROL_CODE_ENABLE_PROVIDER, 4, 0xFFFFFFFFFFFFFFFFUL, 0, 0, IntPtr.Zero);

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
                Marshal.WriteInt32(propBuf, propSize - 4, propSize); // LoggerNameOffset
                ControlTraceW(0, SessionName, propBuf, EVENT_TRACE_CONTROL_STOP);
            }
            catch { }
            finally { Marshal.FreeHGlobal(propBuf); }
        }
    }
}
