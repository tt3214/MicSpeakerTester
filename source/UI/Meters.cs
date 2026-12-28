using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MicSpeakerTester.Core;
using WUH.Shared;

namespace MicSpeakerTester.UI
{
    /// <summary>Level bar (RMS) with a peak marker, -60 dB to 0 dB.</summary>
    internal sealed class LevelMeter : Control
    {
        private readonly Theme _theme;
        private double _rms, _peak;

        public LevelMeter(Theme theme)
        {
            _theme = theme;
            DoubleBuffered = true;
            AccessibleName = "Microphone level";
            AccessibleRole = AccessibleRole.ProgressBar;
        }

        public void SetLevel(double rms, double peak)
        {
            _rms = rms;
            _peak = Math.Max(peak, _peak * 0.85); // the marker falls back slowly
            AccessibleDescription = peak <= 0 ? "silent" : Math.Round(Levels.ToDb(peak)) + " decibels";
            Invalidate();
        }

        public void Clear() { _rms = _peak = 0; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var bg = new SolidBrush(_theme.Surface)) g.FillRectangle(bg, ClientRectangle);
            var w = (int)(Levels.MeterFraction(_rms) * Width);
            var color = _peak >= 0.97 ? _theme.Error : _peak >= 0.7 ? _theme.Warning : _theme.Success;
            using (var fill = new SolidBrush(color))
            {
                g.FillRectangle(fill, 0, 0, w, Height);
                if (_peak > 0)
                {
                    var x = (int)(Levels.MeterFraction(_peak) * (Width - 3));
                    g.FillRectangle(fill, x, 0, 3, Height);
                }
            }
            using (var pen = new Pen(_theme.Border)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    /// <summary>Scrolling waveform: one vertical line per short slice of sound, newest on the right.</summary>
    internal sealed class Waveform : Control
    {
        private readonly Theme _theme;
        private readonly Queue<double> _slices = new Queue<double>();

        public Waveform(Theme theme)
        {
            _theme = theme;
            DoubleBuffered = true;
            AccessibleName = "Microphone waveform";
        }

        public void Add(short[] block, int count)
        {
            var slice = Math.Max(1, count / 8);
            for (var at = 0; at + slice <= count; at += slice) _slices.Enqueue(Levels.Peak(block, at, slice));
            while (_slices.Count > Width / 2) _slices.Dequeue();
            Invalidate();
        }

        public void Clear() { _slices.Clear(); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var bg = new SolidBrush(_theme.InputBackground)) g.FillRectangle(bg, ClientRectangle);
            var mid = Height / 2;
            using (var line = new Pen(_theme.Border))
            {
                g.DrawLine(line, 0, mid, Width, mid);
                g.DrawRectangle(line, 0, 0, Width - 1, Height - 1);
            }
            using (var pen = new Pen(_theme.Primary))
            {
                var x = Width - 1 - _slices.Count * 2;
                foreach (var v in _slices)
                {
                    var h = (int)(Math.Min(1, v) * (mid - 2));
                    g.DrawLine(pen, x, mid - h, x, mid + h);
                    x += 2;
                }
            }
        }
    }
}
