@echo off
setlocal
dotnet run --configuration Release --project "%~dp0ProfileSmoke.csproj"
exit /b %errorlevel%
