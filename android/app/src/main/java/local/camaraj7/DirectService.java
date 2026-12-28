package local.camaraj7;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.res.Configuration;
import android.net.wifi.WifiManager;
import android.os.IBinder;
import android.os.PowerManager;
import android.os.SystemClock;
import android.util.Log;

import java.io.IOException;
import java.util.HashSet;
import java.util.Set;

/** Escucha los eventos de la camara por la red local, sin pasar por Internet. */
public class DirectService extends Service {
    private static final String TAG = "CamaraJ7";
    private static final String CHANNEL = "directo";
    private static final int SUBSCRIPTION_MIN = 10;
    private static final long RENEW_MS = 8 * 60_000L;
    private static final int PULL_SECONDS = 20;
    private static final long STUCK_MS = 60_000;
    private static final long MAX_RETRY_MS = 5 * 60_000L;
    // La camara puede bloquear el acceso tras varios intentos con mala clave.
    private static final long AUTH_RETRY_MS = 30 * 60_000L;

    /** Texto (R.string) para la pantalla de ajustes. */
    static volatile int status = R.string.status_off;

    private Worker worker;
    private PowerManager.WakeLock wakeLock;
    private WifiManager.WifiLock wifiLock;

    /** Arranca o detiene el servicio segun los ajustes guardados. */
    static void sync(Context context) {
        Settings settings = new Settings(context);
        Intent intent = new Intent(context, DirectService.class);
        if (settings.direct() && settings.password() != null) {
            try {
                context.startForegroundService(intent);
            } catch (RuntimeException e) {
                // Android nuevo puede impedirlo en segundo plano; queda Tapo como respaldo.
                Log.w(TAG, "Directo: no se pudo iniciar");
            }
        } else {
            context.stopService(intent);
        }
    }

    @Override
    public IBinder onBind(Intent intent) { return null; }

    @Override
    @SuppressWarnings("deprecation")
    public void onCreate() {
        super.onCreate();
        showNotification();

        wakeLock = getSystemService(PowerManager.class)
                .newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "camaraj7:directo");
        wakeLock.acquire();
        wifiLock = ((WifiManager) getApplicationContext().getSystemService(WIFI_SERVICE))
                .createWifiLock(WifiManager.WIFI_MODE_FULL_HIGH_PERF, "camaraj7:directo");
        wifiLock.acquire();
    }

    /** Cambio el idioma del telefono. */
    @Override
    public void onConfigurationChanged(Configuration config) {
        super.onConfigurationChanged(config);
        showNotification();
    }

    /** Repetirla solo actualiza los textos al idioma actual. */
    private void showNotification() {
        Context text = Language.wrap(this);
        NotificationChannel channel = new NotificationChannel(
                CHANNEL, text.getString(R.string.channel_name), NotificationManager.IMPORTANCE_LOW);
        getSystemService(NotificationManager.class).createNotificationChannel(channel);
        Notification notification = new Notification.Builder(this, CHANNEL)
                .setSmallIcon(android.R.drawable.ic_menu_camera)
                .setContentTitle(text.getString(R.string.app_name))
                .setContentText(text.getString(R.string.waiting))
                .setContentIntent(PendingIntent.getActivity(this, 0,
                        new Intent(this, MainActivity.class), PendingIntent.FLAG_IMMUTABLE))
                .setOngoing(true)
                .build();
        startForeground(1, notification);
    }

    @Override
    public int onStartCommand(Intent intent, int flags, int startId) {
        showNotification();
        Settings s = new Settings(this);
        String password = s.password();
        if (!s.direct() || password == null) {
            stopSelf();
            return START_NOT_STICKY;
        }
        // Si nada cambio, se conserva la conexion que ya funciona.
        if (worker != null && worker.isAlive() && worker.matches(s.host(), s.user(), password)) {
            return START_STICKY;
        }
        if (worker != null) worker.quit();
        worker = new Worker(s.host(), s.user(), password);
        worker.start();
        return START_STICKY;
    }

    @Override
    public void onDestroy() {
        if (worker != null) worker.quit();
        status = R.string.status_off;
        if (wifiLock.isHeld()) wifiLock.release();
        if (wakeLock.isHeld()) wakeLock.release();
        super.onDestroy();
    }

    private final class Worker extends Thread {
        private final String host;
        private final String user;
        private final String password;
        private final Set<String> known = new HashSet<>();
        private volatile boolean running = true;
        private volatile Onvif onvif;
        private boolean person;
        private long lastTrue;
        private long connectedAt;

        Worker(String host, String user, String password) {
            super("directo");
            this.host = host;
            this.user = user;
            this.password = password;
        }

        boolean matches(String h, String u, String p) {
            return running && host.equals(h) && user.equals(u) && password.equals(p);
        }

        void quit() {
            running = false;
            interrupt();
            Onvif o = onvif;
            // Cerrar la red no se permite en el hilo principal.
            if (o != null) new Thread(o::close).start();
        }

        private void setStatus(int text) {
            if (running) status = text;
        }

        @Override
        public void run() {
            long retry = 5_000;
            while (running) {
                long wait;
                try {
                    setStatus(R.string.status_connecting);
                    onvif = new Onvif(host, user, password);
                    onvif.subscribe(SUBSCRIPTION_MIN);
                    if (status != R.string.status_connected) Log.i(TAG, "Directo: conectado");
                    setStatus(R.string.status_connected);
                    retry = 5_000;
                    connectedAt = SystemClock.elapsedRealtime();
                    long end = connectedAt + RENEW_MS;
                    while (running && SystemClock.elapsedRealtime() < end) {
                        long before = SystemClock.elapsedRealtime();
                        java.util.List<Onvif.Event> events = onvif.pull(PULL_SECONDS);
                        for (Onvif.Event event : events) handle(event);
                        // Algunas camaras contestan al instante aunque no haya nada.
                        if (events.isEmpty() && SystemClock.elapsedRealtime() - before < 300) {
                            Thread.sleep(300);
                        }
                    }
                    onvif.unsubscribe();
                    continue;
                } catch (InterruptedException e) {
                    break;
                } catch (Onvif.AuthException e) {
                    Log.w(TAG, "Directo: usuario o clave rechazados");
                    setStatus(R.string.status_rejected);
                    wait = AUTH_RETRY_MS;
                } catch (IOException | RuntimeException e) {
                    if (!running) break;
                    Log.w(TAG, "Directo: " + e.getClass().getSimpleName() + " " + e.getMessage());
                    setStatus(R.string.status_retrying);
                    if (connectedAt > 0
                            && SystemClock.elapsedRealtime() - connectedAt > 30_000) {
                        // Funcionaba y se corto: se vuelve a conectar casi al instante.
                        wait = 200;
                    } else {
                        wait = retry;
                        retry = Math.min(retry * 2, MAX_RETRY_MS);
                    }
                    connectedAt = 0;
                }
                try {
                    Thread.sleep(wait);
                } catch (InterruptedException e) {
                    break;
                }
            }
        }

        private void handle(Onvif.Event event) {
            if (known.size() < 50 && known.add(event.topic + event.name)) {
                Log.i(TAG, "Directo: tipo de evento " + event.topic + " " + event.name);
            }
            if (!"IsPeople".equals(event.name)) return;
            boolean now = "true".equalsIgnoreCase(event.value) || "1".equals(event.value);
            long time = SystemClock.elapsedRealtime();
            // Solo los cambios: la camara repite el mismo estado muchas veces por segundo.
            if (now != person) Log.i(TAG, "Directo: IsPeople=" + now + " " + event.operation);
            // Solo cuenta cuando alguien aparece, no mientras sigue ahi.
            boolean appeared = now && (!person || time - lastTrue > STUCK_MS);
            person = now;
            if (now) lastTrue = time;
            // "Initialized" recien conectado es el estado previo, no una deteccion nueva.
            boolean oldState = "Initialized".equals(event.operation)
                    && time - connectedAt < 3_000;
            if (!appeared || oldState) return;
            Log.i(TAG, "Directo: persona detectada");
            Alert.fromCamera(DirectService.this);
        }
    }
}
