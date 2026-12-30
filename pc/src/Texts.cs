using System.Collections.Generic;
using System.Globalization;

namespace Asomate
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
        static readonly string[] Columns = { "es", "en" };

        static int column;
        /// <summary>Los textos de un idioma que no es espanol ni ingles, o null.</summary>
        static Dictionary<string, string> other;

        static readonly Dictionary<string, string[]> All = new Dictionary<string, string[]>
        {
            { "app_name", new[] { "Asómate", "Asómate" } },
            { "tagline", new[] { "Ver mis cámaras", "Watch my cameras" } },
            { "language_title", new[] { "Idioma / Language", "Idioma / Language" } },
            { "language_auto", new[] { "Automático (idioma de Windows)", "Automatic (Windows language)" } },
            { "camera_label", new[] { "Cámara", "Camera" } },
            { "camera_name", new[] { "Cámara {0}", "Camera {0}" } },
            { "add_camera", new[] { "Agregar cámara…", "Add camera…" } },
            { "paste", new[] { "Pegar conexión de Asómate Webcam", "Paste connection from Asómate Webcam" } },
            { "paste_none", new[] {
                "No hay ninguna conexión copiada.\n\nEn Asómate Webcam pulsa “Conectar un celular o una PC” y luego “Copiar para Asómate de PC”. Después vuelve aquí y pega. Lo copiado se borra a los 3 minutos.",
                "No connection has been copied.\n\nIn Asómate Webcam press “Connect a phone or a PC” and then “Copy for Asómate on a PC”. Then come back here and paste. What was copied is erased after 3 minutes." } },
            { "paste_new", new[] { "¿Conectar “{0}”?\n\nDirección: {1}\nEsta PC mostrará el video cuando vea a una persona.", "Connect “{0}”?\n\nAddress: {1}\nThis PC will show the video when it sees a person." } },
            { "paste_update", new[] { "¿Actualizar “{0}”?\n\nDirección: {1}\nSe cambian su dirección y su contraseña.", "Update “{0}”?\n\nAddress: {1}\nIts address and password will change." } },
            { "account_help", new[] { "¿Cómo consigo el usuario y la contraseña?", "How do I get the username and password?" } },
            { "account_text", new[] {
                "WEBCAM DE UNA PC\nNo hace falta escribirlos: usa “Pegar conexión de Asómate Webcam”.\n\nTAPO\nNo son los de tu cuenta de Tapo o TP-Link. En la app Tapo, toca tu cámara, luego el icono de ajustes y entra en Configuración avanzada → Cuenta de cámara (Advanced Settings → Camera Account). Crea ahí un usuario y una contraseña de 6 a 32 caracteres, y escríbelos aquí. La dirección IP está en la información del dispositivo (Device Info). Las Tapo de batería normalmente no sirven.\n\nOTRAS CÁMARAS\nBusca en su app o en su página un apartado llamado ONVIF, RTSP, “Cuenta de dispositivo” o “Usuarios”. Si no lo hay, prueba los datos que elegiste al instalarla, o mira su etiqueta o su manual. Si trae una contraseña de fábrica, cámbiala antes. Sin ONVIF no sirve con Asómate.",
                "WEBCAM ON A PC\nNo need to type them: use “Paste connection from Asómate Webcam”.\n\nTAPO\nThey are not those of your Tapo or TP-Link account. In the Tapo app, tap your camera, then the settings icon, and go to Advanced Settings → Camera Account. Create a username and a password of 6 to 32 characters there, and type them here. The IP address is under Device Info. Battery-powered Tapo cameras usually do not work.\n\nOTHER CAMERAS\nIn the camera’s app or web page, look for a section called ONVIF, RTSP, “Device account” or “Users”. If there is none, try the details you chose when you set it up, or check its label or manual. If it has a factory password, change it first. Without ONVIF it does not work with Asómate." } },
            { "delete_camera", new[] { "Eliminar", "Delete" } },
            { "delete_question", new[] { "¿Eliminar “{0}”? Se borran sus datos y su contraseña de esta PC.", "Delete “{0}”? Its details and password are erased from this PC." } },
            { "discard_question", new[] { "Hay cambios sin guardar en esta cámara. ¿Descartarlos?", "This camera has unsaved changes. Discard them?" } },
            { "name_label", new[] { "Nombre", "Name" } },
            { "watch_camera", new[] { "Vigilar esta cámara", "Watch this camera" } },
            { "same_address", new[] { "Ya hay una cámara con esa dirección IP", "There is already a camera with that IP address" } },
            { "full_enter", new[] { "Pantalla completa", "Full screen" } },
            { "full_exit", new[] { "Volver al tamaño anterior", "Back to the previous size" } },
            { "connected_count", new[] { "{0} de {1} conectadas", "{0} of {1} connected" } },
            { "lost_title", new[] { "{0} no está vigilando", "{0} is not being watched" } },
            { "lost_text", new[] { "No hay conexión con la cámara. Revisa la red y que la cámara esté encendida. Se sigue reintentando sola.", "There is no connection to the camera. Check the network and that the camera is on. It keeps retrying by itself." } },
            { "search", new[] { "Buscar", "Find" } },
            { "searching", new[] { "Buscando…", "Searching…" } },
            { "search_none", new[] { "No se encontraron cámaras nuevas. Revisa que la cámara esté encendida y en la misma red. En una Tapo, crea antes su “Cuenta de cámara” en la app Tapo.", "No new cameras were found. Check that the camera is on and on the same network. On a Tapo, first create its “Camera account” in the Tapo app." } },
            { "search_no_network", new[] { "Conéctate primero a tu red", "Connect to your network first" } },
            { "donate", new[] { "❤ Donar", "❤ Donate" } },
            { "github_star", new[] { "★ Dar una estrella en GitHub", "★ Star it on GitHub" } },
            { "link_soon", new[] { "Disponible muy pronto", "Coming soon" } },
            { "user_label", new[] { "Usuario de la cámara", "Camera username" } },
            { "password_label", new[] { "Contraseña de la cámara", "Camera password" } },
            { "password_saved_hint", new[] { "Guardada (escribe para cambiarla)", "Saved (type to change it)" } },
            { "show_password", new[] { "Mostrar lo que escribo", "Show what I type" } },
            { "host_label", new[] { "Dirección IP de la cámara", "Camera IP address" } },
            { "seconds_label", new[] { "Segundos de video por aviso", "Seconds of video per alert" } },
            { "high_quality", new[] { "Alta calidad (varias a la vez pueden ir lento)", "High quality (several at once may be slow)" } },
            { "motion_option", new[] { "Avisar con cualquier movimiento, no solo personas", "Alert on any movement, not only people" } },
            { "position_label", new[] { "Dónde aparece el video", "Where the video appears" } },
            { "pos_br", new[] { "Esquina inferior derecha", "Bottom right corner" } },
            { "pos_bl", new[] { "Esquina inferior izquierda", "Bottom left corner" } },
            { "pos_tr", new[] { "Esquina superior derecha", "Top right corner" } },
            { "pos_tl", new[] { "Esquina superior izquierda", "Top left corner" } },
            { "pos_center", new[] { "Centro", "Center" } },
            { "pos_full", new[] { "Pantalla completa", "Full screen" } },
            { "pos_saved", new[] { "Donde la dejé", "Where I left it" } },
            { "position_hint", new[] { "Arrastra el video para moverlo y sus bordes para cambiar el tamaño. Un clic lo cierra. Pasa el mouse por encima y saldrá un botón para verlo en toda la pantalla.", "Drag the video to move it and its edges to resize it. One click closes it. Move the mouse over it to get a full screen button." } },
            { "monitor_label", new[] { "Monitor", "Monitor" } },
            { "monitor_name", new[] { "Monitor {0}", "Monitor {0}" } },
            { "monitor_primary", new[] { "Monitor {0} (principal)", "Monitor {0} (main)" } },
            { "start_windows", new[] { "Iniciar con Windows", "Start with Windows" } },
            { "save", new[] { "Guardar", "Save" } },
            { "test_now", new[] { "Probar ahora", "Test now" } },
            { "direct_status", new[] { "Detección directa: {0}", "Direct detection: {0}" } },
            { "player_ok", new[] { "Reproductor de video: VLC {0} ✓", "Video player: VLC {0} ✓" } },
            { "player_missing", new[] { "Reproductor de video: FALTA. Instala VLC (gratis):", "Video player: MISSING. Install VLC (free):" } },
            { "saved_title", new[] { "Guardado ✓", "Saved ✓" } },
            { "saved_summary", new[] {
                "Cámara: {6}\nUsuario: {0}\nContraseña: guardada ✓ (oculta)\nDirección: {1}\nTiempo de video: {2} segundos\nCalidad: {3}\nDónde aparece: {4}\nIniciar con Windows: {5}",
                "Camera: {6}\nUsername: {0}\nPassword: saved ✓ (hidden)\nAddress: {1}\nVideo time: {2} seconds\nQuality: {3}\nWhere it appears: {4}\nStart with Windows: {5}" } },
            { "quality_high", new[] { "alta", "high" } },
            { "quality_normal", new[] { "normal", "normal" } },
            { "yes", new[] { "sí", "yes" } },
            { "no", new[] { "no", "no" } },
            { "check_fields", new[] { "Revisa el usuario y la dirección IP (debe ser de tu red local)", "Check the username and IP address (it must be on your local network)" } },
            { "enter_password", new[] { "Escribe la contraseña de la cámara", "Enter the camera password" } },
            { "encrypt_failed", new[] { "No se pudo cifrar la contraseña; no se guardó nada", "The password could not be encrypted; nothing was saved" } },
            { "save_failed", new[] { "No se pudieron guardar los ajustes", "The settings could not be saved" } },
            { "not_configured", new[] { "Falta configurar la cámara", "The camera is not set up yet" } },
            { "vlc_missing", new[] { "Falta instalar VLC", "VLC is not installed" } },
            { "video_connecting", new[] { "Conectando…", "Connecting…" } },
            { "video_retrying", new[] { "Sin conexión con la cámara. Reintentando…", "No connection to the camera. Retrying…" } },
            { "video_rejected", new[] { "La cámara rechazó el usuario o la contraseña.\nRevísalos en los ajustes.", "The camera rejected the username or password.\nCheck them in the settings." } },
            { "video_insecure", new[] { "La cámara pidió la contraseña sin protección.\nNo se envió.", "The camera asked for the password unprotected.\nIt was not sent." } },
            { "menu_show", new[] { "Ver la cámara ahora", "View the camera now" } },
            { "menu_all", new[] { "Todas", "All" } },
            { "menu_first", new[] { "Las primeras {0}", "The first {0}" } },
            { "menu_watch", new[] { "Vigilar", "Watch" } },
            { "menu_settings", new[] { "Ajustes…", "Settings…" } },
            { "menu_exit", new[] { "Salir", "Exit" } },
            { "tray_tip", new[] { "Asómate: {0}", "Asómate: {0}" } },
            { "status_off", new[] { "apagada", "off" } },
            { "status_paused", new[] { "en pausa", "paused" } },
            { "status_connecting", new[] { "conectando…", "connecting…" } },
            { "status_connected", new[] { "conectada", "connected" } },
            { "status_motion_only", new[] { "conectada, pero esta cámara solo ha avisado de movimiento. Si no distingue personas, activa «cualquier movimiento»", "connected, but this camera has only reported movement. If it cannot tell people apart, turn on “any movement”" } },
            { "status_rejected", new[] { "la cámara rechazó el usuario o la contraseña", "the camera rejected the username or password" } },
            { "status_retrying", new[] { "sin conexión, reintentando", "no connection, retrying" } },
        };

        /// <summary>Codigo elegido, o vacio para seguir el idioma de Windows (si no hay, ingles).</summary>
        public static void Use(string code)
        {
            if (string.IsNullOrEmpty(code)) code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            Translations.All.TryGetValue(code, out other);
            column = System.Array.IndexOf(Columns, code);
            if (column < 0) column = 1;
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
