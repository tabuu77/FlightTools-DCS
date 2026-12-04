param([string]$Out)
Add-Type -AssemblyName System.Drawing

# 1. A flat US flag at high resolution (proportions from the flag spec: 1.9:1, 13 stripes, canton 7 stripes x 0.76 wide)
$W = 1520; $H = 800
$flat = New-Object Drawing.Bitmap $W, $H
$g = [Drawing.Graphics]::FromImage($flat)
$g.SmoothingMode = 'AntiAlias'
$red = [Drawing.Color]::FromArgb(178, 34, 52); $blue = [Drawing.Color]::FromArgb(60, 59, 110)
$g.Clear([Drawing.Color]::White)
$sh = $H / 13
for ($i = 0; $i -lt 13; $i += 2) { $g.FillRectangle((New-Object Drawing.SolidBrush $red), 0, [float]($i * $sh), $W, [float]$sh) }
$cw = $W * 0.4; $ch = $sh * 7
$g.FillRectangle((New-Object Drawing.SolidBrush $blue), 0, 0, [float]$cw, [float]$ch)
function Star($g, $cx, $cy, $r) {
    $pts = @()
    for ($k = 0; $k -lt 10; $k++) {
        $rad = if ($k % 2 -eq 0) { $r } else { $r * 0.382 }
        $a = -[Math]::PI / 2 + $k * [Math]::PI / 5
        $pts += New-Object Drawing.PointF ([float]($cx + $rad * [Math]::Cos($a))), ([float]($cy + $rad * [Math]::Sin($a)))
    }
    $g.FillPolygon([Drawing.Brushes]::White, $pts)
}
# 50 stars: 9 rows alternating 6 and 5
$sx = $cw / 12; $sy = $ch / 10; $r = $sh * 0.616 / 2 * 1.0
for ($row = 0; $row -lt 9; $row++) {
    $odd = ($row % 2 -eq 0)
    $count = if ($odd) { 6 } else { 5 }
    for ($c = 0; $c -lt $count; $c++) {
        $col = if ($odd) { 1 + 2 * $c } else { 2 + 2 * $c }
        Star $g ($sx * $col) ($sy * ($row + 1)) $r
    }
}
$g.Dispose()

# 2. Wave it: shift each column up/down along a sine and shade the folds, on a square transparent canvas
$S = 1024
$wave = New-Object Drawing.Bitmap $S, $S
$fw = 980; $fh = [int]($fw / 1.9); $x0 = ($S - $fw) / 2; $y0 = ($S - $fh) / 2
$amp = 34
$gw = [Drawing.Graphics]::FromImage($wave)
$gw.InterpolationMode = 'HighQualityBicubic'; $gw.PixelOffsetMode = 'HighQuality'
for ($x = 0; $x -lt $fw; $x++) {
    $t = $x / $fw
    $phase = $t * 2.2 * [Math]::PI
    $dy = $amp * [Math]::Sin($phase) * (0.35 + 0.65 * $t)
    $srcX = [float]($x * $W / $fw)
    $dest = New-Object Drawing.RectangleF ([float]($x0 + $x)), ([float]($y0 + $dy)), 1.6, ([float]$fh)
    $src = New-Object Drawing.RectangleF $srcX, 0, ([float]($W / $fw)), $H
    $gw.DrawImage($flat, $dest, $src, 'Pixel')
    # light on the crests, shadow in the troughs
    $shade = [Math]::Cos($phase)
    $alpha = [int](60 * [Math]::Abs($shade))
    $c = if ($shade -gt 0) { [Drawing.Color]::FromArgb($alpha, 255, 255, 255) } else { [Drawing.Color]::FromArgb($alpha, 0, 0, 0) }
    $gw.FillRectangle((New-Object Drawing.SolidBrush $c), $dest)
}
$gw.Dispose()

# 2b. Flat F-16 silhouette seen from above, nose up, from the bottom of the icon to the top.
# Right half in metres (x from the centreline, y back from the nose; the jet is 15 m long), mirrored for the left.
$half = @(
    @(0, 0), @(0.18, 0.6), @(0.35, 1.4), @(0.48, 2.4), @(0.56, 3.4), @(0.6, 4.4),
    @(0.72, 5.4), @(0.95, 6.3), @(1.3, 7.0), @(1.6, 7.4),          # nose, canopy, LERX
    @(4.55, 10.6), @(4.75, 10.6), @(4.75, 12.0), @(4.5, 12.0),      # wing leading edge, tip missile rail
    @(1.35, 12.0), @(1.2, 12.4),                                    # trailing edge into the fuselage
    @(2.85, 14.0), @(2.85, 14.45), @(1.0, 14.55),                   # stabilator
    @(0.72, 14.55), @(0.58, 15.0), @(0, 15.0)                       # nozzle
)
$scale = 60.0                       # pixels per metre on the 1024 canvas: 900 px long
$top = ($S - 15 * $scale) / 2
$pts = New-Object 'System.Collections.Generic.List[Drawing.PointF]'
foreach ($p in $half) { $pts.Add((New-Object Drawing.PointF ([float]($S / 2 + $p[0] * $scale)), ([float]($top + $p[1] * $scale)))) }
for ($k = $half.Count - 2; $k -ge 1; $k--) { $p = $half[$k]; $pts.Add((New-Object Drawing.PointF ([float]($S / 2 - $p[0] * $scale)), ([float]($top + $p[1] * $scale)))) }
$path = New-Object Drawing.Drawing2D.GraphicsPath
$path.AddPolygon($pts.ToArray())
$gj = [Drawing.Graphics]::FromImage($wave)
$gj.SmoothingMode = 'AntiAlias'
$outline = New-Object Drawing.Pen ([Drawing.Color]::White), 22
$outline.LineJoin = 'Round'
$gj.DrawPath($outline, $path)
$gj.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(17, 17, 17))), $path)
$gj.Dispose()

# 3. Scale to each icon size and pack them as PNG frames in one .ico
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$frames = @()
foreach ($n in $sizes) {
    $bmp = New-Object Drawing.Bitmap $n, $n
    $gs = [Drawing.Graphics]::FromImage($bmp)
    $gs.InterpolationMode = 'HighQualityBicubic'; $gs.PixelOffsetMode = 'HighQuality'; $gs.SmoothingMode = 'AntiAlias'
    $gs.DrawImage($wave, 0, 0, $n, $n)
    $gs.Dispose()
    $ms = New-Object IO.MemoryStream
    $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png)
    $frames += , @($n, $ms.ToArray())
    if ($n -eq 256) { $bmp.Save([IO.Path]::ChangeExtension($Out, '.png'), [Drawing.Imaging.ImageFormat]::Png) }
    $bmp.Dispose()
}
$fs = [IO.File]::Create($Out); $bw = New-Object IO.BinaryWriter $fs
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$frames.Count)
$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) {
    $n = $f[0]; $data = $f[1]
    $bw.Write([byte]($n % 256)); $bw.Write([byte]($n % 256)); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$data.Length); $bw.Write([uint32]$offset)
    $offset += $data.Length
}
foreach ($f in $frames) { $bw.Write($f[1]) }
$bw.Close()
"wrote $Out"
