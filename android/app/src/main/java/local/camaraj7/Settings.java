package local.camaraj7;

import android.content.Context;
import android.content.SharedPreferences;
import android.net.Uri;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.Base64;

import java.nio.charset.StandardCharsets;
import java.security.GeneralSecurityException;
import java.security.KeyStore;

import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

/**
 * Ajustes guardados solo en el telefono, en el espacio privado de la app.
 * La contrasena se cifra con una llave del almacen de Android (AndroidKeyStore).
 */
final class Settings {
    private static final String KEY_ALIAS = "camara";
    private static final String CIPHER = "AES/GCM/NoPadding";

    private final SharedPreferences prefs;

    Settings(Context context) {
        prefs = context.getSharedPreferences("camara", Context.MODE_PRIVATE);
    }

    String host() { return prefs.getString("host", ""); }
    String user() { return prefs.getString("user", ""); }
    boolean hasPassword() { return prefs.contains("secret"); }
    boolean highQuality() { return prefs.getBoolean("hq", false); }
    int seconds() { return prefs.getInt("seconds", 90); }
    boolean direct() { return prefs.getBoolean("direct", true); }
    /** Codigo del idioma, o vacio para seguir el del telefono. */
    String language() { return prefs.getString("lang", ""); }

    void saveLanguage(String code) { prefs.edit().putString("lang", code).apply(); }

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

    /** Si password es null se conserva la que ya estaba guardada. */
    void save(String host, String user, String password, boolean hq, int seconds,
            boolean direct)
            throws GeneralSecurityException, java.io.IOException {
        SharedPreferences.Editor editor = prefs.edit();
        if (password != null) editor.putString("secret", encrypt(password));
        editor.putString("host", host)
                .putString("user", user)
                .putBoolean("hq", hq)
                .putInt("seconds", seconds)
                .putBoolean("direct", direct)
                .apply();
    }

    /** No escribir nunca en el registro ni en pantalla. Null si falta algun dato. */
    String password() {
        if (!hasPassword() || user().isEmpty() || !isLocalAddress(host())) return null;
        try {
            return decrypt(prefs.getString("secret", ""));
        } catch (GeneralSecurityException | java.io.IOException | IllegalArgumentException e) {
            return null;
        }
    }

    /** Contiene la clave: mismas precauciones que password(). */
    Uri streamUri() {
        String password = password();
        if (password == null) return null;
        return Uri.parse("rtsp://" + Uri.encode(user()) + ":" + Uri.encode(password)
                + "@" + host() + ":554/" + (highQuality() ? "stream1" : "stream2"));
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
