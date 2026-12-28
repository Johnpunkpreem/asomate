package local.camaraj7;

import android.content.Context;
import android.content.SharedPreferences;

import java.util.ArrayList;
import java.util.List;

/** Los ultimos avisos y cortes, guardados solo en el telefono. Sin imagenes. */
final class History {
    static final int PERSON = 0;
    static final int MOTION = 1;
    static final int LOST = 2;
    static final int BACK = 3;
    private static final int MAX = 100;

    static final class Entry {
        long time;
        int kind;
        /** Como se llamaba entonces: la camara pudo cambiar de nombre o eliminarse. */
        String name;
    }

    private History() { }

    private static SharedPreferences prefs(Context context) {
        return context.getSharedPreferences("historial", Context.MODE_PRIVATE);
    }

    static synchronized void add(Context context, int cameraId, int kind) {
        Camera camera = new Settings(context).camera(cameraId);
        if (camera == null) return;
        String[] old = prefs(context).getString("lines", "").split("\n");
        StringBuilder lines = new StringBuilder();
        lines.append(System.currentTimeMillis()).append('\t').append(kind).append('\t')
                .append(camera.name.replaceAll("\\s+", " "));
        for (int i = 0; i < old.length && i < MAX - 1; i++) {
            if (!old[i].isEmpty()) lines.append('\n').append(old[i]);
        }
        prefs(context).edit().putString("lines", lines.toString()).apply();
    }

    /** Del mas nuevo al mas viejo. */
    static synchronized List<Entry> all(Context context) {
        List<Entry> all = new ArrayList<>();
        for (String line : prefs(context).getString("lines", "").split("\n")) {
            String[] parts = line.split("\t", 3);
            if (parts.length != 3) continue;
            Entry entry = new Entry();
            entry.time = Long.parseLong(parts[0]);
            entry.kind = Integer.parseInt(parts[1]);
            entry.name = parts[2];
            all.add(entry);
        }
        return all;
    }

    static synchronized void clear(Context context) {
        prefs(context).edit().clear().apply();
    }
}
