# Compila Asomate.exe con el compilador de C# que ya trae Windows (.NET Framework 4).
# Uso: powershell -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $out | Out-Null
Add-Type -AssemblyName System.Drawing

# Icono: ojo blanco sobre circulo naranja, en varios tamanos dentro de un .ico.
function New-EyePng([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $orange = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 255, 167, 38))
    $g.FillEllipse($orange, 0, 0, $size - 1, $size - 1)
    $s = $size / 24.0
    $eye = New-Object System.Drawing.Drawing2D.GraphicsPath
    $eye.AddBezier(3*$s, 12*$s, 7*$s, 5.5*$s, 17*$s, 5.5*$s, 21*$s, 12*$s)
    $eye.AddBezier(21*$s, 12*$s, 17*$s, 18.5*$s, 7*$s, 18.5*$s, 3*$s, 12*$s)
    $g.FillPath([System.Drawing.Brushes]::White, $eye)
    $dark = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 66, 66, 66))
    $g.FillEllipse($dark, 9*$s, 9*$s, 6*$s, 6*$s)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return ,$ms.ToArray()
}
$sizes = 16, 24, 32, 48, 256
$images = foreach ($n in $sizes) { ,(New-EyePng $n) }
$ico = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $ico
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
$iconFile = Join-Path $root 'src\asomate.ico'
[System.IO.File]::WriteAllBytes($iconFile, $ico.ToArray())

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object FullName
& $csc /nologo /target:winexe /platform:x64 /optimize+ /utf8output /codepage:65001 `
    "/out:$(Join-Path $out 'Asomate.exe')" "/win32icon:$iconFile" `
    "/win32manifest:$(Join-Path $root 'src\app.manifest')" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Security.dll `
    /r:System.Xml.Linq.dll /r:System.Xml.dll /r:System.Core.dll $sources
if ($LASTEXITCODE -ne 0) { throw "No compilo" }
Get-Item (Join-Path $out 'Asomate.exe') | Select-Object Name, Length, LastWriteTime
