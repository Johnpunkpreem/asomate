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
import android.view.SurfaceView;
import android.view.View;
import android.view.WindowManager;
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

/** Video en vivo a pantalla completa. Se apaga solo; tocar la pantalla lo cierra. */
@OptIn(markerClass = UnstableApi.class)
public class CameraActivity extends Activity {
    private static final String TAG = "CamaraJ7";
    private static final long RETRY_MS = 2_000;

    /** La pantalla de video abierta y visible, o null. */
    private static volatile CameraActivity visible;

    private final Handler handler = new Handler(Looper.getMainLooper());
    private final Runnable expire = this::onTimeUp;
    private final Runnable connect = this::connect;

    private Settings settings;
    private FrameLayout root;
    private SurfaceView video;
    private TextView status;
    private ExoPlayer player;
    private VideoSize videoSize = VideoSize.UNKNOWN;
    private long deadline;
    private boolean started;

    static void show(Context context) {
        // Si el video ya esta a la vista basta con alargarlo, sin volver a abrir la pantalla.
        CameraActivity current = visible;
        if (current != null) {
            current.handler.post(current::onAlert);
            return;
        }
        context.startActivity(new Intent(context, CameraActivity.class)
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
        // Impide que otras apps graben o capturen el video.
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);

        root = new FrameLayout(this);
        root.setBackgroundColor(Color.BLACK);
        video = new SurfaceView(this);
        video.setVisibility(View.INVISIBLE);
        root.addView(video, new FrameLayout.LayoutParams(-1, -1, Gravity.CENTER));
        status = new TextView(this);
        status.setTextColor(Color.WHITE);
        status.setTextSize(20);
        root.addView(status, new FrameLayout.LayoutParams(-2, -2, Gravity.CENTER));
        View touch = new View(this);
        touch.setOnClickListener(v -> finish());
        root.addView(touch, new FrameLayout.LayoutParams(-1, -1));
        setContentView(root);
        // Al encender desde el bloqueo la pantalla puede empezar en vertical y girar despues:
        // el video se ajusta de nuevo cada vez que cambia el espacio disponible.
        root.addOnLayoutChangeListener((v, l, t, r, b, oldL, oldT, oldR, oldB) -> {
            if (r - l != oldR - oldL || b - t != oldB - oldT) handler.post(this::fitVideo);
        });

        restartTimer();
    }

    /** Llego otro aviso mientras el video ya estaba abierto: el tiempo vuelve a empezar. */
    @Override
    protected void onNewIntent(Intent intent) {
        super.onNewIntent(intent);
        onAlert();
    }

    private void onAlert() {
        if (isFinishing() || isDestroyed()) return;
        restartTimer();
        if (started && player == null) connect();
    }

    @Override
    protected void onStart() {
        super.onStart();
        started = true;
        visible = this;
        if (timeLeft() > 0) connect();
    }

    @Override
    protected void onStop() {
        started = false;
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
        getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        setBacklight(false);
        if (!started) finish();
    }

    private void connect() {
        releasePlayer();
        if (!started || timeLeft() <= 0) return;
        Uri stream = settings.streamUri();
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
            @Override
            public void onRenderedFirstFrame() {
                Log.i(TAG, "Video en pantalla");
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
                retry();
            }

            @Override
            public void onPlaybackStateChanged(int state) {
                if (state == Player.STATE_ENDED) retry();
            }
        });
        video.setVisibility(View.VISIBLE);
        player.setVideoSurfaceView(video);
        player.setMediaSource(new RtspMediaSource.Factory()
                .setForceUseRtpTcp(true)
                .setSocketFactory(new SafeSockets(settings.host(),
                        () -> handler.post(() -> onInsecure(current))))
                .createMediaSource(MediaItem.fromUri(stream)));
        player.setPlayWhenReady(true);
        player.prepare();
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

    private void retry() {
        retry(R.string.video_retrying);
    }

    private void retry(int text) {
        status.setText(text);
        handler.removeCallbacks(connect);
        handler.postDelayed(connect, RETRY_MS);
    }

    private void releasePlayer() {
        handler.removeCallbacks(connect);
        if (player != null) {
            player.release();
            player = null;
            // Oculto queda en negro, en vez de mostrar la ultima imagen congelada.
            video.setVisibility(View.INVISIBLE);
        }
    }
}
