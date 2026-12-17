# Builds NetworkShow, installs it for the current user and starts it at every logon.
# No admin rights needed. Run from a normal PowerShell window:  .\install.ps1
$ErrorActionPreference = 'Stop'

$installDir = Join-Path $env:LOCALAPPDATA 'Programs\NetworkShow'
$exe = Join-Path $installDir 'NetworkShow.exe'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'

# Stop a running copy so its files can be replaced.
Get-Process NetworkShow -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500

dotnet publish (Join-Path $PSScriptRoot 'NetworkShow') -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -o $installDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }

Set-ItemProperty -Path $runKey -Name 'NetworkShow' -Value "`"$exe`""
Start-Process $exe

Write-Host "Installed to $installDir and set to start at logon."
