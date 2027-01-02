using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MicSpeakerTester.Core;
using MicSpeakerTester.Sys;
using WUH.Shared;

namespace MicSpeakerTester.UI
{
    public sealed class MainForm : UtilityForm
    {
        private const string AppName = "Mic & Speaker Tester";
        private const int Rate = 44100;
        private const int BlockFrames = Rate / 20; // 50 ms
        private const int RecordSamples = Rate * 5;

        private readonly bool _sample = Environment.GetEnvironmentVariable("WUH_SAMPLE") != null;
        private readonly ComboBox _outputs, _inputs;
        private readonly NumericUpDown _frequency;
        private readonly TrackBar _volume;
        private readonly Label _volumeText, _indicator;
        private readonly Button _left, _right, _both, _stop, _listen, _record, _save, _privacy, _refresh;
        private readonly LevelMeter _meter;
        private readonly Waveform _wave;
        private readonly StatusPanel _status;

        private WaveStream _playing, _listening;
        private volatile Channel _channel;
        private volatile int _volumeValue;
        private volatile int _frequencyValue;

        private SoundDetector _detector;
        private short[] _recording;   // the last complete recording, kept in memory only
        private short[] _capture;     // the recording being made
        private int _captured;
        private bool _hasOutput, _hasInput;

        public MainForm() : base(AppName, "Check your speakers with a test tone and your microphone with a live meter.", 560, true, false)
        {
            _status = NewStatusPanel();
            _status.Margin = new Padding(0, 0, 0, S(4));
            Root.Controls.Add(_status);
            Root.Controls.Add(FieldLabel("Speakers or headphones"));
            _outputs = Combo("Output device");
            Root.Controls.Add(_outputs);

            var tone = Row();
            tone.Controls.Add(Caption("Tone (Hz)"));
            _frequency = Spinner(new NumericUpDown
            {
                Minimum = 50, Maximum = 12000, Value = 440, Increment = 10, Width = S(80),
                BackColor = Theme.InputBackground, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, S(6), S(20), 0), AccessibleName = "Tone frequency in hertz",
            });
            tone.Controls.Add(_frequency);
            tone.Controls.Add(Caption("Volume"));
            _volume = new TrackBar
            {
                Minimum = 0, Maximum = 100, Value = 30, TickStyle = TickStyle.None, AutoSize = false,
                Size = new Size(S(220), S(30)), Margin = new Padding(0, S(4), 0, 0),
                BackColor = Theme.Background, AccessibleName = "Test tone volume",
            };
            tone.Controls.Add(_volume);
            _volumeText = Caption("30 %");
            tone.Controls.Add(_volumeText);
            Root.Controls.Add(tone);

            var play = Row();
            _left = SecondaryButton("Play left", 104);
            _right = SecondaryButton("Play right", 104);
            _both = SecondaryButton("Play both", 104);
            _stop = SecondaryButton("Stop", 80);
            foreach (var b in new[] { _left, _right, _both, _stop })
            {
                b.Margin = new Padding(0, 0, S(8), 0);
                play.Controls.Add(b);
            }
            Root.Controls.Add(play);
            Root.Controls.Add(HintLabel("The volume slider only changes this test tone and playback, never your Windows volume. Start low with headphones."));

            Root.Controls.Add(FieldLabel("Microphone"));
            _inputs = Combo("Input device");
            Root.Controls.Add(_inputs);

            var mic = Row();
            _listen = PrimaryButton("Start listening", 130);
            _record = SecondaryButton("Record 5 seconds and play back", 230);
            _save = SecondaryButton("Save as WAV\u2026", 120);
            foreach (var b in new[] { _listen, _record, _save })
            {
                b.Margin = new Padding(0, 0, S(8), 0);
                mic.Controls.Add(b);
            }
            Root.Controls.Add(mic);

            _indicator = new Label
            {
                AutoSize = false, Size = new Size(ContentWidth, S(20)), Margin = new Padding(0, S(8), 0, S(2)),
                Font = new Font("Segoe UI Semibold", 9.75f), UseMnemonic = false,
            };
            Root.Controls.Add(_indicator);
            _meter = new LevelMeter(Theme) { Size = new Size(ContentWidth, S(18)), Margin = new Padding(0, 0, 0, S(6)) };
            Root.Controls.Add(_meter);
            _wave = new Waveform(Theme) { Size = new Size(ContentWidth, S(70)), Margin = Padding.Empty };
            Root.Controls.Add(_wave);

            _privacy = SecondaryButton("Microphone privacy settings", 210);
            _refresh = SecondaryButton("Refresh devices", 130);
            var close = SecondaryButton("Close");
            Root.Controls.Add(ActionRow(new[] { _privacy, _refresh }, close));
            Root.Controls.Add(FooterLabel(
                "Version " + Version + "  \u00B7  The microphone is only used after you select a button. Recordings stay in memory " +
                "unless you save one. Nothing is sent over the internet."));

            _volumeValue = _volume.Value;
            _frequencyValue = (int)_frequency.Value;
            _volume.ValueChanged += (s, e) => { _volumeValue = _volume.Value; _volumeText.Text = _volume.Value + " %"; };
            _frequency.ValueChanged += (s, e) => _frequencyValue = (int)_frequency.Value;
            _left.Click += (s, e) => PlayTone(Channel.Left);
            _right.Click += (s, e) => PlayTone(Channel.Right);
            _both.Click += (s, e) => PlayTone(Channel.Both);
            _stop.Click += (s, e) => StopPlaying();
            _listen.Click += (s, e) => ToggleListening();
            _record.Click += (s, e) => StartListening(true);
            _save.Click += (s, e) => Save();
            _privacy.Click += (s, e) => OpenPrivacy();
            _refresh.Click += (s, e) => LoadDevices();
            _outputs.SelectedIndexChanged += (s, e) => StopPlaying();
            _inputs.SelectedIndexChanged += (s, e) => StopListening();
            close.Click += (s, e) => Close();
            CancelButton = close;

            _indicator.Text = "\u25CB  Microphone off";
            _indicator.ForeColor = Theme.MutedText;
            UpdateButtons();
            FinishLayout();
        }

        private ComboBox Combo(string name) => new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, Width = ContentWidth,
            BackColor = Theme.InputBackground, ForeColor = Theme.Text, Margin = new Padding(0, 0, 0, S(8)), AccessibleName = name,
        };

        private FlowLayoutPanel Row() => new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };

        private Label Caption(string text) => new Label { Text = text, AutoSize = true, Margin = new Padding(0, S(9), S(8), 0), UseMnemonic = false };

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            LoadDevices();
        }

        private async void LoadDevices()
        {
            StopPlaying();
            StopListening();
            _hasInput = _hasOutput = false;
            _refresh.Enabled = false;
            UpdateButtons();
            _status.Show(StatusKind.Progress, "Loading sound devices\u2026");
            var found = await Task.Run(() => _sample ? Sample.Devices() : Tuple.Create(WinMm.Outputs(), WinMm.Inputs()));
            if (IsDisposed) return;
            _hasOutput = Fill(_outputs, found.Item1, "output");
            _hasInput = Fill(_inputs, found.Item2, "input");
            _refresh.Enabled = true;
            UpdateButtons();
            if (!_hasInput)
                _status.Show(StatusKind.Warning, "No microphone was found. Plug one in or check privacy settings, then select Refresh devices.");
            else if (!_hasOutput)
                _status.Show(StatusKind.Warning, "No speakers or headphones were found. Plug them in, then select Refresh devices.");
            else
                _status.Show(StatusKind.Info, "Select Play to hear a tone, or Start listening and speak into the microphone.");
            _both.Focus();
            if (_sample) ShowSample();
        }

        private static bool Fill(ComboBox box, System.Collections.Generic.List<AudioDevice> devices, string kind)
        {
            box.Items.Clear();
            if (devices.Count > 0) box.Items.Add(new AudioDevice { Id = WinMm.DefaultDevice, Name = "Windows default " + kind + " device" });
            box.Items.AddRange(devices.Cast<object>().ToArray());
            box.Enabled = devices.Count > 0;
            if (box.Items.Count > 0) box.SelectedIndex = 0;
            return devices.Count > 0;
        }

        private void UpdateButtons()
        {
            _left.Enabled = _right.Enabled = _both.Enabled = _hasOutput;
            _stop.Enabled = _playing != null;
            _listen.Enabled = _hasInput;
            _listen.Text = _listening == null ? "Start listening" : "Stop listening";
            _record.Enabled = _hasInput && _capture == null;
            _save.Enabled = _recording != null && _capture == null;
        }

        private int DeviceId(ComboBox box) => (box.SelectedItem as AudioDevice)?.Id ?? WinMm.DefaultDevice;

        // ── speakers ──

        private void PlayTone(Channel channel)
        {
            if (_sample) return;
            _channel = channel;
            var generator = new ToneGenerator();
            StartPlayback(block =>
            {
                generator.Fill(block, Rate, _frequencyValue, _volumeValue, _channel);
                return block.Length;
            }, 2, "Playing a tone on " + (channel == Channel.Both ? "both sides." : "the " + channel.ToString().ToLowerInvariant() + " side."),
               "Select Stop to end it.", null);
        }

        private void StartPlayback(Func<short[], int> fill, short channels, string message, string detail, string whenDone)
        {
            StopPlaying();
            var stream = WaveStream.Play(new WinMm.Output(), DeviceId(_outputs), WaveFormat.Pcm16(Rate, channels), BlockFrames * channels, fill);
            stream.Ended += error => Post(() =>
            {
                if (_playing != stream) return;
                _playing = null;
                UpdateButtons();
                if (error != null) _status.Show(StatusKind.Error, "The sound could not be played.", error);
                else if (whenDone != null) _status.Show(StatusKind.Success, whenDone);
            });
            _playing = stream;
            _status.Show(StatusKind.Info, message, detail);
            stream.Start();
            UpdateButtons();
        }

        private void StopPlaying()
        {
            var stream = _playing;
            if (stream == null) return;
            _playing = null;
            stream.Stop();
            UpdateButtons();
            _status.Show(StatusKind.Info, "Stopped.");
        }

        // ── microphone ──

        private void StartListening(bool record)
        {
            if (_sample) return;
            StopPlaying();
            if (record)
            {
                _capture = new short[RecordSamples];
                _captured = 0;
            }
            if (_listening != null) { UpdateButtons(); return; }

            _detector = new SoundDetector();
            _wave.Clear();
            WaveStream stream = null;
            stream = WaveStream.Record(new WinMm.Input(), DeviceId(_inputs), WaveFormat.Pcm16(Rate, 1), BlockFrames, (block, count) =>
            {
                var copy = new short[count];
                Array.Copy(block, copy, count);
                Post(() => { if (_listening == stream) Heard(copy); });
            });
            stream.Ended += error => Post(() =>
            {
                if (_listening != stream) return;
                StopListening();
                if (error != null)
                    _status.Show(StatusKind.Error, "The microphone could not be used. Check privacy settings and that no other app has locked it.", error);
            });
            _listening = stream;
            _indicator.Text = "\u25CF  Listening \u2014 the microphone is on";
            _indicator.ForeColor = Theme.Error;
            _shownVerdict = null;
            ShowVerdict(MicVerdict.Waiting, false);
            stream.Start();
            UpdateButtons();
        }

        private void StopListening()
        {
            var stream = _listening;
            if (stream == null) return;
            _listening = null;
            _capture = null;
            stream.Stop();
            _meter.Clear();
            _indicator.Text = "\u25CB  Microphone off";
            _indicator.ForeColor = Theme.MutedText;
            UpdateButtons();
        }

        private void ToggleListening()
        {
            if (_listening == null) { StartListening(false); return; }
            var waiting = _shownVerdict == MicVerdict.Waiting;
            StopListening();
            if (waiting) _status.Show(StatusKind.Info, "Microphone off.");
        }

        private void Heard(short[] block)
        {
            var rms = Levels.Rms(block, 0, block.Length);
            var peak = Levels.Peak(block, 0, block.Length);
            _meter.SetLevel(rms, peak);
            _wave.Add(block, block.Length);
            _detector.Add(rms, peak, block.Length / (double)Rate);
            ShowVerdict(_detector.Verdict, _detector.AllZero);

            if (_capture == null) return;
            var n = Math.Min(block.Length, _capture.Length - _captured);
            Array.Copy(block, 0, _capture, _captured, n);
            _captured += n;
            _indicator.Text = "\u25CF  Listening and recording \u2014 " + Math.Ceiling((_capture.Length - _captured) / (double)Rate) + " s left";
            if (_captured < _capture.Length) return;

            _recording = _capture;
            var verdict = _detector.Verdict;
            StopListening(); // closes the microphone before playback, so the speakers are not re-recorded
            PlayRecording(verdict);
        }

        private void PlayRecording(MicVerdict verdict)
        {
            var data = _recording;
            var position = 0;
            if (!_hasOutput)
            {
                _status.Show(StatusKind.Info, "Recorded 5 seconds. There is no output device to play it on; you can save it as a WAV file.");
                return;
            }
            StartPlayback(block =>
            {
                var n = Math.Min(block.Length, data.Length - position);
                var gain = Math.Min(1.0, _volumeValue / 50.0); // full level from 50 % upwards
                for (var i = 0; i < n; i++) block[i] = (short)(data[position + i] * gain);
                position += n;
                return n;
            }, 1, "Playing back your recording\u2026",
               verdict == MicVerdict.Heard ? "Microphone is picking up sound." : "Little or no sound was detected while recording.",
               "Playback finished. Did you hear yourself? Select Save as WAV to keep the recording.");
        }

        private MicVerdict? _shownVerdict;
        private bool _shownZero;

        private void ShowVerdict(MicVerdict verdict, bool allZero)
        {
            // Only redraw on change (this runs 20 times a second).
            if (verdict == _shownVerdict && allZero == _shownZero) return;
            _shownVerdict = verdict;
            _shownZero = allZero;
            if (verdict == MicVerdict.Heard)
                _status.Show(StatusKind.Success, "Microphone is picking up sound.");
            else if (verdict == MicVerdict.Silent)
                _status.Show(StatusKind.Warning, "No sound detected: check privacy settings, the mute switch and that the right microphone is selected.",
                    allZero ? "Windows is sending pure silence, which usually means the microphone is muted or blocked." : "Only very quiet noise is arriving. Speak closer or raise the input level in Windows Sound settings.");
            else
                _status.Show(StatusKind.Info, "Listening\u2026 say something.");
        }

        private void Save()
        {
            var data = _recording;
            if (data == null) return;
            using (var dlg = new SaveFileDialog { Title = "Save recording", Filter = "WAV audio (*.wav)|*.wav", FileName = "mic-test", AddExtension = true, OverwritePrompt = true })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    using (var file = File.Create(dlg.FileName)) Wav.Write(file, data, Rate, 1);
                    _status.Show(StatusKind.Success, "Recording saved.", dlg.FileName);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    _status.Show(StatusKind.Error, "The file could not be saved.", ex.Message);
                }
            }
        }

        private void OpenPrivacy()
        {
            try { Process.Start(new ProcessStartInfo("ms-settings:privacy-microphone") { UseShellExecute = true }); }
            catch (Win32Exception) { _status.Show(StatusKind.Error, "Windows Settings could not be opened. Open Settings, then Privacy & security, then Microphone."); }
        }

        private void Post(Action action)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(action); }
            catch (InvalidOperationException) { } // the window is closing
        }

        /// <summary>WUH_SAMPLE: a made-up picture of a working microphone for screenshots; no device is opened.</summary>
        private void ShowSample()
        {
            var random = new Random(7);
            for (var b = 0; b < 40; b++)
            {
                var block = new short[BlockFrames];
                var loud = Math.Max(0.02, Math.Sin(b / 3.1) * Math.Sin(b / 1.7)) * 16000;
                for (var i = 0; i < block.Length; i++) block[i] = (short)((random.NextDouble() * 2 - 1) * Math.Abs(loud));
                _wave.Add(block, block.Length);
            }
            _meter.SetLevel(0.12, 0.34);
            _indicator.Text = "\u25CF  Listening \u2014 the microphone is on";
            _indicator.ForeColor = Theme.Error;
            _listen.Text = "Stop listening";
            ActiveControl = _listen;
            _status.Show(StatusKind.Success, "Microphone is picking up sound.");
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            StopPlaying();
            StopListening();
            base.OnFormClosing(e);
        }
    }
}
