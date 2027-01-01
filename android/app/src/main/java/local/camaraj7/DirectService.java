package local.camaraj7;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.res.Configuration;
import android.net.ConnectivityManager;
import android.net.Network;
import android.net.NetworkRequest;
import android.net.Uri;
import android.net.wifi.WifiManager;
import android.os.Handler;
import android.os.IBinder;
import android.os.Looper;
import android.os.PowerManager;
import android.os.SystemClock;
import android.util.Log;
import android.widget.Toast;

import java.io.IOException;
import java.util.HashMap;
import java.util.HashSet;
import java.util.Map;
import java.util.Set;
import java.util.concurrent.ConcurrentHashMap;

/** Escucha los eventos de las camaras activas por la red local, sin pasar por Internet. */
public class DirectService extends Service {
    private static final String EXTRA_RESTART = "restart";
    private static final String ACTION_WATCH = "vigilancia";
    private static final String TAG = "CamaraJ7";
    private static final String CHANNEL = "directo";
    private static final String LOST_CHANNEL = "conexion";
    /** Un corte corto no molesta; pasado este tiempo se avisa. */
    private static final long LOST_MS = 3 * 60_000L;
    private static final int SUBSCRIPTION_MIN = 10;
    private static final long RENEW_MS = 8 * 60_000L;
    private static final int PULL_SECONDS = 20;
    private static final long STUCK_MS = 60_000;
    private static final long MAX_RETRY_MS = 5 * 60_000L;
    // La camara puede bloquear el acceso tras varios intentos con mala clave.
    private static final long AUTH_RETRY_MS = 30 * 60_000L;

    /** Como va cada camara: textos (R.string) para la pantalla de inicio. */
    private static final Map<Integer, Integer> statuses = new ConcurrentHashMap<>();

    /** Uno por camara; si una falla o tarda, las demas siguen. */
    private final Map<Integer, Worker> workers = new HashMap<>();
    private PowerManager.WakeLock wakeLock;
    private WifiManager.WifiLock wifiLock;
    /** Al volver la red se reintenta enseguida, sin esperar al proximo turno. */
    private final ConnectivityManager.NetworkCallback network =
            new ConnectivityManager.NetworkCallback() {
                @Override
                public void onAvailable(Network n) {
                    for (Worker worker : workers.values()) worker.retryNow();
                }
            };

    static int status(int camera) {
        Integer status = statuses.get(camera);
        return status == null ? R.string.status_off : status;
    }

    /** Arranca o detiene el servicio segun los ajustes guardados. */
    static void sync(Context context) { sync(context, 0); }

    /** Igual que sync, pero con esa camara empieza de nuevo aunque sus datos sean los mismos. */
    static void sync(Context context, int restart) {
        Intent intent = new Intent(context, DirectService.class).putExtra(EXTRA_RESTART, restart);
        if (!new Settings(context).watched().isEmpty()) {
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
        getSystemService(ConnectivityManager.class).registerNetworkCallback(
                new NetworkRequest.Builder().build(), network, new Handler(Looper.getMainLooper()));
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
        NotificationManager manager = getSystemService(NotificationManager.class);
        manager.createNotificationChannel(channel);
        manager.createNotificationChannel(new NotificationChannel(LOST_CHANNEL,
                text.getString(R.string.lost_channel), NotificationManager.IMPORTANCE_DEFAULT));
        Notification notification = new Notification.Builder(this, CHANNEL)
                .setSmallIcon(R.drawable.ic_notice)
                .setContentTitle(text.getString(R.string.app_name))
                .setContentText(text.getString(R.string.waiting))
                .setContentIntent(PendingIntent.getActivity(this, 0,
                        new Intent(this, MainActivity.class), PendingIntent.FLAG_IMMUTABLE))
                .setOngoing(true)
                .addAction(new Notification.Action.Builder(null, text.getString(
                        Corner.isWatching() ? R.string.watch_stop : R.string.watch_mode),
                        PendingIntent.getService(this, 1,
                                new Intent(this, DirectService.class).setAction(ACTION_WATCH),
                                PendingIntent.FLAG_IMMUTABLE)).build())
                .build();
        startForeground(1, notification);
    }

    /** Se pulso el boton de la notificacion. */
    @SuppressWarnings({"deprecation", "MissingPermission"})
    private void toggleWatch() {
        // Recoge la barra de notificaciones, que taparia el video.
        sendBroadcast(new Intent(Intent.ACTION_CLOSE_SYSTEM_DIALOGS));
        if (android.provider.Settings.canDrawOverlays(this)) {
            Corner.toggleWatch(this);
            return;
        }
        Toast.makeText(this, Language.wrap(this).getString(R.string.allow_overlay),
                Toast.LENGTH_LONG).show();
        startActivity(new Intent(android.provider.Settings.ACTION_MANAGE_OVERLAY_PERMISSION,
                Uri.parse("package:" + getPackageName())).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
    }

    @Override
    public int onStartCommand(Intent intent, int flags, int startId) {
        showNotification();
        if (intent != null && ACTION_WATCH.equals(intent.getAction())) toggleWatch();
        Map<Integer, Worker> keep = new HashMap<>();
        // Sin intent cuando es Android quien lo vuelve a abrir.
        int restart = intent == null ? 0 : intent.getIntExtra(EXTRA_RESTART, 0);
        for (Camera camera : new Settings(this).watched()) {
            // Si nada cambio, se conserva la conexion que ya funciona.
            Worker worker = workers.get(camera.id);
            boolean same = worker != null && worker.isAlive() && worker.matches(camera)
                    && camera.id != restart;
            keep.put(camera.id, same ? worker : new Worker(camera));
        }
        for (Worker old : workers.values()) {
            if (keep.get(old.id) != old) old.quit();
        }
        workers.clear();
        workers.putAll(keep);
        if (workers.isEmpty()) {
            stopSelf();
            return START_NOT_STICKY;
        }
        for (Worker worker : workers.values()) {
            if (worker.getState() == Thread.State.NEW) worker.start();
        }
        return START_STICKY;
    }

    @Override
    public void onDestroy() {
        getSystemService(ConnectivityManager.class).unregisterNetworkCallback(network);
        for (Worker worker : workers.values()) worker.quit();
        workers.clear();
        if (wifiLock.isHeld()) wifiLock.release();
        if (wakeLock.isHeld()) wakeLock.release();
        super.onDestroy();
    }

    private final class Worker extends Thread {
        private final int id;
        private final String host;
        private final String user;
        private final String password;
        /** Principio de cada linea del registro, con el numero de la camara. */
        private final String log;
        private final Set<String> known = new HashSet<>();
        private volatile boolean running = true;
        private volatile Onvif onvif;
        private final boolean anyMotion;
        /** Ultima vez que cada tipo de deteccion estuvo activa; sin entrada = inactiva. */
        private final Map<String, Long> active = new HashMap<>();
        private boolean streamsKnown;
        private boolean seesPeople;
        private boolean generic;
        private long connectedAt;
        /** Ultima respuesta de la camara; -1 si aun no hubo ninguna. */
        private long lastContact = -1;
        /** El corte fue corto: lo que se sabia de la camara sigue valiendo. */
        private boolean resumed;
        /** Desde cuando no hay conexion; 0 si la hay. */
        private long downSince;
        /** Motivo ya avisado (R.string), o 0 si no se ha avisado. */
        private int lostReason;
        private boolean rejected;
        private boolean wake;

        Worker(Camera camera) {
            super("directo " + camera.id);
            id = camera.id;
            host = camera.host;
            user = camera.user;
            password = camera.password();
            anyMotion = camera.anyMotion;
            log = "Directo " + id + ": ";
        }

        boolean matches(Camera c) {
            return running && host.equals(c.host) && user.equals(c.user)
                    && password.equals(c.password()) && anyMotion == c.anyMotion;
        }

        synchronized void quit() {
            running = false;
            statuses.remove(id);
            getSystemService(NotificationManager.class).cancel(noticeId());
            interrupt();
            Onvif o = onvif;
            // Cerrar la red no se permite en el hilo principal.
            if (o != null) new Thread(o::close).start();
        }

        private synchronized void setStatus(int text) {
            if (running) statuses.put(id, text);
        }

        private int noticeId() { return 100 + id; }

        /** Con la clave rechazada no se insiste: la camara podria bloquear el acceso. */
        synchronized void retryNow() {
            if (rejected) return;
            wake = true;
            notifyAll();
        }

        /** Espera; devuelve true si volvio la red antes de tiempo. */
        private synchronized boolean pause(long ms) throws InterruptedException {
            // Un aviso de red anterior al rechazo no debe gastar otro intento.
            if (rejected) wake = false;
            long end = SystemClock.elapsedRealtime() + ms;
            while (!wake) {
                long left = end - SystemClock.elapsedRealtime();
                if (left <= 0) return false;
                wait(left);
            }
            wake = false;
            return true;
        }

        /** Avisa si ya paso el limite; si no, acorta la espera para avisar a tiempo. */
        private long checkLost(long wait) {
            long now = SystemClock.elapsedRealtime();
            if (downSince == 0) downSince = now;
            long left = downSince + LOST_MS - now;
            if (rejected || left <= 0) {
                showLost(rejected ? R.string.status_rejected : R.string.lost_text);
                return wait;
            }
            return lostReason != 0 ? wait : Math.min(wait, left);
        }

        private synchronized void showLost(int reason) {
            if (!running || lostReason == reason) return;
            Camera camera = new Settings(DirectService.this).camera(id);
            if (camera == null) return;
            if (lostReason == 0) History.add(DirectService.this, id, History.LOST);
            lostReason = reason;
            Log.w(TAG, log + "aviso de camara sin conexion");
            Context text = Language.wrap(DirectService.this);
            getSystemService(NotificationManager.class).notify(noticeId(),
                    new Notification.Builder(DirectService.this, LOST_CHANNEL)
                            .setSmallIcon(android.R.drawable.stat_notify_error)
                            .setContentTitle(text.getString(R.string.lost_title, camera.name))
                            .setContentText(text.getString(reason))
                            .setStyle(new Notification.BigTextStyle()
                                    .bigText(text.getString(reason)))
                            .setContentIntent(PendingIntent.getActivity(DirectService.this, 0,
                                    new Intent(DirectService.this, MainActivity.class),
                                    PendingIntent.FLAG_IMMUTABLE))
                            .build());
        }

        private synchronized void connectionBack() {
            downSince = 0;
            rejected = false;
            wake = false;
            if (!running) return;
            // Tambien quita el que pudo quedar de antes de reiniciarse la app.
            getSystemService(NotificationManager.class).cancel(noticeId());
            if (lostReason != 0) History.add(DirectService.this, id, History.BACK);
            lostReason = 0;
        }

        /** Averigua el puerto y, si no es una Tapo, de donde sacar el video. */
        private void findCamera() throws IOException {
            Settings settings = new Settings(DirectService.this);
            Camera saved = settings.camera(id);
            int lastPort = saved == null ? 0 : saved.onvifPort;
            int port = onvif.connect(lastPort);
            generic = port != Onvif.TAPO_PORT;
            if (streamsKnown && port == lastPort) return;
            Onvif.Stream[] streams = {null, null};
            if (generic) {
                try {
                    streams = onvif.streams();
                    // La ruta no se anota: en algunas camaras incluye la clave.
                    Log.i(TAG, log + "camara generica, ONVIF " + port
                            + ", video " + streams[1].port);
                } catch (Onvif.AuthException e) {
                    throw e;
                } catch (IOException e) {
                    // Los avisos pueden funcionar igual; se conserva lo que ya se sabia.
                    Log.w(TAG, log + "sin direccion de video: " + e.getMessage());
                    return;
                }
            }
            if (!running) return;
            try {
                settings.saveAddress(id, host, port, streams[0], streams[1]);
                streamsKnown = true;
            } catch (java.security.GeneralSecurityException e) {
                Log.w(TAG, log + "no se guardo la camara");
            }
        }

        @Override
        public void run() {
            long retry = 5_000;
            while (running) {
                long wait;
                try {
                    setStatus(R.string.status_connecting);
                    onvif = new Onvif(host, user, password);
                    findCamera();
                    onvif.subscribe(SUBSCRIPTION_MIN);
                    Log.i(TAG, log + "conectado");
                    setStatus(R.string.status_connected);
                    connectionBack();
                    retry = 5_000;
                    connectedAt = SystemClock.elapsedRealtime();
                    resumed = lastContact >= 0 && connectedAt - lastContact < STUCK_MS;
                    lastContact = connectedAt;
                    long end = connectedAt + RENEW_MS;
                    while (running && SystemClock.elapsedRealtime() < end) {
                        long before = SystemClock.elapsedRealtime();
                        java.util.List<Onvif.Event> events = onvif.pull(PULL_SECONDS);
                        lastContact = SystemClock.elapsedRealtime();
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
                    Log.w(TAG, log + "usuario o clave rechazados");
                    setStatus(R.string.status_rejected);
                    rejected = true;
                    wait = AUTH_RETRY_MS;
                } catch (IOException | RuntimeException e) {
                    if (!running) break;
                    rejected = false;
                    Log.w(TAG, log + e.getClass().getSimpleName() + " " + e.getMessage());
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
                    if (pause(checkLost(wait))) retry = 5_000;
                } catch (InterruptedException e) {
                    break;
                }
            }
        }

        private void handle(Onvif.Event event) {
            if (known.size() < 50 && known.add(event.topic + event.name)) {
                Log.i(TAG, log + "tipo de evento " + event.topic + " " + event.name);
            }
            Detection kind = Detection.of(event.topic, event.name, event.value);
            if (kind == Detection.NONE) return;
            if (kind == Detection.PERSON && !seesPeople) {
                seesPeople = true;
                setStatus(R.string.status_connected);
            }
            if (kind == Detection.MOTION && !anyMotion) {
                // Se avisa en los ajustes: asi como esta, esta camara no abriria el video nunca.
                if (generic && !seesPeople) setStatus(R.string.status_motion_only);
                return;
            }
            boolean now = Detection.isTrue(event.value);
            long time = SystemClock.elapsedRealtime();
            // Cada tipo de movimiento lleva su propio estado; las personas comparten uno.
            String key = kind == Detection.PERSON ? "persona" : event.topic + " " + event.name;
            if (active.size() >= 50 && !active.containsKey(key)) return;
            Long lastTrue = active.get(key);
            // Solo los cambios: la camara repite el mismo estado muchas veces por segundo.
            if (now != (lastTrue != null)) {
                Log.i(TAG, log + event.name + "=" + now + " " + event.operation);
            }
            // Solo cuenta cuando alguien aparece, no mientras sigue ahi.
            boolean appeared = now && (lastTrue == null || time - lastTrue > STUCK_MS);
            if (now) active.put(key, time);
            else active.remove(key);
            // "Initialized" recien conectado puede ser el estado previo. Pero la Tapo marca todo asi:
            // si el corte fue corto y antes no habia nadie, es alguien que acaba de llegar.
            boolean oldState = "Initialized".equals(event.operation)
                    && time - connectedAt < 3_000 && (lastTrue != null || !resumed);
            if (!appeared || oldState) return;
            Log.i(TAG, kind == Detection.PERSON ? log + "persona detectada"
                    : log + "movimiento detectado");
            Alert.fromCamera(DirectService.this, id, kind == Detection.PERSON);
        }
    }
}
