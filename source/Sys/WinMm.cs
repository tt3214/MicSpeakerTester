using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace MicSpeakerTester.Sys
{
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct WaveFormat
    {
        public short FormatTag, Channels;
        public int SamplesPerSec, AvgBytesPerSec;
        public short BlockAlign, BitsPerSample, Size;

        public static WaveFormat Pcm16(int sampleRate, short channels) => new WaveFormat
        {
            FormatTag = 1,
            Channels = channels,
            SamplesPerSec = sampleRate,
            AvgBytesPerSec = sampleRate * channels * 2,
            BlockAlign = (short)(channels * 2),
            BitsPerSample = 16,
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WaveHeader
    {
        public IntPtr Data;
        public int BufferLength, BytesRecorded;
        public IntPtr User;
        public int Flags, Loops;
        public IntPtr Next, Reserved;

        public const int Done = 1;
    }

    /// <summary>The few calls a wave stream needs, so the buffer loop can be tested without a sound device.</summary>
    public interface IWaveIo
    {
        int Open(out IntPtr handle, int device, ref WaveFormat format, IntPtr doneEvent);
        int Prepare(IntPtr handle, IntPtr header);
        int Submit(IntPtr handle, IntPtr header);
        int Start(IntPtr handle);
        void Reset(IntPtr handle);
        void Unprepare(IntPtr handle, IntPtr header);
        void Close(IntPtr handle);
    }

    public sealed class AudioDevice
    {
        public int Id;       // -1 = the Windows default device
        public string Name;
        public override string ToString() => Name;
    }

    public static class WinMm
    {
        public const int DefaultDevice = -1;
        private const int CallbackEvent = 0x50000;
        private const int FormatQuery = 1;
        private static readonly int HeaderSize = Marshal.SizeOf(typeof(WaveHeader));

        public static List<AudioDevice> Outputs()
        {
            var list = new List<AudioDevice>();
            var count = waveOutGetNumDevs();
            for (var i = 0; i < count; i++)
                if (waveOutGetDevCaps((IntPtr)i, out var caps, Marshal.SizeOf(typeof(OutCaps))) == 0)
                    list.Add(new AudioDevice { Id = i, Name = caps.Name });
            return list;
        }

        public static List<AudioDevice> Inputs()
        {
            var list = new List<AudioDevice>();
            var count = waveInGetNumDevs();
            for (var i = 0; i < count; i++)
                if (waveInGetDevCaps((IntPtr)i, out var caps, Marshal.SizeOf(typeof(InCaps))) == 0)
                    list.Add(new AudioDevice { Id = i, Name = caps.Name });
            return list;
        }

        /// <summary>Asks whether a format would be accepted. Does not open the device.</summary>
        public static int QueryOutput(int device, WaveFormat f) =>
            waveOutOpen(IntPtr.Zero, device, ref f, IntPtr.Zero, IntPtr.Zero, FormatQuery);

        public static int QueryInput(int device, WaveFormat f) =>
            waveInOpen(IntPtr.Zero, device, ref f, IntPtr.Zero, IntPtr.Zero, FormatQuery);

        public sealed class Output : IWaveIo
        {
            public int Open(out IntPtr handle, int device, ref WaveFormat format, IntPtr doneEvent) =>
                waveOutOpen(out handle, device, ref format, doneEvent, IntPtr.Zero, CallbackEvent);
            public int Prepare(IntPtr h, IntPtr header) => waveOutPrepareHeader(h, header, HeaderSize);
            public int Submit(IntPtr h, IntPtr header) => waveOutWrite(h, header, HeaderSize);
            public int Start(IntPtr h) => 0;
            public void Reset(IntPtr h) => waveOutReset(h);
            public void Unprepare(IntPtr h, IntPtr header) => waveOutUnprepareHeader(h, header, HeaderSize);
            public void Close(IntPtr h) => waveOutClose(h);
        }

        public sealed class Input : IWaveIo
        {
            public int Open(out IntPtr handle, int device, ref WaveFormat format, IntPtr doneEvent) =>
                waveInOpen(out handle, device, ref format, doneEvent, IntPtr.Zero, CallbackEvent);
            public int Prepare(IntPtr h, IntPtr header) => waveInPrepareHeader(h, header, HeaderSize);
            public int Submit(IntPtr h, IntPtr header) => waveInAddBuffer(h, header, HeaderSize);
            public int Start(IntPtr h) => waveInStart(h);
            public void Reset(IntPtr h) => waveInReset(h);
            public void Unprepare(IntPtr h, IntPtr header) => waveInUnprepareHeader(h, header, HeaderSize);
            public void Close(IntPtr h) => waveInClose(h);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct OutCaps
        {
            public short Mid, Pid;
            public int Version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            public int Formats;
            public short Channels, Reserved;
            public int Support;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct InCaps
        {
            public short Mid, Pid;
            public int Version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            public int Formats;
            public short Channels, Reserved;
        }

        [DllImport("winmm.dll")] private static extern int waveOutGetNumDevs();
        [DllImport("winmm.dll", EntryPoint = "waveOutGetDevCapsW", CharSet = CharSet.Unicode)] private static extern int waveOutGetDevCaps(IntPtr id, out OutCaps caps, int size);
        [DllImport("winmm.dll")] private static extern int waveOutOpen(out IntPtr h, int device, ref WaveFormat format, IntPtr callback, IntPtr instance, int flags);
        [DllImport("winmm.dll")] private static extern int waveOutOpen(IntPtr h, int device, ref WaveFormat format, IntPtr callback, IntPtr instance, int flags);
        [DllImport("winmm.dll")] private static extern int waveOutPrepareHeader(IntPtr h, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveOutWrite(IntPtr h, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveOutReset(IntPtr h);
        [DllImport("winmm.dll")] private static extern int waveOutUnprepareHeader(IntPtr h, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveOutClose(IntPtr h);

        [DllImport("winmm.dll")] private static extern int waveInGetNumDevs();
        [DllImport("winmm.dll", EntryPoint = "waveInGetDevCapsW", CharSet = CharSet.Unicode)] private static extern int waveInGetDevCaps(IntPtr id, out InCaps caps, int size);
        [DllImport("winmm.dll")] private static extern int waveInOpen(out IntPtr h, int device, ref WaveFormat format, IntPtr callback, IntPtr instance, int flags);
        [DllImport("winmm.dll")] private static extern int waveInOpen(IntPtr h, int device, ref WaveFormat format, IntPtr callback, IntPtr instance, int flags);
        [DllImport("winmm.dll")] private static extern int waveInPrepareHeader(IntPtr h, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveInAddBuffer(IntPtr h, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveInStart(IntPtr h);
        [DllImport("winmm.dll")] private static extern int waveInReset(IntPtr h);
        [DllImport("winmm.dll")] private static extern int waveInUnprepareHeader(IntPtr h, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveInClose(IntPtr h);
    }
}
