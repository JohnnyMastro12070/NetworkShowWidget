@echo off
rem Double-click to install NetworkShow. Runs install.ps1 even when PowerShell scripts are
rem blocked on this PC (execution policy) or the folder came from a downloaded ZIP.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1"
set "code=%errorlevel%"
echo.
pause
exit /b %code%
