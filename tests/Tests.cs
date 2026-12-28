using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using MicSpeakerTester.Core;
using MicSpeakerTester.Sys;

namespace MicSpeakerTester.Tests
{
    internal static class Program
    {
        private static int _passed, _failed;

        /// <summary>A pretend sound device: finishes every queued buffer at once, on the next poll.</summary>
        private sealed class Fake : IWaveIo
        {
            public int OpenResult, SubmitFailsAfter = int.MaxValue;
            public bool Hang;
            public int Submitted, Prepared, Unprepared, Closed, Resets;
            public readonly List<short> Played = new List<short>();
            public short Feed = 1000;
            private IntPtr _event;
            private static readonly int Flags = (int)Marshal.OffsetOf(typeof(WaveHeader), "Flags");

            public int Open(out IntPtr handle, int device, ref WaveFormat format, IntPtr doneEvent) { handle = (IntPtr)1; _event = doneEvent; return OpenResult; }
            public int Prepare(IntPtr h, IntPtr header) { Prepared++; return 0; }
            public int Start(IntPtr h) => 0;
            public void Reset(IntPtr h) => Resets++;
            public void Unprepare(IntPtr h, IntPtr header) => Unprepared++;
            public void Close(IntPtr h) => Closed++;
            public int Submit(IntPtr h, IntPtr header)
            {
                if (++Submitted > SubmitFailsAfter) return 5;
                if (Hang) return 0;
                var x = (WaveHeader)Marshal.PtrToStructure(header, typeof(WaveHeader));
                var data = new short[x.BufferLength / 2];
                Marshal.Copy(x.Data, data, 0, data.Length);
                Played.AddRange(data);
                for (var i = 0; i < data.Length; i++) data[i] = Feed; // what a microphone would deliver
                Marshal.Copy(data, 0, x.Data, data.Length);
                x.BytesRecorded = x.BufferLength;
                x.Flags |= WaveHeader.Done;
                Marshal.StructureToPtr(x, header, false);
                return 0;
            }
        }

        private static string RunToEnd(WaveStream stream)
        {
            string result = "never ended";
            var done = new ManualResetEventSlim();
            stream.Ended += e => { result = e; done.Set(); };
            stream.Start();
            done.Wait(5000);
            return result;
        }

        private static int Main(string[] args)
        {
            var format = WaveFormat.Pcm16(44100, 2);
            Run("Tone frequency matches what was asked", () =>
            {
                foreach (var hz in new[] { 440, 1000, 5000 })
                {
                    var buffer = new short[44100 * 2];
                    new ToneGenerator().Fill(buffer, 44100, hz, 100, Channel.Both);
                    var rising = 0;
                    for (var i = 1; i < 44100; i++) if (buffer[2 * i - 2] < 0 && buffer[2 * i] >= 0) rising++;
                    Assert(Math.Abs(rising - hz) <= 1, hz + " Hz measured " + rising);
                }
            });
            Run("Channel layout is interleaved and the other side is exact silence", () =>
            {
                foreach (var channel in new[] { Channel.Left, Channel.Right, Channel.Both })
                {
                    var b = new short[2000];
                    new ToneGenerator().Fill(b, 44100, 440, 80, channel);
                    var left = Enumerable.Range(0, 1000).Any(i => b[2 * i] != 0);
                    var right = Enumerable.Range(0, 1000).Any(i => b[2 * i + 1] != 0);
                    Assert(left == (channel != Channel.Right) && right == (channel != Channel.Left), channel.ToString());
                    if (channel == Channel.Both) Assert(Enumerable.Range(0, 1000).All(i => b[2 * i] == b[2 * i + 1]));
                }
            });
            Run("Volume, fade-in and continuity between blocks", () =>
            {
                Assert(ToneGenerator.Amplitude(-5) == 0 && ToneGenerator.Amplitude(500) == ToneGenerator.MaxAmplitude);
                var g = new ToneGenerator();
                var a = new short[4410]; var b = new short[4410];
                g.Fill(a, 44100, 440, 50, Channel.Both);
                g.Fill(b, 44100, 440, 50, Channel.Both);
                Assert(Math.Abs((int)a[2]) < 200, "no fade in: " + a[2]);
                var peak = Levels.Peak(b, 0, b.Length);
                Assert(Math.Abs(peak - 0.4) < 0.01, "peak " + peak);
                Assert(Math.Abs(b[0] - a[a.Length - 2]) < 900, "jump between blocks");
                g.Fill(b, 44100, 440, 0, Channel.Both);
                Assert(b[b.Length - 2] == 0);
            });
            Run("Peak, RMS and decibels", () =>
            {
                var square = new short[] { 16384, -16384, 16384, -16384 };
                Assert(Levels.Peak(square, 0, 4) == 0.5 && Math.Abs(Levels.Rms(square, 0, 4) - 0.5) < 1e-9);
                Assert(Levels.Peak(new short[] { short.MinValue }, 0, 1) == 1.0);
                Assert(Levels.Rms(new short[] { 5000, 5000, 5000 }, 0, 3) < 1e-6, "DC offset is not sound");
                Assert(Levels.Rms(square, 0, 0) == 0);
                Assert(Levels.ToDb(0) == -60 && Levels.ToDb(1) == 0 && Math.Abs(Levels.ToDb(0.5) + 6.02) < 0.01);
                Assert(Levels.MeterFraction(0) == 0 && Levels.MeterFraction(1) == 1 && Levels.MeterFraction(2) == 1);
            });
            Run("Verdict: waiting, then silent or heard", () =>
            {
                var quiet = new SoundDetector();
                for (var i = 0; i < 70; i++) quiet.Add(0, 0, 0.05);
                Assert(quiet.Verdict == MicVerdict.Waiting);
                for (var i = 0; i < 20; i++) quiet.Add(0, 0, 0.05);
                Assert(quiet.Verdict == MicVerdict.Silent && quiet.AllZero);
                var click = new SoundDetector();
                click.Add(0.5, 0.9, 0.05);
                Assert(click.Verdict == MicVerdict.Waiting && !click.AllZero);
                click.Add(0.05, 0.1, 0.05); click.Add(0.05, 0.1, 0.05);
                Assert(click.Verdict == MicVerdict.Heard);
            });
            Run("WAV file header and data", () =>
            {
                var path = Path.Combine(Path.GetTempPath(), "WUH_TEST_" + Guid.NewGuid().ToString("N") + ".wav");
                try
                {
                    using (var f = File.Create(path)) Wav.Write(f, new short[] { 1, -2, 300 }, 44100, 1);
                    var bytes = File.ReadAllBytes(path);
                    string Tag(int at) => System.Text.Encoding.ASCII.GetString(bytes, at, 4);
                    Assert(bytes.Length == 50 && Tag(0) == "RIFF" && Tag(8) == "WAVE" && Tag(12) == "fmt " && Tag(36) == "data");
                    Assert(BitConverter.ToInt32(bytes, 4) == 42 && BitConverter.ToInt32(bytes, 16) == 16);
                    Assert(BitConverter.ToInt16(bytes, 20) == 1 && BitConverter.ToInt16(bytes, 22) == 1);
                    Assert(BitConverter.ToInt32(bytes, 24) == 44100 && BitConverter.ToInt32(bytes, 28) == 88200);
                    Assert(BitConverter.ToInt16(bytes, 32) == 2 && BitConverter.ToInt16(bytes, 34) == 16);
                    Assert(BitConverter.ToInt32(bytes, 40) == 6 && BitConverter.ToInt16(bytes, 46) == -2 && BitConverter.ToInt16(bytes, 48) == 300);
                }
                finally { File.Delete(path); }
            });
            Run("winmm structure sizes", () =>
            {
                Assert(Marshal.SizeOf(typeof(WaveFormat)) == 18);
                Assert(Marshal.SizeOf(typeof(WaveHeader)) == (IntPtr.Size == 8 ? 48 : 32));
                Assert(format.BlockAlign == 4 && format.AvgBytesPerSec == 176400);
            });
            Run("Playback plays every sample in order, then frees and closes", () =>
            {
                var fake = new Fake();
                var next = 0;
                var error = RunToEnd(WaveStream.Play(fake, -1, format, 100, block =>
                {
                    var n = Math.Min(block.Length, 1050 - next);
                    for (var i = 0; i < n; i++) block[i] = (short)next++;
                    return n;
                }));
                Assert(error == null, error);
                Assert(fake.Played.Count == 1050 && fake.Played.Select((v, i) => v == i).All(x => x), "played " + fake.Played.Count);
                Assert(fake.Prepared == fake.Unprepared && fake.Closed == 1 && fake.Resets == 1);
            });
            Run("Recording delivers blocks until stopped", () =>
            {
                var fake = new Fake { Feed = 1234 };
                var blocks = 0; var ok = true;
                WaveStream s = null;
                s = WaveStream.Record(fake, -1, format, 100, (block, n) => { ok &= n == 100 && block[99] == 1234; if (++blocks == 10) s.Stop(); });
                Assert(RunToEnd(s) == null && ok && blocks == 10, "blocks " + blocks);
                Assert(fake.Prepared == 4 && fake.Unprepared == 4 && fake.Closed == 1);
            });
            Run("Open failure, submit failure and a hanging device are reported and cleaned up", () =>
            {
                var closed = new Fake { OpenResult = 32 };
                Assert(RunToEnd(WaveStream.Record(closed, -1, format, 100, (b, n) => { })).Contains("32") && closed.Closed == 0);
                var broken = new Fake { SubmitFailsAfter = 6 };
                Assert(RunToEnd(WaveStream.Record(broken, -1, format, 100, (b, n) => { })) != null);
                Assert(broken.Unprepared == 4 && broken.Closed == 1);
                var hung = new Fake { Hang = true };
                var s = WaveStream.Record(hung, -1, format, 100, (b, n) => { });
                s.StallMilliseconds = 200;
                Assert(RunToEnd(s) != null && hung.Closed == 1);
            });

            if (args.Contains("--live"))
            {
                Run("LIVE: devices can be listed (nothing is opened)", () =>
                {
                    var o = WinMm.Outputs(); var i = WinMm.Inputs();
                    Assert(o.Select((d, n) => d.Id == n && d.Name != null).All(x => x));
                    Assert(i.Select((d, n) => d.Id == n && d.Name != null).All(x => x));
                    Console.WriteLine("    outputs: " + o.Count + ", inputs: " + i.Count);
                });
                Run("LIVE: Windows accepts the formats (query only, no device opened)", () =>
                {
                    if (WinMm.Outputs().Count > 0) Assert(WinMm.QueryOutput(-1, format) == 0 && WinMm.QueryOutput(-1, WaveFormat.Pcm16(44100, 1)) == 0, "output");
                    if (WinMm.Inputs().Count > 0) Assert(WinMm.QueryInput(-1, WaveFormat.Pcm16(44100, 1)) == 0, "input");
                });
            }

            Console.WriteLine(_passed + " passed, " + _failed + " failed");
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            try { test(); _passed++; Console.WriteLine("PASS " + name); }
            catch (Exception ex) { _failed++; Console.WriteLine("FAIL " + name + ": " + ex.Message); }
        }

        private static void Assert(bool condition, string message = "assertion failed")
        {
            if (!condition) throw new Exception(message);
        }
    }
}
