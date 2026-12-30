# Asómate

[English](README.en.md)

Muestra en vivo la cámara de seguridad cuando detecta a una persona. Hay una versión para
Android y otra para Windows. Sirve, por ejemplo, para darle uso a un celular viejo.

- Escucha los avisos de la cámara dentro de la red local (ONVIF) y abre el video (RTSP).
- El video se cierra solo al terminar el tiempo.
- Las apps de Android y Windows guardan cifrada la clave de la cámara.
- Sin cuentas, anuncios ni servidores: ver [Privacidad](PRIVACIDAD.md).
- En español e inglés.
- Varias cámaras a la vez: la imagen se divide en cuadros, uno por cámara. En Windows se ven hasta 8 en dos ventanas de 4, y un botón las extiende a toda la pantalla.
- Búsqueda de cámaras en la red y aviso si una se queda sin conexión.
- En Android, además, historial de avisos.

## ¿Cuál necesito?

| | App | Para qué sirve | Dónde se instala |
| --- | --- | --- | --- |
| <img src="iconos/asomate.png" width="56" alt="Personaje naranja que se asoma"> | **Asómate** | Ver mis cámaras | Celular Android 8.1 o superior, o PC con Windows |
| <img src="iconos/asomate-webcam.png" width="56" alt="Webcam azul que se asoma"> | **Asómate Webcam** | Convertir una PC y su webcam en cámara | PC con Windows |
| <img src="iconos/asomate-webcam-linux.png" width="56" alt="Webcam azul sobre una placa verde con código"> | **Asómate Webcam para Linux** | Lo mismo, sin ventana: se maneja con órdenes | PC con Linux o Raspberry Pi de 64 bits |

La naranja mira y las azules son la cámara. Si ya tienes una cámara de vigilancia, solo necesitas la naranja.
La de Linux se probó con un video grabado; todavía no en una Raspberry Pi real. [Cómo se instala](#compilar-la-versión-para-webcam).

## Sin cámara de vigilancia: Asómate Webcam

Es la opción más barata: una PC con Windows y una webcam hacen de cámara, y un celular viejo muestra el video cuando
llega alguien. Instrucciones paso a paso: [Guía de Asómate Webcam](webcam/GUIA.md).

## Agregar una cámara

La webcam se agrega con un código QR, sin escribir nada. Para una Tapo u otra cámara hacen falta su usuario y su contraseña:
[cómo conseguirlos](GUIA-CAMARAS.md).

## Cámaras probadas

Probada con una cámara Tapo C217. También admite cámaras genéricas con ONVIF (en pruebas): busca
sola el puerto y le pide a la cámara la dirección del video. Si la cámara no distingue personas,
se puede activar "Avisar con cualquier movimiento". Todavía no se ha probado con una genérica real.

¿Buscas la primera versión, pensada solo para cámaras Tapo? Está en la etiqueta
[`solo-tapo-1.6.1`](https://github.com/Johnpunkpreem/asomate/tree/solo-tapo-1.6.1).

## Carpetas

Cada parte usa un lenguaje distinto: las apps son Java (Android) y C# (Windows), y la de la webcam es Rust.

| Carpeta | Contenido |
| --- | --- |
| `android/` | App para Android 8.1 o superior (Java, Media3) |
| `pc/` | Programa para Windows (C#, .NET Framework 4) |
| `webcam/` | Convierte una webcam en cámara de red con detección de personas (Rust) |
| `iconos/` | Los iconos y el guion que los dibuja |
| `webcam/ventana/` | Asómate Webcam para Windows: la ventana y el código QR (C#); lleva dentro el programa de Rust |

## Compilar para Android

Requiere el SDK de Android, el Java que trae Android Studio y Gradle 9.4.1:

```
gradle -p android :app:assembleRelease
```

El instalador queda en `android/app/build/outputs/apk/release/`. Se firma con la clave de
depuración del equipo donde se compila.

## Compilar para Windows

```
powershell -ExecutionPolicy Bypass -File pc\build.ps1
```

El programa queda en `pc\dist\Asomate.exe`. Para ver el video necesita VLC de 64 bits instalado.

## Compilar la versión para webcam

Requiere Rust y un compilador de C++. El programa con ventana para Windows, un solo archivo, se compila con:

```
powershell -ExecutionPolicy Bypass -File webcam\compilar-ventana.ps1
```

Queda en `webcam\dist-ventana\AsomateWebcam.exe`. La versión sin ventana, para usar con órdenes o en Linux:

```
cargo build --release --manifest-path webcam/Cargo.toml
```

`asomate-webcam --probar 60` prueba la detección en pantalla. `--iniciar` la ofrece solo a este
equipo y `--red` a toda la red local. La primera vez crea un usuario y una clave al azar,
que quedan sin cifrar en `ajustes.txt`: no compartas ese archivo. El programa con ventana sí la guarda cifrada.
Las apps de Asómate la usan como una cámara genérica. `--video ARCHIVO.mjpeg` usa un video grabado
en lugar de la webcam; se crea con `ffmpeg -i video.mp4 -an -r 15 -s 1280x720 -c:v mjpeg -q:v 4 video.mjpeg`.

En Linux, `bash webcam/compilar-linux.sh` compila para PC y Raspberry Pi de 64 bits (Raspberry Pi OS 12
o posterior), y `sudo sh webcam/instalar.sh` la deja como servicio que arranca con el equipo. Probada en
Windows con una webcam y en Debian con un video grabado; en una Raspberry Pi real todavía no.

Usa el modelo YOLOX-nano de Megvii (licencia Apache 2.0, en `webcam/modelo/`).

Raspberry Pi es una marca de Raspberry Pi Ltd. Este proyecto no tiene relación con esa empresa.

## Licencia

[MIT](LICENSE). Componentes de otros autores: [LICENCIAS.md](LICENCIAS.md).
