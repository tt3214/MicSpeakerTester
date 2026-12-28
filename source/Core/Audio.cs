using System;
using System.IO;
using System.Text;

namespace MicSpeakerTester.Core
{
    public enum Channel { Left, Right, Both }

    /// <summary>Generates a sine test tone as 16-bit stereo (interleaved L, R). The unused channel is exact silence.</summary>
    public sealed class ToneGenerator
    {
        public const double MaxAmplitude = 0.8; // head room: 100 % on the slider is 80 % of full scale
        private double _phase;
        private double _amplitude; // ramps towards the target so starting and volume changes do not click

        public static double Amplitude(int volumePercent) => Math.Max(0, Math.Min(100, volumePercent)) / 100.0 * MaxAmplitude;

        public void Fill(short[] stereo, int sampleRate, double frequency, int volumePercent, Channel channel)
        {
            var frames = stereo.Length / 2;
            var target = Amplitude(volumePercent);
            var step = 2 * Math.PI * frequency / sampleRate;
            var from = _amplitude;
            for (var i = 0; i < frames; i++)
            {
                var a = from + (target - from) * Math.Min(1.0, (i + 1) / 441.0);
                var v = (short)Math.Round(Math.Sin(_phase) * a * short.MaxValue);
                stereo[2 * i] = channel == Channel.Right ? (short)0 : v;
                stereo[2 * i + 1] = channel == Channel.Left ? (short)0 : v;
                _phase += step;
                if (_phase >= 2 * Math.PI) _phase -= 2 * Math.PI;
            }
            _amplitude = target;
        }
    }

    public static class Levels
    {
        public const double FloorDb = -60;

        /// <summary>Largest absolute sample, 0..1.</summary>
        public static double Peak(short[] samples, int offset, int count)
        {
            var max = 0;
            for (var i = offset; i < offset + count; i++) max = Math.Max(max, Math.Abs((int)samples[i]));
            return max / 32768.0;
        }

        /// <summary>Root mean square around the average (a constant DC offset is not sound), 0..1.</summary>
        public static double Rms(short[] samples, int offset, int count)
        {
            if (count <= 0) return 0;
            double sum = 0, squares = 0;
            for (var i = offset; i < offset + count; i++)
            {
                var v = samples[i] / 32768.0;
                sum += v;
                squares += v * v;
            }
            var mean = sum / count;
            return Math.Sqrt(Math.Max(0, squares / count - mean * mean));
        }

        public static double ToDb(double level) => level <= 0 ? FloorDb : Math.Max(FloorDb, 20 * Math.Log10(level));

        /// <summary>Position of a level on a meter that runs from -60 dB (0) to 0 dB (1).</summary>
        public static double MeterFraction(double level) => Math.Min(1, (ToDb(level) - FloorDb) / -FloorDb);
    }

    public enum MicVerdict { Waiting, Heard, Silent }

    /// <summary>Decides from the incoming blocks whether the microphone is picking up sound.</summary>
    public sealed class SoundDetector
    {
        public const double Threshold = 0.01;      // RMS, about -40 dB
        public const int BlocksNeeded = 3;         // loud blocks, so a single click does not count
        public const double PatienceSeconds = 4;

        private int _loud;
        private double _seconds;

        public bool AllZero { get; private set; } = true;

        public void Add(double rms, double peak, double seconds)
        {
            _seconds += seconds;
            if (peak > 0) AllZero = false;
            if (rms >= Threshold) _loud++;
        }

        public MicVerdict Verdict =>
            _loud >= BlocksNeeded ? MicVerdict.Heard : _seconds >= PatienceSeconds ? MicVerdict.Silent : MicVerdict.Waiting;
    }

    public static class Wav
    {
        public static void Write(Stream stream, short[] samples, int sampleRate, int channels)
        {
            var dataBytes = samples.Length * 2;
            using (var w = new BinaryWriter(stream, Encoding.ASCII, true))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF"));
                w.Write(36 + dataBytes);
                w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt "));
                w.Write(16);
                w.Write((short)1); // PCM
                w.Write((short)channels);
                w.Write(sampleRate);
                w.Write(sampleRate * channels * 2);
                w.Write((short)(channels * 2));
                w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data"));
                w.Write(dataBytes);
                var bytes = new byte[dataBytes];
                Buffer.BlockCopy(samples, 0, bytes, 0, dataBytes);
                w.Write(bytes);
            }
        }
    }
}
