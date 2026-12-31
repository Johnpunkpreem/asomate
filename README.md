# Asómate

**Español** · [English](README.en.md)

![Asómate: tu cámara de vigilancia, en vivo, justo cuando detecta a una persona](imagenes/portada-es.png)

**Como un timbre con cámara, pero sin que nadie tenga que tocarlo.** Cuando llega una persona, el video de tu cámara
aparece solo en tu celular o en tu PC. Y se cierra solo.

### Descargar: [Android](https://github.com/Johnpunkpreem/asomate/releases/latest/download/Asomate-Android.apk) · [Windows](https://github.com/Johnpunkpreem/asomate/releases/latest/download/Asomate-Windows.zip) · [¿No tienes cámara? Usa una webcam](#cuál-necesito)

Gratis, sin anuncios ni cuentas. Asómate no graba el video ni lo envía a internet: [Privacidad](PRIVACIDAD.md).

<img src="imagenes/demo-es.gif" width="720" alt="Animación: alguien llega a la puerta con un paquete, la cámara lo detecta y el video se abre solo en la PC y en el celular; después se cierra">

*Animación de ejemplo, no es una grabación real.*

## Cómo funciona

1. **Instala Asómate** en un celular viejo o en tu PC, conectado a la misma red que la cámara.
2. **Agrega tu cámara** una sola vez. Está probada con una Tapo C217; [mira qué otras admite](#cámaras-probadas).
3. **Listo.** Cuando la cámara detecta a una persona, el video se abre solo.

<img src="imagenes/video-es.gif" width="720" alt="Presentación animada de Asómate: la cámara avisa, el video se abre solo en la PC y en un celular viejo, se ven varias cámaras a la vez y también sirve una webcam">

*Demostración dibujada, sin sonido. [Descargar el video con música](https://github.com/Johnpunkpreem/asomate/raw/main/videos/asomate-promo-es.mp4) (7 MB).*

## ¿Cuál necesito?

| | Quiero… | Descarga | Qué hace falta |
| --- | --- | --- | --- |
| <img src="iconos/asomate.png" width="56" alt="Personaje naranja que se asoma"> | **Ver mis cámaras en un celular** | [Asomate-Android.apk](https://github.com/Johnpunkpreem/asomate/releases/latest/download/Asomate-Android.apk) | Android 8.1 o superior |
| <img src="iconos/asomate.png" width="56" alt="Personaje naranja que se asoma"> | **Ver mis cámaras en una PC** | [Asomate-Windows.zip](https://github.com/Johnpunkpreem/asomate/releases/latest/download/Asomate-Windows.zip) | Windows y VLC de 64 bits |
| <img src="iconos/asomate-webcam.png" width="56" alt="Webcam azul que se asoma"> | **Usar una webcam como cámara** | [Asomate-Webcam-Windows.zip](https://github.com/Johnpunkpreem/asomate/releases/latest/download/Asomate-Webcam-Windows.zip) | Una PC con Windows y una webcam |
| <img src="iconos/asomate-webcam-linux.png" width="56" alt="Webcam azul sobre una placa verde con código"> | **Lo mismo en Linux** | [Asomate-Webcam-Linux.tar.gz](https://github.com/Johnpunkpreem/asomate/releases/latest/download/Asomate-Webcam-Linux.tar.gz) | Linux o Raspberry Pi de 64 bits; se instala desde la terminal con `sudo sh instalar.sh` y arranca sola |

La naranja mira y las azules son la cámara. Si ya tienes una cámara de vigilancia, solo necesitas la naranja.
Si usas una webcam, instala también la naranja donde quieras ver el video.
La de Linux se probó con un video grabado; todavía no en una Raspberry Pi real. [Más sobre esa versión](#compilar-la-versión-para-webcam).

**¿Sale un aviso de origen desconocido?** Es normal: las apps no están en las tiendas de Android y Windows, y los programas de
Windows no llevan firma. Descárgalas solo desde esta página. [Todas las versiones y sumas de comprobación](https://github.com/Johnpunkpreem/asomate/releases/latest) · [Política de firma (Code signing policy)](FIRMA.md) · [Desinstalar](DESINSTALAR.md)

## Qué más hace

- **Varias cámaras a la vez.** La imagen se divide en cuadros, uno por cámara. En el celular se ven hasta 4. En Windows, hasta 8 en dos ventanas de 4, y un botón las extiende a toda la pantalla.
- **Se cierra cuando quieras.** El video termina solo al pasar el tiempo que elijas. Para cerrarlo antes, tócalo una vez en el celular o haz un clic en la PC.
- **Lo pones donde quieras.** En la PC, mantén el clic y arrastra para mover el video; desde los bordes cambias su tamaño. El lugar queda guardado.
- **No te interrumpe.** En Android, el [modo Trabajo](#modo-trabajo-en-el-celular) muestra el aviso en una esquina, y el [modo vigilancia](#modo-vigilancia-en-el-celular) deja el video pequeño a la vista hasta que lo cierres.
- **Te avisa si algo falla.** Busca las cámaras de tu red y avisa si una se queda sin conexión. En Android, además, hay un historial de avisos.
- **Cuida tus claves.** Las apps de Android y Windows guardan cifrada la clave de la cámara.
- **En seis idiomas:** español, inglés, portugués, francés, italiano y alemán. Las guías y la versión para Linux no están en todos.

## Agregar una cámara

La webcam se agrega con un código QR, sin escribir nada. Para una Tapo u otra cámara hacen falta su usuario y su contraseña:
[cómo conseguirlos](GUIA-CAMARAS.md).

## Cámaras probadas

Probada con una cámara Tapo C217. Asómate escucha los avisos de la cámara dentro de la red local (ONVIF) y abre el video (RTSP).
También admite cámaras genéricas con ONVIF (en pruebas): busca
sola el puerto y le pide a la cámara la dirección del video. Si la cámara no distingue personas,
se puede activar "Avisar con cualquier movimiento". Todavía no se ha probado con una genérica real.

> **Proyecto independiente.** Asómate no está hecho, patrocinado ni aprobado por TP-Link ni por ningún otro fabricante de
> cámaras. Tapo es una marca de TP-Link y aquí solo se nombra para indicar con qué cámaras funciona la app. Las demás marcas
> pertenecen a sus dueños.

## En el celular Android

La app avisa y muestra el video en el celular. Tiene dos modos, según cómo lo uses.

<img src="imagenes/app-android-es.png" width="360" alt="Pantalla de inicio de Asómate en Android con dos cámaras, Entrada y Patio">

*La app en Android, con cámaras de ejemplo.*

### Modo Trabajo en el celular

Para quien usa Asómate en su celular de todos los días. Al encenderlo, si estás usando el teléfono,
el aviso sale en una esquina, encima de la otra app, y puedes seguir escribiendo o viendo un video.

<img src="imagenes/modo-trabajo-es.png" width="360" alt="Ajustes del modo Trabajo: solo icono o video pequeño, esquina y tamaño del video">

- Eliges solo un icono o el video pequeño, en qué esquina sale y de qué tamaño.
- Arrástralo con el dedo para moverlo: se queda donde lo sueltes, también en los próximos avisos. Para volver a una esquina, elígela en los ajustes.
- Toca el icono para agrandarlo a video; toca el video para achicarlo a icono. La X lo cierra, y esa cámara no vuelve a salir en la esquina durante los segundos de video que elegiste.
- Con varias cámaras, eliges la principal, que sale en video. Las demás salen como icono.
- Con la pantalla apagada o bloqueada, el video se abre completo, como siempre.
- Necesita el permiso de mostrarse sobre otras apps. Android puede ocultar la ventanita en algunas pantallas del sistema.

### Modo vigilancia en el celular

Para ver una cámara todo el tiempo mientras usas otras apps, sin esperar un aviso. En la notificación fija de Asómate,
pulsa **Modo vigilancia** (quizá tengas que desplegarla). El video pequeño de la cámara principal se queda en la esquina, sin límite de tiempo.

- Para cerrarlo, toca el video, la X o **Cerrar vigilancia** en la notificación.
- Si avisa otra cámara, sale como icono al lado.
- También se mueve arrastrándolo. Usa el lugar, el tamaño y la cámara principal del modo Trabajo, aunque ese modo esté apagado.
- La pantalla no se apaga sola mientras vigilas y gasta más batería: para muchas horas, deja el cargador puesto. Si la apagas con el botón, el video vuelve al desbloquear.
- Necesita el permiso de mostrarse sobre otras apps y al menos una cámara con su interruptor encendido.

**Android 13 o superior:** al instalar Asómate, permite sus notificaciones. Sin ese permiso no se ven la notificación con este botón
ni el aviso de cámara sin conexión. Se cambia en los ajustes del teléfono: Aplicaciones → Asómate → Notificaciones.

### Qué celular usar

Lo mejor es **un celular viejo que ya no uses**, enchufado y fijo en un lugar visible: con cada aviso enciende la pantalla y
muestra el video, algo molesto en el celular de todos los días. No uses uno con la batería hinchada.

Asómate se prueba en un celular modesto, un Samsung Galaxy J7 de 2015:

| | |
| --- | --- |
| Modelo | Galaxy J7 2015 (SM-J700M) |
| Sistema | Android 11 (crDroid 7.39, instalado aparte; no es el de fábrica) |
| Memoria RAM | 1,5 GB |
| Procesador | 1,5 GHz |
| Pantalla | 1280x720 |

- El video suele aparecer entre medio segundo y dos segundos después del aviso.
- Con dos cámaras a la vez se ve fluido, a unas 14 imágenes por segundo cada una, y la app usa unos 40 MB de memoria.

Uno más potente debería ir igual o mejor, aunque todavía no se ha probado en otros celulares reales. Necesita Android 8.1 o
superior: un J7 de 2015 con su sistema de fábrica no sirve. Quita también el ahorro de batería para Asómate; si no,
algunos celulares la cierran.

## En la PC con Windows

Asómate queda junto al reloj. Cuando una cámara avisa, el video sale encima de lo que estés haciendo, en la esquina que elijas.
Con varias cámaras, cada una ocupa un cuadro.

<img src="imagenes/pc-video-es.png" width="640" alt="Cuatro cámaras a la vez en la PC: Entrada, Patio, Garaje y Tienda">

*Asómate en Windows con cuatro cámaras. Las escenas son dibujos de ejemplo.*

<img src="imagenes/pc-ajustes-es.png" width="640" alt="Ajustes de Asómate en Windows: cámara, segundos de video, lugar donde aparece y monitor">

*Los ajustes de Asómate en Windows.*

### Mejora la imagen con Nítido

¿El video de la cámara se ve borroso o con ruido? [Nítido](https://github.com/Johnpunkpreem/nitido) es otro programa libre del mismo autor que lo mejora en vivo:
lo amplía mejor, le da nitidez y puede quitarle ruido. Es opcional, solo para Windows, y reconoce a Asómate sin configurar nada.

1. Descarga [Nitido-Windows.zip](https://github.com/Johnpunkpreem/nitido/releases/latest/download/Nitido-Windows.zip) y abre `Nitido.exe`.
2. Cuando Asómate muestre un video, Nítido lo mejora solo. De noche, prueba a subir **Quitar ruido**.

Funciona con hasta 4 cámaras a la vez; si Asómate abre una segunda ventana, esa se ve normal. No añade detalles que la cámara no captó.

### Varias cámaras: qué PC hace falta

Cuantas más cámaras se ven a la vez, más trabajan la PC y la red. En una PC potente, ocho cámaras simuladas (1280x720, 15 imágenes
por segundo) usaron cerca del 22 % de un núcleo del procesador, unos 520 MB de memoria y parte de la tarjeta gráfica.

**En una PC modesta o con cámaras de más resolución el consumo puede ser bastante mayor**, y todavía no se ha medido.
Antes de usarlo en un negocio, pruébalo en esa PC con todas las cámaras abiertas. Si va lento, quita "Alta calidad" en cada cámara.

## Sin cámara de vigilancia: Asómate Webcam

Es la opción más barata: una PC con Windows y una webcam hacen de cámara, y un celular viejo muestra el video cuando
llega alguien. Instrucciones paso a paso: [Guía de Asómate Webcam](webcam/GUIA.md).

<img src="imagenes/webcam-es.png" width="640" alt="Ventana de Asómate Webcam: la imagen de la webcam con el aviso de persona detectada y el botón para conectar un celular">

*Asómate Webcam, con una escena dibujada.*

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

Para compilar los dos programas de Windows y armar sus `.zip`, como hace [GitHub Actions](.github/workflows/windows.yml):
`powershell -ExecutionPolicy Bypass -File empaquetar-windows.ps1`. Quedan en `dist-windows`; requiere también Rust.

## Compilar la versión para webcam

Requiere Rust y un compilador de C++. El programa con ventana para Windows, un solo archivo, se compila con:

```
powershell -ExecutionPolicy Bypass -File webcam\compilar-ventana.ps1
```

Queda en `webcam\dist-ventana\AsomateWebcam.exe`. La versión sin ventana, para usar desde la terminal o en Linux:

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

## Apoya el proyecto

Asómate es gratis y no tiene anuncios. Si te sirve, puedes [invitarme un café en Ko-fi](https://ko-fi.com/johnpunkpreem) para ayudarme a crear más apps.
Dar una estrella a [este proyecto](https://github.com/Johnpunkpreem/asomate) también ayuda, y no cuesta nada.

## Licencia

[MIT](LICENSE). Componentes de otros autores: [LICENCIAS.md](LICENCIAS.md).
