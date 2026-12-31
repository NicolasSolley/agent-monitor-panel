@echo off
setlocal EnableExtensions DisableDelayedExpansion
pushd "%~dp0" || exit /b 1
where dotnet >nul 2>&1
if errorlevel 1 (
    echo Building from source needs the .NET 10 SDK for Windows x64.
    echo With a prebuilt download, run PanelSetup.exe instead.
    goto failed
)
echo Building Agent Monitor for Windows x64...
set "PUBLISH=--configuration Release --runtime win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false"
dotnet publish src\AgentMonitor.csproj %PUBLISH% --output build
if errorlevel 1 goto failed
dotnet publish setup\PanelSetup.csproj %PUBLISH% --output build
if errorlevel 1 goto failed
copy /Y LICENSE build\LICENSE >nul || goto failed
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
