# Draws the app icon (NetworkShow\app.ico) in the widget's crimson style: a dark tile with the
# widget's cut corners, a neon frame, "IP" with a colour-split ghost and a yellow accent bar.
#   .\tools\make-icon.ps1
# Each size is drawn separately (not scaled down from 256) so small icons stay sharp; the ICO
# holds PNG images, which Windows Vista and later read.
param(
    [string]$OutFile = (Join-Path $PSScriptRoot '..\NetworkShow\app.ico'),
    [string]$PreviewFile
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$background = [System.Drawing.Color]::FromArgb(7, 8, 15)
$grid = [System.Drawing.Color]::FromArgb(22, 26, 44)
$primary = [System.Drawing.ColorTranslator]::FromHtml('#cf2b2b')
$secondary = [System.Drawing.ColorTranslator]::FromHtml('#7b369e')
$accent = [System.Drawing.ColorTranslator]::FromHtml('#fcea51')
$text = [System.Drawing.Color]::FromArgb(255, 243, 235)

$families = (New-Object System.Drawing.Text.InstalledFontCollection).Families | ForEach-Object { $_.Name }
$font = @('Bahnschrift SemiBold Condensed', 'Bahnschrift', 'Segoe UI') | Where-Object { $families -contains $_ } | Select-Object -First 1

function New-IconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.TextRenderingHint = 'AntiAliasGridFit'
    $g.Clear([System.Drawing.Color]::Transparent)

    $s = $size / 32.0                      # design units: a 32x32 grid
    $cut = [math]::Max(2, 6 * $s)
    $pts = [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF $cut, 0),
        (New-Object System.Drawing.PointF $size, 0),
        (New-Object System.Drawing.PointF $size, ($size - $cut)),
        (New-Object System.Drawing.PointF ($size - $cut), $size),
        (New-Object System.Drawing.PointF 0, $size),
        (New-Object System.Drawing.PointF 0, $cut))
    $tile = New-Object System.Drawing.Drawing2D.GraphicsPath
    $tile.AddPolygon($pts)

    $brush = New-Object System.Drawing.SolidBrush $background
    $g.FillPath($brush, $tile); $brush.Dispose()

    # Faint grid on larger sizes only; it turns to noise below 48 px.
    if ($size -ge 48) {
        $g.SetClip($tile)
        $pen = New-Object System.Drawing.Pen $grid, ([math]::Max(1, $size / 128))
        $step = $size / 8
        for ($i = 1; $i -lt 8; $i++) {
            $g.DrawLine($pen, $i * $step, 0, $i * $step, $size)
            $g.DrawLine($pen, 0, $i * $step, $size, $i * $step)
        }
        $pen.Dispose(); $g.ResetClip()
    }

    # Neon frame, inset by half its width so it isn't clipped.
    $w = [math]::Max(1, 1.5 * $s)
    $h = $w / 2
    $frame = New-Object System.Drawing.Drawing2D.GraphicsPath
    $frame.AddPolygon([System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF ($cut + $h * 0.4), $h),
        (New-Object System.Drawing.PointF ($size - $h), $h),
        (New-Object System.Drawing.PointF ($size - $h), ($size - $cut - $h * 0.4)),
        (New-Object System.Drawing.PointF ($size - $cut - $h * 0.4), ($size - $h)),
        (New-Object System.Drawing.PointF $h, ($size - $h)),
        (New-Object System.Drawing.PointF $h, ($cut + $h * 0.4))))
    $pen = New-Object System.Drawing.Pen $primary, $w
    $g.DrawPath($pen, $frame); $pen.Dispose()

    # Thick accent on the top-left cut, like the widget.
    if ($size -ge 24) {
        $pen = New-Object System.Drawing.Pen $primary, ([math]::Max(2, 3 * $s))
        $g.DrawLine($pen, 0, $cut + 2 * $s, $cut + 2 * $s, 0); $pen.Dispose()
    }

    # "IP": purple ghost left, red ghost right, light text on top.
    $f = New-Object System.Drawing.Font $font, ([float](18 * $s)), ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
    $fmt = New-Object System.Drawing.StringFormat
    $fmt.Alignment = 'Center'; $fmt.LineAlignment = 'Center'
    $box = New-Object System.Drawing.RectangleF 0, (1.2 * $s), $size, ($size - 2 * $s)
    $o = [math]::Max(1, 1.1 * $s)
    $b1 = New-Object System.Drawing.SolidBrush $secondary
    $b2 = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(200, $primary))
    $b3 = New-Object System.Drawing.SolidBrush $text
    $g.DrawString('IP', $f, $b1, (New-Object System.Drawing.RectangleF ($box.X - $o), $box.Y, $box.Width, $box.Height), $fmt)
    $g.DrawString('IP', $f, $b2, (New-Object System.Drawing.RectangleF ($box.X + $o), $box.Y, $box.Width, $box.Height), $fmt)
    $g.DrawString('IP', $f, $b3, $box, $fmt)
    $b1.Dispose(); $b2.Dispose(); $b3.Dispose(); $f.Dispose()

    # Yellow bar bottom-left and purple bar top-right.
    $bar = New-Object System.Drawing.SolidBrush $accent
    $g.FillRectangle($bar, 3 * $s, $size - 4.5 * $s, 11 * $s, [math]::Max(1, 2 * $s)); $bar.Dispose()
    if ($size -ge 32) {
        $bar = New-Object System.Drawing.SolidBrush $secondary
        $g.FillRectangle($bar, $size - 14 * $s, 2.5 * $s, 9 * $s, [math]::Max(1, 1.5 * $s)); $bar.Dispose()
    }

    $g.Dispose()
    return $bmp
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = foreach ($size in $sizes) {
    $bmp = New-IconBitmap $size
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    , $ms.ToArray()
}

# ICO: 6-byte header, a 16-byte entry per image, then the PNG data.
$out = New-Object System.IO.MemoryStream
$wr = New-Object System.IO.BinaryWriter $out
$wr.Write([uint16]0); $wr.Write([uint16]1); $wr.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $wr.Write([byte]$dim); $wr.Write([byte]$dim); $wr.Write([byte]0); $wr.Write([byte]0)
    $wr.Write([uint16]1); $wr.Write([uint16]32)
    $wr.Write([uint32]$images[$i].Length); $wr.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $wr.Write($img) }
$wr.Flush()
$full = [System.IO.Path]::GetFullPath($OutFile)
[System.IO.File]::WriteAllBytes($full, $out.ToArray())
"Wrote $full ($($sizes -join ', ') px)"

# Optional preview: every size side by side on a light and a dark strip.
if ($PreviewFile) {
    $width = [int](($sizes | Measure-Object -Sum).Sum + 12 * ($sizes.Count + 1))
    $sheet = New-Object System.Drawing.Bitmap $width, 560
    $g = [System.Drawing.Graphics]::FromImage($sheet)
    $g.Clear([System.Drawing.Color]::FromArgb(243, 243, 243))
    $dark = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(32, 32, 32))
    $g.FillRectangle($dark, 0, 280, $width, 280); $dark.Dispose()
    foreach ($y in 12, 292) {
        $x = 12
        foreach ($size in $sizes) {
            $bmp = New-IconBitmap $size; $g.DrawImageUnscaled($bmp, $x, $y); $bmp.Dispose()
            $x += $size + 12
        }
    }
    $g.Dispose(); $sheet.Save($PreviewFile); $sheet.Dispose()
    "Preview $PreviewFile"
}
