# Desinstalar Asómate / Uninstall

[English](#english)

Los programas de Windows no usan instalador: se quitan cerrándolos y borrando sus archivos.

## Asómate para Windows

1. En los ajustes de Asómate, desmarca **Iniciar con Windows** y guarda.
2. Clic derecho en su icono, junto al reloj → **Salir**.
3. Borra `Asomate.exe`.
4. Para borrar también tus cámaras y ajustes, pulsa `Windows + R`, escribe `%APPDATA%` y borra la carpeta `Asomate`.

VLC es un programa aparte y no se quita.

## Asómate Webcam para Windows

1. En su ventana, desmarca **Iniciar con Windows**.
2. Clic derecho en su icono, junto al reloj → **Salir**.
3. Borra `AsomateWebcam.exe`.
4. Pulsa `Windows + R` y borra la carpeta `AsomateWebcam` de estos dos lugares: `%APPDATA%` (ajustes y clave) y `%LOCALAPPDATA%` (el motor).
5. Quita el permiso del cortafuegos: abre **Terminal** o **PowerShell** como administrador y ejecuta:

```powershell
netsh advfirewall firewall delete rule name="Asomate Webcam (ventana)"
```

## Si ya borraste el programa sin desmarcar "Iniciar con Windows"

Abre PowerShell y ejecuta la línea del programa que tenías. No hace falta ser administrador.

```powershell
Remove-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Run -Name "Asomate"
```

```powershell
Remove-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Run -Name "Asomate Webcam"
```

## Android

Ajustes del teléfono → Aplicaciones → Asómate → **Desinstalar**. Se borran también sus datos.

---

## English

The Windows programs have no installer: to remove them, close them and delete their files.

**Asómate for Windows**

1. In Asómate's settings, untick **Start with Windows** and save.
2. Right-click its icon next to the clock → **Exit**.
3. Delete `Asomate.exe`.
4. To delete your cameras and settings too, press `Windows + R`, type `%APPDATA%` and delete the `Asomate` folder.

VLC is a separate program and is not removed.

**Asómate Webcam for Windows**

1. In its window, untick **Start with Windows**.
2. Right-click its icon next to the clock → **Exit**.
3. Delete `AsomateWebcam.exe`.
4. Press `Windows + R` and delete the `AsomateWebcam` folder from both `%APPDATA%` (settings and password) and `%LOCALAPPDATA%` (the engine).
5. Remove the firewall permission: open **Terminal** or **PowerShell** as administrator and run
   `netsh advfirewall firewall delete rule name="Asomate Webcam (ventana)"`

If you already deleted the program without unticking **Start with Windows**, run the matching line in PowerShell:
`Remove-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Run -Name "Asomate"` or
`Remove-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Run -Name "Asomate Webcam"`

**Android:** phone settings → Apps → Asómate → **Uninstall**. Its data is deleted too.
