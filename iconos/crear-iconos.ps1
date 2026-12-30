# Dibuja los iconos de Asomate (naranja, ver camaras) y de Asomate Webcam (azul, ser la camara).
# Uso: powershell -ExecutionPolicy Bypass -File iconos\crear-iconos.ps1
# El de Android es el mismo dibujo, en android\app\src\main\res\drawable\ic_launcher_character.xml.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
Add-Type -AssemblyName System.Drawing

function Get-Color([string]$hex) { [Drawing.ColorTranslator]::FromHtml($hex) }

# Rectangulo de esquinas redondas. Todas las medidas van sobre un cuadro de 96.
function New-Round([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function Add-Shape($g, $path, [string]$fill, [string]$line, [single]$width) {
    $b = New-Object Drawing.SolidBrush (Get-Color $fill)
    $g.FillPath($b, $path)
    if ($width -gt 0) {
        $pen = New-Object Drawing.Pen (Get-Color $line), $width
        $pen.LineJoin = 'Round'
        $g.DrawPath($pen, $path)
    }
}

function Add-Dot($g, [single]$x, [single]$y, [single]$r, [string]$fill, [string]$line = '#000000', [single]$width = 0) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $p.AddEllipse($x - $r, $y - $r, 2 * $r, 2 * $r)
    Add-Shape $g $p $fill $line $width
}

# El borde por el que se asoman.
function Add-Ledge($g, [string]$fill, [string]$line) {
    $b = New-Object Drawing.SolidBrush (Get-Color $fill)
    $g.FillRectangle($b, 0, 77, 96, 19)
    $pen = New-Object Drawing.Pen (Get-Color $line), 6
    $g.DrawLine($pen, 0, 77, 96, 77)
}

function Add-Hands($g, [string]$fill, [string]$line) {
    foreach ($x in 13, 63) { Add-Shape $g (New-Round $x 68 20 17 8) $fill $line 5 }
}

function Add-Smile($g, [single]$y, [string]$line) {
    $pen = New-Object Drawing.Pen (Get-Color $line), 4.5
    $pen.StartCap = $pen.EndCap = 'Round'
    $g.DrawBezier($pen, 39, $y, 43, ($y + 8), 53, ($y + 8), 57, $y)
}

function Add-Asomate($g, [bool]$small) {
    $line = '#3E2723'
    $r = if ($small) { 41 } else { 37 }
    $head = New-Object Drawing.Drawing2D.GraphicsPath
    $head.AddArc(48 - $r, 11, 2 * $r, 2 * $r, 180, 180)
    $head.AddLine(48 + $r, 77, 48 - $r, 77)
    $head.CloseFigure()
    Add-Shape $g $head '#FFF3E0' $line 6
    if ($small) {
        # Junto al reloj solo caben los ojos.
        foreach ($x in 29, 67) { Add-Dot $g $x 47 16 '#FFFFFF' $line 5; Add-Dot $g ($x + 2) 49 9 $line }
        Add-Ledge $g '#E65100' $line
        return
    }
    foreach ($x in 34, 62) {
        Add-Dot $g $x 41 14 '#FFFFFF' $line 5
        Add-Dot $g ($x + 2) 42 8 $line
        Add-Dot $g ($x + 5) 38.5 3 '#FFFFFF'
    }
    foreach ($x in 22, 74) { Add-Dot $g $x 60 4.5 '#FFAB91' }
    Add-Smile $g 62 $line
    Add-Ledge $g '#E65100' $line
    Add-Hands $g '#FFF3E0' $line
}

function Add-Webcam($g, [bool]$small, [bool]$alone = $false) {
    $line = '#0D2A4A'
    Add-Shape $g (New-Round 37 56 22 24 1) '#FFFFFF' $line 5
    if ($small) {
        Add-Shape $g (New-Round 6 10 84 52 24) '#FFFFFF' $line 6
        Add-Dot $g 48 36 19 $line
        Add-Dot $g 55 29 7 '#FFFFFF'
        Add-Ledge $g '#0D47A1' $line
        return
    }
    Add-Shape $g (New-Round 9 9 78 54 25) '#FFFFFF' $line 6
    Add-Dot $g 48 31 15 $line
    Add-Dot $g 54 25 5.5 '#FFFFFF'
    Add-Dot $g 42 37 2.5 '#FFFFFF'
    Add-Dot $g 75 30 3.5 '#F44336'
    foreach ($x in 25, 71) { Add-Dot $g $x 46 4.5 '#FFAB91' }
    Add-Smile $g 49.5 $line
    if ($alone) { return }
    Add-Ledge $g '#0D47A1' $line
    Add-Hands $g '#FFFFFF' $line
}
# La misma webcam sobre una placa electronica con codigo: la version sin ventana, para Linux y Raspberry Pi.
# Solo es una imagen para las guias; ese programa no tiene icono. Sin la frambuesa, que es una marca.
function Add-Linux($g) {
    $line = '#0D2A4A'
    $before = $g.Save()
    $g.TranslateTransform(8.2, 0)
    $g.ScaleTransform(0.83, 0.83)
    Add-Webcam $g $false $true
    $g.Restore($before)
    $board = New-Object Drawing.SolidBrush (Get-Color '#2E7D32')
    $g.FillRectangle($board, 0, 64, 96, 32)
    $g.DrawLine((New-Object Drawing.Pen (Get-Color $line), 5), 0, 64, 96, 64)
    $gold = New-Object Drawing.Pen (Get-Color '#FFD54F'), 2.4
    $gold.StartCap = $gold.EndCap = 'Round'
    foreach ($y in 77, 82, 87) { $g.DrawLine($gold, 27, $y, 69, $y) }
    foreach ($x in 9, 87) { Add-Dot $g $x 86 2.6 '#FFD54F' }
    Add-Shape $g (New-Round 31 70.5 34 22 3) '#1B1B1B' $line 2.5
    $code = New-Object Drawing.Pen (Get-Color '#69F0AE'), 3.6
    $code.StartCap = $code.EndCap = 'Round'
    $code.LineJoin = 'Round'
    $prompt = New-Object Drawing.Drawing2D.GraphicsPath
    $prompt.AddLine(38, 76.5, 44, 81.5)
    $prompt.AddLine(44, 81.5, 38, 86.5)
    $g.DrawPath($code, $prompt)
    $g.DrawLine($code, 49, 87, 57, 87)
    foreach ($x in 9, 70) { Add-Shape $g (New-Round $x 56 17 15 7) '#FFFFFF' $line 4.2 }
}

function New-Png([string]$who, [int]$size) {
    $bmp = New-Object Drawing.Bitmap $size, $size
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([Drawing.Color]::Transparent)
    $g.ScaleTransform($size / 96, $size / 96)
    # Se dibuja aparte y se usa de pintura: asi las esquinas salen suaves.
    $all = New-Object Drawing.Bitmap $size, $size
    $a = [Drawing.Graphics]::FromImage($all)
    $a.SmoothingMode = 'AntiAlias'
    $a.PixelOffsetMode = 'HighQuality'
    $a.Clear((Get-Color $(if ($who -eq 'asomate') { '#FFA726' } else { '#2196F3' })))
    $a.ScaleTransform($size / 96, $size / 96)
    if ($who -eq 'asomate') { Add-Asomate $a ($size -le 24) }
    elseif ($who -eq 'linux') { Add-Linux $a }
    else { Add-Webcam $a ($size -le 24) }
    $a.Dispose()
    $paint = New-Object Drawing.TextureBrush $all
    $paint.ScaleTransform(96 / $size, 96 / $size)
    $g.FillPath($paint, (New-Round 0 0 96 96 21))
    $g.Dispose()
    $ms = New-Object IO.MemoryStream
    $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png)
    return ,$ms.ToArray()
}

function Save-Ico([string]$who, [string]$file) {
    $sizes = 16, 20, 24, 32, 48, 256
    $images = foreach ($n in $sizes) { ,(New-Png $who $n) }
    $ico = New-Object IO.MemoryStream
    $w = New-Object IO.BinaryWriter $ico
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $n = $sizes[$i]; $data = $images[$i]
        $w.Write([byte]($n % 256)); $w.Write([byte]($n % 256)); $w.Write([byte]0); $w.Write([byte]0)
        $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$data.Length); $w.Write([uint32]$offset)
        $offset += $data.Length
    }
    foreach ($data in $images) { $w.Write($data) }
    $w.Flush()
    [IO.File]::WriteAllBytes($file, $ico.ToArray())
}

Save-Ico 'asomate' (Join-Path $root 'pc\src\asomate.ico')
Save-Ico 'webcam' (Join-Path $root 'webcam\ventana\asomate-webcam.ico')
[IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'asomate.png'), (New-Png 'asomate' 512))
[IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'asomate-webcam.png'), (New-Png 'webcam' 512))
[IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'asomate-webcam-linux.png'), (New-Png 'linux' 512))
'Iconos listos.'
