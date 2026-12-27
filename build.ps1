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

Write-Host "Desinstallateur..."
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw "csc.exe introuvable (.NET Framework 4.8 requis)" }
& $csc /nologo /target:winexe /optimize+ /out:"dist\PulseBeat\PulseBeat-Uninstall.exe" "uninstaller\PulseBeat-Uninstaller.cs"
if ($LASTEXITCODE -ne 0) { throw "Compilation de PulseBeat-Uninstall.exe echouee" }

# Signature Authenticode optionnelle : definir PB_SIGN_CERT (fichier .pfx) et PB_SIGN_PASS.
# Sans certificat de signature de code (autorite reconnue), Windows affiche "Editeur inconnu".
function Get-SignTool {
  $cmd = Get-Command signtool.exe -ErrorAction SilentlyContinue
  if ($cmd) { return $cmd.Source }
  $kits = Get-ChildItem "C:\Program Files (x86)\Windows Kits\10\bin" -Directory -ErrorAction SilentlyContinue | Sort-Object Name -Descending
  foreach ($k in $kits) { $p = Join-Path $k.FullName "x64\signtool.exe"; if (Test-Path $p) { return $p } }
  return $null
}
function Invoke-Sign([string]$file) {
  if (-not $env:PB_SIGN_CERT -and -not $env:PB_SIGN_THUMBPRINT) {
    Write-Host "Signature ignoree (PB_SIGN_CERT ou PB_SIGN_THUMBPRINT non defini): $file"; return
  }
  $st = Get-SignTool
  if (-not $st) { throw "signtool.exe introuvable (installez le Windows SDK)" }
  $a = @("sign", "/fd", "SHA256", "/tr", "http://timestamp.digicert.com", "/td", "SHA256")
  if ($env:PB_SIGN_CERT) {
    if (-not (Test-Path $env:PB_SIGN_CERT)) { throw "PB_SIGN_CERT introuvable: $env:PB_SIGN_CERT" }
    $a += @("/f", $env:PB_SIGN_CERT)
    if ($env:PB_SIGN_PASS) { $a += @("/p", $env:PB_SIGN_PASS) }
  } else {
    # Certificat sur token USB / magasin Windows (cle privee non exportable).
    $a += @("/sha1", $env:PB_SIGN_THUMBPRINT)
  }
  $a += $file
  & $st @a
  if ($LASTEXITCODE -ne 0) { throw "Echec de signature: $file" }
  Write-Host "Signe: $file"
}

Invoke-Sign "dist\PulseBeat\PulseBeat.exe"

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
Invoke-Sign "dist\PulseBeat-Setup.exe"
& "dist\PulseBeat-Setup.exe" --selftest
if ($LASTEXITCODE -ne 0) { throw "PulseBeat-Setup --selftest a echoue" }

Write-Host "OK: dist\PulseBeat-Setup.exe et dist\PulseBeat-win-x64.zip"
