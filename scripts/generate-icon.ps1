<#
.SYNOPSIS
    Generates multi-size icon.ico and appicon.png for Build-Cleaner using GitHub Dark styling.
#>
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.Drawing

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$assetsDir = Join-Path $repoRoot 'src\BuildCleaner.App\Assets'
New-Item -ItemType Directory -Force -Path $assetsDir | Out-Null

$pngPath = Join-Path $assetsDir 'appicon.png'
$icoPath = Join-Path $assetsDir 'icon.ico'

function New-IconBitmap {
    param([int]$Size)

    $bmp = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.Clear([System.Drawing.Color]::Transparent)

        $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 13, 17, 23))
        $borderPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 88, 166, 255), [Math]::Max(1.5, $Size * 0.045))
        $greenBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 63, 185, 80))
        $blueBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 88, 166, 255))

        $pad = [float]($Size * 0.08)
        $w = [float]($Size - ($pad * 2))
        $g.FillEllipse($bgBrush, $pad, $pad, $w, $w)
        $g.DrawEllipse($borderPen, $pad, $pad, $w, $w)

        $barW = [Math]::Max(2.0, $Size * 0.44)
        $barH = [Math]::Max(2.0, $Size * 0.11)
        $startX = ($Size - $barW) / 2.0
        $y1 = $Size * 0.28
        $y2 = $Size * 0.46
        $y3 = $Size * 0.64

        $g.FillRectangle($blueBrush, $startX, $y1, $barW, $barH)
        $g.FillRectangle($greenBrush, $startX, $y2, $barW * 0.78, $barH)
        $g.FillRectangle($blueBrush, $startX, $y3, $barW * 0.56, $barH)

        $bgBrush.Dispose()
        $borderPen.Dispose()
        $greenBrush.Dispose()
        $blueBrush.Dispose()
    }
    finally {
        $g.Dispose()
    }
    return $bmp
}

$bmp256 = New-IconBitmap -Size 256
$bmp256.Save($pngPath, [System.Drawing.Imaging.ImageFormat]::Png)

$sizes = @(16, 32, 48, 256)
$pngStreams = New-Object System.Collections.Generic.List[byte[]]
foreach ($sz in $sizes) {
    $b = New-IconBitmap -Size $sz
    $ms = New-Object System.IO.MemoryStream
    $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngStreams.Add($ms.ToArray())
    $ms.Dispose()
    $b.Dispose()
}

$icoMs = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($icoMs)
try {
    # ICONDIR header
    $bw.Write([UInt16]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]$sizes.Count)

    $offset = 6 + (16 * $sizes.Count)
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $sz = $sizes[$i]
        $raw = $pngStreams[$i]
        $wByte = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
        $hByte = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
        $bw.Write($wByte)
        $bw.Write($hByte)
        $bw.Write([byte]0)
        $bw.Write([byte]0)
        $bw.Write([UInt16]1)
        $bw.Write([UInt16]32)
        $bw.Write([UInt32]$raw.Length)
        $bw.Write([UInt32]$offset)
        $offset += $raw.Length
    }

    foreach ($raw in $pngStreams) {
        $bw.Write($raw)
    }

    $bw.Flush()
    [System.IO.File]::WriteAllBytes($icoPath, $icoMs.ToArray())
}
finally {
    $bw.Dispose()
    $icoMs.Dispose()
    $bmp256.Dispose()
}

Write-Host "Generated $pngPath and $icoPath"
