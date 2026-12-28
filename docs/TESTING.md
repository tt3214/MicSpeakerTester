# Mic & Speaker Tester: testing record

Only results that were actually observed are recorded here.

## Environment
| | |
|---|---|
| OS | Windows 11 Home 26H2 (build 26300) |
| Date | 2026-12-28 |
| Rights | Standard (not elevated) process |

## Automated tests
`cd tests; dotnet run -c Release -- --live`: 12 passed, 0 failed (10 unit, 2 live).
- Unit: tone frequency, left/right/both buffer layout, volume and fade-in, block continuity, peak/RMS/dB, verdict logic, WAV header (temporary file, deleted), winmm structure sizes.
- Unit: the playback and recording buffer loop against a fake device (order of samples, cleanup, open failure, submit failure, hanging device).
- Live: listed 3 output and 2 input devices and queried formats. No sound was played and the microphone was not opened.

## Manual checks
- [x] The release exe stayed responsive and idle for 10 s after start with real device enumeration (2026-12-28).
- [x] Sample data renders in light and dark mode without clipped text.
- [x] Release exe: 97792 bytes, Microsoft Defender found no threats.

## Not tested
- [ ] Actually playing a tone, on any device, and that left and right come out of the correct side.
- [ ] Actually recording from a microphone, the live meter and verdict with real sound, and playing a recording back.
- [ ] The real winmm open/prepare/write/record calls (only the loop around them was tested, with a fake).
- [ ] Behaviour with microphone access turned off in Windows privacy settings, and unplugging a device while in use.
- [ ] The Save as WAV dialog and the privacy settings button.
- [ ] Windows 10, 32-bit Windows, display scaling of 150 % and above, screen readers, keyboard-only use.
- [ ] SmartScreen behaviour of a downloaded copy, and VirusTotal.
