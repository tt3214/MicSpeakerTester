# Mic & Speaker Tester

Plays a test tone on the left, right or both speakers and shows a live level meter for your microphone.
Part of Windows Utility Hub. One small `.exe`, no installer, no administrator rights.

## Features
- Choose any output device, or the Windows default.
- Test tone to the left side, right side or both, with a Stop button. Frequency adjustable from 50 to 12000 Hz (440 Hz by default).
- A volume slider for the test tone only; your Windows volume is never changed.
- Live microphone level meter and scrolling waveform, with a red Listening indicator while the microphone is on.
- Record 5 seconds and play it back. The recording stays in memory unless you choose Save as WAV.
- Clear verdict, and a button that opens the Windows microphone privacy settings.

## How it works
- It uses the classic Windows multimedia functions (winmm) that are part of every copy of Windows. The tone is a sine wave the program generates itself; the unused side is pure silence.
- The microphone is opened only after you select Start listening or Record. The level is the loudness of each short slice of sound; after about 4 seconds with nothing above a quiet threshold, it says no sound was detected.

## Privacy and security
- No network requests, no telemetry, no settings stored.
- Recordings are kept in memory only and are gone when you close the window, unless you save one as a WAV file yourself.

## Limitations
- Windows shortens some device names to 31 characters.
- Left and right test a stereo pair only, not surround speakers.
- The verdict means sound arrived, not that it sounds good.
- Not code-signed yet, so SmartScreen may warn the first time it runs on a PC.

## Build and test
```powershell
cd source; dotnet build -c Release            # bin\Release\net48\MicSpeakerTester.exe
cd ..\tests; dotnet run -c Release            # unit tests
dotnet run -c Release -- --live               # also lists devices and asks Windows about the audio formats; opens nothing
```

## Screenshots
`WUH_SAMPLE=1` shows made-up device names and a made-up waveform, without opening any device.

## Download and verify
- Download `MicSpeakerTester.exe` and `SHA256.txt` from the [latest release](https://github.com/tt3214/MicSpeakerTester/releases/latest).
- Check the file before running it: `(Get-FileHash .\MicSpeakerTester.exe -Algorithm SHA256).Hash` must equal the value in `SHA256.txt`.
- Or build it yourself from this source with the .NET SDK: `dotnet build source -c Release`, and run the tests with `dotnet run -c Release --project tests`.
- The exe is not code-signed yet, so Windows SmartScreen may warn on first run.

## Repository layout
- `source/`: the app. `tests/`: dependency-free test runner. `docs/`: testing notes. `assets/`: icon and screenshots.
- `shared/`: the window, theme and button code that every NeatExe tool compiles into its exe (an identical copy is in each tool's repository).

## More free Windows tools
Part of **[NeatExe](https://neatexe.com)**, a collection of free, portable Windows tools. See the [full list of tools](https://github.com/tt3214/windows-utility-hub), each open source with checksummed releases.

Tool page with download and checksum: https://neatexe.com/tools/mic-speaker-tester

## Licence
[MIT](LICENSE).
