<#
.SYNOPSIS
    Generates custom QuickFind application icons (appicon.png and multi-size icon.ico)
    in GitHub Dark visual style without external image assets.
#>
param(
    [string]$OutputDir = (Join-Path $PSScriptRoot '..\src\QuickFind.App\Assets')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.Drawing

function New-RoundedRectPath {
    param(
        [float]$X,
        [float]$Y,
        [float]$Width,
        [float]$Height,
        [float]$Radius
    )
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = [float]($Radius * 2.0)
    $path.AddArc($X, $Y, $d, $d, 180, 90)
    $path.AddArc([float]($X + $Width - $d), $Y, $d, $d, 270, 90)
    $path.AddArc([float]($X + $Width - $d), [float]($Y + $Height - $d), $d, $d, 0, 90)
    $path.AddArc($X, [float]($Y + $Height - $d), $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-QuickFindBitmap {
    param([int]$Size)

    $bmp = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $s = [float]$Size
    $pad = [float]([Math]::Max(1.0, $s * 0.045))
    $rectSize = [float]($s - ($pad * 2.0))
    $radius = [float]($s * 0.22)

    # GitHub Dark base gradient (#161b22 -> #0d1117)
    $pt1 = New-Object System.Drawing.PointF($pad, $pad)
    $pt2 = New-Object System.Drawing.PointF([float]($pad + $rectSize), [float]($pad + $rectSize))
    $cTop = [System.Drawing.Color]::FromArgb(255, 22, 27, 34)
    $cBot = [System.Drawing.Color]::FromArgb(255, 13, 17, 23)

    $bgPath = New-RoundedRectPath -X $pad -Y $pad -Width $rectSize -Height $rectSize -Radius $radius
    $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($pt1, $pt2, $cTop, $cBot)
    $g.FillPath($bgBrush, $bgPath)

    # Subtle blue ambient glow (#58a6ff)
    $glowPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $glowPath.AddEllipse($pad, $pad, [float]($rectSize * 0.85), [float]($rectSize * 0.85))
    $glowBrush = New-Object System.Drawing.Drawing2D.PathGradientBrush($glowPath)
    $glowBrush.CenterColor = [System.Drawing.Color]::FromArgb(52, 88, 166, 255)
    $glowBrush.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 88, 166, 255))
    $g.SetClip($bgPath)
    $g.FillPath($glowBrush, $glowPath)
    $g.ResetClip()

    # GitHub Dark border (#30363d)
    $borderWidth = [float]([Math]::Max(1.0, $s * 0.032))
    $borderPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 48, 54, 61), $borderWidth)
    $g.DrawPath($borderPen, $bgPath)

    # Magnifying glass lens (#58a6ff)
    $cx = [float]($s * 0.44)
    $cy = [float]($s * 0.44)
    $r = [float]($s * 0.23)
    $stroke = [float]([Math]::Max(1.5, $s * 0.08))

    $bluePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 88, 166, 255), $stroke)
    $bluePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $bluePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $bluePen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round

    $handlePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 47, 129, 247), [float]($stroke * 1.15))
    $handlePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $handlePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round

    # Handle
    $hx1 = [float]($cx + ($r * 0.72))
    $hy1 = [float]($cy + ($r * 0.72))
    $hx2 = [float]($s * 0.77)
    $hy2 = [float]($s * 0.77)
    $g.DrawLine($handlePen, $hx1, $hy1, $hx2, $hy2)

    # Inner dark lens fill (#010409)
    $lensFill = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(220, 1, 4, 9))
    $g.FillEllipse($lensFill, [float]($cx - $r), [float]($cy - $r), [float]($r * 2.0), [float]($r * 2.0))

    # Lens ring
    $g.DrawEllipse($bluePen, [float]($cx - $r), [float]($cy - $r), [float]($r * 2.0), [float]($r * 2.0))

    # Speed spark / index bolt inside lens (#3fb950)
    if ($Size -ge 24) {
        $boltPts = @(
            (New-Object System.Drawing.PointF([float]($cx + $r * 0.06), [float]($cy - $r * 0.56))),
            (New-Object System.Drawing.PointF([float]($cx - $r * 0.34), [float]($cy + $r * 0.06))),
            (New-Object System.Drawing.PointF([float]($cx - $r * 0.02), [float]($cy + $r * 0.06))),
            (New-Object System.Drawing.PointF([float]($cx - $r * 0.12), [float]($cy + $r * 0.56))),
            (New-Object System.Drawing.PointF([float]($cx + $r * 0.36), [float]($cy - $r * 0.08))),
            (New-Object System.Drawing.PointF([float]($cx + $r * 0.04), [float]($cy - $r * 0.08)))
        )
        $boltBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 63, 185, 80))
        $g.FillPolygon($boltBrush, $boltPts)
        $boltBrush.Dispose()
    }

    # Accent dot badge (#e3b341)
    $dotR = [float]([Math]::Max(1.6, $s * 0.068))
    $dotCx = [float]($s * 0.77)
    $dotCy = [float]($s * 0.25)
    $dotBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 227, 179, 65))
    $g.FillEllipse($dotBrush, [float]($dotCx - $dotR), [float]($dotCy - $dotR), [float]($dotR * 2.0), [float]($dotR * 2.0))

    $dotBrush.Dispose()
    $lensFill.Dispose()
    $handlePen.Dispose()
    $bluePen.Dispose()
    $borderPen.Dispose()
    $glowBrush.Dispose()
    $glowPath.Dispose()
    $bgBrush.Dispose()
    $bgPath.Dispose()
    $g.Dispose()

    return $bmp
}

function Write-MultiSizeIco {
    param(
        [string]$IcoPath,
        [int[]]$Sizes
    )

    $pngBuffers = New-Object System.Collections.ArrayList
    foreach ($sz in $Sizes) {
        $bmp = New-QuickFindBitmap -Size $sz
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        [void]$pngBuffers.Add(@($sz, $ms.ToArray()))
        $ms.Dispose()
        $bmp.Dispose()
    }

    $fs = [System.IO.File]::Open($IcoPath, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write)
    $bw = New-Object System.IO.BinaryWriter($fs)

    $bw.Write([UInt16]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]$pngBuffers.Count)

    $offset = 6 + (16 * $pngBuffers.Count)
    foreach ($entry in $pngBuffers) {
        $sz = [int]$entry[0]
        $bytes = [byte[]]$entry[1]
        $dim = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
        $bw.Write($dim)
        $bw.Write($dim)
        $bw.Write([byte]0)
        $bw.Write([byte]0)
        $bw.Write([UInt16]1)
        $bw.Write([UInt16]32)
        $bw.Write([UInt32]$bytes.Length)
        $bw.Write([UInt32]$offset)
        $offset += $bytes.Length
    }

    foreach ($entry in $pngBuffers) {
        $bytes = [byte[]]$entry[1]
        $bw.Write($bytes)
    }

    $bw.Flush()
    $bw.Dispose()
    $fs.Dispose()
}

if (-not (Test-Path $OutputDir)) {
    New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
}

$resolvedOut = (Resolve-Path $OutputDir).Path
$pngPath = Join-Path $resolvedOut 'appicon.png'
$icoPath = Join-Path $resolvedOut 'icon.ico'

$mainBmp = New-QuickFindBitmap -Size 256
$mainBmp.Save($pngPath, [System.Drawing.Imaging.ImageFormat]::Png)
$mainBmp.Dispose()

Write-MultiSizeIco -IcoPath $icoPath -Sizes @(16, 24, 32, 48, 64, 128, 256)

Write-Host "Generated PNG: $pngPath"
Write-Host "Generated ICO: $icoPath"
