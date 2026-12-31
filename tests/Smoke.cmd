@echo off
setlocal
set "FX=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FX%\csc.exe" (
  echo Install .NET Framework 4.8 on 64-bit Windows to run these tests.
  exit /b 1
)
if not defined TEMP exit /b 1
set "OUT=%TEMP%\AgentPanelTests-%RANDOM%-%RANDOM%"
mkdir "%OUT%" || exit /b 1
"%FX%\csc.exe" /nologo /codepage:65001 /target:exe /platform:x64 /r:System.Web.Extensions.dll /out:"%OUT%\ProfileSmoke.exe" ^
  "/r:%FX%\WPF\UIAutomationClient.dll" "/r:%FX%\WPF\UIAutomationTypes.dll" "/r:%FX%\WPF\WindowsBase.dll" ^
  "%~dp0ProfileSmoke.cs" "%~dp0..\src\State.cs" "%~dp0..\src\Widgets.cs" "%~dp0..\src\DesktopUsage.cs" ^
  "%~dp0PlacementSmoke.cs" "%~dp0..\src\SettingsPlacement.cs"
if errorlevel 1 exit /b 1
"%OUT%\ProfileSmoke.exe"
exit /b %errorlevel%
