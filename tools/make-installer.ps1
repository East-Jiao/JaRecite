# Build the installer package:
#   1) publish app self-contained win-x64
#   2) pack payload.zip (app + notes)
#   3) publish self-contained single-file installer to repo root as JaRecite-Setup.exe
# Usage: powershell -NoProfile -File tools/make-installer.ps1
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
$pubDir = Join-Path $repo "publish/win-x64"
$stage = Join-Path $repo "installer-staging"
$zip = Join-Path $repo "payload.zip"
$setupOut = Join-Path $repo "JaRecite-Setup.exe"
$appProj = Join-Path $repo "src/JaRecite.App/JaRecite.App.csproj"
$instProj = Join-Path $repo "tools/Installer/JaRecite.Installer.csproj"

Write-Output "== 1/3 publish app (Release, self-contained win-x64)"
dotnet publish $appProj -c Release -r win-x64 --self-contained true -o $pubDir | Out-Null
if (-not (Test-Path (Join-Path $pubDir "JaRecite.App.exe"))) { throw "publish failed" }

Write-Output "== 2/3 pack payload.zip (app + notes)"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stage | Out-Null
Copy-Item $pubDir (Join-Path $stage "app") -Recurse
Copy-Item (Join-Path $repo "notes") (Join-Path $stage "notes") -Recurse
if (Test-Path $zip) { Remove-Item $zip -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
Remove-Item $stage -Recurse -Force
$zipMb = [math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Output ("payload.zip = " + $zipMb + " MB")

Write-Output "== 3/3 publish installer (self-contained single file)"
$instOut = Join-Path $repo "installer-publish"
dotnet publish $instProj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o $instOut | Out-Null
Copy-Item (Join-Path $instOut "JaRecite-Setup.exe") $setupOut -Force
$setupMb = [math]::Round((Get-Item $setupOut).Length / 1MB, 1)
Write-Output ("installer = " + $setupOut + " (" + $setupMb + " MB)")
Write-Output "INSTALLER DONE"