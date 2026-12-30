package local.camaraj7;

import android.content.Context;
import android.os.PowerManager;
import android.os.SystemClock;

import java.util.HashMap;
import java.util.Map;

/** Enciende la pantalla y abre el video, venga el aviso de la camara o de Tapo. */
final class Alert {
    private static final long SCREEN_ON_MS = 10_000;
    private static final long SAME_EVENT_MS = 25_000;
    // Tapo y el directo avisan casi a la vez; tambien la camara repite el aviso.
    private static final long REPEAT_MS = 3_000;

    /** Por camara: lo de una no debe tapar los avisos de otra. */
    private static final Map<Integer, Long> lastDirect = new HashMap<>();
    private static final Map<Integer, Long> lastShown = new HashMap<>();

    private Alert() { }

    static synchronized void fromCamera(Context context, int camera, boolean person) {
        lastDirect.put(camera, SystemClock.elapsedRealtime());
        if (show(context, camera)) {
            History.add(context, camera, person ? History.PERSON : History.MOTION);
        }
    }

    /** El aviso de Tapo suele llegar despues del directo: si es el mismo evento, se ignora. */
    static synchronized boolean fromTapo(Context context, int camera) {
        if (recent(lastDirect, camera, SAME_EVENT_MS)) return false;
        if (!show(context, camera)) return false;
        History.add(context, camera, History.PERSON);
        return true;
    }

    private static boolean recent(Map<Integer, Long> times, int camera, long limit) {
        Long last = times.get(camera);
        return last != null && SystemClock.elapsedRealtime() - last < limit;
    }

    @SuppressWarnings("deprecation")
    private static boolean show(Context context, int camera) {
        if (recent(lastShown, camera, REPEAT_MS)) return false;
        lastShown.put(camera, SystemClock.elapsedRealtime());
        // Con el video ya abierto a pantalla completa, el aviso se suma ahi.
        if (!CameraActivity.isVisible() && Corner.applies(context)) {
            Corner.alert(context, camera);
            return true;
        }
        PowerManager power = context.getSystemService(PowerManager.class);
        power.newWakeLock(PowerManager.SCREEN_BRIGHT_WAKE_LOCK
                | PowerManager.ACQUIRE_CAUSES_WAKEUP, "camaraj7:aviso").acquire(SCREEN_ON_MS);
        CameraActivity.show(context, camera);
        return true;
    }
}
