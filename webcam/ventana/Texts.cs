using System.Collections.Generic;
using System.Globalization;

namespace AsomateWebcam
{
    /// <summary>
    /// Textos en espanol e ingles; los demas idiomas estan en Translations. Para agregar otro:
    /// sus textos alli, y su codigo y su nombre en Codes y Names.
    /// </summary>
    static class Texts
    {
        /// <summary>El primero, vacio, sigue el idioma de Windows.</summary>
        public static readonly string[] Codes = { "", "es", "en", "pt", "fr", "it", "de" };
        public static readonly string[] Names = { null, "Español", "English", "Português", "Français", "Italiano", "Deutsch" };
        static int column;
        /// <summary>Los textos de un idioma que no es espanol ni ingles, o null.</summary>
        static Dictionary<string, string> other;

        static readonly Dictionary<string, string[]> All = new Dictionary<string, string[]>
        {
            { "app_name", new[] { "Asómate Webcam", "Asómate Webcam" } },
            { "tagline", new[] { "Esta PC es la cámara", "This PC is the camera" } },
            { "language_auto", new[] { "Automático (idioma de Windows)", "Automatic (Windows language)" } },
            { "camera_label", new[] { "Webcam", "Webcam" } },
            { "no_cameras", new[] { "No se encontró ninguna webcam", "No webcam was found" } },
            { "refresh", new[] { "Actualizar", "Refresh" } },
            { "activate", new[] { "Activar vigilancia", "Start watching" } },
            { "deactivate", new[] { "Desactivar vigilancia", "Stop watching" } },
            { "name_label", new[] { "Nombre que verás en el celular", "Name shown on the phone" } },
            { "startup", new[] { "Iniciar con Windows", "Start with Windows" } },
            { "awake", new[] { "No dejar que la PC se suspenda mientras vigila", "Keep the PC from sleeping while watching" } },
            { "pair", new[] { "Conectar un celular o una PC", "Connect a phone or a PC" } },
            { "pair_hide", new[] { "Ocultar el código", "Hide the code" } },
            { "steps", new[] {
                "1. Conecta el celular al wifi de esta casa.\n2. Abre Asómate, toca “Agregar cámara” y elige “Webcam de una PC”.\n3. Apunta a este código.",
                "1. Connect the phone to this home’s Wi-Fi.\n2. Open Asómate, tap “Add camera” and choose “Webcam on a PC”.\n3. Point it at this code." } },
            { "manual", new[] { "A mano:\r\nDirección: {0}\r\nUsuario: {1}\r\nContraseña: {2}", "By hand:\r\nAddress: {0}\r\nUsername: {1}\r\nPassword: {2}" } },
            { "copy_link", new[] { "Copiar para Asómate de PC", "Copy for Asómate on a PC" } },
            { "copied", new[] { "Copiado ✓ Pégalo en Asómate", "Copied ✓ Paste it in Asómate" } },
            { "copy_failed", new[] { "Otro programa está usando el portapapeles. Inténtalo de nuevo.", "Another program is using the clipboard. Try again." } },
            { "qr_private", new[] { "No compartas este código: permite ver tu cámara dentro de tu red.", "Do not share this code: it gives access to your camera inside your network." } },
            { "new_key", new[] { "Cambiar la clave", "Change the password" } },
            { "new_key_question", new[] {
                "Los celulares que ya conectaste dejarán de ver la cámara hasta que escaneen el código nuevo. ¿Cambiar la clave?",
                "Phones you already connected will lose the camera until they scan the new code. Change the password?" } },
            { "firewall_ask", new[] {
                "Windows va a pedir permiso de administrador una sola vez, para que los celulares de tu red puedan ver la cámara. No se abre a Internet.",
                "Windows will ask for administrator permission once, so phones on your network can see the camera. It is not opened to the Internet." } },
            { "firewall_no", new[] { "Sin ese permiso los celulares no pueden ver la cámara, así que no se activó.", "Without that permission phones cannot see the camera, so it was not started." } },
            { "engine_failed", new[] {
                "No se pudo preparar el programa. Puede que el antivirus lo haya bloqueado o que falte espacio en el disco.",
                "The program could not be prepared. An antivirus may have blocked it or the disk may be full." } },
            { "save_failed", new[] { "No se pudieron guardar los ajustes", "The settings could not be saved" } },
            { "tray_hint", new[] { "Sigo vigilando aquí, junto al reloj. Para cerrar del todo: clic derecho, Salir.", "Still watching from here, next to the clock. To close it completely: right-click, Exit." } },
            { "menu_open", new[] { "Abrir", "Open" } },
            { "menu_exit", new[] { "Salir", "Exit" } },
            { "status_off", new[] { "Apagada. Aquí puedes probar la imagen; nadie más la ve.", "Off. You can check the picture here; nobody else sees it." } },
            { "status_starting", new[] { "Encendiendo la webcam…", "Starting the webcam…" } },
            { "status_no_camera", new[] { "La webcam no da imagen. Revisa que esté conectada y que otro programa no la esté usando.", "The webcam gives no picture. Check that it is plugged in and that no other program is using it." } },
            { "status_port", new[] { "Otro programa ya usa los puertos de la cámara. ¿Hay otra Asómate Webcam abierta?", "Another program is already using the camera’s ports. Is another Asómate Webcam open?" } },
            { "status_no_network", new[] { "Esta PC no está conectada a una red.", "This PC is not connected to a network." } },
            { "status_moved", new[] { "Vigilando, pero cambió la dirección de esta PC. Vuelve a escanear el código con el celular.", "Watching, but this PC’s address changed. Scan the code again with the phone." } },
            { "status_waiting", new[] { "Vigilando. Ningún celular conectado.", "Watching. No phone connected." } },
            { "status_one", new[] { "Vigilando. 1 aparato conectado ✓", "Watching. 1 device connected ✓" } },
            { "status_many", new[] { "Vigilando. {0} aparatos conectados ✓", "Watching. {0} devices connected ✓" } },
            { "person", new[] { "Persona detectada", "Person detected" } },
        };

        /// <summary>Codigo elegido, o vacio para seguir el idioma de Windows (si no hay, ingles).</summary>
        public static void Use(string code)
        {
            if (string.IsNullOrEmpty(code)) code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            Translations.All.TryGetValue(code, out other);
            column = code == "es" ? 0 : 1;
        }

        public static string Get(string key)
        {
            string text;
            if (other != null && other.TryGetValue(key, out text)) return text;
            string[] values;
            return All.TryGetValue(key, out values) ? values[column] : key;
        }

        public static string Format(string key, params object[] args)
        {
            return string.Format(Get(key), args);
        }
    }
}
