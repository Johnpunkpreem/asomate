package local.camaraj7;

import android.net.Uri;

/** Una camara guardada, tal como estaba al leerla. Para cambiarla se usa Settings. */
final class Camera {
    // Se guardan: no cambiar los numeros.
    static final int TAPO = 0;
    static final int WEBCAM = 1;
    static final int GENERIC = 2;

    /** 0 si todavia no se ha guardado. */
    int id;
    int type = TAPO;
    String name = "";
    String host = "";
    String user = "";
    boolean enabled = true;
    boolean highQuality;
    boolean anyMotion;
    /** Abrir el video tambien con los avisos de la app Tapo. */
    boolean tapoAlerts = true;
    /** Puerto ONVIF que funciono, o 0 si todavia no se sabe. */
    int onvifPort;

    /** Cifrados; se leen con password() y streamUri(). */
    String secret;
    String address;

    boolean hasPassword() { return secret != null; }

    /** No escribir nunca en el registro ni en pantalla. Null si falta algun dato. */
    String password() {
        if (user.isEmpty() || !Settings.isLocalAddress(host)) return null;
        return Settings.reveal(secret);
    }

    /** Las Tapo tienen direcciones conocidas; a las demas hay que preguntarles una vez. */
    boolean needsAddress() { return type != TAPO && onvifPort == 0; }

    /** Contiene la clave: mismas precauciones que password(). */
    Uri streamUri() {
        String password = password();
        if (password == null) return null;
        String where = Settings.reveal(address);
        if (where == null) {
            where = type == WEBCAM ? "8554/video" : highQuality ? "554/stream1" : "554/stream2";
        }
        return Uri.parse("rtsp://" + Uri.encode(user) + ":" + Uri.encode(password)
                + "@" + host + ":" + where);
    }
}
