# Construit PulseBeat: coeur Rust, jeu C#, archive, installateur.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

Write-Host "[1/5] Coeur Rust..."
Push-Location core
cargo test
cargo build --release
Pop-Location

Write-Host "[2/5] Copie du DLL natif..."
Copy-Item "core\target\release\pulsebeat_core.dll" "app\pulsebeat_core.dll" -Force

Write-Host "[3/5] Publication du jeu (self-contained, win-x64)..."
New-Item -ItemType Directory -Force -Path "dist\PulseBeat" | Out-Null
dotnet publish "app\PulseBeat.csproj" -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:DebugType=none -o "dist\PulseBeat"

New-Item -ItemType Directory -Force -Path "dist\PulseBeat\Beatmaps" | Out-Null
Copy-Item "beatmaps\*.pbmap" "dist\PulseBeat\Beatmaps\" -Force

Write-Host "[4/5] Test logique du jeu..."
& "dist\PulseBeat\PulseBeat.exe" --selftest
if ($LASTEXITCODE -ne 0) { throw "PulseBeat --selftest a echoue" }

Write-Host "[5/5] Archive + installateur..."
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = Join-Path $root "dist\PulseBeat-win-x64.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
[System.IO.Compression.ZipFile]::CreateFromDirectory((Join-Path $root "dist\PulseBeat"), $zip)
dotnet publish "installer\PulseBeat.Installer.csproj" -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:DebugType=none -o "dist\setup"
Copy-Item "dist\setup\PulseBeat-Setup.exe" "dist\PulseBeat-Setup.exe" -Force
& "dist\PulseBeat-Setup.exe" --selftest
if ($LASTEXITCODE -ne 0) { throw "PulseBeat-Setup --selftest a echoue" }

Write-Host "OK: dist\PulseBeat-Setup.exe et dist\PulseBeat-win-x64.zip"
