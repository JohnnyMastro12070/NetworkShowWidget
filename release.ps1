# Builds the release downloads: a self-contained NetworkShow.exe for x64 and ARM64, each in a
# zip, so the PC running it needs no .NET at all. Output goes to publish\release (gitignored).
#   .\release.ps1
# The version comes from <Version> in NetworkShow\NetworkShow.csproj.
#
# The exe is left uncompressed inside the zip on purpose: single-file compression makes the
# download smaller but unpacks into memory on every start, about 50 MB more RAM all the time.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$project = Join-Path $root 'NetworkShow\NetworkShow.csproj'
$out = Join-Path $root 'publish\release'

$version = ([xml](Get-Content $project)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $version) { throw "No <Version> in $project" }

if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force $out | Out-Null

$sums = @()
foreach ($rid in 'win-x64', 'win-arm64') {
    $build = Join-Path $out "build-$rid"
    Write-Host "Building $version for $rid..." -ForegroundColor Cyan
    & dotnet publish $project -c Release -r $rid --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o $build
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $rid" }

    $zip = Join-Path $out "NetworkShow-$version-$rid.zip"
    Compress-Archive -Path (Join-Path $build 'NetworkShow.exe') -DestinationPath $zip
    Remove-Item $build -Recurse -Force
    $hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    $sums += "$hash  $(Split-Path $zip -Leaf)"
}

$sums | Set-Content (Join-Path $out 'SHA256SUMS.txt') -Encoding ascii
Write-Host ""
Write-Host "Release files in $out" -ForegroundColor Green
Get-ChildItem $out | ForEach-Object { "{0,-40} {1,6:N1} MB" -f $_.Name, ($_.Length / 1MB) }
