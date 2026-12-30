# Compila Asomate.exe con el compilador de C# que ya trae Windows (.NET Framework 4).
# Uso: powershell -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $out | Out-Null
# Lo dibuja iconos\crear-iconos.ps1.
$iconFile = Join-Path $root 'src\asomate.ico'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object FullName
& $csc /nologo /target:winexe /platform:x64 /optimize+ /utf8output /codepage:65001 `
    "/out:$(Join-Path $out 'Asomate.exe')" "/win32icon:$iconFile" "/resource:$iconFile,icono.ico" `
    "/win32manifest:$(Join-Path $root 'src\app.manifest')" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Security.dll `
    /r:System.Xml.Linq.dll /r:System.Xml.dll /r:System.Core.dll $sources
if ($LASTEXITCODE -ne 0) { throw "No compilo" }
Get-Item (Join-Path $out 'Asomate.exe') | Select-Object Name, Length, LastWriteTime
