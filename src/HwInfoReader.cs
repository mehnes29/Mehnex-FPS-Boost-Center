using System;
using System.Collections.Generic;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;

namespace SistemMonitoru
{
    internal class HwInfoReading
    {
        public string Label;
        public string Unit;
        public double Value;
        public uint Type; // 1=Temp, 2=Volt, 3=Fan, 4=Current, 5=Power, 6=Clock, 7=Usage
    }

    internal static class HwInfoReader
    {
        private const string MapName = @"Global\HWiNFO_SENS_SM2";
        public static volatile bool IsActive = false;

        public static List<HwInfoReading> ReadAll()
        {
            List<HwInfoReading> list = new List<HwInfoReading>();
            try
            {
                using (MemoryMappedFile mmf = MemoryMappedFile.OpenExisting(MapName, MemoryMappedFileRights.Read))
                using (MemoryMappedViewAccessor acc = mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
                {
                    uint sig = acc.ReadUInt32(0);
                    if (sig != 0x53695748 /* 'HWiS' */) { IsActive = false; return list; }

                    uint offsetReading = acc.ReadUInt32(28);
                    uint sizeReading   = acc.ReadUInt32(32);
                    uint numReadings   = acc.ReadUInt32(36);

                    if (numReadings == 0 || numReadings > 4096 || sizeReading < 312) { IsActive = false; return list; }

                    byte[] strBuf = new byte[128];
                    byte[] unitBuf = new byte[16];
                    for (uint i = 0; i < numReadings; i++)
                    {
                        long pos = offsetReading + (long)i * sizeReading;
                        uint rType = acc.ReadUInt32(pos);
                        // Reading layout: Type(4), SensorIdx(4), ReadingId(4), LabelOrig(128), LabelUser(128), Unit(16), Value(8)
                        acc.ReadArray(pos + 140, strBuf, 0, 128);
                        string lbl = ReadNullTerm(strBuf);
                        if (string.IsNullOrEmpty(lbl))
                        {
                            acc.ReadArray(pos + 12, strBuf, 0, 128);
                            lbl = ReadNullTerm(strBuf);
                        }
                        acc.ReadArray(pos + 268, unitBuf, 0, 16);
                        string unit = ReadNullTerm(unitBuf);
                        double val = acc.ReadDouble(pos + 284);

                        if (!double.IsNaN(val) && !double.IsInfinity(val))
                            list.Add(new HwInfoReading { Type = rType, Label = lbl, Unit = unit, Value = val });
                    }
                    IsActive = list.Count > 0;
                }
            }
            catch { IsActive = false; }
            return list;
        }

        private static string ReadNullTerm(byte[] b)
        {
            int len = 0;
            while (len < b.Length && b[len] != 0) len++;
            return Encoding.Default.GetString(b, 0, len).Trim();
        }
    }
}
