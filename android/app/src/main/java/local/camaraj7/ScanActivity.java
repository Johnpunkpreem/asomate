package local.camaraj7;

import android.Manifest;
import android.app.AlertDialog;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.graphics.Color;
import android.graphics.ImageFormat;
import android.graphics.SurfaceTexture;
import android.os.Bundle;
import android.os.Handler;
import android.os.HandlerThread;
import android.view.Gravity;
import android.view.Surface;
import android.view.TextureView;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.TextView;
import android.widget.Toast;

import com.google.zxing.BinaryBitmap;
import com.google.zxing.PlanarYUVLuminanceSource;
import com.google.zxing.ReaderException;
import com.google.zxing.common.HybridBinarizer;
import com.google.zxing.qrcode.QRCodeReader;

import java.io.IOException;
import java.util.List;

/**
 * Lee el QR que muestra Asomate Webcam y deja la camara guardada. Las imagenes no se guardan.
 * Usa la interfaz de camara antigua de Android: es mas corta y funciona en todos los telefonos.
 */
@SuppressWarnings("deprecation")
public class ScanActivity extends FormActivity implements TextureView.SurfaceTextureListener {
    private static final int ASK_CAMERA = 1;
    private static final String EXTRA_ID = "camara";

    /** La webcam que se vuelve a conectar, o 0 si es para agregar una. */
    private int id;

    private TextureView preview;
    private android.hardware.Camera camera;
    private int width;
    private int height;
    private HandlerThread thread;
    private Handler reader;
    private final Handler main = new Handler(android.os.Looper.getMainLooper());
    /** Mientras se pregunta algo no se siguen leyendo codigos. */
    private boolean paused;
    private boolean resumed;
    private AlertDialog question;
    private String lastWrong = "";

    static boolean possible(Context context) {
        return context.getPackageManager().hasSystemFeature(PackageManager.FEATURE_CAMERA_ANY);
    }

    static void open(Context context, int id) {
        context.startActivity(new Intent(context, ScanActivity.class).putExtra(EXTRA_ID, id));
    }

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        id = getIntent().getIntExtra(EXTRA_ID, 0);
        setTitle(R.string.scan);
        if (getActionBar() != null) getActionBar().setDisplayHomeAsUpEnabled(true);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        FrameLayout all = new FrameLayout(this);
        all.setBackgroundColor(Color.BLACK);
        preview = new TextureView(this);
        preview.setSurfaceTextureListener(this);
        all.addView(preview, new FrameLayout.LayoutParams(1, 1, Gravity.CENTER));
        TextView help = new TextView(this);
        help.setText(R.string.scan_help);
        help.setTextSize(16);
        help.setTextColor(Color.WHITE);
        help.setPadding(dp(16), dp(12), dp(16), 0);
        Button byHand = new Button(this, null, android.R.attr.borderlessButtonStyle);
        byHand.setText(R.string.scan_by_hand);
        byHand.setAllCaps(false);
        byHand.setTextColor(ORANGE);
        byHand.setOnClickListener(v -> writeByHand());
        LinearLayout bottom = new LinearLayout(this);
        bottom.setOrientation(LinearLayout.VERTICAL);
        bottom.setBackgroundColor(0xB0000000);
        bottom.addView(help);
        bottom.addView(byHand, new LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT,
                LinearLayout.LayoutParams.WRAP_CONTENT));
        all.addView(bottom, new FrameLayout.LayoutParams(FrameLayout.LayoutParams.MATCH_PARENT,
                FrameLayout.LayoutParams.WRAP_CONTENT, Gravity.BOTTOM));
        setContentView(all);
        if (state == null && !allowed()) {
            requestPermissions(new String[] {Manifest.permission.CAMERA}, ASK_CAMERA);
        }
    }

    /** Pide lo minimo: la direccion y la clave que muestra Asomate Webcam. */
    private void writeByHand() {
        EditActivity.byHand(this, id);
        finish();
    }

    private boolean allowed() {
        return checkSelfPermission(Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED;
    }

    @Override
    public void onRequestPermissionsResult(int code, String[] names, int[] results) {
        if (allowed()) {
            open();
            return;
        }
        Toast.makeText(this, R.string.scan_no_permission, Toast.LENGTH_LONG).show();
        writeByHand();
    }

    @Override
    public boolean onOptionsItemSelected(android.view.MenuItem item) {
        if (item.getItemId() != android.R.id.home) return super.onOptionsItemSelected(item);
        finish();
        return true;
    }

    @Override
    protected void onResume() {
        super.onResume();
        resumed = true;
        open();
    }

    @Override
    protected void onPause() {
        resumed = false;
        close();
        super.onPause();
    }

    @Override
    protected void onDestroy() {
        if (question != null) question.dismiss();
        super.onDestroy();
    }

    private void open() {
        // Hasta que no haya permiso, pantalla a la vista y donde dibujar, no se abre.
        if (camera != null || !resumed || !allowed()) return;
        int id = back();
        try {
            camera = id < 0 ? null : android.hardware.Camera.open(id);
            if (camera == null) throw new IOException("sin camara");
            android.hardware.Camera.Parameters p = camera.getParameters();
            android.hardware.Camera.Size size = choose(p.getSupportedPreviewSizes());
            width = size.width;
            height = size.height;
            p.setPreviewSize(width, height);
            p.setPreviewFormat(ImageFormat.NV21);
            List<String> focus = p.getSupportedFocusModes();
            String wanted = android.hardware.Camera.Parameters.FOCUS_MODE_CONTINUOUS_PICTURE;
            if (focus != null && focus.contains(wanted)) p.setFocusMode(wanted);
            camera.setParameters(p);
            int turn = turn(id);
            camera.setDisplayOrientation(turn);
            fit(turn % 180 != 0);
            if (preview.isAvailable()) start(preview.getSurfaceTexture());
        } catch (IOException | RuntimeException e) {
            close();
            toast(R.string.scan_no_camera);
            finish();
        }
    }

    private static int back() {
        android.hardware.Camera.CameraInfo info = new android.hardware.Camera.CameraInfo();
        int count = android.hardware.Camera.getNumberOfCameras();
        for (int i = 0; i < count; i++) {
            android.hardware.Camera.getCameraInfo(i, info);
            if (info.facing == android.hardware.Camera.CameraInfo.CAMERA_FACING_BACK) return i;
        }
        return count > 0 ? 0 : -1;
    }

    /** La mas parecida a 1280x720: suficiente para el codigo y rapida de leer. */
    private static android.hardware.Camera.Size choose(List<android.hardware.Camera.Size> all) {
        android.hardware.Camera.Size best = all.get(0);
        for (android.hardware.Camera.Size s : all) {
            if (Math.abs(s.width * s.height - 921_600) < Math.abs(best.width * best.height - 921_600)) {
                best = s;
            }
        }
        return best;
    }

    private int turn(int id) {
        android.hardware.Camera.CameraInfo info = new android.hardware.Camera.CameraInfo();
        android.hardware.Camera.getCameraInfo(id, info);
        int rotation = getWindowManager().getDefaultDisplay().getRotation();
        int degrees = rotation == Surface.ROTATION_90 ? 90 : rotation == Surface.ROTATION_180 ? 180
                : rotation == Surface.ROTATION_270 ? 270 : 0;
        return info.facing == android.hardware.Camera.CameraInfo.CAMERA_FACING_FRONT
                ? (360 - (info.orientation + degrees) % 360) % 360
                : (info.orientation - degrees + 360) % 360;
    }

    /** Llena la pantalla sin deformar la imagen. */
    private void fit(boolean upright) {
        android.util.DisplayMetrics screen = getResources().getDisplayMetrics();
        float w = upright ? height : width;
        float h = upright ? width : height;
        float scale = Math.max(screen.widthPixels / w, screen.heightPixels / h);
        FrameLayout.LayoutParams size = (FrameLayout.LayoutParams) preview.getLayoutParams();
        size.width = Math.round(w * scale);
        size.height = Math.round(h * scale);
        preview.setLayoutParams(size);
    }

    private void start(SurfaceTexture surface) throws IOException {
        if (thread != null) return;
        thread = new HandlerThread("qr");
        thread.start();
        reader = new Handler(thread.getLooper());
        camera.setPreviewTexture(surface);
        camera.startPreview();
        next();
    }

    /** Pide una sola imagen; la siguiente se pide al terminar de leerla. */
    private void next() {
        android.hardware.Camera from = camera;
        if (from == null || paused) return;
        from.setOneShotPreviewCallback((data, c) -> {
            Handler h = reader;
            if (h == null) return;
            int w = width;
            int t = height;
            h.post(() -> {
                String text = read(data, w, t);
                main.post(() -> {
                    if (camera != from) return;
                    if (text != null) found(text);
                    next();
                });
            });
        });
    }

    private static String read(byte[] data, int width, int height) {
        try {
            return new QRCodeReader().decode(new BinaryBitmap(new HybridBinarizer(
                    new PlanarYUVLuminanceSource(data, width, height, 0, 0, width, height, false))))
                    .getText();
        } catch (ReaderException | RuntimeException e) {
            // En esta imagen no hay ningun codigo legible.
            return null;
        }
    }

    private void close() {
        if (camera != null) {
            camera.stopPreview();
            camera.release();
            camera = null;
        }
        if (thread != null) {
            thread.quit();
            thread = null;
            reader = null;
        }
    }

    private void found(String text) {
        Pairing pairing = Pairing.parse(text);
        if (pairing == null) {
            if (!text.equals(lastWrong)) toast(R.string.scan_other);
            lastWrong = text;
            return;
        }
        Camera old = pairing.saved(settings, id);
        if (old != null && (old.type != Camera.WEBCAM || taken(pairing.host, old.id))) {
            if (!text.equals(lastWrong)) toast(R.string.same_address);
            lastWrong = text;
            return;
        }
        paused = true;
        String name = old != null ? old.name
                : pairing.name.isEmpty() ? getString(R.string.type_webcam) : pairing.name;
        question = new AlertDialog.Builder(this)
                .setTitle(getString(old == null ? R.string.scan_question
                        : R.string.scan_update_question, name))
                .setMessage(getString(R.string.scan_explained, pairing.host))
                .setPositiveButton(R.string.scan_connect, (d, w) -> save(pairing, old, name))
                .setNegativeButton(android.R.string.cancel, null)
                .setOnDismissListener(d -> {
                    paused = false;
                    if (!isFinishing()) next();
                })
                .create();
        question.show();
        question.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
    }

    /** Si esa direccion ya es de otra camara guardada. */
    private boolean taken(String host, int except) {
        for (Camera c : settings.cameras()) if (c.id != except && c.host.equals(host)) return true;
        return false;
    }

    private void save(Pairing pairing, Camera old, String name) {
        Camera c = old == null ? new Camera() : old;
        c.type = Camera.WEBCAM;
        c.name = name;
        c.host = pairing.host;
        c.user = pairing.user;
        c.enabled = true;
        try {
            settings.save(c, pairing.password);
        } catch (java.security.GeneralSecurityException | IOException | RuntimeException e) {
            toast(R.string.encrypt_failed);
            return;
        }
        // Si antes la rechazaba, no hay que esperar al siguiente intento.
        DirectService.sync(this, c.id);
        toast(R.string.saved_title);
        finish();
        // La mejor prueba de que quedo bien es verla.
        CameraActivity.show(this, c.id);
    }

    @Override
    public void onSurfaceTextureAvailable(SurfaceTexture surface, int w, int h) {
        if (camera == null) return;
        try {
            start(surface);
        } catch (IOException | RuntimeException e) {
            close();
            toast(R.string.scan_no_camera);
            finish();
        }
    }

    @Override
    public void onSurfaceTextureSizeChanged(SurfaceTexture surface, int w, int h) { }

    @Override
    public boolean onSurfaceTextureDestroyed(SurfaceTexture surface) {
        close();
        return true;
    }

    @Override
    public void onSurfaceTextureUpdated(SurfaceTexture surface) { }
}
