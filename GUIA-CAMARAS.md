# Cómo conseguir el usuario y la contraseña de tu cámara

[English](#english)

Asómate se conecta a la cámara por tu red local, y la cámara le pide un usuario y una contraseña propios. Casi nunca
son los de tu cuenta en la app del fabricante.

> Asómate es un proyecto independiente, sin relación con TP-Link (Tapo) ni con otros fabricantes de cámaras.

## Webcam de una PC

No hay que escribir nada:

- **En el celular:** **Agregar cámara** → **Webcam de una PC** y escanea el código QR que muestra Asómate Webcam.
- **En Asómate de PC:** en Asómate Webcam pulsa **Conectar un celular o una PC** → **Copiar para Asómate de PC**; en Asómate
  pulsa **Pegar conexión de Asómate Webcam**.

Más detalles en la [guía de Asómate Webcam](webcam/GUIA.md).

## Tapo

Los datos se crean para cada cámara, en la app Tapo. No uses los de tu cuenta de Tapo o TP-Link.

1. Abre la app Tapo y toca tu cámara para ver su imagen.
2. Toca el icono de ajustes, arriba a la derecha.
3. Entra en **Configuración avanzada** → **Cuenta de cámara** (en inglés, *Advanced Settings* → *Camera Account*).
   Los nombres pueden cambiar un poco según la versión de la app.
4. Acepta el aviso y crea un usuario y una contraseña. Cada uno debe tener entre 6 y 32 caracteres. Usa una contraseña
   distinta de la de tu cuenta de Tapo.
5. En Asómate, agrega una **Cámara Tapo** y escribe esos mismos datos.

**La dirección IP** está en esos mismos ajustes, en la información del dispositivo (*Device Info*). También puedes usar el
botón de buscar cámaras de Asómate.

Ten en cuenta:

- Las cámaras y timbres Tapo **de batería** normalmente no admiten esta conexión.
- Tapo solo permite dos de estas tres cosas a la vez: grabar en su nube (Tapo Care), grabar en la tarjeta de memoria y
  conectarse con otros programas. Si usas las dos primeras y Asómate no conecta, prueba a quitar una.

Fuente: [ayuda oficial de Tapo](https://www.tapo.com/us/faq/34/) (en inglés).

## Otras cámaras

Cambia según la marca y el modelo. La cámara necesita **ONVIF**; si no lo tiene, no sirve con Asómate. Prueba en este orden:

1. En la app de la cámara, o en su página web si la tiene, busca un apartado llamado **ONVIF**, **RTSP**, **Cuenta de
   dispositivo** o **Usuarios**. Suele estar en los ajustes avanzados o de red. Actívalo y crea ahí un usuario para Asómate.
2. Si no existe ese apartado, prueba el usuario y la contraseña que elegiste al instalar la cámara.
3. Mira la etiqueta de la cámara, la caja o el manual. Si trae una contraseña de fábrica, cámbiala antes de usarla: esas
   contraseñas son públicas.
4. Si nada funciona, busca en Internet el modelo exacto junto a la palabra ONVIF, o pregunta al fabricante.

## Si Asómate dice que rechazó el usuario o la contraseña

- Revisa las mayúsculas y que no haya espacios al principio o al final.
- Comprueba que sean los datos de la cámara y no los de la app del fabricante.
- No pruebes muchas veces seguidas: algunas cámaras bloquean el acceso durante un rato.
- Si los olvidaste, crea otros en el mismo apartado y escríbelos de nuevo en Asómate.

---

## English

# How to get your camera's username and password

Asómate connects to the camera over your local network, and the camera asks for its own username and password. They are
almost never those of your account in the maker's app.

> Asómate is an independent project, not affiliated with TP-Link (Tapo) or any other camera maker.

### Webcam on a PC

There is nothing to type:

- **On the phone:** **Add camera** → **Webcam on a PC**, and scan the QR code shown by Asómate Webcam.
- **In Asómate on a PC:** in Asómate Webcam press **Connect a phone or a PC** → **Copy for Asómate on a PC**; in Asómate press
  **Paste connection from Asómate Webcam**.

### Tapo

You create them for each camera in the Tapo app. Do not use your Tapo or TP-Link account.

1. Open the Tapo app and tap your camera to see its picture.
2. Tap the settings icon at the top right.
3. Go to **Advanced Settings** → **Camera Account**.
4. Accept the notice and create a username and a password, each 6 to 32 characters long. Use a password that is not the one
   of your Tapo account.
5. In Asómate, add a **Tapo camera** and type those same details.

**The IP address** is in those settings, under **Device Info**. You can also use Asómate's button to find cameras.

- **Battery-powered** Tapo cameras and doorbells usually do not support this connection.
- Tapo allows only two of these three at once: recording to its cloud (Tapo Care), recording to the memory card, and connecting
  to other programs. If you use the first two and Asómate cannot connect, try turning one off.

Source: [Tapo's official help](https://www.tapo.com/us/faq/34/).

### Other cameras

It depends on the brand and model. The camera needs **ONVIF**; without it, it does not work with Asómate. Try in this order:

1. In the camera's app, or its web page if it has one, look for a section called **ONVIF**, **RTSP**, **Device account** or
   **Users**, usually under advanced or network settings. Turn it on and create a user there for Asómate.
2. If there is no such section, try the username and password you chose when you set up the camera.
3. Check the camera's label, box or manual. If it has a factory password, change it before using it: those are public.
4. If nothing works, search for the exact model together with the word ONVIF, or ask the maker.

### If Asómate says the username or password was rejected

- Check capital letters, and that there are no spaces at the start or end.
- Make sure they are the camera's details and not those of the maker's app.
- Do not try many times in a row: some cameras block access for a while.
- If you forgot them, create new ones in the same section and type them again in Asómate.
