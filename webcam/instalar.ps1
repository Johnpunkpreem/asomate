# Hace que Asomate Webcam arranque sola al iniciar sesion en Windows, sin ventana.
# Usarlo como administrador:   powershell -ExecutionPolicy Bypass -File instalar.ps1 [-Ajustes archivo]
# Para quitarla:               powershell -ExecutionPolicy Bypass -File instalar.ps1 -Quitar
param([string]$Ajustes, [string]$Usuario = "$env:USERDOMAIN\$env:USERNAME", [switch]$Quitar)
$ErrorActionPreference = 'Stop'
$nombre = 'Asomate Webcam'
$regla = 'Asomate Webcam (red de casa)'
$programa = Join-Path $PSScriptRoot 'dist\asomate-webcam.exe'

if (Get-ScheduledTask -TaskName $nombre -ErrorAction SilentlyContinue) {
    Stop-ScheduledTask -TaskName $nombre
    Unregister-ScheduledTask -TaskName $nombre -Confirm:$false
}
Get-NetFirewallRule -DisplayName $regla -ErrorAction SilentlyContinue | Remove-NetFirewallRule
if ($Quitar) { 'Quitada.'; return }

if (-not (Test-Path $programa)) { throw "Falta $programa" }
$registro = Join-Path $PSScriptRoot 'dist\registro.txt'
$opciones = "--registro `"$registro`" --red"
if ($Ajustes) { $opciones = "--ajustes `"$Ajustes`" $opciones" }

# conhost --headless: es un programa de consola y asi no abre ninguna ventana.
$accion = New-ScheduledTaskAction -Execute "$env:WINDIR\System32\conhost.exe" -Argument "--headless `"$programa`" $opciones"
# Al iniciar sesion y, si se cayo, otra vez en menos de un minuto. Nunca hay dos a la vez.
$alEntrar = New-ScheduledTaskTrigger -AtLogOn -User $Usuario
$revision = New-ScheduledTaskTrigger -Once -At (Get-Date) -RepetitionInterval (New-TimeSpan -Minutes 1)
$reglas = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit ([TimeSpan]::Zero) `
    -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -Priority 6
$quien = New-ScheduledTaskPrincipal -UserId $Usuario -LogonType Interactive -RunLevel Limited
Register-ScheduledTask -TaskName $nombre -Action $accion -Trigger $alEntrar, $revision -Settings $reglas `
    -Principal $quien -Description 'Camara de red con deteccion de personas' | Out-Null
New-NetFirewallRule -DisplayName $regla -Direction Inbound -Action Allow -Program $programa -Protocol TCP `
    -LocalPort 8899, 8554 -RemoteAddress LocalSubnet -Profile Any | Out-Null
'Instalada.'