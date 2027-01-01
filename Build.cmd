@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
"%CSC%" /nologo /platform:x64 /codepage:65001 /optimize+ /resource:FlightLog.ico,FlightLog.FlightLog.ico /out:Tests.exe Career.cs SteamInstall.cs Preferences.cs Journal.cs SaveSlot.cs Appearance.cs Tests.cs
if errorlevel 1 exit /b 1
Tests.exe
if errorlevel 1 exit /b 1
"%CSC%" /nologo /platform:x64 /codepage:65001 /optimize+ /target:winexe /win32icon:FlightLog.ico /resource:FlightLog.ico,FlightLog.FlightLog.ico /out:FlightLog.exe Career.cs SteamInstall.cs Panel.cs Journal.cs SaveSlot.cs Appearance.cs Preferences.cs Shortcuts.cs ChatNotice.cs FloatingLog.cs
