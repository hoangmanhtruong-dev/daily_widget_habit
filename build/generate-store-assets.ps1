# Tạo bộ Logo gói MSIX & Store Assets chuẩn HabitGrid 6.0 ("Graphite Teal Bento"):
# Nền squircle Graphite (#1E2D47 -> #141E35) viền kính sáng Teal (#94F5D3), lưới 3x3 chuyển sắc Mint->Teal (#94F5D3 -> #2DD4BF).
Add-Type -AssemblyName System.Drawing

$ErrorActionPreference = "Stop"
$outputDir = Join-Path $PSScriptRoot "..\src\HabitGrid.Package\Images"
New-Item -ItemType Directory -Force -Path $outputDir | Out-Null

function New-RoundedRectPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = [Math]::Min([Math]::Min($w, $h), $r * 2)
    if ($d -le 0.5) {
        $path.AddRectangle([System.Drawing.RectangleF]::new($x, $y, $w, $h))
        return $path
    }
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function Draw-HabitGridMark([System.Drawing.Graphics]$g, [float]$cx, [float]$cy, [float]$side, [bool]$drawCardBack = $true) {
    $x = $cx - $side / 2
    $y = $cy - $side / 2

    if ($drawCardBack) {
        $squircle = New-RoundedRectPath $x $y $side $side ($side * 0.24)
        $bgRect = [System.Drawing.RectangleF]::new($x, $y, $side, $side)
        $bgGrad = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            $bgRect,
            [System.Drawing.Color]::FromArgb(255, 38, 55, 83),   # #263753
            [System.Drawing.Color]::FromArgb(255, 15, 23, 42),   # #0F172A
            45.0)
        $g.FillPath($bgGrad, $squircle)

        # Top-edge Teal glass rim
        $rimW = [Math]::Max(1.0, $side * 0.024)
        $rimGrad = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            $bgRect,
            [System.Drawing.Color]::FromArgb(145, 148, 245, 211), # #9194F5D3
            [System.Drawing.Color]::FromArgb(45, 255, 255, 255),
            45.0)
        $rimPen = New-Object System.Drawing.Pen($rimGrad, $rimW)
        $g.DrawPath($rimPen, $squircle)
        $rimPen.Dispose()
        $rimGrad.Dispose()
        $bgGrad.Dispose()
        $squircle.Dispose()
    }

    # Lưới 3x3: đường chéo Streak (#94F5D3 -> #2DD4BF) + các ô mờ Slate (#354666)
    $grid = $side * 0.58
    $gap = $grid * 0.10
    $cell = ($grid - 2 * $gap) / 3
    $gx = $x + ($side - $grid) / 2
    $gy = $y + ($side - $grid) / 2
    $cr = $cell * 0.28

    $offBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(145, 53, 70, 102)) # #91354666
    $offRimPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(42, 255, 255, 255), [Math]::Max(0.75, $cell * 0.05))
    $glowBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(55, 148, 245, 211))

    for ($r = 0; $r -lt 3; $r++) {
        for ($c = 0; $c -lt 3; $c++) {
            $cellX = $gx + $c * ($cell + $gap)
            $cellY = $gy + $r * ($cell + $gap)
            $isOn = (($r -eq 0 -and $c -eq 0) -or ($r -eq 1 -and $c -eq 1) -or ($r -eq 2 -and $c -eq 2))
            $p = New-RoundedRectPath $cellX $cellY $cell $cell $cr

            if ($isOn) {
                $pad = $cell * 0.12
                $gp = New-RoundedRectPath ($cellX - $pad) ($cellY - $pad) ($cell + $pad * 2) ($cell + $pad * 2) ($cr + $pad)
                $g.FillPath($glowBrush, $gp)
                $gp.Dispose()

                $cRect = [System.Drawing.RectangleF]::new($cellX, $cellY, $cell, $cell)
                $onGrad = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
                    $cRect,
                    [System.Drawing.Color]::FromArgb(255, 148, 245, 211), # #94F5D3
                    [System.Drawing.Color]::FromArgb(255, 45, 212, 191),  # #2DD4BF
                    45.0)
                $g.FillPath($onGrad, $p)
                $onGrad.Dispose()
            } else {
                $g.FillPath($offBrush, $p)
                if ($cell -ge 10) {
                    $g.DrawPath($offRimPen, $p)
                }
            }
            $p.Dispose()
        }
    }

    $glowBrush.Dispose()
    $offRimPen.Dispose()
    $offBrush.Dispose()
}

function New-LogoBitmap([int]$Width, [int]$Height, [float]$Scale = 0.86) {
    $bmp = New-Object System.Drawing.Bitmap($Width, $Height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.Clear([System.Drawing.Color]::Transparent)

    $side = [Math]::Min($Width, $Height) * $Scale
    Draw-HabitGridMark $g ($Width / 2.0) ($Height / 2.0) $side $true
    $g.Dispose()
    return $bmp
}

function New-Logo([int]$Width, [int]$Height, [string]$FileName, [float]$Scale = 0.86) {
    $bmp = New-LogoBitmap $Width $Height $Scale
    $dest = Join-Path $outputDir $FileName
    $bmp.Save($dest, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    Write-Host "Created: $FileName ($Width x $Height)"
}

function New-MultiSizeIco([string]$FileName, [int[]]$Sizes = @(16, 24, 32, 48, 64, 256)) {
    $dest = Join-Path $outputDir $FileName
    $pngBlobs = New-Object System.Collections.Generic.List[byte[]]

    foreach ($sz in $Sizes) {
        $bmp = New-LogoBitmap $sz $sz 0.96
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
        $pngBlobs.Add($ms.ToArray())
        $ms.Dispose()
    }

    $fs = [System.IO.File]::Create($dest)
    $bw = New-Object System.IO.BinaryWriter($fs)
    try {
        # ICONDIR header: Reserved(0), Type(1 = ICO), Count
        $bw.Write([uint16]0)
        $bw.Write([uint16]1)
        $bw.Write([uint16]$Sizes.Count)

        $offset = 6 + 16 * $Sizes.Count
        for ($i = 0; $i -lt $Sizes.Count; $i++) {
            $sz = $Sizes[$i]
            $blob = $pngBlobs[$i]
            [byte]$dimByte = if ($sz -ge 256) { 0 } else { [byte]$sz }
            $bw.Write($dimByte)            # bWidth
            $bw.Write($dimByte)            # bHeight
            $bw.Write([byte]0)             # bColorCount
            $bw.Write([byte]0)             # bReserved
            $bw.Write([uint16]1)           # wPlanes
            $bw.Write([uint16]32)          # wBitCount
            $bw.Write([uint32]$blob.Length)# dwBytesInRes
            $bw.Write([uint32]$offset)     # dwImageOffset
            $offset += $blob.Length
        }

        foreach ($blob in $pngBlobs) {
            $bw.Write($blob)
        }
    }
    finally {
        $bw.Dispose()
        $fs.Dispose()
    }
    Write-Host "Created: $FileName ($($Sizes -join ',') px)"
}

function New-StorePoster([string]$FileName) {
    $W = 720; $H = 1080
    $bmp = New-Object System.Drawing.Bitmap($W, $H, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit

    # Deep Graphite background
    $bgRect = [System.Drawing.RectangleF]::new(0, 0, $W, $H)
    $bgGrad = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $bgRect,
        [System.Drawing.Color]::FromArgb(255, 20, 30, 53),   # #141E35
        [System.Drawing.Color]::FromArgb(255, 11, 19, 36),   # #0B1324
        90.0)
    $g.FillRectangle($bgGrad, $bgRect)
    $bgGrad.Dispose()

    # Soft Teal ambient aura behind hero icon
    $auraPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $auraPath.AddEllipse(80, 120, 560, 560)
    $pgb = New-Object System.Drawing.Drawing2D.PathGradientBrush($auraPath)
    $pgb.CenterColor = [System.Drawing.Color]::FromArgb(56, 45, 212, 191)
    $pgb.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 20, 30, 53))
    $g.FillPath($pgb, $auraPath)
    $pgb.Dispose()
    $auraPath.Dispose()

    # Center Graphite Teal Icon
    Draw-HabitGridMark $g ($W / 2.0) 355 248 $true

    # "STUDIO 6.0" pill badge
    $pillW = 152; $pillH = 34; $pillX = ($W - $pillW) / 2; $pillY = 532
    $pillPath = New-RoundedRectPath $pillX $pillY $pillW $pillH 17
    $pillBg = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(40, 148, 245, 211))
    $pillPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(110, 148, 245, 211), 1.5)
    $g.FillPath($pillBg, $pillPath)
    $g.DrawPath($pillPen, $pillPath)
    $pillBg.Dispose(); $pillPen.Dispose(); $pillPath.Dispose()

    $sf = New-Object System.Drawing.StringFormat
    $sf.Alignment = [System.Drawing.StringAlignment]::Center
    $sf.LineAlignment = [System.Drawing.StringAlignment]::Center

    $fPill = New-Object System.Drawing.Font("Segoe UI", 12, [System.Drawing.FontStyle]::Bold)
    $tealBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 148, 245, 211))
    $g.DrawString("STUDIO 6.0", $fPill, $tealBrush, [System.Drawing.RectangleF]::new($pillX, $pillY, $pillW, $pillH), $sf)

    # Wordmark
    $fTitle = New-Object System.Drawing.Font("Segoe UI", 54, [System.Drawing.FontStyle]::Bold)
    $whiteBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 244, 247, 251))
    $g.DrawString("HabitGrid", $fTitle, $whiteBrush, [System.Drawing.RectangleF]::new(40, 588, $W - 80, 92), $sf)

    # Tagline
    $fSub = New-Object System.Drawing.Font("Segoe UI", 21, [System.Drawing.FontStyle]::Regular)
    $secBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 184, 199, 224))
    $g.DrawString("Build lasting habits, time-block`nyour day & stay in deep focus.", $fSub, $secBrush, [System.Drawing.RectangleF]::new(60, 692, $W - 120, 95), $sf)

    # 3 subtle footer bento chips
    $chips = @("Local-First", "Dynamic Island", "Win11 Native")
    $cw = 178; $ch = 44; $cgap = 16
    $totalW = $chips.Count * $cw + ($chips.Count - 1) * $cgap
    $startX = ($W - $totalW) / 2
    $fChip = New-Object System.Drawing.Font("Segoe UI", 13, [System.Drawing.FontStyle]::Bold)
    $chipFill = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(230, 38, 55, 83))
    $chipRim = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(45, 255, 255, 255), 1.2)
    for ($i = 0; $i -lt $chips.Count; $i++) {
        $cx = $startX + $i * ($cw + $cgap)
        $cp = New-RoundedRectPath $cx 842 $cw $ch 14
        $g.FillPath($chipFill, $cp)
        $g.DrawPath($chipRim, $cp)
        $g.DrawString($chips[$i], $fChip, $whiteBrush, [System.Drawing.RectangleF]::new($cx, 842, $cw, $ch), $sf)
        $cp.Dispose()
    }

    $fFooter = New-Object System.Drawing.Font("Segoe UI", 13, [System.Drawing.FontStyle]::Regular)
    $mutedBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 144, 162, 189))
    $g.DrawString("MTD Studio  ·  Free with Pro Studio", $fFooter, $mutedBrush, [System.Drawing.RectangleF]::new(40, 960, $W - 80, 40), $sf)

    $fPill.Dispose(); $fTitle.Dispose(); $fSub.Dispose(); $fChip.Dispose(); $fFooter.Dispose()
    $tealBrush.Dispose(); $whiteBrush.Dispose(); $secBrush.Dispose(); $mutedBrush.Dispose()
    $chipFill.Dispose(); $chipRim.Dispose(); $sf.Dispose()

    $g.Dispose()
    $dest = Join-Path $outputDir $FileName
    $bmp.Save($dest, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    Write-Host "Created: $FileName (720 x 1080)"
}

# MSIX Shell Icons & Splash (default scale-100 + HiDPI scales + Windows 11 Search/Taskbar unplated targets)
New-Logo -Width 50 -Height 50 -FileName "StoreLogo.png" -Scale 0.88
New-Logo -Width 44 -Height 44 -FileName "Square44x44Logo.png" -Scale 0.90
New-Logo -Width 150 -Height 150 -FileName "Square150x150Logo.png" -Scale 0.82
New-Logo -Width 310 -Height 150 -FileName "Wide310x150Logo.png" -Scale 0.78
New-Logo -Width 310 -Height 310 -FileName "Square310x310Logo.png" -Scale 0.78
New-Logo -Width 620 -Height 300 -FileName "SplashScreen.png" -Scale 0.68

foreach ($scale in @(125, 150, 200)) {
    $factor = $scale / 100.0
    New-Logo -Width ([int](50 * $factor))  -Height ([int](50 * $factor))  -FileName "StoreLogo.scale-$scale.png" -Scale 0.88
    New-Logo -Width ([int](44 * $factor))  -Height ([int](44 * $factor))  -FileName "Square44x44Logo.scale-$scale.png" -Scale 0.90
    New-Logo -Width ([int](150 * $factor)) -Height ([int](150 * $factor)) -FileName "Square150x150Logo.scale-$scale.png" -Scale 0.82
    New-Logo -Width ([int](310 * $factor)) -Height ([int](150 * $factor)) -FileName "Wide310x150Logo.scale-$scale.png" -Scale 0.78
    New-Logo -Width ([int](310 * $factor)) -Height ([int](310 * $factor)) -FileName "Square310x310Logo.scale-$scale.png" -Scale 0.78
    New-Logo -Width ([int](620 * $factor)) -Height ([int](300 * $factor)) -FileName "SplashScreen.scale-$scale.png" -Scale 0.68
}

foreach ($sz in @(16, 24, 32, 48, 256)) {
    New-Logo -Width $sz -Height $sz -FileName "Square44x44Logo.targetsize-$sz.png" -Scale 0.90
    New-Logo -Width $sz -Height $sz -FileName "Square44x44Logo.altform-unplated_targetsize-$sz.png" -Scale 0.94
    New-Logo -Width $sz -Height $sz -FileName "Square44x44Logo.altform-lightunplated_targetsize-$sz.png" -Scale 0.94
}

# Multi-size EXE / Taskbar / System Tray ICO
New-MultiSizeIco -FileName "HabitGrid.ico"

# Partner Center Store Logos & Poster Art
New-Logo -Width 1080 -Height 1080 -FileName "StoreListing-1080x1080.png" -Scale 0.88
New-Logo -Width 300 -Height 300 -FileName "StoreListing-300x300.png" -Scale 0.88
New-StorePoster -FileName "StoreListing-poster-720x1080.png"
