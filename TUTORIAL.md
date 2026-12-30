# Mod2YTPMV tutorial (Windows 8.1, 64-bit)

## 1. Set up
1. Download a release, or download the source and run `build.bat`.
2. Get the libopenmpt 0.6.x **Windows 7 SP1** development package from https://lib.openmpt.org/libopenmpt/download/ and copy every DLL from its `amd64` folder next to `Mod2Ytpmv.exe`.
3. Put a 64-bit `ffmpeg.exe` (with libx264) in the same folder. If `ffmpeg -version` fails on 8.1, try an older release.
4. If the DLL will not load, install the Visual C++ 2015-2022 x64 redistributable and pending Windows updates.

## 2. Open a module
Click **Open module** and choose a MOD, XM, IT, S3M or MPTM file. Check the **Plays** column (Lead, Chord, Arp, Bass, Drum or Off) and fix wrong guesses.

## 3. Choose clips
- **Auto clips from folder**: files named with `lead`, `chord`, `arp`, `bass` or `drum` go to that part. Others are assigned by sound. Leading silence is trimmed and tuning filled in. Up to 40 videos are read.
- **Auto visuals**: generates test patterns with simple sounds, so you can export without footage.
- **Browse**: pick each clip yourself.

The first 2 seconds of each clip are used.

## 4. Fix the tuning
Auto tuning moves each clip to the nearest C and can miss on speech or noise. Adjust **Tune** by semitones (12 is an octave).

## 5. Export
Tick **Keep module audio**, **Play clip sounds as instruments**, or both, then **Render MP4**. Output is 1280x720, 30 fps, H.264 and AAC.

## Problems
- *cannot read this module*: damaged or unsupported file.
- *ffmpeg failed*: read the message; a cut-down ffmpeg may lack libx264.
