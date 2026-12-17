@echo off
rem Double-click to uninstall NetworkShow (keeps the saved window position and theme).
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0uninstall.ps1" %*
set "code=%errorlevel%"
echo.
pause
exit /b %code%
