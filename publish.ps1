# Builds a single standalone DesktopPet.exe that runs on any 64-bit Windows 10/11 PC
# without installing .NET. Output: .\publish\DesktopPet.exe and .\release\DesktopPet-Standalone-Win64.zip
$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

$root = $PSScriptRoot
$publishOut = Join-Path $root 'publish'
$releaseOut = Join-Path $root 'release\DesktopPet-Standalone-win-x64'
$zipOut = Join-Path $root 'release\DesktopPet-Standalone-Win64.zip'

# Terminate any running DesktopPet instances to avoid file lock
Get-Process -Name "DesktopPet*" -ErrorAction SilentlyContinue | Stop-Process -Force

Write-Host "Publishing self-contained win-x64 standalone DesktopPet..." -ForegroundColor Cyan
dotnet publish (Join-Path $root 'desktop-pet-win\DesktopPet.csproj') -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o $publishOut
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

# Mirror to release directory
if (!(Test-Path $releaseOut)) { New-Item -ItemType Directory -Path $releaseOut -Force | Out-Null }
Copy-Item (Join-Path $publishOut 'DesktopPet.exe') (Join-Path $releaseOut 'DesktopPet.exe') -Force

Write-Host "Packaging release ZIP..." -ForegroundColor Cyan
if (Test-Path $zipOut) { Remove-Item -Force $zipOut }
Compress-Archive -Path (Join-Path $releaseOut 'DesktopPet.exe') -DestinationPath $zipOut -Force

Write-Host ""
Write-Host "Done! Standalone distribution ready (Zero .NET dependency required):" -ForegroundColor Green
Write-Host "  Executable: $publishOut\DesktopPet.exe" -ForegroundColor Green
Write-Host "  Zip Archive: $zipOut" -ForegroundColor Green
