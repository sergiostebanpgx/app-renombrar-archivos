# Genera src/RenombradorMasivo.App/Resources/app.ico (varios tamaños, PNG embebido).
# Uso: pwsh tools/make-icon.ps1
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$out = Join-Path $PSScriptRoot '..\src\RenombradorMasivo.App\Resources\app.ico'
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256

function New-RoundRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure(); return $p
}

$pngs = foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $k = $s / 256.0
    # Fondo oscuro redondeado (#101012 con leve degradado, como el vidrio del sistema)
    $bg = New-RoundRect (8 * $k) (8 * $k) (240 * $k) (240 * $k) (52 * $k)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.PointF 0, 0), (New-Object System.Drawing.PointF $s, $s), [System.Drawing.Color]::FromArgb(44, 44, 50), [System.Drawing.Color]::FromArgb(16, 16, 18))
    $g.FillPath($brush, $bg)
    $g.DrawPath((New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(70, 255, 255, 255)), ([float][Math]::Max(1, 3 * $k))), $bg)
    # Documento blanco con esquina doblada
    $doc = New-Object System.Drawing.Drawing2D.GraphicsPath
    $doc.AddLines([System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF (58 * $k), (44 * $k)), (New-Object System.Drawing.PointF (140 * $k), (44 * $k)),
        (New-Object System.Drawing.PointF (184 * $k), (88 * $k)), (New-Object System.Drawing.PointF (184 * $k), (212 * $k)),
        (New-Object System.Drawing.PointF (58 * $k), (212 * $k))))
    $doc.CloseFigure()
    $g.FillPath([System.Drawing.Brushes]::White, $doc)
    $fold = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(170, 170, 176))
    $g.FillPolygon($fold, [System.Drawing.PointF[]]@((New-Object System.Drawing.PointF (140 * $k), (44 * $k)), (New-Object System.Drawing.PointF (184 * $k), (88 * $k)), (New-Object System.Drawing.PointF (140 * $k), (88 * $k))))
    if ($s -ge 32) {
        $line = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(150, 150, 156))
        foreach ($yy in 112, 140, 168) { $g.FillRectangle($line, [float](80 * $k), [float]($yy * $k), [float](82 * $k), [float]([Math]::Max(1, 12 * $k))) }
    }
    # Insignia blanca con flecha oscura (renombrar)
    $g.FillEllipse((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(16, 16, 18))), [float](128 * $k), [float](128 * $k), [float](120 * $k), [float](120 * $k))
    $g.FillEllipse((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)), [float](136 * $k), [float](136 * $k), [float](104 * $k), [float](104 * $k))
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(16, 16, 18)), ([float][Math]::Max(1.5, 16 * $k))
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'; $pen.LineJoin = 'Round'
    $g.DrawLine($pen, [float](160 * $k), [float](188 * $k), [float](214 * $k), [float](188 * $k))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((New-Object System.Drawing.PointF (192 * $k), (166 * $k)), (New-Object System.Drawing.PointF (214 * $k), (188 * $k)), (New-Object System.Drawing.PointF (192 * $k), (210 * $k))))
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    , $ms.ToArray()
}

$fs = [System.IO.File]::Create($out)
$w = New-Object System.IO.BinaryWriter $fs
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $b = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$b); $w.Write([byte]$b); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([UInt16]1); $w.Write([UInt16]32); $w.Write([UInt32]$pngs[$i].Length); $w.Write([UInt32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $w.Write($p) }
$w.Dispose()
Write-Host "Icono generado: $out"
