package local.camaraj7;

import android.app.Activity;
import android.content.Context;
import android.content.Intent;
import android.content.res.Configuration;
import android.graphics.Color;
import android.net.Uri;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.util.Log;
import android.view.Gravity;
import android.view.OrientationEventListener;
import android.view.TextureView;
import android.view.View;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.TextView;

import androidx.annotation.OptIn;
import androidx.media3.common.C;
import androidx.media3.common.MediaItem;
import androidx.media3.common.PlaybackException;
import androidx.media3.common.Player;
import androidx.media3.common.VideoSize;
import androidx.media3.common.util.UnstableApi;
import androidx.media3.exoplayer.ExoPlayer;
import androidx.media3.exoplayer.rtsp.RtspMediaSource;

/**
 * Video en vivo a pantalla completa. Se apaga solo; tocar la pantalla lo cierra.
 * Siempre se ve en horizontal, pero girando el contenido y no la pantalla: en un telefono con Android 11
 * cada giro de pantalla dejaba memoria ocupada en la interfaz del sistema.
 */
@OptIn(markerClass = UnstableApi.class)
public class CameraActivity extends Activity {
    private static final String TAG = "CamaraJ7";
    private static final long RETRY_MS = 2_000;
    private static final String EXTRA_ID = "camara";

    /** La pantalla de video abierta y visible, o null. */
    private static volatile CameraActivity visible;

    private final Handler handler = new Handler(Looper.getMainLooper());
    private final Runnable expire = this::onTimeUp;
    private final Runnable connect = this::connect;

    private Settings settings;
    /** La que se esta viendo. Null si ya no existe. */
    private Camera camera;
    private int cameraId;
    private TextView name;
    private Button other;
    /** Hay imagen en pantalla, y si no la hay, si ya fallo algun intento. */
    private boolean showing;
    private boolean failed;
    /** La pregunta en curso a una camara de la que no se sabe la direccion del video. */
    private Onvif asking;
    private FrameLayout root;
    private TextureView video;
    /** Tapa negra sobre el video mientras no hay imagen nueva. */
    private View cover;
    private OrientationEventListener tilt;
    /** Como esta puesto el telefono, en grados. Se recuerda para abrir ya del lado correcto. */
    private static volatile int held = OrientationEventListener.ORIENTATION_UNKNOWN;
    private TextView status;
    private ExoPlayer player;
    private VideoSize videoSize = VideoSize.UNKNOWN;
    private long deadline;
    private boolean started;

    static void show(Context context, int id) {
        // Si el video ya esta a la vista basta con alargarlo, sin volver a abrir la pantalla.
        CameraActivity current = visible;
        if (current != null) {
            current.handler.post(() -> current.onAlert(id));
            return;
        }
        context.startActivity(new Intent(context, CameraActivity.class)
                .putExtra(EXTRA_ID, id)
                .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_SINGLE_TOP));
    }

    @Override
    protected void attachBaseContext(Context base) {
        super.attachBaseContext(base);
        Configuration language = Language.override(base);
        if (language != null) applyOverrideConfiguration(language);
    }

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        settings = new Settings(this);
        cameraId = getIntent().getIntExtra(EXTRA_ID, 0);
        // Impide que otras apps graben o capturen el video.
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);

        root = new FrameLayout(this);
        root.setBackgroundColor(Color.BLACK);
        // TextureView y no SurfaceView, que no se puede girar.
        video = new TextureView(this);
        root.addView(video, new FrameLayout.LayoutParams(-1, -1, Gravity.CENTER));
        cover = new View(this);
        cover.setBackgroundColor(Color.BLACK);
        root.addView(cover, new FrameLayout.LayoutParams(-1, -1));
        status = new TextView(this);
        status.setTextColor(Color.WHITE);
        status.setTextSize(20);
        root.addView(status, new FrameLayout.LayoutParams(-2, -2, Gravity.CENTER));
        View touch = new View(this);
        touch.setOnClickListener(v -> finish());
        root.addView(touch, new FrameLayout.LayoutParams(-1, -1));
        int gap = (int) (16 * getResources().getDisplayMetrics().density);
        name = new TextView(this);
        name.setTextColor(Color.WHITE);
        name.setTextSize(18);
        name.setShadowLayer(6, 0, 0, Color.BLACK);
        name.setPadding(gap, gap, gap, gap);
        root.addView(name, new FrameLayout.LayoutParams(-2, -2, Gravity.TOP | Gravity.START));
        other = new Button(this);
        other.setAllCaps(false);
        other.setTextSize(18);
        FormActivity.paint(other, FormActivity.ORANGE);
        other.setVisibility(View.GONE);
        FrameLayout.LayoutParams corner =
                new FrameLayout.LayoutParams(-2, -2, Gravity.BOTTOM | Gravity.END);
        corner.setMargins(gap, gap, gap, gap);
        root.addView(other, corner);
        FrameLayout screen = new FrameLayout(this);
        screen.setBackgroundColor(Color.BLACK);
        screen.addView(root, new FrameLayout.LayoutParams(-1, -1, Gravity.CENTER));
        setContentView(screen);
        screen.addOnLayoutChangeListener((v, l, t, r, b, oldL, oldT, oldR, oldB) -> {
            if (r - l != oldR - oldL || b - t != oldB - oldT) handler.post(this::turn);
        });
        tilt = new OrientationEventListener(this) {
            @Override
            public void onOrientationChanged(int degrees) {
                // Acostado sobre la mesa no se sabe: se deja como estaba.
                if (degrees == ORIENTATION_UNKNOWN) return;
                held = degrees;
                turn();
            }
        };
        // El video se ajusta de nuevo cada vez que cambia el espacio disponible.
        root.addOnLayoutChangeListener((v, l, t, r, b, oldL, oldT, oldR, oldB) -> {
            if (r - l != oldR - oldL || b - t != oldB - oldT) handler.post(this::fitVideo);
        });

        restartTimer();
    }

    /** Llego otro aviso mientras el video ya estaba abierto: el tiempo vuelve a empezar. */
    @Override
    protected void onNewIntent(Intent intent) {
        super.onNewIntent(intent);
        onAlert(intent.getIntExtra(EXTRA_ID, 0));
    }

    /** Si avisa otra camara no se cambia lo que se esta viendo: se ofrece un boton. */
    private void onAlert(int id) {
        if (isFinishing() || isDestroyed()) return;
        boolean busy = started && timeLeft() > 0 && (showing || !failed);
        restartTimer();
        if (id == cameraId) {
            if (started && player == null && asking == null) connect();
        } else if (busy) {
            offer(id, R.string.other_alert);
        } else {
            watch(id);
        }
    }

    private void offer(int id, int text) {
        Camera next = settings.camera(id);
        if (next == null) return;
        other.setText(getString(text, next.name));
        other.setOnClickListener(v -> {
            int before = cameraId;
            restartTimer();
            watch(id);
            offer(before, R.string.other_back);
        });
        other.setVisibility(View.VISIBLE);
    }

    private void watch(int id) {
        cameraId = id;
        failed = false;
        videoSize = VideoSize.UNKNOWN;
        other.setVisibility(View.GONE);
        if (started) connect();
    }

    @Override
    protected void onStart() {
        super.onStart();
        started = true;
        visible = this;
        tilt.enable();
        if (timeLeft() > 0) connect();
    }

    @Override
    protected void onStop() {
        started = false;
        tilt.disable();
        if (visible == this) visible = null;
        releasePlayer();
        if (timeLeft() <= 0) finish();
        super.onStop();
    }

    @Override
    protected void onDestroy() {
        handler.removeCallbacksAndMessages(null);
        releasePlayer();
        super.onDestroy();
    }

    @Override
    @SuppressWarnings("deprecation")
    public void onWindowFocusChanged(boolean hasFocus) {
        super.onWindowFocusChanged(hasFocus);
        if (hasFocus) {
            getWindow().getDecorView().setSystemUiVisibility(
                    View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY | View.SYSTEM_UI_FLAG_HIDE_NAVIGATION
                            | View.SYSTEM_UI_FLAG_FULLSCREEN | View.SYSTEM_UI_FLAG_LAYOUT_STABLE
                            | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION
                            | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN);
        }
    }

    private long timeLeft() {
        return deadline - SystemClock.elapsedRealtime();
    }

    private void restartTimer() {
        long duration = settings.seconds() * 1000L;
        deadline = SystemClock.elapsedRealtime() + duration;
        handler.removeCallbacks(expire);
        handler.postDelayed(expire, duration);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        setBacklight(true);
    }

    /** Sin luz la pantalla casi no gasta mientras Android termina de apagarla. */
    private void setBacklight(boolean on) {
        WindowManager.LayoutParams attrs = getWindow().getAttributes();
        attrs.screenBrightness = on ? WindowManager.LayoutParams.BRIGHTNESS_OVERRIDE_NONE
                : WindowManager.LayoutParams.BRIGHTNESS_OVERRIDE_OFF;
        getWindow().setAttributes(attrs);
    }

    /** Queda en negro y deja de mantener la pantalla encendida; el sistema la apaga. */
    private void onTimeUp() {
        Log.i(TAG, "Tiempo cumplido");
        releasePlayer();
        status.setText("");
        name.setText("");
        other.setVisibility(View.GONE);
        getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        setBacklight(false);
        if (!started) finish();
    }

    private void connect() {
        releasePlayer();
        if (!started || timeLeft() <= 0) return;
        camera = settings.camera(cameraId);
        name.setText(camera == null ? "" : camera.name);
        if (camera != null && camera.needsAddress() && camera.password() != null) {
            askAddress(camera);
            return;
        }
        Uri stream = camera == null ? null : camera.streamUri();
        if (stream == null) {
            status.setText(R.string.not_configured);
            return;
        }
        status.setText(R.string.video_connecting);

        ExoPlayer current = new ExoPlayer.Builder(this).build();
        player = current;
        // Solo imagen: ahorra trabajo al telefono.
        player.setTrackSelectionParameters(player.getTrackSelectionParameters().buildUpon()
                .setTrackTypeDisabled(C.TRACK_TYPE_AUDIO, true).build());
        player.addListener(new Player.Listener() {
            private boolean seen;

            @Override
            public void onRenderedFirstFrame() {
                seen = true;
                Log.i(TAG, "Video en pantalla, camara " + camera.id);
                showing = true;
                cover.setVisibility(View.GONE);
                status.setText("");
            }

            @Override
            public void onVideoSizeChanged(VideoSize size) {
                videoSize = size;
                fitVideo();
            }

            @Override
            public void onPlayerError(PlaybackException error) {
                Log.w(TAG, "Error de video: " + error.getErrorCodeName());
                // Si ya se vio el video la clave sirve: solo caduco la conexion.
                if (!seen && (isRejected(error)
                        || DirectService.status(cameraId) == R.string.status_rejected)) {
                    reject();
                } else {
                    retry(R.string.video_retrying);
                }
            }

            @Override
            public void onPlaybackStateChanged(int state) {
                if (state == Player.STATE_ENDED) retry(R.string.video_retrying);
            }
        });
        player.setVideoTextureView(video);
        player.setMediaSource(new RtspMediaSource.Factory()
                .setForceUseRtpTcp(true)
                .setSocketFactory(new SafeSockets(camera.host,
                        () -> handler.post(() -> onInsecure(current))))
                .createMediaSource(MediaItem.fromUri(stream)));
        player.setPlayWhenReady(true);
        player.prepare();
    }

    /** Con la vigilancia apagada nadie averiguo aun la direccion del video: se pregunta aqui. */
    private void askAddress(Camera from) {
        status.setText(R.string.video_connecting);
        Onvif onvif = new Onvif(from.host, from.user, from.password());
        asking = onvif;
        new Thread(() -> {
            int problem = 0;
            try {
                int port = onvif.connect(0);
                Onvif.Stream[] streams = port == Onvif.TAPO_PORT
                        ? new Onvif.Stream[] {null, null} : onvif.streams();
                settings.saveAddress(from.id, from.host, port, streams[0], streams[1]);
            } catch (Onvif.AuthException e) {
                problem = R.string.video_rejected;
            } catch (java.io.IOException | java.security.GeneralSecurityException
                     | RuntimeException e) {
                Log.w(TAG, "Sin direccion de video: " + e.getClass().getSimpleName());
                problem = R.string.video_retrying;
            }
            int result = problem;
            handler.post(() -> {
                if (asking != onvif) return;
                asking = null;
                if (result == 0) connect();
                // Con la clave mala no se insiste: la camara podria bloquear el acceso.
                else if (result == R.string.video_rejected) {
                    failed = true;
                    status.setText(result);
                } else retry(result);
            });
        }, "direccion").start();
    }

    /** Pone el contenido en horizontal, del lado que este puesto el telefono, sin girar la pantalla. */
    @SuppressWarnings("deprecation")
    private void turn() {
        View screen = (View) root.getParent();
        int w = screen.getWidth();
        int h = screen.getHeight();
        if (w == 0 || h == 0) return;
        int shown = getWindowManager().getDefaultDisplay().getRotation();
        int angle = Tilt.content(w > h, shown, held, Math.round(root.getRotation()));
        root.setRotation(angle);
        boolean across = angle % 180 != 0;
        int rootW = across ? h : w;
        int rootH = across ? w : h;
        FrameLayout.LayoutParams now = (FrameLayout.LayoutParams) root.getLayoutParams();
        if (now.width == rootW && now.height == rootH) return;
        root.setLayoutParams(new FrameLayout.LayoutParams(rootW, rootH, Gravity.CENTER));
    }

    /** Ajusta el video a la pantalla sin deformarlo. */
    private void fitVideo() {
        VideoSize size = videoSize;
        int w = root.getWidth();
        int h = root.getHeight();
        if (w == 0 || h == 0 || size.width == 0 || size.height == 0) return;
        float ratio = size.width * size.pixelWidthHeightRatio / size.height;
        int videoW = Math.min(w, Math.round(h * ratio));
        int videoH = Math.min(h, Math.round(w / ratio));
        FrameLayout.LayoutParams now = (FrameLayout.LayoutParams) video.getLayoutParams();
        if (now.width == videoW && now.height == videoH) return;
        Log.i(TAG, "Video ajustado a " + videoW + "x" + videoH + " en " + w + "x" + h);
        video.setLayoutParams(new FrameLayout.LayoutParams(videoW, videoH, Gravity.CENTER));
    }

    /** Quien contesta pidio la clave sin proteccion. No se envio. */
    private void onInsecure(ExoPlayer from) {
        if (player != from) return;
        Log.w(TAG, "Se pidio la clave sin proteccion: no se envio");
        releasePlayer();
        retry(R.string.video_insecure);
    }

    /** Media3 solo lo dice en el texto del error: "DESCRIBE 401". */
    private static boolean isRejected(Throwable error) {
        for (Throwable e = error; e != null; e = e.getCause()) {
            if (e.getMessage() != null && e.getMessage().endsWith(" 401")) return true;
        }
        return false;
    }

    /** Con la clave mala no se insiste: la camara podria bloquear el acceso. */
    private void reject() {
        Log.w(TAG, "Video: usuario o clave rechazados, no se reintenta");
        releasePlayer();
        showing = false;
        failed = true;
        status.setText(R.string.video_rejected);
    }

    private void retry(int text) {
        showing = false;
        failed = true;
        status.setText(text);
        handler.removeCallbacks(connect);
        handler.postDelayed(connect, RETRY_MS);
    }

    private void releasePlayer() {
        handler.removeCallbacks(connect);
        showing = false;
        Onvif onvif = asking;
        asking = null;
        // Cerrar la red no se permite en el hilo principal.
        if (onvif != null) new Thread(onvif::close).start();
        if (player != null) {
            player.release();
            player = null;
            // Queda en negro, en vez de mostrar la ultima imagen congelada.
            cover.setVisibility(View.VISIBLE);
        }
    }
}
