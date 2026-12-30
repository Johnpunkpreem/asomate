# Licencias de terceros

El código de Asómate usa la licencia [MIT](LICENSE). Lo que sigue es de otros autores y conserva la suya.

| Parte | Componente | Licencia |
| --- | --- | --- |
| Android | AndroidX (Media3 y otras), Guava y Kotlin | Apache 2.0 |
| Android | ZXing (lee el código QR) | Apache 2.0 |
| Webcam | Modelo YOLOX-nano, de Megvii | Apache 2.0 ([texto](webcam/modelo/LICENSE-YOLOX.txt)) |
| Webcam | OpenH264, de Cisco, y su adaptación a Rust, de Ralf Biedert | BSD de 2 cláusulas |
| Webcam | Demás bibliotecas de Rust (lista exacta en `webcam/Cargo.lock`) | MIT, Apache 2.0, BSD, ISC, Zlib, Unicode y similares |

Los textos completos están en [`android/LICENCIAS-TERCEROS.txt`](android/LICENCIAS-TERCEROS.txt) y
[`webcam/LICENCIAS-TERCEROS.txt`](webcam/LICENCIAS-TERCEROS.txt). Al distribuir un programa ya compilado, hay que incluir con él su
archivo y [LICENSE](LICENSE). Si cambian las bibliotecas, hay que actualizarlos.

La versión de Windows usa el VLC que ya esté instalado en el equipo; no lo incluye.

El video H.264 está cubierto por patentes en algunos países. La licencia de OpenH264 no incluye esos derechos cuando
el programa se distribuye ya compilado.

Tapo es una marca de TP-Link. Asómate es un proyecto independiente, sin relación con TP-Link.
