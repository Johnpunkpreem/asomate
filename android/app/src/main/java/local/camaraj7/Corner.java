package local.camaraj7;

import android.app.KeyguardManager;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.graphics.Color;
import android.graphics.PixelFormat;
import android.graphics.drawable.GradientDrawable;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.os.PowerManager;
import android.os.SystemClock;
import android.util.DisplayMetrics;
import android.util.Log;
import android.view.Gravity;
import android.view.View;
import android.view.WindowInsets;
import android.view.WindowManager;
import android.widget.FrameLayout;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

/**
 * Modo Trabajo: con el telefono en uso, el aviso sale en una esquina, encima de las otras apps.
 * Cada camara es un icono o un video pequeno; tocarlo cambia de uno a otro. Solo una se ve en video.
 * Todo ocurre en el hilo principal.
 */
final class Corner {
    private static final String TAG = "CamaraJ7";
    /** Ancho del video en dp: pequeno, mediano y grande. */
    private static final int[] WIDTHS = {160, 220, 300};

    private static final Handler handler = new Handler(Looper.getMainLooper());
    private static final Runnable expire = Corner::onTimeUp;
    /** Las que se cerraron a mano no vuelven enseguida, aunque la camara repita el aviso. */
    private static final Map<Integer, Long> quietUntil = new HashMap<>();
    /** La ventana abierta, o null. */
    private static Corner open;

    private static final class Item {
        int id;
        long deadline;
        /** Null mientras es un icono: asi no gasta red ni bateria. */
        VideoTile tile;
    }

    private final Context app;
    private final Context context;
    private final Settings settings;
    private final WindowManager windows;
    private final LinearLayout column;
    /** Android tarda un instante en ponerla: isAttachedToWindow no basta con dos avisos seguidos. */
    private boolean added;
    private final List<Item> items = new ArrayList<>();
    private final BroadcastReceiver screenOff = new BroadcastReceiver() {
        @Override
        public void onReceive(Context c, Intent intent) {
            closeAll();
        }
    };

    /** Solo si alguien usa el telefono; con la pantalla apagada o bloqueada se abre el video completo. */
    static boolean applies(Context context) {
        return new Settings(context).work()
                && android.provider.Settings.canDrawOverlays(context)
                && context.getSystemService(PowerManager.class).isInteractive()
                && !context.getSystemService(KeyguardManager.class).isKeyguardLocked();
    }

    /** Un aviso de esta camara. */
    static void alert(Context context, int camera) {
        Context app = context.getApplicationContext();
        handler.post(() -> {
            Long quiet = quietUntil.get(camera);
            if (quiet != null && SystemClock.elapsedRealtime() < quiet) return;
            window(app).add(camera, false);
        });
    }

    /** Desde los ajustes: muestra como queda lo elegido. */
    static void preview(Context context, int camera) {
        Context app = context.getApplicationContext();
        handler.post(() -> {
            closeAll();
            quietUntil.remove(camera);
            window(app).add(camera, true);
        });
    }

    /** Quita todo de la esquina. */
    static void closeAll() {
        if (open != null) open.close();
    }

    private static Corner window(Context app) {
        if (open == null) open = new Corner(app);
        return open;
    }

    private Corner(Context app) {
        this.app = app;
        context = Language.wrap(app);
        settings = new Settings(app);
        windows = app.getSystemService(WindowManager.class);
        column = new LinearLayout(context);
        column.setOrientation(LinearLayout.VERTICAL);
    }

    private void add(int id, boolean preview) {
        boolean main = id == settings.mainCamera();
        Item item = find(id);
        boolean fresh = item == null;
        if (fresh) {
            item = new Item();
            item.id = id;
            if (items.size() >= CameraActivity.MAX_TILES) remove(soonest());
            items.add(item);
            Log.i(TAG, "Aviso en la esquina, camara " + id);
            if (settings.workVideo() && (main || preview)) grow(item);
        } else if (item.tile != null) {
            item.tile.again();
        }
        // Si ya estaba se queda como la dejo la persona, y su tiempo vuelve a empezar.
        item.deadline = SystemClock.elapsedRealtime() + settings.seconds() * 1000L;
        // Redibujar interrumpe un instante el video: solo si algo cambio.
        if (fresh) draw();
        waitForNext();
    }

    private Item find(int id) {
        for (Item item : items) if (item.id == id) return item;
        return null;
    }

    private Item soonest() {
        Item next = items.get(0);
        for (Item item : items) if (item.deadline < next.deadline) next = item;
        return next;
    }

    private void grow(Item item) {
        for (Item other : items) shrink(other);
        item.tile = new VideoTile(context, settings, item.id);
        item.tile.setAlone(false);
        item.tile.restartTimer();
        item.tile.start();
    }

    private static void shrink(Item item) {
        if (item.tile != null) item.tile.stop();
        item.tile = null;
    }

    private void remove(Item item) {
        shrink(item);
        items.remove(item);
    }

    private void draw() {
        if (items.isEmpty()) {
            close();
            return;
        }
        column.removeAllViews();
        boolean right = settings.workCorner() % 2 == 1;
        boolean video = false;
        for (Item item : items) {
            LinearLayout.LayoutParams place = item.tile == null
                    ? new LinearLayout.LayoutParams(-2, -2) : videoSize();
            place.gravity = right ? Gravity.RIGHT : Gravity.LEFT;
            place.topMargin = column.getChildCount() == 0 ? 0 : dp(6);
            column.addView(item.tile == null ? icon(item) : video(item), place);
            video |= item.tile != null;
        }
        WindowManager.LayoutParams params = params(video);
        if (added) {
            windows.updateViewLayout(column, params);
            return;
        }
        try {
            windows.addView(column, params);
            added = true;
        } catch (WindowManager.BadTokenException | SecurityException e) {
            // Pudieron quitar el permiso en este instante.
            Log.w(TAG, "No se pudo mostrar en la esquina: " + e.getClass().getSimpleName());
            close();
            return;
        }
        app.registerReceiver(screenOff, new IntentFilter(Intent.ACTION_SCREEN_OFF));
    }

    private WindowManager.LayoutParams params(boolean video) {
        // Sin foco: el teclado y la app de abajo siguen funcionando igual.
        // Con ALT_FOCUSABLE_IM queda debajo del teclado y Android le avisa cuando se abre.
        int flags = WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE
                | WindowManager.LayoutParams.FLAG_ALT_FOCUSABLE_IM
                | WindowManager.LayoutParams.FLAG_HARDWARE_ACCELERATED;
        // El icono no muestra nada privado, y asi no impide las capturas de quien usa el telefono.
        if (video) flags |= WindowManager.LayoutParams.FLAG_SECURE;
        WindowManager.LayoutParams params = new WindowManager.LayoutParams(-2, -2,
                WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY, flags,
                PixelFormat.TRANSLUCENT);
        int corner = settings.workCorner();
        params.gravity = (corner < 2 ? Gravity.TOP : Gravity.BOTTOM)
                | (corner % 2 == 0 ? Gravity.LEFT : Gravity.RIGHT);
        params.x = dp(8);
        params.y = dp(8);
        params.setTitle("Asomate esquina");
        if (Build.VERSION.SDK_INT >= 30) {
            // Abajo, sube con el teclado en vez de quedar tapada.
            params.setFitInsetsTypes(WindowInsets.Type.systemBars() | WindowInsets.Type.ime());
        }
        return params;
    }

    private LinearLayout.LayoutParams videoSize() {
        DisplayMetrics screen = app.getResources().getDisplayMetrics();
        int width = Math.min(dp(WIDTHS[settings.workSize()]),
                Math.min(screen.widthPixels, screen.heightPixels) * 9 / 10);
        return new LinearLayout.LayoutParams(width, width * 9 / 16);
    }

    private View icon(Item item) {
        ImageView eye = new ImageView(context);
        eye.setImageResource(R.drawable.ic_eye);
        eye.setPadding(dp(11), dp(11), dp(11), dp(11));
        eye.setBackground(shape(GradientDrawable.OVAL, FormActivity.ORANGE));
        LinearLayout box = new LinearLayout(context);
        box.setOrientation(LinearLayout.VERTICAL);
        box.setGravity(Gravity.CENTER_HORIZONTAL);
        box.addView(eye, new LinearLayout.LayoutParams(dp(48), dp(48)));
        String name = name(item);
        if (settings.cameras().size() > 1) {
            TextView label = new TextView(context);
            label.setText(name);
            label.setTextSize(11);
            label.setTextColor(Color.WHITE);
            label.setSingleLine(true);
            label.setEllipsize(android.text.TextUtils.TruncateAt.END);
            label.setMaxWidth(dp(84));
            label.setPadding(dp(6), dp(1), dp(6), dp(1));
            label.setBackground(shape(GradientDrawable.RECTANGLE, 0xCC000000));
            box.addView(label, new LinearLayout.LayoutParams(-2, -2));
        }
        box.setContentDescription(context.getString(R.string.view_camera, name));
        box.setOnClickListener(v -> {
            grow(item);
            draw();
        });
        return box;
    }

    private View video(Item item) {
        FrameLayout old = (FrameLayout) item.tile.getParent();
        if (old != null) old.removeView(item.tile);
        FrameLayout box = new FrameLayout(context);
        box.addView(item.tile, new FrameLayout.LayoutParams(-1, -1));
        item.tile.setContentDescription(context.getString(R.string.corner_shrink));
        item.tile.setOnClickListener(v -> {
            shrink(item);
            draw();
        });
        TextView close = new TextView(context);
        close.setText("✕");
        close.setTextSize(18);
        close.setTextColor(Color.WHITE);
        close.setShadowLayer(6, 0, 0, Color.BLACK);
        close.setGravity(Gravity.CENTER);
        close.setContentDescription(context.getString(R.string.corner_close));
        close.setOnClickListener(v -> {
            quietUntil.put(item.id, SystemClock.elapsedRealtime() + settings.seconds() * 1000L);
            remove(item);
            draw();
            waitForNext();
        });
        box.addView(close, new FrameLayout.LayoutParams(dp(44), dp(44), Gravity.TOP | Gravity.RIGHT));
        return box;
    }

    private String name(Item item) {
        Camera camera = settings.camera(item.id);
        return camera == null ? "" : camera.name;
    }

    private GradientDrawable shape(int kind, int color) {
        GradientDrawable shape = new GradientDrawable();
        shape.setShape(kind);
        shape.setColor(color);
        if (kind == GradientDrawable.RECTANGLE) shape.setCornerRadius(dp(8));
        return shape;
    }

    private int dp(int value) {
        return Math.round(value * app.getResources().getDisplayMetrics().density);
    }

    private void waitForNext() {
        handler.removeCallbacks(expire);
        if (!items.isEmpty()) {
            handler.postDelayed(expire,
                    Math.max(0, soonest().deadline - SystemClock.elapsedRealtime()));
        }
    }

    private static void onTimeUp() {
        Corner corner = open;
        if (corner == null) return;
        long now = SystemClock.elapsedRealtime();
        for (Item item : new ArrayList<>(corner.items)) {
            if (item.deadline <= now) corner.remove(item);
        }
        corner.draw();
        corner.waitForNext();
    }

    private void close() {
        handler.removeCallbacks(expire);
        for (Item item : items) shrink(item);
        items.clear();
        if (added) {
            added = false;
            windows.removeViewImmediate(column);
            app.unregisterReceiver(screenOff);
        }
        if (open == this) open = null;
    }
}
