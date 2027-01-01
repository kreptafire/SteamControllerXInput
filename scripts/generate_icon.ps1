$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$assetsDir = Join-Path $root "assets"
New-Item -ItemType Directory -Force -Path $assetsDir | Out-Null
$outIco = Join-Path $assetsDir "app.ico"

function New-RoundedRectPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2.0
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function Render-MasterIcon([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.Clear([System.Drawing.Color]::Transparent)

    $s = $size / 512.0
    function Pt([float]$x, [float]$y) { New-Object System.Drawing.PointF(($x * $s), ($y * $s)) }

    # Badge background (rounded square)
    $pad = 22.0 * $s
    $bw = $size - 2.0 * $pad
    $badgePath = New-RoundedRectPath $pad $pad $bw $bw (106.0 * $s)
    $bgGrad = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF(0, $pad)),
        (New-Object System.Drawing.PointF(0.0, [float]($size - $pad))),
        [System.Drawing.Color]::FromArgb(255, 22, 31, 44),
        [System.Drawing.Color]::FromArgb(255, 13, 18, 26)
    )
    $g.FillPath($bgGrad, $badgePath)
    $bgGrad.Dispose()

    # Subtle radial glow behind center Guide ring
    $glowPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $glowPath.AddEllipse(136 * $s, 136 * $s, 240 * $s, 240 * $s)
    $glowBrush = New-Object System.Drawing.Drawing2D.PathGradientBrush($glowPath)
    $glowBrush.CenterColor = [System.Drawing.Color]::FromArgb(85, 34, 197, 94)
    $glowBrush.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 34, 197, 94))
    $g.FillPath($glowBrush, $glowPath)
    $glowBrush.Dispose()
    $glowPath.Dispose()

    # Accent rim border (emerald to cyan gradient)
    $rimBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF($pad, $pad)),
        (New-Object System.Drawing.PointF([float]($size - $pad), [float]($size - $pad))),
        [System.Drawing.Color]::FromArgb(220, 34, 197, 94),
        [System.Drawing.Color]::FromArgb(210, 56, 189, 248)
    )
    $rimPen = New-Object System.Drawing.Pen($rimBrush, 12.0 * $s)
    $g.DrawPath($rimPen, $badgePath)
    $rimPen.Dispose()
    $rimBrush.Dispose()
    $badgePath.Dispose()

    # Stylized Steam Controller silhouette
    $bodyPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $pts = @(
        (Pt 164 166),
        (Pt 348 166),
        (Pt 396 188),
        (Pt 424 250),
        (Pt 434 340),
        (Pt 406 376),
        (Pt 362 360),
        (Pt 320 304),
        (Pt 192 304),
        (Pt 150 360),
        (Pt 106 376),
        (Pt 78 340),
        (Pt 88 250),
        (Pt 116 188)
    )
    $bodyPath.AddClosedCurve($pts, 0.38)

    # Drop shadow under controller
    $shadowM = New-Object System.Drawing.Drawing2D.Matrix
    $shadowM.Translate(0, 12 * $s)
    $shadowPath = $bodyPath.Clone()
    $shadowPath.Transform($shadowM)
    $shadowBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(115, 0, 0, 0))
    $g.FillPath($shadowBrush, $shadowPath)
    $shadowBrush.Dispose()
    $shadowPath.Dispose()
    $shadowM.Dispose()

    # Controller body silver gradient
    $bodyGrad = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF(0, 156 * $s)),
        (New-Object System.Drawing.PointF(0, 382 * $s)),
        [System.Drawing.Color]::FromArgb(255, 240, 245, 250),
        [System.Drawing.Color]::FromArgb(255, 195, 206, 220)
    )
    $g.FillPath($bodyGrad, $bodyPath)
    $bodyGrad.Dispose()
    $bodyOutline = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(200, 120, 138, 158), 5.0 * $s)
    $g.DrawPath($bodyOutline, $bodyPath)
    $bodyOutline.Dispose()
    $bodyPath.Dispose()

    # Dual circular trackpads
    $padDark = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 27, 36, 50))
    $padRing = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 56, 189, 248), 5.5 * $s)
    $padInner = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(120, 148, 163, 184), 3.0 * $s)
    $crossPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(170, 148, 163, 184), 5.0 * $s)
    $crossPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $crossPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round

    # Left pad
    $lpx = 114 * $s; $lpy = 198 * $s; $pd = 86 * $s
    $g.FillEllipse($padDark, $lpx, $lpy, $pd, $pd)
    $g.DrawEllipse($padRing, $lpx, $lpy, $pd, $pd)
    $g.DrawEllipse($padInner, $lpx + 13 * $s, $lpy + 13 * $s, $pd - 26 * $s, $pd - 26 * $s)
    $lcx = $lpx + $pd / 2.0; $lcy = $lpy + $pd / 2.0
    $g.DrawLine($crossPen, $lcx - 19 * $s, $lcy, $lcx + 19 * $s, $lcy)
    $g.DrawLine($crossPen, $lcx, $lcy - 19 * $s, $lcx, $lcy + 19 * $s)

    # Right pad
    $rpx = 312 * $s; $rpy = 198 * $s
    $g.FillEllipse($padDark, $rpx, $rpy, $pd, $pd)
    $g.DrawEllipse($padRing, $rpx, $rpy, $pd, $pd)
    $g.DrawEllipse($padInner, $rpx + 13 * $s, $rpy + 13 * $s, $pd - 26 * $s, $pd - 26 * $s)
    $dotBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(200, 56, 189, 248))
    $g.FillEllipse($dotBrush, $rpx + $pd / 2.0 - 7 * $s, $rpy + $pd / 2.0 - 7 * $s, 14 * $s, 14 * $s)
    $dotBrush.Dispose()

    $crossPen.Dispose()
    $padInner.Dispose()
    $padRing.Dispose()
    $padDark.Dispose()

    # Center glowing emerald XInput guide ring
    $gcx = 256 * $s; $gcy = 228 * $s; $gr = 30 * $s
    $guideBg = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 16, 24, 34))
    $g.FillEllipse($guideBg, $gcx - $gr, $gcy - $gr, $gr * 2, $gr * 2)
    $guideBg.Dispose()

    $guideRing = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 34, 197, 94), 9.0 * $s)
    $g.DrawEllipse($guideRing, $gcx - $gr, $gcy - $gr, $gr * 2, $gr * 2)
    $guideRing.Dispose()

    # Subtle Xbox/XInput "X" inside the green ring
    $xPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 74, 222, 128), 7.5 * $s)
    $xPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $xPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $xo = 12.5 * $s
    $g.DrawLine($xPen, $gcx - $xo, $gcy - $xo, $gcx + $xo, $gcy + $xo)
    $g.DrawLine($xPen, $gcx + $xo, $gcy - $xo, $gcx - $xo, $gcy + $xo)
    $xPen.Dispose()

    # Subtle left stick dot below left pad
    $stickDark = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 36, 46, 62))
    $g.FillEllipse($stickDark, 188 * $s, 268 * $s, 30 * $s, 30 * $s)
    $stickCap = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 72, 86, 108))
    $g.FillEllipse($stickCap, 194 * $s, 274 * $s, 18 * $s, 18 * $s)
    $stickDark.Dispose()
    $stickCap.Dispose()

    # Subtle ABXY cluster dots below right pad
    $abxy = @(
        @{ dx = 309; dy = 272; c = [System.Drawing.Color]::FromArgb(255, 245, 190, 50) },  # Y
        @{ dx = 297; dy = 283; c = [System.Drawing.Color]::FromArgb(255, 56, 165, 240) },  # X
        @{ dx = 321; dy = 283; c = [System.Drawing.Color]::FromArgb(255, 235, 82, 82) },   # B
        @{ dx = 309; dy = 294; c = [System.Drawing.Color]::FromArgb(255, 52, 200, 106) }   # A
    )
    foreach ($b in $abxy) {
        $bb = New-Object System.Drawing.SolidBrush($b.c)
        $g.FillEllipse($bb, $b.dx * $s - 5 * $s, $b.dy * $s - 5 * $s, 10 * $s, 10 * $s)
        $bb.Dispose()
    }

    $g.Dispose()
    return $bmp
}

function Resize-Bitmap([System.Drawing.Bitmap]$src, [int]$size) {
    $dst = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($dst)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.DrawImage($src, 0, 0, $size, $size)
    $g.Dispose()
    return $dst
}

$master = Render-MasterIcon 512
$sizes = @(256, 128, 64, 48, 32, 24, 16)
$frames = @()
foreach ($sz in $sizes) {
    $resized = Resize-Bitmap $master $sz
    $ms = New-Object System.IO.MemoryStream
    $resized.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bytes = $ms.ToArray()
    $ms.Dispose()
    $resized.Dispose()
    $frames += [PSCustomObject]@{ Size = $sz; Bytes = $bytes }
}
$master.Dispose()

# Pack Vista+ PNG-in-ICO
$fs = New-Object System.IO.FileStream($outIco, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0) # reserved
$bw.Write([uint16]1) # type = ICO
$bw.Write([uint16]$frames.Count)

$offset = 6 + (16 * $frames.Count)
foreach ($f in $frames) {
    $dim = if ($f.Size -ge 256) { [byte]0 } else { [byte]$f.Size }
    $bw.Write($dim)              # width
    $bw.Write($dim)              # height
    $bw.Write([byte]0)           # colors
    $bw.Write([byte]0)           # reserved
    $bw.Write([uint16]1)         # planes
    $bw.Write([uint16]32)        # bpp
    $bw.Write([uint32]$f.Bytes.Length)
    $bw.Write([uint32]$offset)
    $offset += $f.Bytes.Length
}
foreach ($f in $frames) {
    $bw.Write($f.Bytes)
}
$bw.Dispose()
$fs.Dispose()

$ico = New-Object System.Drawing.Icon($outIco)
Write-Output ("ICON_OK={0} BYTES={1} FRAMES={2} DEFAULT_DIM={3}x{4}" -f $outIco, (Get-Item $outIco).Length, $frames.Count, $ico.Width, $ico.Height)
$ico.Dispose()
