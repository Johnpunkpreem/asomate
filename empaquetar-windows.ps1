# Compila los dos programas de Windows y arma los .zip de descarga, siempre con los mismos nombres.
# Lo usa GitHub Actions; en una PC: powershell -ExecutionPolicy Bypass -File empaquetar-windows.ps1
$ErrorActionPreference = 'Stop'
$raiz = $PSScriptRoot
$salida = Join-Path $raiz 'dist-windows'
if (Test-Path $salida) { Remove-Item $salida -Recurse -Force }
New-Item -ItemType Directory $salida | Out-Null

& (Join-Path $raiz 'pc\build.ps1')
& (Join-Path $raiz 'webcam\compilar-ventana.ps1')

function New-Paquete($zip, $exe, $leeme, $licencias) {
    $carpeta = Join-Path $salida 'temp'
    New-Item -ItemType Directory $carpeta | Out-Null
    Copy-Item (@($exe, (Join-Path $raiz 'LICENSE')) + $licencias) $carpeta
    $version = (Get-Item $exe).VersionInfo.ProductVersion -replace '\.0$', ''
    $texto = [IO.File]::ReadAllText($leeme).Replace('{VERSION}', $version) -replace "`r?`n", "`r`n"
    [IO.File]::WriteAllText((Join-Path $carpeta 'LEEME.txt'), $texto)
    Compress-Archive (Join-Path $carpeta '*') (Join-Path $salida $zip)
    Remove-Item $carpeta -Recurse -Force
}

New-Paquete 'Asomate-Windows.zip' (Join-Path $raiz 'pc\dist\Asomate.exe') (Join-Path $raiz 'pc\LEEME.txt') @()
New-Paquete 'Asomate-Webcam-Windows.zip' (Join-Path $raiz 'webcam\dist-ventana\AsomateWebcam.exe') `
    (Join-Path $raiz 'webcam\LEEME.txt') `
    @((Join-Path $raiz 'webcam\LICENCIAS-TERCEROS.txt'), (Join-Path $raiz 'webcam\modelo\LICENSE-YOLOX.txt'))

Get-ChildItem $salida -Filter *.zip | ForEach-Object {
    '{0} *{1}' -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Name
} | Set-Content -Encoding ascii (Join-Path $salida 'SHA256-Windows.txt')
Get-Content (Join-Path $salida 'SHA256-Windows.txt')
