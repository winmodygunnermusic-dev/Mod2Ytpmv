@echo off
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /optimize /out:Mod2Ytpmv.exe /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll Song.cs Render.cs Auto.cs MainForm.cs
set ERR=%ERRORLEVEL%
if not defined CI pause
exit /b %ERR%
