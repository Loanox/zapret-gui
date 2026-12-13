<#
 Uygulama simgesini kodla üretir: yuvarlatılmış kare zemin (yeşil #22C55E -> mavi #0EA5E9 gradyan) üstünde beyaz kalkan.
 Çıktı: src/ZapretGui.App/Assets/app.ico (16, 24, 32, 48, 64, 128, 256 px; PNG sıkıştırmalı) ve docs/simge.png (256 px önizleme).
 Kullanım: powershell -NoProfile -File tools/simge-uret.ps1
#>
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$icoPath = Join-Path $root 'src/ZapretGui.App/Assets/app.ico'
$pngPath = Join-Path $root 'docs/simge.png'
$sizes = 16, 24, 32, 48, 64, 128, 256
$ss = 4   # süper örnekleme: 4 kat büyük çizip küçültünce kenarlar yumuşak olur

function New-RoundedRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function New-Shield([single]$s) {
    # 0..1 birim kareye göre kalkan; s ile ölçeklenir
    $pt = { param($x, $y) New-Object System.Drawing.PointF ([single]($x * $s)), ([single]($y * $s)) }
    $g = New-Object System.Drawing.Drawing2D.GraphicsPath
    $g.AddBezier((& $pt 0.50 0.17), (& $pt 0.60 0.25), (& $pt 0.70 0.29), (& $pt 0.80 0.29))
    $g.AddLine((& $pt 0.80 0.29), (& $pt 0.80 0.50))
    $g.AddBezier((& $pt 0.80 0.50), (& $pt 0.80 0.67), (& $pt 0.67 0.79), (& $pt 0.50 0.85))
    $g.AddBezier((& $pt 0.50 0.85), (& $pt 0.33 0.79), (& $pt 0.20 0.67), (& $pt 0.20 0.50))
    $g.AddLine((& $pt 0.20 0.50), (& $pt 0.20 0.29))
    $g.AddBezier((& $pt 0.20 0.29), (& $pt 0.30 0.29), (& $pt 0.40 0.25), (& $pt 0.50 0.17))
    $g.CloseFigure()
    return $g
}

function New-IconBitmap([int]$size) {
    $big = $size * $ss
    $bmp = New-Object System.Drawing.Bitmap $big, $big, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $m = $big * 0.04
    $tile = New-RoundedRect $m $m ($big - 2 * $m) ($big - 2 * $m) ($big * 0.23)
    $rect = New-Object System.Drawing.RectangleF 0, 0, $big, $big
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect,
        ([System.Drawing.ColorTranslator]::FromHtml('#22C55E')), ([System.Drawing.ColorTranslator]::FromHtml('#0EA5E9')), 45.0
    $g.FillPath($grad, $tile)

    $shield = New-Shield $big
    $g.FillPath([System.Drawing.Brushes]::White, $shield)

    $g.Dispose(); $grad.Dispose(); $tile.Dispose(); $shield.Dispose()

    $out = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $og = [System.Drawing.Graphics]::FromImage($out)
    $og.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $og.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $og.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $og.DrawImage($bmp, 0, 0, $size, $size)
    $og.Dispose(); $bmp.Dispose()
    return $out
}

$pngs = @()
foreach ($s in $sizes) {
    $b = New-IconBitmap $s
    $ms = New-Object System.IO.MemoryStream
    $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs += , @($s, $ms.ToArray())
    if ($s -eq 256) {
        New-Item -ItemType Directory -Force -Path (Split-Path $pngPath) | Out-Null
        $b.Save($pngPath, [System.Drawing.Imaging.ImageFormat]::Png)
        $b.Save((Join-Path $root 'src/ZapretGui.App/Assets/logo.png'), [System.Drawing.Imaging.ImageFormat]::Png)   # başlık logosu
    }
    $b.Dispose(); $ms.Dispose()
}

# ICO: ICONDIR + ICONDIRENTRY'ler + PNG verileri (256 px boyutu 0 olarak yazılır)
New-Item -ItemType Directory -Force -Path (Split-Path $icoPath) | Out-Null
$fs = [System.IO.File]::Create($icoPath)
$w = New-Object System.IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$pngs.Count)
$offset = 6 + 16 * $pngs.Count
foreach ($e in $pngs) {
    $dim = if ($e[0] -ge 256) { 0 } else { $e[0] }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$e[1].Length); $w.Write([uint32]$offset)
    $offset += $e[1].Length
}
foreach ($e in $pngs) { $w.Write([byte[]]$e[1]) }
$w.Dispose(); $fs.Dispose()

"{0} ({1} boyut, {2} bayt), {3}" -f $icoPath, $pngs.Count, (Get-Item $icoPath).Length, $pngPath
