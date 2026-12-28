package local.camaraj7;

import android.app.AlertDialog;
import android.content.Context;
import android.content.Intent;
import android.graphics.Color;
import android.os.Bundle;
import android.text.InputType;
import android.text.method.PasswordTransformationMethod;
import android.view.Gravity;
import android.view.MenuItem;
import android.view.View;
import android.view.WindowManager;
import android.widget.CheckBox;
import android.widget.EditText;
import android.widget.ImageButton;
import android.widget.LinearLayout;
import android.widget.RadioButton;
import android.widget.RadioGroup;

import java.util.ArrayList;
import java.util.List;

/** Agregar una camara o cambiar sus datos. Las demas camaras no se tocan. */
public class EditActivity extends FormActivity {
    private static final String EXTRA_ID = "camara";
    private static final int[] TYPES = {Camera.TAPO, Camera.WEBCAM, Camera.GENERIC};

    /** 0 mientras es nueva y no se ha guardado. */
    private int id;
    private RadioGroup types;
    private EditText name;
    private EditText host;
    private EditText user;
    private EditText password;
    private CheckBox highQuality;
    private CheckBox anyMotion;
    private CheckBox tapoAlerts;
    private View delete;
    private ImageButton eye;
    private boolean passwordVisible;
    private AlertDialog confirm;
    private View search;
    private CameraFinder finder;

    /** Con id 0 se agrega una nueva. */
    static void open(Context context, int id) {
        context.startActivity(new Intent(context, EditActivity.class).putExtra(EXTRA_ID, id));
    }

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        id = state != null ? state.getInt(EXTRA_ID) : getIntent().getIntExtra(EXTRA_ID, 0);
        Camera camera = id == 0 ? new Camera() : settings.camera(id);
        if (camera == null) {
            finish();
            return;
        }
        if (getActionBar() != null) getActionBar().setDisplayHomeAsUpEnabled(true);

        types = new RadioGroup(this);
        types.setOrientation(LinearLayout.HORIZONTAL);
        for (int type : TYPES) {
            RadioButton option = new RadioButton(this);
            option.setText(Settings.typeName(type));
            // View.NO_ID es -1 y los identificadores deben ser positivos.
            option.setId(type + 1);
            types.addView(option, new RadioGroup.LayoutParams(
                    0, RadioGroup.LayoutParams.WRAP_CONTENT, 1));
        }
        types.check(camera.type + 1);
        form.addView(types);

        name = field(R.string.name_label, camera.name, InputType.TYPE_CLASS_TEXT
                | InputType.TYPE_TEXT_FLAG_CAP_SENTENCES);
        host = field(R.string.host_label, camera.host, PLAIN);
        search = button(R.string.search, v -> searchCameras());
        user = field(R.string.user_label, camera.user, PLAIN);
        // La clave guardada nunca se vuelve a mostrar.
        password = field(R.string.password_label, "",
                InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_PASSWORD);
        updatePasswordHint(camera.hasPassword());
        addEye();
        highQuality = check(R.string.high_quality, camera.highQuality);
        tapoAlerts = check(R.string.tapo_option, id == 0 || camera.type != Camera.TAPO
                || camera.tapoAlerts);
        anyMotion = check(R.string.motion_option, camera.anyMotion);

        button(R.string.save, v -> save(() -> {
            toast(R.string.saved_title);
            finish();
        }));
        button(R.string.test_now, v -> save(() -> CameraActivity.show(this, id)));
        delete = button(R.string.delete_camera, v -> confirmDelete());

        restoreDraft();
        types.setOnCheckedChangeListener((group, checked) -> showOptions());
        showOptions();
    }

    private int type() { return types.getCheckedRadioButtonId() - 1; }

    /** Solo lo que le sirve a cada tipo de camara. */
    private void showOptions() {
        int type = type();
        highQuality.setVisibility(type == Camera.WEBCAM ? View.GONE : View.VISIBLE);
        tapoAlerts.setVisibility(type == Camera.TAPO ? View.VISIBLE : View.GONE);
        anyMotion.setVisibility(type == Camera.GENERIC ? View.VISIBLE : View.GONE);
        name.setHint(Settings.typeName(type));
        user.setHint(type == Camera.WEBCAM ? "asomate" : "");
        delete.setVisibility(id == 0 ? View.GONE : View.VISIBLE);
        setTitle(id == 0 ? R.string.add_camera : R.string.edit_camera);
        // El tipo solo se elige al agregar: una camara guardada no se convierte en otra.
        types.setVisibility(id == 0 ? View.VISIBLE : View.GONE);
        search.setVisibility(id == 0 ? View.VISIBLE : View.GONE);
        if (getActionBar() != null) {
            getActionBar().setSubtitle(id == 0 ? null : getString(Settings.typeName(type)));
        }
    }

    @Override
    protected void onSaveInstanceState(Bundle state) {
        super.onSaveInstanceState(state);
        // "Probar ahora" pudo guardarla ya: al girar la pantalla no debe crearse otra.
        state.putInt(EXTRA_ID, id);
    }

    /**
     * Lo escrito sin guardar sobrevive al giro de la pantalla.
     * Queda solo en memoria: la clave no debe ir a onSaveInstanceState.
     */
    @Override
    public Object onRetainNonConfigurationInstance() {
        if (types == null) return null;
        return new Object[] {type(), name.getText().toString(), host.getText().toString(),
                user.getText().toString(), password.getText().toString(),
                highQuality.isChecked(), tapoAlerts.isChecked(), anyMotion.isChecked()};
    }

    @SuppressWarnings("deprecation")
    private void restoreDraft() {
        Object[] draft = (Object[]) getLastNonConfigurationInstance();
        if (draft == null) return;
        types.check((Integer) draft[0] + 1);
        name.setText((String) draft[1]);
        host.setText((String) draft[2]);
        user.setText((String) draft[3]);
        password.setText((String) draft[4]);
        highQuality.setChecked((Boolean) draft[5]);
        tapoAlerts.setChecked((Boolean) draft[6]);
        anyMotion.setChecked((Boolean) draft[7]);
    }

    @Override
    public boolean onOptionsItemSelected(MenuItem item) {
        if (item.getItemId() != android.R.id.home) return super.onOptionsItemSelected(item);
        finish();
        return true;
    }

    @Override
    protected void onPause() {
        if (eye != null) showPassword(false);
        super.onPause();
    }

    @Override
    protected void onDestroy() {
        if (finder != null) finder.cancel();
        if (confirm != null) confirm.dismiss();
        super.onDestroy();
    }

    /** Boton de ojo: muestra solo lo que se esta escribiendo, nunca la clave guardada. */
    private void addEye() {
        LinearLayout row = new LinearLayout(this);
        row.setGravity(Gravity.CENTER_VERTICAL);
        form.removeView(password);
        row.addView(password, new LinearLayout.LayoutParams(
                0, LinearLayout.LayoutParams.WRAP_CONTENT, 1));
        eye = new ImageButton(this);
        eye.setBackgroundColor(Color.TRANSPARENT);
        eye.setOnClickListener(v -> showPassword(!passwordVisible));
        row.addView(eye, new LinearLayout.LayoutParams(dp(48), dp(48)));
        form.addView(row);
        showPassword(false);
    }

    private void showPassword(boolean visible) {
        passwordVisible = visible;
        int start = password.getSelectionStart();
        int end = password.getSelectionEnd();
        password.setTransformationMethod(
                visible ? null : PasswordTransformationMethod.getInstance());
        if (start >= 0 && end >= 0) password.setSelection(start, end);
        eye.setImageResource(visible ? R.drawable.ic_eye_off : R.drawable.ic_eye);
        eye.setContentDescription(getString(
                visible ? R.string.hide_password : R.string.show_password));
    }

    private void updatePasswordHint(boolean saved) {
        password.setHint(saved ? getString(R.string.password_saved_hint) : "");
    }

    /** Revisa lo escrito y lo guarda; "done" solo se ejecuta si quedo guardado. */
    private void save(Runnable done) {
        Camera old = id == 0 ? null : settings.camera(id);
        Camera camera = old == null ? new Camera() : old;
        String h = host.getText().toString().trim();
        String u = user.getText().toString().trim();
        if (u.isEmpty() || !Settings.isLocalAddress(h)) {
            toast(R.string.check_fields);
            return;
        }
        for (Camera other : settings.cameras()) {
            if (other.id != camera.id && other.host.equals(h)) {
                toast(R.string.same_address);
                return;
            }
        }
        if (old == null || (h.equals(old.host) && u.equals(old.user))) {
            store(camera, h, u, done);
            return;
        }
        confirm = new AlertDialog.Builder(this)
                .setTitle(getString(R.string.same_question, old.name))
                .setMessage(getString(R.string.same_explained, old.name))
                .setPositiveButton(R.string.same_yes, (d, w) -> store(camera, h, u, done))
                .setNegativeButton(R.string.same_no, (d, w) -> becomeNew(old))
                .setNeutralButton(android.R.string.cancel, null)
                .create();
        showConfirm();
    }

    /** Lo escrito pasa a ser una camara nueva; la guardada queda como estaba. */
    private void becomeNew(Camera old) {
        id = 0;
        if (name.getText().toString().trim().equals(old.name)) name.setText("");
        updatePasswordHint(false);
        showOptions();
        toast(R.string.choose_type);
    }

    private void store(Camera camera, String h, String u, Runnable done) {
        String p = password.getText().toString();
        // Al cambiar de camara o de usuario se pide la clave otra vez, para que
        // nadie pueda desviar la clave guardada hacia otro aparato.
        boolean sameCamera = h.equals(camera.host) && u.equals(camera.user);
        if (p.isEmpty() && !(camera.hasPassword() && sameCamera)) {
            toast(R.string.enter_password);
            return;
        }
        String n = name.getText().toString().trim();
        camera.type = type();
        camera.name = n.isEmpty() ? getString(Settings.typeName(camera.type)) : n;
        camera.host = h;
        camera.user = u;
        camera.highQuality = highQuality.isChecked();
        camera.tapoAlerts = tapoAlerts.isChecked();
        camera.anyMotion = anyMotion.isChecked();
        try {
            settings.save(camera, p.isEmpty() ? null : p);
        } catch (java.security.GeneralSecurityException | java.io.IOException
                 | RuntimeException e) {
            toast(R.string.encrypt_failed);
            return;
        }
        id = camera.id;
        name.setText(camera.name);
        password.setText("");
        showPassword(false);
        updatePasswordHint(true);
        showOptions();
        DirectService.sync(this);
        done.run();
    }

    private void searchCameras() {
        String network = CameraFinder.network(this);
        if (network == null) {
            toast(R.string.search_no_wifi);
            return;
        }
        if (finder != null) finder.cancel();
        CameraFinder current = new CameraFinder();
        finder = current;
        confirm = new AlertDialog.Builder(this)
                .setMessage(R.string.searching)
                .setNegativeButton(android.R.string.cancel, null)
                .setOnDismissListener(d -> current.cancel())
                .create();
        showConfirm();
        current.start(network, this::showFound);
    }

    private void showFound(List<CameraFinder.Found> all) {
        List<CameraFinder.Found> cameras = new ArrayList<>(all);
        for (Camera saved : settings.cameras()) {
            cameras.removeIf(found -> found.host.equals(saved.host));
        }
        confirm.dismiss();
        AlertDialog.Builder dialog = new AlertDialog.Builder(this)
                .setNegativeButton(android.R.string.cancel, null);
        if (cameras.isEmpty()) {
            dialog.setMessage(R.string.search_none);
        } else {
            String[] labels = new String[cameras.size()];
            for (int i = 0; i < labels.length; i++) {
                CameraFinder.Found found = cameras.get(i);
                labels[i] = found.host + (found.port == Onvif.TAPO_PORT ? " · Tapo" : "");
            }
            dialog.setTitle(R.string.search_choose)
                    .setItems(labels, (d, which) -> useFound(cameras.get(which)));
        }
        confirm = dialog.create();
        showConfirm();
    }

    private void useFound(CameraFinder.Found found) {
        host.setText(found.host);
        if (found.port == Onvif.TAPO_PORT) types.check(Camera.TAPO + 1);
        else if (type() == Camera.TAPO) types.check(Camera.GENERIC + 1);
        user.requestFocus();
    }

    private void confirmDelete() {
        Camera camera = settings.camera(id);
        if (camera == null) return;
        confirm = new AlertDialog.Builder(this)
                .setTitle(getString(R.string.delete_question, camera.name))
                .setMessage(R.string.delete_warning)
                .setNegativeButton(android.R.string.cancel, null)
                .setPositiveButton(R.string.delete_camera, (dialog, which) -> {
                    settings.delete(id);
                    DirectService.sync(this);
                    finish();
                })
                .create();
        showConfirm();
    }

    private void showConfirm() {
        confirm.show();
        // Este dialogo es otra ventana, asi que tambien hay que protegerla de capturas.
        confirm.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
    }
}
