@echo off
setlocal
cd /d "%~dp0"
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
echo [i] installing .NET SDK 8 (needed for WPF / C#)...
where dotnet >nul 2>&1
if %errorlevel%==0 (
  dotnet --list-sdks
)
winget install --id Microsoft.DotNet.SDK.8 --accept-package-agreements --accept-source-agreements --silent
echo.
echo [i] done. reopen the shell and check:  dotnet --list-sdks
pause
