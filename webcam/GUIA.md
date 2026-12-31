# Guía de Asómate Webcam

[English](#english)

Convierte una PC con Windows y una webcam en una cámara de vigilancia. Cuando ve a una persona, tu celular
enciende la pantalla y muestra el video en vivo. Sin cuentas, sin mensualidades y sin Internet.

La webcam **azul** (Asómate Webcam) va en la PC que hace de cámara; el personaje **naranja** (Asómate), donde quieras ver el video.

<img src="../iconos/asomate-webcam-linux.png" width="56" alt="Webcam azul sobre una placa verde con código">

¿Tienes Linux o una Raspberry Pi? Esta guía es la de Windows; la versión con órdenes está en el [README](../README.md#compilar-la-versión-para-webcam).

## Qué necesitas

- Una PC con Windows 10 u 11 de 64 bits, encendida mientras quieras vigilar.
- Una webcam, por USB o la del portátil.
- Un celular con Android 8.1 o superior, en el mismo wifi que la PC. Mejor uno viejo que ya no uses:
  [en cuál se ha probado](../README.md#qué-celular-usar).

Descarga [Asomate-Webcam-Windows.zip](https://github.com/Johnpunkpreem/asomate/releases/latest/download/Asomate-Webcam-Windows.zip) en la PC y [Asomate-Android.apk](https://github.com/Johnpunkpreem/asomate/releases/latest/download/Asomate-Android.apk) en el celular.
Del `.zip`, extrae `AsomateWebcam.exe`.

<img src="../imagenes/webcam-es.png" width="640" alt="Ventana de Asómate Webcam vigilando, con una escena dibujada">

## Primera vez

1. **En la PC**, abre `AsomateWebcam.exe`. Guárdalo antes en una carpeta fija, no en Descargas.
   Si Windows avisa de que el editor es desconocido, es porque el programa no está firmado.
2. Elige tu webcam y comprueba la imagen. Camina delante: debe aparecer “Persona detectada”.
3. Pulsa **Activar vigilancia**. Windows pide permiso de administrador una sola vez, para que el celular pueda conectarse.
4. **En el celular**, instala `Asomate-Android.apk` y concede “mostrarse sobre otras apps”.
5. En la PC pulsa **Conectar un celular o una PC**. En el celular toca **Agregar cámara** → **Webcam de una PC**, apunta al
   código y toca **Conectar**. No hay que escribir usuario ni contraseña.

Debes ver el video en el celular, y en la PC “1 aparato conectado ✓”. Puedes repetir el paso 5 con más celulares.
Al cerrar la ventana sigue vigilando junto al reloj; para cerrarla del todo, clic derecho en su icono y **Salir**.

## Ver la webcam desde Asómate de PC

1. En Asómate Webcam pulsa **Conectar un celular o una PC** y luego **Copiar para Asómate de PC**.
2. En los ajustes de Asómate pulsa **Pegar conexión de Asómate Webcam** y acepta.

Lo copiado lleva la clave de la webcam: se borra solo a los 3 minutos y no queda en el historial del portapapeles de Windows.
Si Asómate está en otra PC, tendrás que escribir allí los datos que aparecen junto al código.

## Consejos

- Pon la webcam alta y con luz de frente a quien llega. De noche hace falta una luz encendida: casi ninguna webcam ve a oscuras.
- Evita apuntar a través de un vidrio: de noche solo se verá el reflejo.
- En un portátil, cerrar la tapa puede suspenderlo aunque esté marcada la opción de no suspender.

## Si algo falla

| Qué pasa | Qué hacer |
| --- | --- |
| “La webcam no da imagen” | Cierra otros programas que la usen (Zoom, Teams, el navegador) y revisa el cable. |
| El celular dice “sin conexión” | Comprueba que esté en el mismo wifi, que no sea la red de invitados y que la PC esté encendida. |
| “Cambió la dirección de esta PC” | Vuelve a escanear el código. Para que no pase, reserva la dirección de la PC en tu router. |
| “Otro programa ya usa los puertos” | Hay otra Asómate Webcam abierta en esta PC. Cierra una. |
| Perdiste un celular conectado | **Conectar un celular o una PC** → **Cambiar la clave**, y vuelve a escanear con los demás. |
| No puedes escanear | En el escáner toca **No puedo escanear** y escribe la dirección y la contraseña que aparecen junto al código. |

## Lo que no hace

- No graba: solo muestra el video en vivo.
- No funciona fuera de casa, sin el wifi de la PC.
- El video viaja sin cifrar dentro de tu red. Usa un wifi con contraseña.
- No sustituye a una alarma ni a un sistema de seguridad profesional.

---

## English

Turns a Windows PC and a webcam into a security camera. When it sees a person, your phone turns its screen on and shows
the live video. No accounts, no fees and no Internet.

**You need** a 64-bit Windows 10 or 11 PC that stays on, a webcam, and a phone with Android 8.1 or later on the same Wi-Fi.
An old phone you no longer use is best: [which one it was tested on](../README.en.md#which-phone-to-use).

Download [Asomate-Webcam-Windows.zip](https://github.com/Johnpunkpreem/asomate/releases/latest/download/Asomate-Webcam-Windows.zip) on the PC and [Asomate-Android.apk](https://github.com/Johnpunkpreem/asomate/releases/latest/download/Asomate-Android.apk) on the phone.
Extract `AsomateWebcam.exe` from the `.zip`.

<img src="../imagenes/webcam-en.png" width="640" alt="Asómate Webcam window while watching, with a drawn scene">

1. **On the PC**, save `AsomateWebcam.exe` in a permanent folder and open it. Windows may warn about an unknown publisher:
   the program is not signed.
2. Choose your webcam and check the picture. Walk in front of it: “Person detected” should appear.
3. Press **Start watching**. Windows asks for administrator permission once, so the phone can connect.
4. **On the phone**, install `Asomate-Android.apk` and allow “display over other apps”.
5. On the PC press **Connect a phone or a PC**. On the phone tap **Add camera** → **Webcam on a PC**, point it at the code and
   tap **Connect**. There is no username or password to type.

**From Asómate on a PC:** press **Connect a phone or a PC** → **Copy for Asómate on a PC**, then in Asómate press **Paste connection
from Asómate Webcam**. What was copied contains the password: it is erased after 3 minutes. If Asómate is on another PC, type
there the details shown next to the code.

Closing the window keeps it watching next to the clock; right-click its icon and choose **Exit** to stop it.

- **No picture:** close other programs using the webcam and check the cable.
- **Phone says “no connection”:** same Wi-Fi, not the guest network, PC on.
- **“This PC’s address changed”:** scan again, or reserve the PC’s address in your router.
- **Cannot scan:** tap **I can’t scan** and type the address and password shown next to the code.
- **Lost phone:** **Connect a phone or a PC** → **Change the password**, then scan again with the others.

It does not record, does not work away from home, and the video is not encrypted inside your network. Most webcams cannot
see in the dark. It does not replace an alarm or a professional security system.
