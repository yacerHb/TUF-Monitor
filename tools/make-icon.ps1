param(
    [string]$OutputPath = (Join-Path $PSScriptRoot "..\src\TufMonitor.App\Assets\tuf-monitor.ico")
)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$pngBytes = New-Object System.Collections.Generic.List[byte[]]

function New-RoundedRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

foreach ($size in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = [single]($size / 256.0)
    $bg = New-RoundedRect (10 * $s) (10 * $s) (236 * $s) (236 * $s) (54 * $s)
    $rect = New-Object System.Drawing.RectangleF(0, 0, $size, $size)
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, [System.Drawing.Color]::FromArgb(255, 22, 36, 49), [System.Drawing.Color]::FromArgb(255, 9, 15, 22), 55.0)
    $g.FillPath($grad, $bg)
    $borderPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(90, 34, 211, 238), [single](3.0 * $s))
    $g.DrawPath($borderPen, $bg)

    # Courbe de surveillance montante
    $pts = @(
        (New-Object System.Drawing.PointF((44 * $s), (170 * $s))),
        (New-Object System.Drawing.PointF((92 * $s), (118 * $s))),
        (New-Object System.Drawing.PointF((128 * $s), (146 * $s))),
        (New-Object System.Drawing.PointF((176 * $s), (82 * $s))),
        (New-Object System.Drawing.PointF((212 * $s), (102 * $s)))
    )
    $area = New-Object System.Drawing.Drawing2D.GraphicsPath
    $area.AddLines([System.Drawing.PointF[]]$pts)
    $area.AddLine($pts[4], (New-Object System.Drawing.PointF((212 * $s), (188 * $s))))
    $area.AddLine((New-Object System.Drawing.PointF((212 * $s), (188 * $s))), (New-Object System.Drawing.PointF((44 * $s), (188 * $s))))
    $area.CloseFigure()
    $areaBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.RectangleF(0, (60 * $s), 1, (140 * $s))), [System.Drawing.Color]::FromArgb(90, 34, 211, 238), [System.Drawing.Color]::FromArgb(0, 34, 211, 238), 90.0)
    $g.FillPath($areaBrush, $area)

    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 34, 211, 238), [single](15.0 * $s))
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $g.DrawLines($pen, [System.Drawing.PointF[]]$pts)
    $dotBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 52, 211, 153))
    $g.FillEllipse($dotBrush, (196 * $s), (82 * $s), (32 * $s), (32 * $s))
    $innerBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 6, 33, 42))
    $g.FillEllipse($innerBrush, (205 * $s), (91 * $s), (14 * $s), (14 * $s))

    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngBytes.Add($ms.ToArray())
    $ms.Dispose()
    $bmp.Dispose()
}

$outDir = Split-Path -Parent $OutputPath
if (-not (Test-Path $outDir)) { New-Item -ItemType Directory -Path $outDir -Force | Out-Null }
$fs = [System.IO.File]::Create($OutputPath)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0)
$bw.Write([uint16]1)
$bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $size = $sizes[$i]
    $bytes = $pngBytes[$i]
    $dim = if ($size -ge 256) { 0 } else { $size }
    $bw.Write([byte]$dim)
    $bw.Write([byte]$dim)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]$bytes.Length)
    $bw.Write([uint32]$offset)
    $offset += $bytes.Length
}
foreach ($bytes in $pngBytes) { $bw.Write($bytes) }
$bw.Flush()
$bw.Dispose()
$fs.Dispose()
Write-Output ("Icône générée : " + (Resolve-Path $OutputPath) + " (" + (Get-Item $OutputPath).Length + " octets)")
