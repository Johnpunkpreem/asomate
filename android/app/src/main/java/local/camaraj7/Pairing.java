package local.camaraj7;

import android.net.Uri;

/**
 * Lo que trae el QR de Asomate Webcam: asomate://webcam?v=1&h=IP&u=usuario&p=clave&n=nombre
 * Contiene la clave: no escribirlo en el registro.
 */
final class Pairing {
    final String host;
    final String user;
    final String password;
    final String name;

    private Pairing(String host, String user, String password, String name) {
        this.host = host;
        this.user = user;
        this.password = password;
        this.name = name;
    }

    /** Null si el texto no es de Asomate Webcam o le falta algo. */
    static Pairing parse(String text) {
        if (text.length() > 500 || !text.startsWith("asomate://webcam?")) return null;
        Uri uri = Uri.parse(text);
        String host = uri.getQueryParameter("h");
        String user = uri.getQueryParameter("u");
        String password = uri.getQueryParameter("p");
        String name = uri.getQueryParameter("n");
        if (!"1".equals(uri.getQueryParameter("v")) || host == null || user == null
                || password == null || user.isEmpty() || password.length() < 8
                || !Settings.isLocalAddress(host)) return null;
        name = name == null ? "" : name.replaceAll("\\p{Cntrl}", " ").trim();
        if (name.length() > 30) name = name.substring(0, 30);
        return new Pairing(host, user, password, name);
    }

    /**
     * La webcam ya guardada a la que corresponde, o null si es nueva. La clave es distinta en cada
     * PC, asi que sirve para reconocerla aunque haya cambiado de direccion. "editing" es la que se
     * estaba editando, por si cambiaron las dos cosas; 0 si no hay ninguna.
     */
    Camera saved(Settings settings, int editing) {
        Camera sameHost = null;
        for (Camera c : settings.cameras()) {
            if (c.type == Camera.WEBCAM && password.equals(c.password())) return c;
            if (c.host.equals(host)) sameHost = c;
        }
        return sameHost != null ? sameHost : settings.camera(editing);
    }
}
