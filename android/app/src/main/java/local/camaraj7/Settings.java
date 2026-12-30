package local.camaraj7;

import android.content.Context;
import android.content.SharedPreferences;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.Base64;

import java.nio.charset.StandardCharsets;
import java.security.GeneralSecurityException;
import java.security.KeyStore;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;

import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

/**
 * Ajustes guardados solo en el telefono, en el espacio privado de la app.
 * Cada camara guarda sus datos por separado, con su numero delante ("c2_host").
 * Las contrasenas se cifran con una llave del almacen de Android (AndroidKeyStore).
 */
final class Settings {
    private static final String KEY_ALIAS = "camara";
    private static final String CIPHER = "AES/GCM/NoPadding";
    /** Todo lo que se guarda de una camara; sirve para borrarla completa. */
    private static final String[] FIELDS = {"type", "name", "host", "user", "secret", "on", "hq",
            "motion", "tapo", "cam_host", "cam_port", "cam_low", "cam_high"};
    /** Lo que guardaban las versiones hasta la 1.8, con una sola camara. */
    private static final String[] OLD = {"host", "user", "secret", "hq", "direct", "motion",
            "cam_host", "cam_port", "cam_low", "cam_high"};
    private static final Object LOCK = new Object();

    private final SharedPreferences prefs;

    Settings(Context context) {
        prefs = context.getSharedPreferences("camara", Context.MODE_PRIVATE);
        synchronized (LOCK) {
            if (!prefs.contains("cams")) migrate(context);
        }
    }

    /** Pasa la unica camara de antes a la lista, con su clave cifrada tal como estaba. */
    private void migrate(Context context) {
        SharedPreferences.Editor editor = prefs.edit();
        String ids = "";
        if (prefs.contains("secret")) {
            ids = "1";
            String host = prefs.getString("host", "");
            int port = host.equals(prefs.getString("cam_host", "")) ? prefs.getInt("cam_port", 0) : 0;
            String low = prefs.getString("cam_low", null);
            String where = reveal(low);
            int type = port == 0 || port == Onvif.TAPO_PORT ? Camera.TAPO
                    : "8554/video".equals(where) ? Camera.WEBCAM : Camera.GENERIC;
            editor.putInt("c1_type", type)
                    .putString("c1_name", context.getString(typeName(type)))
                    .putString("c1_host", host)
                    .putString("c1_user", prefs.getString("user", ""))
                    .putString("c1_secret", prefs.getString("secret", ""))
                    .putBoolean("c1_on", true)
                    .putBoolean("c1_hq", prefs.getBoolean("hq", false))
                    .putBoolean("c1_motion", prefs.getBoolean("motion", false))
                    .putBoolean("c1_tapo", true);
            if (port != 0) {
                editor.putString("c1_cam_host", host).putInt("c1_cam_port", port)
                        .putString("c1_cam_low", low)
                        .putString("c1_cam_high", prefs.getString("cam_high", null));
            }
        }
        for (String key : OLD) editor.remove(key);
        editor.putInt("last_id", ids.isEmpty() ? 0 : 1).putString("cams", ids).commit();
    }

    static int typeName(int type) {
        return type == Camera.TAPO ? R.string.type_tapo
                : type == Camera.WEBCAM ? R.string.type_webcam : R.string.type_generic;
    }

    int seconds() { return prefs.getInt("seconds", 90); }

    void saveSeconds(int seconds) { prefs.edit().putInt("seconds", seconds).apply(); }

    /** Modo Trabajo: con el telefono en uso, los avisos salen en una esquina. */
    boolean work() { return prefs.getBoolean("work", false); }

    void saveWork(boolean on) { prefs.edit().putBoolean("work", on).apply(); }

    /** Video pequeno, o solo un icono. */
    boolean workVideo() { return prefs.getBoolean("work_video", true); }

    void saveWorkVideo(boolean video) { prefs.edit().putBoolean("work_video", video).apply(); }

    /** 0 arriba a la izquierda, 1 arriba a la derecha, 2 abajo a la izquierda, 3 abajo a la derecha. */
    int workCorner() { return prefs.getInt("work_corner", 1); }

    void saveWorkCorner(int corner) {
        prefs.edit().putInt("work_corner", corner).putBoolean("work_moved", false).apply();
    }

    /** Se arrastro a otro lugar: manda sobre la esquina hasta que se elija una. */
    boolean workMoved() { return prefs.getBoolean("work_moved", false); }

    /** El lado mas cercano, y las distancias en dp a ese lado y al borde de arriba. */
    boolean workRight() {
        return workMoved() ? prefs.getBoolean("work_right", true) : workCorner() % 2 == 1;
    }

    int workSide() { return prefs.getInt("work_side", 8); }

    int workTop() { return prefs.getInt("work_top", 8); }

    void saveWorkPlace(boolean right, int side, int top) {
        prefs.edit().putBoolean("work_moved", true).putBoolean("work_right", right)
                .putInt("work_side", side).putInt("work_top", top).apply();
    }

    /** 0 pequeno, 1 mediano, 2 grande. */
    int workSize() { return prefs.getInt("work_size", 0); }

    void saveWorkSize(int size) { prefs.edit().putInt("work_size", size).apply(); }

    /** La que sale en video en la esquina; sin elegir, la primera activa. 0 si no hay camaras. */
    int mainCamera() {
        int chosen = prefs.getInt("main_cam", 0);
        List<Camera> all = cameras();
        for (Camera c : all) if (c.id == chosen) return chosen;
        for (Camera c : all) if (c.enabled) return c.id;
        return all.isEmpty() ? 0 : all.get(0).id;
    }

    void saveMainCamera(int id) { prefs.edit().putInt("main_cam", id).apply(); }

    /** Codigo del idioma, o vacio para seguir el del telefono. */
    String language() { return prefs.getString("lang", ""); }

    void saveLanguage(String code) { prefs.edit().putString("lang", code).apply(); }

    private List<Integer> ids() {
        List<Integer> ids = new ArrayList<>();
        for (String id : prefs.getString("cams", "").split(",")) {
            if (!id.isEmpty()) ids.add(Integer.parseInt(id));
        }
        return ids;
    }

    List<Camera> cameras() {
        synchronized (LOCK) {
            List<Camera> all = new ArrayList<>();
            for (int id : ids()) all.add(read(id));
            return all;
        }
    }

    /** Null si no existe o se elimino. */
    Camera camera(int id) {
        synchronized (LOCK) {
            return ids().contains(id) ? read(id) : null;
        }
    }

    private Camera read(int id) {
        String p = "c" + id + "_";
        Camera c = new Camera();
        c.id = id;
        c.type = prefs.getInt(p + "type", Camera.GENERIC);
        c.name = prefs.getString(p + "name", "");
        c.host = prefs.getString(p + "host", "");
        c.user = prefs.getString(p + "user", "");
        c.secret = prefs.getString(p + "secret", null);
        c.enabled = prefs.getBoolean(p + "on", true);
        // Lo que no se ofrece para un tipo de camara tampoco se aplica.
        c.highQuality = c.type != Camera.WEBCAM && prefs.getBoolean(p + "hq", false);
        c.anyMotion = c.type == Camera.GENERIC && prefs.getBoolean(p + "motion", false);
        c.tapoAlerts = c.type == Camera.TAPO && prefs.getBoolean(p + "tapo", true);
        if (c.host.equals(prefs.getString(p + "cam_host", ""))) {
            c.onvifPort = prefs.getInt(p + "cam_port", 0);
            c.address = prefs.getString(p + (c.highQuality ? "cam_high" : "cam_low"), null);
        }
        return c;
    }

    /** Las que hay que vigilar: activas y con todos los datos. */
    List<Camera> watched() {
        List<Camera> ready = new ArrayList<>();
        for (Camera c : cameras()) if (c.enabled && c.password() != null) ready.add(c);
        return ready;
    }

    /** La camara de un aviso de la app Tapo: la que se nombra en el, o la primera. Puede ser null. */
    Camera tapoFor(String notice) {
        Camera first = null;
        for (Camera c : cameras()) {
            if (!c.enabled || !c.tapoAlerts) continue;
            if (notice.toLowerCase(Locale.ROOT).contains(c.name.toLowerCase(Locale.ROOT))) return c;
            if (first == null) first = c;
        }
        return first;
    }

    /** Guarda los datos de una camara; si es nueva le da numero. Sin clave conserva la que tenia. */
    void save(Camera c, String password) throws GeneralSecurityException, java.io.IOException {
        String secret = password == null ? c.secret : encrypt(password);
        synchronized (LOCK) {
            SharedPreferences.Editor editor = prefs.edit();
            if (c.id == 0) {
                // Los numeros no se repiten: un aviso atrasado no puede caer en otra camara.
                c.id = prefs.getInt("last_id", 0) + 1;
                List<Integer> ids = ids();
                ids.add(c.id);
                editor.putInt("last_id", c.id).putString("cams", join(ids));
            }
            String p = "c" + c.id + "_";
            c.secret = secret;
            editor.putInt(p + "type", c.type)
                    .putString(p + "name", c.name)
                    .putString(p + "host", c.host)
                    .putString(p + "user", c.user)
                    .putString(p + "secret", secret)
                    .putBoolean(p + "on", c.enabled)
                    .putBoolean(p + "hq", c.highQuality)
                    .putBoolean(p + "motion", c.anyMotion)
                    .putBoolean(p + "tapo", c.tapoAlerts)
                    .apply();
        }
    }

    void enable(int id, boolean on) {
        synchronized (LOCK) {
            if (ids().contains(id)) prefs.edit().putBoolean("c" + id + "_on", on).apply();
        }
    }

    void delete(int id) {
        synchronized (LOCK) {
            List<Integer> ids = ids();
            ids.remove((Integer) id);
            SharedPreferences.Editor editor = prefs.edit().putString("cams", join(ids));
            for (String field : FIELDS) editor.remove("c" + id + "_" + field);
            editor.apply();
        }
    }

    private static String join(List<Integer> ids) {
        return android.text.TextUtils.join(",", ids);
    }

    /**
     * Lo que se averiguo de la camara; low y high son null en las Tapo (rutas conocidas).
     * Se guarda cifrado porque algunas camaras ponen la clave dentro de la direccion.
     */
    void saveAddress(int id, String host, int port, Onvif.Stream low, Onvif.Stream high)
            throws GeneralSecurityException, java.io.IOException {
        boolean known = low == null || high == null;
        String lowText = known ? null : encrypt(low.port + "/" + low.path);
        String highText = known ? null : encrypt(high.port + "/" + high.path);
        synchronized (LOCK) {
            // Pudo eliminarse mientras se le preguntaba.
            if (!ids().contains(id)) return;
            String p = "c" + id + "_";
            prefs.edit().putString(p + "cam_host", host).putInt(p + "cam_port", port)
                    .putString(p + "cam_low", lowText).putString(p + "cam_high", highText).apply();
        }
    }
    /** Solo direcciones de red local: la clave nunca puede salir a Internet. */
    static boolean isLocalAddress(String host) {
        String[] parts = host.split("\\.", -1);
        if (parts.length != 4) return false;
        int[] n = new int[4];
        for (int i = 0; i < 4; i++) {
            if (!parts[i].matches("[0-9]{1,3}")) return false;
            n[i] = Integer.parseInt(parts[i]);
            if (n[i] > 255) return false;
        }
        return n[0] == 10 || (n[0] == 192 && n[1] == 168)
                || (n[0] == 172 && n[1] >= 16 && n[1] <= 31);
    }

    /** Descifra, o null si no hay nada o no se puede leer. */
    static String reveal(String stored) {
        if (stored == null) return null;
        try {
            return decrypt(stored);
        } catch (GeneralSecurityException | java.io.IOException | IllegalArgumentException e) {
            return null;
        }
    }
    private static SecretKey key() throws GeneralSecurityException, java.io.IOException {
        KeyStore store = KeyStore.getInstance("AndroidKeyStore");
        store.load(null);
        SecretKey existing = (SecretKey) store.getKey(KEY_ALIAS, null);
        if (existing != null) return existing;
        KeyGenerator generator = KeyGenerator.getInstance(
                KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore");
        generator.init(new KeyGenParameterSpec.Builder(KEY_ALIAS,
                KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
                .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
                .setKeySize(256)
                .build());
        return generator.generateKey();
    }

    private static String encrypt(String plain) throws GeneralSecurityException, java.io.IOException {
        Cipher cipher = Cipher.getInstance(CIPHER);
        cipher.init(Cipher.ENCRYPT_MODE, key());
        byte[] data = cipher.doFinal(plain.getBytes(StandardCharsets.UTF_8));
        return Base64.encodeToString(cipher.getIV(), Base64.NO_WRAP) + ":"
                + Base64.encodeToString(data, Base64.NO_WRAP);
    }

    private static String decrypt(String stored) throws GeneralSecurityException, java.io.IOException {
        String[] parts = stored.split(":");
        if (parts.length != 2) throw new GeneralSecurityException("formato");
        Cipher cipher = Cipher.getInstance(CIPHER);
        cipher.init(Cipher.DECRYPT_MODE, key(),
                new GCMParameterSpec(128, Base64.decode(parts[0], Base64.NO_WRAP)));
        return new String(cipher.doFinal(Base64.decode(parts[1], Base64.NO_WRAP)),
                StandardCharsets.UTF_8);
    }
}
