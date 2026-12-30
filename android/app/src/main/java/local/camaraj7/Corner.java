package local.camaraj7;

import android.app.KeyguardManager;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.content.res.Configuration;
import android.graphics.Color;
import android.graphics.Insets;
import android.graphics.PixelFormat;
import android.graphics.Point;
import android.graphics.Rect;
import android.graphics.drawable.GradientDrawable;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.os.PowerManager;
import android.os.SystemClock;
import android.util.DisplayMetrics;
import android.util.Log;
import android.view.Gravity;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewConfiguration;
import android.view.WindowInsets;
import android.view.WindowManager;
import android.view.WindowMetrics;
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
 * Modo vigilancia: la camara principal se queda en video, sin tiempo, hasta que se toque.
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
    /** La camara del modo vigilancia, o 0. Sigue puesta aunque la ventana se quite un rato. */
    private static volatile int watching;
    /** Al apagar la pantalla el video descansa; vuelve al encenderla y desbloquearla. */
    private static final BroadcastReceiver screenOn = new BroadcastReceiver() {
        @Override
        public void onReceive(Context c, Intent intent) {
            resume(c.getApplicationContext());
        }
    };

    private static final class Item {
        int id;
        long deadline;
        /** Null mientras es un icono: asi no gasta red ni bateria. */
        VideoTile tile;
    }

    /** Las camaras, una debajo de otra. Un toque es para ellas; arrastrar mueve toda la ventana. */
    private final class Column extends LinearLayout {
        private final int slop = ViewConfiguration.get(getContext()).getScaledTouchSlop();
        private float downX;
        private float downY;
        private int startX;
        private int startY;

        Column(Context context) {
            super(context);
            setOrientation(VERTICAL);
        }

        @Override
        public boolean onInterceptTouchEvent(MotionEvent e) {
            if (e.getActionMasked() == MotionEvent.ACTION_DOWN) {
                downX = e.getRawX();
                downY = e.getRawY();
                int[] at = new int[2];
                getLocationOnScreen(at);
                startX = at[0];
                startY = at[1];
            }
            return e.getActionMasked() == MotionEvent.ACTION_MOVE
                    && Math.hypot(e.getRawX() - downX, e.getRawY() - downY) > slop;
        }

        @Override
        public boolean onTouchEvent(MotionEvent e) {
            switch (e.getActionMasked()) {
                case MotionEvent.ACTION_MOVE:
                    if (drag == null
                            && Math.hypot(e.getRawX() - downX, e.getRawY() - downY) <= slop) break;
                    follow(e);
                    move();
                    break;
                case MotionEvent.ACTION_UP:
                    if (drag != null) follow(e);
                    // Sigue abajo.
                case MotionEvent.ACTION_CANCEL:
                    if (drag != null) drop();
                    break;
                default:
                    break;
            }
            return true;
        }

        /** Al girar la pantalla cambian sus medidas. */
        @Override
        protected void onConfigurationChanged(Configuration config) {
            super.onConfigurationChanged(config);
            drag = null;
            handler.post(Corner.this::move);
        }

        private void follow(MotionEvent e) {
            drag = new Point(startX + Math.round(e.getRawX() - downX),
                    startY + Math.round(e.getRawY() - downY));
        }
    }

    private final Context app;
    private final Context context;
    private final Settings settings;
    private final WindowManager windows;
    private final LinearLayout column;
    /** Donde va la ventana mientras se arrastra, o null. */
    private Point drag;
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
        return (watching != 0 || new Settings(context).work()) && inUse(context);
    }

    private static boolean inUse(Context context) {
        return android.provider.Settings.canDrawOverlays(context)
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
            if (watching != 0) {
                resume(app);
                return;
            }
            quietUntil.remove(camera);
            window(app).add(camera, true);
        });
    }

    static boolean isWatching() { return watching != 0; }

    /** El boton de la notificacion: empieza o termina el modo vigilancia. */
    static void toggleWatch(Context context) {
        Context app = context.getApplicationContext();
        if (watching != 0) {
            stopWatch(app);
            return;
        }
        int camera = new Settings(app).mainCamera();
        if (camera == 0) return;
        watching = camera;
        Log.i(TAG, "Vigilancia encendida, camara " + camera);
        IntentFilter filter = new IntentFilter(Intent.ACTION_SCREEN_ON);
        filter.addAction(Intent.ACTION_USER_PRESENT);
        app.registerReceiver(screenOn, filter);
        resume(app);
        DirectService.sync(app);
    }

    private static void stopWatch(Context app) {
        if (watching == 0) return;
        int camera = watching;
        watching = 0;
        Log.i(TAG, "Vigilancia apagada");
        app.unregisterReceiver(screenOn);
        if (open != null) {
            Item item = open.find(camera);
            if (item != null) open.remove(item);
            open.draw();
        }
        DirectService.sync(app);
    }

    /** Vuelve a poner el video de la vigilancia, si la hay y se puede ver. */
    static void resume(Context app) {
        if (watching != 0 && !CameraActivity.isVisible() && inUse(app)) window(app).watch();
    }

    /** Se apago el modo Trabajo: la vigilancia no depende de el. */
    static void workOff(Context context) {
        closeAll();
        resume(context.getApplicationContext());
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
        column = new Column(context);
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
        if (id != watching) item.deadline = SystemClock.elapsedRealtime() + settings.seconds() * 1000L;
        // Redibujar interrumpe un instante el video: solo si algo cambio.
        if (fresh) draw();
        waitForNext();
    }

    private void watch() {
        Item item = find(watching);
        if (item != null && item.tile != null && item.deadline == Long.MAX_VALUE) return;
        if (item == null) {
            item = new Item();
            item.id = watching;
            if (items.size() >= CameraActivity.MAX_TILES) remove(soonest());
            items.add(0, item);
        }
        item.deadline = Long.MAX_VALUE;
        if (item.tile == null) grow(item);
        draw();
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
        // La vigilancia no se achica: queda junto a la otra.
        for (Item other : items) if (other.id != watching) shrink(other);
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
        boolean right = settings.workRight();
        for (Item item : items) {
            LinearLayout.LayoutParams place = item.tile == null
                    ? new LinearLayout.LayoutParams(-2, -2) : videoSize();
            place.gravity = right ? Gravity.RIGHT : Gravity.LEFT;
            place.topMargin = column.getChildCount() == 0 ? 0 : dp(6);
            column.addView(item.tile == null ? icon(item) : video(item), place);
        }
        WindowManager.LayoutParams params = params();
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

    /** Sigue al dedo. */
    private void move() {
        if (added) windows.updateViewLayout(column, params());
    }

    /** Se solto: se guarda el lugar, medido desde el lado mas cercano. */
    private void drop() {
        Rect area = area();
        Point at = inside(drag, area);
        int w = column.getWidth();
        boolean right = at.x + w / 2 > area.centerX();
        float density = app.getResources().getDisplayMetrics().density;
        settings.saveWorkPlace(right,
                Math.round((right ? area.right - at.x - w : at.x - area.left) / density),
                Math.round((at.y - area.top) / density));
        drag = null;
        // Sin quitar las vistas, que interrumpiria el video.
        for (int i = 0; i < column.getChildCount(); i++) {
            View child = column.getChildAt(i);
            LinearLayout.LayoutParams place = (LinearLayout.LayoutParams) child.getLayoutParams();
            place.gravity = right ? Gravity.RIGHT : Gravity.LEFT;
            child.setLayoutParams(place);
        }
        move();
    }

    /** La pantalla sin las barras del sistema. */
    @SuppressWarnings("deprecation")
    private Rect area() {
        if (Build.VERSION.SDK_INT >= 30) {
            WindowMetrics screen = windows.getMaximumWindowMetrics();
            Insets bars = screen.getWindowInsets().getInsetsIgnoringVisibility(
                    WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
            Rect area = new Rect(screen.getBounds());
            area.left += bars.left;
            area.top += bars.top;
            area.right -= bars.right;
            area.bottom -= bars.bottom;
            return area;
        }
        Point size = new Point();
        windows.getDefaultDisplay().getSize(size);
        int id = app.getResources().getIdentifier("status_bar_height", "dimen", "android");
        return new Rect(0, id == 0 ? 0 : app.getResources().getDimensionPixelSize(id), size.x, size.y);
    }

    private Point inside(Point at, Rect area) {
        return new Point(
                Math.max(area.left, Math.min(at.x, area.right - column.getMeasuredWidth())),
                Math.max(area.top, Math.min(at.y, area.bottom - column.getMeasuredHeight())));
    }

    /** Movida con el dedo: en coordenadas de la pantalla completa, sin salirse de ella. */
    private void placeMoved(WindowManager.LayoutParams params) {
        column.measure(View.MeasureSpec.UNSPECIFIED, View.MeasureSpec.UNSPECIFIED);
        Rect area = area();
        Point at = drag;
        if (at == null) {
            int side = dp(settings.workSide());
            at = new Point(settings.workRight() ? area.right - side - column.getMeasuredWidth()
                    : area.left + side, area.top + dp(settings.workTop()));
        }
        at = inside(at, area);
        params.gravity = Gravity.TOP | Gravity.LEFT;
        params.x = at.x;
        params.y = at.y;
        params.flags |= WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN;
        if (Build.VERSION.SDK_INT >= 30) {
            params.layoutInDisplayCutoutMode =
                    WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_ALWAYS;
            // Solo sube si el teclado la fuera a tapar.
            params.setFitInsetsTypes(WindowInsets.Type.ime());
        }
    }

    private WindowManager.LayoutParams params() {
        boolean video = false;
        for (Item item : items) video |= item.tile != null;
        // Sin foco: el teclado y la app de abajo siguen funcionando igual.
        // Con ALT_FOCUSABLE_IM queda debajo del teclado y Android le avisa cuando se abre.
        int flags = WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE
                | WindowManager.LayoutParams.FLAG_ALT_FOCUSABLE_IM
                | WindowManager.LayoutParams.FLAG_HARDWARE_ACCELERATED;
        // El icono no muestra nada privado, y asi no impide las capturas de quien usa el telefono.
        if (video) flags |= WindowManager.LayoutParams.FLAG_SECURE;
        // Vigilar es mirar sin tocar: la pantalla no debe apagarse sola.
        if (find(watching) != null) flags |= WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON;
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
        if (drag != null || settings.workMoved()) placeMoved(params);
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
        boolean watched = item.id == watching;
        item.tile.setContentDescription(
                context.getString(watched ? R.string.watch_stop : R.string.corner_shrink));
        item.tile.setOnClickListener(v -> {
            if (watched) {
                dismiss(item);
                return;
            }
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
        close.setOnClickListener(v -> dismiss(item));
        box.addView(close, new FrameLayout.LayoutParams(dp(44), dp(44), Gravity.TOP | Gravity.RIGHT));
        return box;
    }

    /** Cerrada a mano: si era la vigilancia, termina. */
    private void dismiss(Item item) {
        quietUntil.put(item.id, SystemClock.elapsedRealtime() + settings.seconds() * 1000L);
        if (item.id == watching) {
            stopWatch(app);
        } else {
            remove(item);
            draw();
        }
        waitForNext();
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
        if (!items.isEmpty() && soonest().deadline != Long.MAX_VALUE) {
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
