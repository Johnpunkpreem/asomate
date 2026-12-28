package local.camaraj7;

import android.content.Context;
import android.os.PowerManager;
import android.os.SystemClock;

/** Enciende la pantalla y abre el video, venga el aviso de la camara o de Tapo. */
final class Alert {
    private static final long SCREEN_ON_MS = 10_000;
    private static final long SAME_EVENT_MS = 25_000;
    // Tapo y el directo avisan casi a la vez; tambien la camara repite el aviso.
    private static final long REPEAT_MS = 3_000;

    private static long lastDirect = -SAME_EVENT_MS;
    private static long lastShown = -REPEAT_MS;

    private Alert() { }

    static synchronized void fromCamera(Context context) {
        lastDirect = SystemClock.elapsedRealtime();
        show(context);
    }

    /** El aviso de Tapo suele llegar despues del directo: si es el mismo evento, se ignora. */
    static synchronized boolean fromTapo(Context context) {
        if (SystemClock.elapsedRealtime() - lastDirect < SAME_EVENT_MS) return false;
        return show(context);
    }

    @SuppressWarnings("deprecation")
    private static boolean show(Context context) {
        long now = SystemClock.elapsedRealtime();
        if (now - lastShown < REPEAT_MS) return false;
        lastShown = now;
        PowerManager power = context.getSystemService(PowerManager.class);
        power.newWakeLock(PowerManager.SCREEN_BRIGHT_WAKE_LOCK
                | PowerManager.ACQUIRE_CAUSES_WAKEUP, "camaraj7:aviso").acquire(SCREEN_ON_MS);
        CameraActivity.show(context);
        return true;
    }
}
