package local.camaraj7;

import android.app.Notification;
import android.service.notification.NotificationListenerService;
import android.service.notification.StatusBarNotification;
import android.util.Log;

import java.util.Locale;

/** Espera el aviso "Person Detected" de Tapo. Ignora los avisos de las demas apps. */
public class TapoListener extends NotificationListenerService {
    private static final String TAG = "CamaraJ7";
    private static final String TAPO = "com.tplink.iot";

    /** Android conecta este servicio al encender el telefono; de paso arranca el directo. */
    @Override
    public void onListenerConnected() {
        DirectService.sync(this);
    }

    @Override
    public void onNotificationPosted(StatusBarNotification sbn) {
        if (sbn == null || !TAPO.equals(sbn.getPackageName())) return;
        CharSequence title = sbn.getNotification().extras.getCharSequence(Notification.EXTRA_TITLE);
        if (title == null) return;
        String text = title.toString().toLowerCase(Locale.ROOT);
        // "Person Detected" en ingles, "Persona detectada" en espanol; en portugues seria "pessoa" (sin comprobar).
        if (!text.contains("person") && !text.contains("pessoa")) return;
        CharSequence body = sbn.getNotification().extras.getCharSequence(Notification.EXTRA_TEXT);
        // Sin ninguna Tapo activa el aviso se deja como esta.
        Camera camera = new Settings(this).tapoFor(title + " " + body);
        if (camera == null) return;

        boolean shown = Alert.fromTapo(this, camera.id);
        Log.i(TAG, "Aviso de persona recibido" + (shown ? "" : " (ya atendido por el directo)"));
        // Android descarta avisos nuevos de una app cuando se le acumulan demasiados,
        // asi que se retira el que ya se atendio. El evento sigue en la app Tapo.
        cancelNotification(sbn.getKey());
    }
}
