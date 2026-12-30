@echo off
rem Build GoodDog.exe with the C# compiler built into Windows (.NET Framework 4.x).
rem Nothing to install on Windows 10 or 11. Run from any folder: windows\build.cmd
setlocal
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Could not find the .NET Framework 4.x C# compiler ^(csc.exe^).
  echo It ships with Windows 10 and 11; on older systems install .NET Framework 4.8.
  exit /b 1
)

echo Building GoodDog.exe...
"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu /win32icon:GoodDog.ico ^
  /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  /out:GoodDog.exe GoodDog.cs
if errorlevel 1 (
  echo Build failed.
  exit /b 1
)

echo Built windows\GoodDog.exe
echo Run it, or copy it anywhere you like, for example "%LOCALAPPDATA%\Programs\GoodDog\".
