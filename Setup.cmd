@echo off
setlocal EnableExtensions DisableDelayedExpansion
pushd "%~dp0" || exit /b 1
set "FX=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FX%\csc.exe" (
    echo Agent Monitor Panel needs 64-bit Windows with .NET Framework 4.8.
    goto failed
)
if not exist "build\" mkdir "build"
if not exist "build\" goto failed
echo Building Agent Monitor Panel...
"%FX%\csc.exe" /nologo /codepage:65001 /optimize+ /platform:x64 /target:winexe /out:"build\ClaudePanel.exe" ^
    /r:System.Web.Extensions.dll /r:System.Drawing.dll /r:System.Xaml.dll ^
    "/r:%FX%\WPF\PresentationCore.dll" "/r:%FX%\WPF\PresentationFramework.dll" "/r:%FX%\WPF\WindowsBase.dll" ^
    "/r:%FX%\WPF\UIAutomationClient.dll" "/r:%FX%\WPF\UIAutomationTypes.dll" ^
    /win32icon:"assets\Panel.ico" "src\DesktopUsage.cs" "src\State.cs" "src\Panel.cs" "src\Widgets.cs" "src\Cards.cs" "src\Editor.cs" ^
    /r:System.Windows.Forms.dll "src\SettingsWindow.cs" "src\SettingsPlacement.cs" "src\Theme.cs"
if errorlevel 1 goto failed
"%FX%\csc.exe" /nologo /codepage:65001 /optimize+ /platform:x64 /target:exe /out:"build\PanelSetup.exe" ^
    /win32icon:"assets\Panel.ico" "setup\Install.cs"
if errorlevel 1 goto failed
if /i "%~1"=="--build-only" goto success
"build\PanelSetup.exe"
if errorlevel 1 goto failed
:success
popd
exit /b 0
:failed
echo Setup did not finish. Review the message above.
if /i not "%~1"=="--build-only" pause
popd
exit /b 1
