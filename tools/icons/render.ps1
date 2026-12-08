# JaRecite icon export script.
# 1) Render the editable SVG source to a 512 master with headless Edge.
# 2) Export all required PNG assets with high-quality scaling (System.Drawing).
# 3) Assemble a multi-size AppIcon.ico.
# Usage: powershell -NoProfile -File tools/icons/render.ps1
$ErrorActionPreference = "Stop"

$scriptDir = $PSScriptRoot
if (-not $scriptDir) { $scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path }
$repoRoot = Split-Path -Parent (Split-Path -Parent $scriptDir)
$svgPath = Join-Path $scriptDir "source\jarecite-icon.svg"
$workDir = Join-Path $scriptDir "build"
$assetsDir = Join-Path $repoRoot "src\JaRecite.App\Assets"

New-Item -ItemType Directory -Force -Path $workDir | Out-Null
Write-Output "scriptDir=$scriptDir"
Write-Output "svgPath=$svgPath exists=$(Test-Path $svgPath)"

$edge = "C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
if (-not (Test-Path $edge)) { $edge = "C:\Program Files\Microsoft\Edge\Application\msedge.exe" }
if (-not (Test-Path $edge)) { throw "Edge not found" }

$htmlPath = Join-Path $workDir "master.html"
$svgText = Get-Content $svgPath -Raw -Encoding UTF8
$htmlBody = @"
<!doctype html><html><head><style>html,body{margin:0;padding:0;width:100%;height:100%;overflow:hidden}svg{width:100%;height:100%;display:block}</style></head>
<body>$svgText</body></html>
"@
[System.IO.File]::WriteAllText($htmlPath, $htmlBody, (New-Object System.Text.UTF8Encoding($false)))

$masterPath = Join-Path $workDir "master-512.png"
$uri = "file:///" + ($htmlPath -replace '\\', '/')
# Edge 会向 stderr 写无害警告；临时降级偏好避免被当作终止错误
$prevPref = $ErrorActionPreference
$ErrorActionPreference = "Continue"
cmd /c "`"$edge`" --headless --disable-gpu --no-sandbox --hide-scrollbars --default-background-color=00000000 --window-size=512,512 --screenshot=`"$masterPath`" `"$uri`" >nul 2>nul"
$ErrorActionPreference = $prevPref
if (-not (Test-Path $masterPath)) { throw "Edge render failed" }
Write-Output "master rendered: $masterPath"

Add-Type -AssemblyName System.Drawing

function Save-Resized {
    param([string]$Src, [string]$Dst, [int]$W, [int]$H)
    $img = [System.Drawing.Image]::FromFile($Src)
    $bmp = New-Object System.Drawing.Bitmap $W, $H
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.DrawImage($img, 0, 0, $W, $H)
    $g.Dispose()
    $bmp.Save($Dst, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $img.Dispose()
}

function Save-Splash {
    param([string]$Src, [string]$Dst, [int]$W, [int]$H, [int]$IconSize)
    $bmp = New-Object System.Drawing.Bitmap $W, $H
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $rect = New-Object System.Drawing.Rectangle 0, 0, $W, $H
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, ([System.Drawing.Color]::FromArgb(255, 59, 76, 202)), ([System.Drawing.Color]::FromArgb(255, 122, 59, 158)), 45
    $g.FillRectangle($brush, $rect)
    $brush.Dispose()
    $icon = [System.Drawing.Image]::FromFile($Src)
    $x = [int](($W - $IconSize) / 2)
    $y = [int](($H - $IconSize) / 2)
    $g.DrawImage($icon, $x, $y, $IconSize, $IconSize)
    $icon.Dispose()
    $g.Dispose()
    $bmp.Save($Dst, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

$pngMap = @{
    "Square150x150Logo.scale-200.png" = 300
    "Square44x44Logo.scale-200.png" = 88
    "Square44x44Logo.targetsize-24_altform-unplated.png" = 24
    "Square44x44Logo.targetsize-48_altform-lightunplated.png" = 48
    "StoreLogo.png" = 50
    "LockScreenLogo.scale-200.png" = 48
}
foreach ($kv in $pngMap.GetEnumerator()) {
    $dst = Join-Path $assetsDir $kv.Key
    Save-Resized -Src $masterPath -Dst $dst -W $kv.Value -H $kv.Value
    Write-Output ("wrote " + $kv.Key)
}

Save-Splash -Src $masterPath -Dst (Join-Path $assetsDir "SplashScreen.scale-200.png") -W 1240 -H 600 -IconSize 300
Save-Splash -Src $masterPath -Dst (Join-Path $assetsDir "Wide310x150Logo.scale-200.png") -W 620 -H 300 -IconSize 150
Write-Output "wrote SplashScreen and Wide310x150Logo"

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$entries = @()
foreach ($s in $sizes) {
    $tmp = Join-Path $workDir ("ico-" + $s + ".png")
    Save-Resized -Src $masterPath -Dst $tmp -W $s -H $s
    $entries += ,@($s, [System.IO.File]::ReadAllBytes($tmp))
}

$ms = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter $ms
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$entries.Count)
$offset = 6 + 16 * $entries.Count
foreach ($e in $entries) {
    $s = $e[0]
    $bytes = $e[1]
    $dim = if ($s -ge 256) { 0 } else { $s }
    $bw.Write([Byte]$dim)
    $bw.Write([Byte]$dim)
    $bw.Write([Byte]0)
    $bw.Write([Byte]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]$bytes.Length)
    $bw.Write([UInt32]$offset)
    $offset += $bytes.Length
}
foreach ($e in $entries) { $bw.Write($e[1]) }
$bw.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $assetsDir "AppIcon.ico"), $ms.ToArray())
$bw.Dispose()
$ms.Dispose()
Write-Output "wrote AppIcon.ico"
Write-Output "ICON EXPORT DONE"