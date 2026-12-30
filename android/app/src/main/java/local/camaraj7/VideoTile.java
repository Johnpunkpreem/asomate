package local.camaraj7;

import android.content.Context;
import android.graphics.Color;
import android.net.Uri;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.util.Log;
import android.view.Gravity;
import android.view.TextureView;
import android.view.View;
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

/** El video de una camara dentro de la pantalla, con su propio tiempo y sus reintentos. */
@OptIn(markerClass = UnstableApi.class)
final class VideoTile extends FrameLayout {
    private static final String TAG = "CamaraJ7";
    private static final long RETRY_MS = 2_000;

    final int cameraId;
    private final Settings settings;
    private final Handler handler = new Handler(Looper.getMainLooper());
    private final Runnable connect = this::connect;
    private final TextView name;
    private final TextView status;
    private final TextureView video;
    /** Tapa negra sobre el video mientras no hay imagen nueva. */
    private final View cover;
    /** La pregunta en curso a una camara de la que no se sabe la direccion del video. */
    private Onvif asking;
    private ExoPlayer player;
    private VideoSize videoSize = VideoSize.UNKNOWN;
    private long deadline;
    private boolean started;

    VideoTile(Context context, Settings settings, int cameraId) {
        super(context);
        this.settings = settings;
        this.cameraId = cameraId;
        setBackgroundColor(Color.BLACK);
        // TextureView y no SurfaceView, que no se puede girar.
        video = new TextureView(context);
        addView(video, new LayoutParams(-1, -1, Gravity.CENTER));
        cover = new View(context);
        cover.setBackgroundColor(Color.BLACK);
        addView(cover, new LayoutParams(-1, -1));
        status = new TextView(context);
        status.setTextColor(Color.WHITE);
        status.setGravity(Gravity.CENTER);
        addView(status, new LayoutParams(-2, -2, Gravity.CENTER));
        name = new TextView(context);
        name.setTextColor(Color.WHITE);
        name.setShadowLayer(6, 0, 0, Color.BLACK);
        name.setSingleLine(true);
        name.setEllipsize(android.text.TextUtils.TruncateAt.END);
        addView(name, new LayoutParams(-2, -2, Gravity.TOP | Gravity.START));
        setAlone(true);
        // El video se ajusta de nuevo cada vez que cambia el espacio disponible.
        addOnLayoutChangeListener((v, l, t, r, b, oldL, oldT, oldR, oldB) -> {
            if (r - l != oldR - oldL || b - t != oldB - oldT) handler.post(this::fitVideo);
        });
    }

    /** Con varias a la vista, los textos son mas pequenos. */
    void setAlone(boolean alone) {
        status.setTextSize(alone ? 20 : 14);
        name.setTextSize(alone ? 18 : 14);
        int gap = (int) ((alone ? 16 : 6) * getResources().getDisplayMetrics().density);
        name.setPadding(gap, gap, gap, gap);
    }

    /** El tiempo de esta camara vuelve a empezar. */
    void restartTimer() {
        deadline = SystemClock.elapsedRealtime() + settings.seconds() * 1000L;
    }

    long timeLeft() {
        return deadline - SystemClock.elapsedRealtime();
    }

    void start() {
        started = true;
        connect();
    }

    void stop() {
        started = false;
        releasePlayer();
    }

    /** Otro aviso de la misma camara: si se habia dejado de insistir, se prueba una vez mas. */
    void again() {
        restartTimer();
        if (started && player == null && asking == null) connect();
    }

    private void connect() {
        releasePlayer();
        if (!started) return;
        Camera camera = settings.camera(cameraId);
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

        ExoPlayer current = new ExoPlayer.Builder(getContext()).build();
        player = current;
        // Solo imagen: ahorra trabajo al telefono.
        player.setTrackSelectionParameters(player.getTrackSelectionParameters().buildUpon()
                .setTrackTypeDisabled(C.TRACK_TYPE_AUDIO, true).build());
        player.addListener(new Player.Listener() {
            private boolean seen;

            @Override
            public void onRenderedFirstFrame() {
                seen = true;
                Log.i(TAG, "Video en pantalla, camara " + cameraId);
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
                Log.w(TAG, "Error de video, camara " + cameraId + ": " + error.getErrorCodeName());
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
                else if (result == R.string.video_rejected) status.setText(result);
                else retry(result);
            });
        }, "direccion").start();
    }

    /** Ajusta el video a su cuadro sin deformarlo. */
    private void fitVideo() {
        VideoSize size = videoSize;
        int w = getWidth();
        int h = getHeight();
        if (w == 0 || h == 0 || size.width == 0 || size.height == 0) return;
        float ratio = size.width * size.pixelWidthHeightRatio / size.height;
        int videoW = Math.min(w, Math.round(h * ratio));
        int videoH = Math.min(h, Math.round(w / ratio));
        LayoutParams now = (LayoutParams) video.getLayoutParams();
        if (now.width == videoW && now.height == videoH) return;
        Log.i(TAG, "Video ajustado a " + videoW + "x" + videoH + " en " + w + "x" + h);
        video.setLayoutParams(new LayoutParams(videoW, videoH, Gravity.CENTER));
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
        status.setText(R.string.video_rejected);
    }

    private void retry(int text) {
        status.setText(text);
        handler.removeCallbacks(connect);
        handler.postDelayed(connect, RETRY_MS);
    }

    private void releasePlayer() {
        handler.removeCallbacks(connect);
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
