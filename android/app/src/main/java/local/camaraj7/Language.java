package local.camaraj7;

import android.content.Context;
import android.content.res.Configuration;

import java.util.Locale;

/**
 * Idioma elegido en la app. Para agregar otro: crear res/values-xx/strings.xml
 * y anadirlo a CODES y NAMES.
 */
final class Language {
    /** El primero, vacio, sigue el idioma del telefono. */
    static final String[] CODES = {"", "es", "en", "pt", "fr", "it", "de"};
    /** Cada idioma en su propio nombre; el del automatico esta en los textos. */
    static final String[] NAMES = {null, "Español", "English", "Português", "Français", "Italiano",
            "Deutsch"};

    private Language() { }

    /** Cambio que hay que aplicar, o null si se sigue el idioma del telefono. */
    static Configuration override(Context context) {
        String code = new Settings(context).language();
        if (code.isEmpty()) return null;
        Configuration config = new Configuration();
        config.setLocale(new Locale(code));
        return config;
    }

    /** Para textos fuera de una pantalla, como la notificacion. */
    static Context wrap(Context context) {
        Configuration config = override(context);
        return config == null ? context : context.createConfigurationContext(config);
    }
}
