Mod2YTPMV (Windows 8.1 64-bit)

1. Run build.bat (uses the C# compiler that ships with Windows).
2. Put next to Mod2Ytpmv.exe:
   - libopenmpt.dll and the DLLs beside it, from the amd64 folder of the
     libopenmpt 0.6.x "Windows 7 SP1" development package:
     https://lib.openmpt.org/libopenmpt/download/
     (install the VC++ 2015-2022 x64 redistributable if the DLL will not load)
   - a 64-bit ffmpeg.exe with libx264. Check that "ffmpeg -version" runs on 8.1;
     if it does not, use an older release.
3. Run Mod2Ytpmv.exe, open a module, check the "Plays" column, pick clips, render.

Tips: the first 2 seconds of each clip are used. Trim so the sound starts at
once. Tune until the clip's note matches C. Parts without a clip get a colour box.
