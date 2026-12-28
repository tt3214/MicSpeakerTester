using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace MicSpeakerTester.Sys
{
    /// <summary>
    /// Runs one playback or recording on a background thread: opens the device, keeps four small buffers
    /// queued, and always resets, frees and closes on the way out. Events are raised on that thread.
    /// </summary>
    public sealed class WaveStream
    {
        private const int BufferCount = 4;
        private static readonly int FlagsOffset = (int)Marshal.OffsetOf(typeof(WaveHeader), nameof(WaveHeader.Flags));

        private readonly IWaveIo _io;
        private readonly int _device;
        private readonly WaveFormat _format;
        private readonly int _samples;
        private readonly Func<short[], int> _fill;    // playback: fill the block, return samples used (0 = finished)
        private readonly Action<short[], int> _read;  // recording: a block and how many samples are valid
        private readonly AutoResetEvent _event = new AutoResetEvent(false);
        private readonly Thread _thread;
        private volatile bool _stop;

        /// <summary>Raised once when the stream ends. The argument is null unless something failed.</summary>
        public event Action<string> Ended;

        public int StallMilliseconds { get; set; } = 3000;

        private WaveStream(IWaveIo io, int device, WaveFormat format, int samplesPerBuffer, Func<short[], int> fill, Action<short[], int> read)
        {
            _io = io; _device = device; _format = format; _samples = samplesPerBuffer; _fill = fill; _read = read;
            _thread = new Thread(Run) { IsBackground = true, Name = fill != null ? "playback" : "recording" };
        }

        public static WaveStream Play(IWaveIo io, int device, WaveFormat format, int samplesPerBuffer, Func<short[], int> fill) =>
            new WaveStream(io, device, format, samplesPerBuffer, fill, null);

        public static WaveStream Record(IWaveIo io, int device, WaveFormat format, int samplesPerBuffer, Action<short[], int> read) =>
            new WaveStream(io, device, format, samplesPerBuffer, null, read);

        public void Start() => _thread.Start();

        /// <summary>Stops and waits for the device to be closed.</summary>
        public void Stop()
        {
            _stop = true;
            _event.Set();
            if (_thread.IsAlive && Thread.CurrentThread != _thread) _thread.Join(5000);
        }

        public bool Stopping => _stop;

        private void Run()
        {
            string error = null;
            var handle = IntPtr.Zero;
            var headers = new IntPtr[BufferCount];
            var prepared = new bool[BufferCount];
            try
            {
                var format = _format;
                var code = _io.Open(out handle, _device, ref format, _event.SafeWaitHandle.DangerousGetHandle());
                if (code != 0) { handle = IntPtr.Zero; error = "The device could not be opened (Windows error " + code + ")."; return; }

                var block = new short[_samples];
                var queued = 0;
                var headerSize = Marshal.SizeOf(typeof(WaveHeader));
                for (var i = 0; i < BufferCount && !_stop; i++)
                {
                    var data = Marshal.AllocHGlobal(_samples * 2);
                    headers[i] = Marshal.AllocHGlobal(headerSize);
                    Marshal.StructureToPtr(new WaveHeader { Data = data, BufferLength = _samples * 2 }, headers[i], false);
                    if (_io.Prepare(handle, headers[i]) != 0) { error = "Windows could not prepare the sound buffers."; return; }
                    prepared[i] = true;
                    if (_fill != null && !FillBuffer(headers[i], block)) break;
                    if (_io.Submit(handle, headers[i]) != 0) { error = "The device refused the sound data."; return; }
                    queued++;
                }
                if (_io.Start(handle) != 0) { error = "The device could not be started."; return; }

                var next = 0; // buffers finish in the order they were queued
                var lastProgress = Environment.TickCount;
                while (!_stop && queued > 0)
                {
                    _event.WaitOne(100);
                    while (!_stop && queued > 0 && (Marshal.ReadInt32(headers[next], FlagsOffset) & WaveHeader.Done) != 0)
                    {
                        var header = (WaveHeader)Marshal.PtrToStructure(headers[next], typeof(WaveHeader));
                        lastProgress = Environment.TickCount;
                        queued--;
                        var again = true;
                        if (_read != null)
                        {
                            var n = Math.Min(_samples, header.BytesRecorded / 2);
                            if (n > 0) { Marshal.Copy(header.Data, block, 0, n); _read(block, n); }
                        }
                        else again = FillBuffer(headers[next], block);
                        if (again && !_stop)
                        {
                            Marshal.WriteInt32(headers[next], FlagsOffset, header.Flags & ~WaveHeader.Done);
                            if (_io.Submit(handle, headers[next]) != 0) { error = "The device stopped responding. Was it unplugged?"; return; }
                            queued++;
                        }
                        else Marshal.WriteInt32(headers[next], FlagsOffset, header.Flags & ~WaveHeader.Done);
                        next = (next + 1) % BufferCount;
                    }
                    if (queued > 0 && Environment.TickCount - lastProgress > StallMilliseconds)
                    {
                        error = "The device stopped responding. Was it unplugged?";
                        return;
                    }
                }
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException || ex is OutOfMemoryException)
            {
                error = "Windows audio is not available (" + ex.GetType().Name + ").";
            }
            finally
            {
                if (handle != IntPtr.Zero) _io.Reset(handle);
                for (var i = 0; i < BufferCount; i++)
                {
                    if (headers[i] == IntPtr.Zero) continue;
                    var data = Marshal.ReadIntPtr(headers[i]);
                    if (prepared[i]) _io.Unprepare(handle, headers[i]);
                    Marshal.FreeHGlobal(data);
                    Marshal.FreeHGlobal(headers[i]);
                }
                if (handle != IntPtr.Zero) _io.Close(handle);
                Ended?.Invoke(error);
            }
        }

        private bool FillBuffer(IntPtr headerPtr, short[] block)
        {
            var n = _fill(block);
            if (n <= 0) return false;
            var header = (WaveHeader)Marshal.PtrToStructure(headerPtr, typeof(WaveHeader));
            Marshal.Copy(block, 0, header.Data, n);
            header.BufferLength = n * 2;
            Marshal.StructureToPtr(header, headerPtr, false);
            return true;
        }
    }
}
