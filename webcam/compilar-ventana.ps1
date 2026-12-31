# Compila AsomateWebcam.exe: un solo programa, con el motor de Rust comprimido adentro.
# Uso: powershell -ExecutionPolicy Bypass -File compilar-ventana.ps1 [-Destino carpeta]
param([string]$Destino = (Join-Path $PSScriptRoot 'dist-ventana'))
$ErrorActionPreference = 'Stop'
$cargo = Join-Path $env:USERPROFILE '.cargo\bin\cargo.exe'
# Sin esto, la ruta de la carpeta personal queda escrita dentro del programa.
$env:RUSTFLAGS = "--remap-path-prefix=$env:USERPROFILE=."
$objetos = Join-Path $PSScriptRoot 'target\publicar'
& $cargo build --release --locked --manifest-path (Join-Path $PSScriptRoot 'Cargo.toml') --target-dir $objetos
if ($LASTEXITCODE -ne 0) { throw 'No compilo el motor' }
$motor = Join-Path $objetos 'release\asomate-webcam.exe'

$temp = Join-Path $objetos 'ventana'
New-Item -ItemType Directory -Force $temp, $Destino | Out-Null
(Get-FileHash $motor -Algorithm SHA256).Hash.ToLowerInvariant() | Set-Content -Encoding ascii "$temp\motor.sha256"
$entra = [IO.File]::OpenRead($motor)
$sale = [IO.File]::Create("$temp\motor.gz")
$gz = New-Object IO.Compression.GZipStream $sale, ([IO.Compression.CompressionLevel]::Optimal)
$entra.CopyTo($gz); $gz.Dispose(); $sale.Dispose(); $entra.Dispose()

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$codigo = Join-Path $PSScriptRoot 'ventana'
$fuentes = Get-ChildItem $codigo -Filter *.cs | ForEach-Object FullName
$programa = Join-Path $Destino 'AsomateWebcam.exe'
& $csc /nologo /target:winexe /platform:x64 /optimize+ /utf8output /codepage:65001 `
    "/out:$programa" "/win32icon:$codigo\asomate-webcam.ico" "/resource:$codigo\asomate-webcam.ico,icono.ico" `
    "/win32manifest:$codigo\app.manifest" "/resource:$temp\motor.gz,motor.gz" "/resource:$temp\motor.sha256,motor.sha256" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Security.dll `
    /r:System.Xml.Linq.dll /r:System.Xml.dll /r:System.Core.dll $fuentes
if ($LASTEXITCODE -ne 0) { throw 'No compilo la ventana' }
Get-Item $programa | Select-Object Name, Length, LastWriteTime
