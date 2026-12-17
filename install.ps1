# Builds NetworkShow, installs it for the current user and starts it at every logon.
# No admin rights needed. Double-click install.cmd, or from PowerShell:
#   powershell -ExecutionPolicy Bypass -File .\install.ps1
$ErrorActionPreference = 'Stop'

function Stop-WithMessage([string]$message) {
    Write-Host ''
    Write-Host $message -ForegroundColor Red
    Write-Host ''
    exit 1
}

$installDir = Join-Path $env:LOCALAPPDATA 'Programs\NetworkShow'
$exe = Join-Path $installDir 'NetworkShow.exe'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$project = Join-Path $PSScriptRoot 'NetworkShow\NetworkShow.csproj'

if (-not (Test-Path $project)) {
    Stop-WithMessage "Can't find $project. Run this from the NetworkShow folder you cloned or unzipped, with the NetworkShow subfolder next to it."
}

# Building needs the .NET 10 SDK. The .NET 10 runtime alone (what most apps ask you to install) is not enough.
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Stop-WithMessage ("The 'dotnet' command wasn't found.`n" +
        "Install the .NET 10 SDK (x64, or Arm64 on an ARM laptop) from https://dotnet.microsoft.com/download/dotnet/10.0`n" +
        "then close this window and run the installer again.")
}

$sdkMajors = @(& dotnet --list-sdks 2>$null | ForEach-Object { if ($_ -match '^(\d+)\.') { [int]$Matches[1] } })
if (-not ($sdkMajors | Where-Object { $_ -ge 10 })) {
    $runtimes = (& dotnet --list-runtimes 2>$null) -join "`n  "
    Stop-WithMessage ("The .NET 10 SDK isn't installed. Building NetworkShow needs the SDK, not just the runtime.`n" +
        "Found SDKs: $(if ($sdkMajors) { $sdkMajors -join ', ' } else { 'none' })`n" +
        "Found runtimes:`n  $runtimes`n" +
        "Install the .NET 10 SDK from https://dotnet.microsoft.com/download/dotnet/10.0 and run the installer again.")
}

# Build for the processor this PC actually has (ARM laptops need win-arm64).
$arch = [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture
$rid = if ($arch -eq [System.Runtime.InteropServices.Architecture]::Arm64) { 'win-arm64' } else { 'win-x64' }
Write-Host "Building NetworkShow for $rid..."

# Stop a running copy so its files can be replaced.
Get-Process NetworkShow -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500

& dotnet publish $project -c Release -r $rid --self-contained false -p:PublishSingleFile=true -o $installDir
if ($LASTEXITCODE -ne 0) {
    Stop-WithMessage ("The build failed (dotnet publish exit code $LASTEXITCODE); see the messages above.`n" +
        "The first build downloads packages, so it needs an internet connection.")
}

Set-ItemProperty -Path $runKey -Name 'NetworkShow' -Value "`"$exe`""
Start-Process $exe

Write-Host ''
Write-Host "Installed to $installDir and set to start at logon." -ForegroundColor Green
Write-Host 'Look for the "IP" icon in the system tray (click ^ near the clock if it is hidden).'
