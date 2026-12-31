@echo off
setlocal
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Install .NET Framework 4.8 on 64-bit Windows to run these tests.
  exit /b 1
)
if not defined TEMP exit /b 1
set "OUT=%TEMP%\AgentPanelTests-%RANDOM%-%RANDOM%"
mkdir "%OUT%" || exit /b 1
"%CSC%" /nologo /codepage:65001 /target:exe /platform:x64 /r:System.Web.Extensions.dll /out:"%OUT%\ProfileSmoke.exe" "%~dp0ProfileSmoke.cs" "%~dp0..\src\State.cs" "%~dp0..\src\Widgets.cs"
if errorlevel 1 exit /b 1
"%OUT%\ProfileSmoke.exe"
exit /b %errorlevel%
