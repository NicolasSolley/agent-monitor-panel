@echo off
setlocal EnableExtensions DisableDelayedExpansion
pushd "%~dp0" || exit /b 1
where dotnet >nul 2>&1
if errorlevel 1 (
    echo Building from source needs the .NET 10 SDK for Windows x64.
    echo For a prebuilt download, open AgentMonitorSetup.exe.
    goto failed
)
echo Building Agent Monitor for Windows x64...
set "PUBLISH=--configuration Release --runtime win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false"
dotnet publish src\AgentMonitor.csproj %PUBLISH% --output build
if errorlevel 1 goto failed
if not exist "build\AgentMonitorSetup.exe" goto failed
if /i "%~1"=="--build-only" goto success
start "" "build\AgentMonitorSetup.exe"
if errorlevel 1 goto failed
:success
popd
exit /b 0
:failed
echo Setup did not finish. Review the message above.
if /i not "%~1"=="--build-only" pause
popd
exit /b 1
