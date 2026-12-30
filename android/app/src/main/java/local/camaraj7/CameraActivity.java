package local.camaraj7;

import android.app.Activity;
import android.content.Context;
import android.content.Intent;
import android.content.res.Configuration;
import android.graphics.Color;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.util.Log;
import android.view.Gravity;
import android.view.OrientationEventListener;
import android.view.View;
import android.view.WindowManager;
import android.widget.FrameLayout;

import java.util.ArrayList;
import java.util.List;

/**
 * Video en vivo a pantalla completa; con varias camaras se divide en cuadros.
 * Se apaga solo; tocar la pantalla lo cierra.
 * Siempre se ve en horizontal, pero girando el contenido y no la pantalla: en un telefono con Android 11
 * cada giro de pantalla dejaba memoria ocupada en la interfaz del sistema.
 */
public class CameraActivity extends Activity {
    private static final String TAG = "CamaraJ7";
    private static final String EXTRA_IDS = "camaras";
    /** Las que se ven a la vez, como en cada ventana de la PC. */
    static final int MAX_TILES = 4;

    /** La pantalla de video abierta y visible, o null. */
    private static volatile CameraActivity visible;

    private final Handler handler = new Handler(Looper.getMainLooper());
    private final Runnable expire = this::onTimeUp;
    /** Las camaras a la vista, en el orden en que llegaron. */
    private final List<VideoTile> tiles = new ArrayList<>();

    private Settings settings;
    private FrameLayout root;
    private OrientationEventListener tilt;
    /** Como esta puesto el telefono, en grados. Se recuerda para abrir ya del lado correcto. */
    private static volatile int held = OrientationEventListener.ORIENTATION_UNKNOWN;
    private boolean started;

    static boolean isVisible() { return visible != null; }

    static void show(Context context, int... ids) {
        // Si el video ya esta a la vista no se vuelve a abrir la pantalla.
        CameraActivity current = visible;
        if (current != null) {
            current.handler.post(() -> current.onAlert(ids));
            return;
        }
        context.startActivity(new Intent(context, CameraActivity.class)
                .putExtra(EXTRA_IDS, ids)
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
        FrameLayout screen = new FrameLayout(this);
        screen.setBackgroundColor(Color.BLACK);
        screen.addView(root, new FrameLayout.LayoutParams(-1, -1, Gravity.CENTER));
        View touch = new View(this);
        touch.setOnClickListener(v -> finish());
        screen.addView(touch, new FrameLayout.LayoutParams(-1, -1));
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
        root.addOnLayoutChangeListener((v, l, t, r, b, oldL, oldT, oldR, oldB) -> {
            if (r - l != oldR - oldL || b - t != oldB - oldT) handler.post(this::arrange);
        });

        onAlert(getIntent().getIntArrayExtra(EXTRA_IDS));
    }

    /** Llego otro aviso mientras la pantalla ya estaba abierta. */
    @Override
    protected void onNewIntent(Intent intent) {
        super.onNewIntent(intent);
        onAlert(intent.getIntArrayExtra(EXTRA_IDS));
    }

    /** Cada camara se suma a las que se ven; si ya estaba, su tiempo vuelve a empezar. */
    private void onAlert(int[] ids) {
        if (ids == null || isFinishing() || isDestroyed()) return;
        for (int id : ids) {
            VideoTile tile = find(id);
            if (tile != null) {
                tile.again();
                continue;
            }
            tile = new VideoTile(this, settings, id);
            tile.restartTimer();
            int place = tiles.size() < MAX_TILES ? tiles.size() : removeNext();
            tiles.add(place, tile);
            root.addView(tile);
            if (tiles.size() > 1) {
                Log.i(TAG, "Se suma la camara " + id + ", " + tiles.size() + " a la vez");
            }
            if (started) tile.start();
        }
        arrange();
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        setBacklight(true);
        waitForNext();
    }

    /** Con la pantalla llena, la nueva ocupa el lugar de la que iba a cerrarse antes. */
    private int removeNext() {
        int next = 0;
        for (int i = 1; i < tiles.size(); i++) {
            if (tiles.get(i).timeLeft() < tiles.get(next).timeLeft()) next = i;
        }
        VideoTile tile = tiles.remove(next);
        Log.i(TAG, "Pantalla llena, sale la camara " + tile.cameraId);
        tile.stop();
        root.removeView(tile);
        return next;
    }

    private VideoTile find(int id) {
        for (VideoTile tile : tiles) if (tile.cameraId == id) return tile;
        return null;
    }

    /** Entre todas llenan la pantalla. */
    private void arrange() {
        int w = root.getWidth();
        int h = root.getHeight();
        if (tiles.isEmpty()) return;
        int gap = Math.round(getResources().getDisplayMetrics().density);
        int[][] cells = Grid.cells(w, h, tiles.size(), gap);
        for (int i = 0; i < cells.length; i++) {
            int[] c = cells[i];
            VideoTile tile = tiles.get(i);
            tile.setAlone(cells.length == 1);
            FrameLayout.LayoutParams place = new FrameLayout.LayoutParams(c[2], c[3]);
            place.leftMargin = c[0];
            place.topMargin = c[1];
            place.gravity = Gravity.TOP | Gravity.LEFT;
            tile.setLayoutParams(place);
        }
    }

    @Override
    protected void onStart() {
        super.onStart();
        started = true;
        visible = this;
        // Lo de la esquina sobra con el video a pantalla completa.
        Corner.closeAll();
        tilt.enable();
        for (VideoTile tile : tiles) tile.start();
    }

    @Override
    protected void onStop() {
        started = false;
        tilt.disable();
        if (visible == this) visible = null;
        for (VideoTile tile : tiles) tile.stop();
        if (tiles.isEmpty()) finish();
        super.onStop();
        Corner.resume(getApplicationContext());
    }

    @Override
    protected void onDestroy() {
        handler.removeCallbacksAndMessages(null);
        for (VideoTile tile : tiles) tile.stop();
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

    /** Espera a que se cumpla el tiempo de la proxima camara. */
    private void waitForNext() {
        long next = Long.MAX_VALUE;
        for (VideoTile tile : tiles) next = Math.min(next, tile.timeLeft());
        handler.removeCallbacks(expire);
        handler.postDelayed(expire, Math.max(0, next));
    }

    /** Sin luz la pantalla casi no gasta mientras Android termina de apagarla. */
    private void setBacklight(boolean on) {
        WindowManager.LayoutParams attrs = getWindow().getAttributes();
        attrs.screenBrightness = on ? WindowManager.LayoutParams.BRIGHTNESS_OVERRIDE_NONE
                : WindowManager.LayoutParams.BRIGHTNESS_OVERRIDE_OFF;
        getWindow().setAttributes(attrs);
    }

    /**
     * Se quitan las camaras que cumplieron su tiempo y las demas ocupan su lugar.
     * Sin ninguna queda en negro y deja de mantener la pantalla encendida; el sistema la apaga.
     */
    private void onTimeUp() {
        for (VideoTile tile : new ArrayList<>(tiles)) {
            if (tile.timeLeft() > 0) continue;
            Log.i(TAG, "Tiempo cumplido, camara " + tile.cameraId);
            tile.stop();
            tiles.remove(tile);
            root.removeView(tile);
        }
        if (!tiles.isEmpty()) {
            arrange();
            waitForNext();
            return;
        }
        getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        setBacklight(false);
        if (!started) finish();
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
}
