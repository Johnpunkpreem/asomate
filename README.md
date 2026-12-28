# Asómate (solo Tapo)

Primera versión de Asómate, pensada únicamente para cámaras Tapo. Muestra en vivo la cámara cuando detecta a una
persona. Las versiones siguientes añaden otras cámaras y webcams.

- `android/`: app para Android 8.1 o superior, versión 1.6.1 (Java, Media3).
- `pc/`: programa para Windows, versión 1.0.1 (C#, .NET Framework 4). Necesita VLC de 64 bits.

Es la versión original (Android 1.6 y PC 1.0) con un arreglo de seguridad: la clave de la cámara ya no se envía si
quien contesta la pide sin protección.

El arreglo se probó con una cámara simulada. Esta versión corregida no se ha probado con una cámara real.

## Compilar

- **Android:** `gradle -p android :app:assembleRelease` (SDK de Android, Java de Android Studio y Gradle 9.4.1).
- **Windows:** `powershell -ExecutionPolicy Bypass -File pc\build.ps1`

Licencia [MIT](LICENSE). Android usa AndroidX Media3 (Apache 2.0). Tapo es una marca de TP-Link; este proyecto es
independiente y no tiene relación con TP-Link.
