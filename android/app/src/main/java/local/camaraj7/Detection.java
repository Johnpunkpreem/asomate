package local.camaraj7;

import java.util.Locale;

/**
 * Que significa un evento ONVIF. Cada fabricante usa sus nombres; Tapo manda "IsPeople" y las
 * genericas suelen poner la persona en el tema (PeopleDetect, HumanShapeDetect) o solo movimiento.
 */
enum Detection {
    NONE, PERSON, MOTION;

    static Detection of(String topic, String name, String value) {
        // Solo interesan los "si o no"; asi se descartan contadores e identificadores.
        if (!isTrue(value) && !"false".equalsIgnoreCase(value) && !"0".equals(value)) return NONE;
        String t = topic.toLowerCase(Locale.ROOT);
        String n = name.toLowerCase(Locale.ROOT);
        if (t.contains("count") || n.contains("count")) return NONE;
        String all = t + " " + n;
        if (all.contains("people") || all.contains("person") || all.contains("human")) {
            return PERSON;
        }
        // IsInside: alguien entro en una zona marcada en la camara.
        if (all.contains("motion") || n.equals("isinside")) return MOTION;
        return NONE;
    }

    static boolean isTrue(String value) {
        return "true".equalsIgnoreCase(value) || "1".equals(value);
    }
}