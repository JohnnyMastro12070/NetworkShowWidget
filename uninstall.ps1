# Stops NetworkShow, removes it from logon startup and deletes the installed files.
# Saved window position in %LOCALAPPDATA%\NetworkShow is kept unless -RemoveSettings is given.
param([switch]$RemoveSettings)
$ErrorActionPreference = 'Stop'

$installDir = Join-Path $env:LOCALAPPDATA 'Programs\NetworkShow'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'

Get-Process NetworkShow -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500

Remove-ItemProperty -Path $runKey -Name 'NetworkShow' -ErrorAction SilentlyContinue
if (Test-Path $installDir) { Remove-Item $installDir -Recurse -Force }
if ($RemoveSettings) { Remove-Item (Join-Path $env:LOCALAPPDATA 'NetworkShow') -Recurse -Force -ErrorAction SilentlyContinue }

Write-Host 'NetworkShow uninstalled.'
