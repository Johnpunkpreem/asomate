package local.camaraj7;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Context;
import android.content.Intent;
import android.content.res.ColorStateList;
import android.content.res.Configuration;
import android.graphics.Color;
import android.net.Uri;
import android.os.Bundle;
import android.text.Editable;
import android.text.InputType;
import android.text.TextWatcher;
import android.text.method.PasswordTransformationMethod;
import android.view.Gravity;
import android.view.Menu;
import android.view.MenuItem;
import android.view.View;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.EditText;
import android.widget.ImageButton;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;

/** Pantalla de ajustes. */
public class MainActivity extends Activity {
    private static final int MIN_SECONDS = 10;
    private static final int MAX_SECONDS = 600;
    private static final int[] PRESETS = {25, 50, 75, 100};
    private static final long SUMMARY_MS = 8_000;
    private static final int GRAY = Color.rgb(0xD6, 0xD7, 0xD7);
    private static final int ORANGE = Color.rgb(0xFF, 0xA7, 0x26);

    private Settings settings;
    private LinearLayout form;
    private EditText host;
    private EditText user;
    private EditText password;
    private EditText seconds;
    private CheckBox highQuality;
    private CheckBox direct;
    private TextView permissions;
    private ImageButton eye;
    private boolean passwordVisible;
    private final Button[] presetButtons = new Button[PRESETS.length];
    private AlertDialog summary;
    private AlertDialog languages;
    private int buttonCount;
    private final Runnable refresh = this::refreshStatus;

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
        // Impide capturas de pantalla y que otras apps vean los datos de la camara.
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);

        form = new LinearLayout(this);
        form.setOrientation(LinearLayout.VERTICAL);
        int pad = (int) (16 * getResources().getDisplayMetrics().density);
        form.setPadding(pad, pad, pad, pad);
        form.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        ScrollView scroll = new ScrollView(this);
        scroll.addView(form);
        setContentView(scroll);

        int plain = InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS;
        user = field(R.string.user_label, settings.user(), plain);
        // La clave guardada nunca se vuelve a mostrar.
        password = field(R.string.password_label, "",
                InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_PASSWORD);
        updatePasswordHint();
        addEye();
        host = field(R.string.host_label, settings.host(), plain);
        seconds = field(R.string.seconds_label, String.valueOf(settings.seconds()),
                InputType.TYPE_CLASS_NUMBER);
        addPresets();
        highQuality = new CheckBox(this);
        highQuality.setText(R.string.high_quality);
        highQuality.setChecked(settings.highQuality());
        form.addView(highQuality);
        direct = new CheckBox(this);
        direct.setText(R.string.direct_option);
        direct.setChecked(settings.direct());
        form.addView(direct);

        button(R.string.save, v -> {
            if (save()) showSummary();
        });
        button(R.string.test_now, v -> {
            if (save()) CameraActivity.show(this);
        });

        permissions = new TextView(this);
        permissions.setPadding(0, pad, 0, 0);
        form.addView(permissions);
        button(R.string.allow_listen, v -> startActivity(
                new Intent(android.provider.Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS)));
        button(R.string.allow_overlay, v -> startActivity(
                new Intent(android.provider.Settings.ACTION_MANAGE_OVERLAY_PERMISSION,
                        Uri.parse("package:" + getPackageName()))));
        restoreDraft();
    }

    /** Boton siempre visible arriba a la derecha, con el idioma actual. */
    @Override
    public boolean onCreateOptionsMenu(Menu menu) {
        menu.add("🌐 " + getString(R.string.language_name))
                .setOnMenuItemClickListener(item -> {
                    chooseLanguage();
                    return true;
                })
                .setShowAsAction(MenuItem.SHOW_AS_ACTION_ALWAYS);
        return true;
    }

    private void chooseLanguage() {
        if (languages != null) languages.dismiss();
        String[] names = Language.NAMES.clone();
        names[0] = getString(R.string.language_auto);
        int current = Math.max(0,
                java.util.Arrays.asList(Language.CODES).indexOf(settings.language()));
        languages = new AlertDialog.Builder(this)
                .setTitle(R.string.language_title)
                .setSingleChoiceItems(names, current, (dialog, which) -> {
                    dialog.dismiss();
                    if (which == current) return;
                    settings.saveLanguage(Language.CODES[which]);
                    recreate();
                })
                .create();
        languages.show();
    }

    /**
     * Lo escrito sin guardar sobrevive al cambio de idioma o al giro de la pantalla.
     * Queda solo en memoria: la clave no debe ir a onSaveInstanceState.
     */
    @Override
    public Object onRetainNonConfigurationInstance() {
        return new Object[] {user.getText().toString(), password.getText().toString(),
                host.getText().toString(), seconds.getText().toString(),
                highQuality.isChecked(), direct.isChecked()};
    }

    @SuppressWarnings("deprecation")
    private void restoreDraft() {
        Object[] draft = (Object[]) getLastNonConfigurationInstance();
        if (draft == null) return;
        user.setText((String) draft[0]);
        password.setText((String) draft[1]);
        host.setText((String) draft[2]);
        seconds.setText((String) draft[3]);
        highQuality.setChecked((Boolean) draft[4]);
        direct.setChecked((Boolean) draft[5]);
    }

    @Override
    protected void onResume() {
        super.onResume();
        DirectService.sync(this);
        refreshStatus();
    }

    /** Se actualiza cada segundo mientras la pantalla esta abierta. */
    private void refreshStatus() {
        String listeners = android.provider.Settings.Secure.getString(
                getContentResolver(), "enabled_notification_listeners");
        boolean canListen = listeners != null && listeners.contains(getPackageName() + "/");
        boolean canShow = android.provider.Settings.canDrawOverlays(this);
        permissions.setText(getString(R.string.permissions_status,
                getString(canListen ? R.string.yes : R.string.missing),
                getString(canShow ? R.string.yes : R.string.missing),
                getString(DirectService.status)));
        permissions.removeCallbacks(refresh);
        permissions.postDelayed(refresh, 1_000);
    }

    @Override
    protected void onPause() {
        showPassword(false);
        permissions.removeCallbacks(refresh);
        super.onPause();
    }

    @Override
    protected void onDestroy() {
        if (summary != null) summary.dismiss();
        if (languages != null) languages.dismiss();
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
        int size = (int) (48 * getResources().getDisplayMetrics().density);
        row.addView(eye, new LinearLayout.LayoutParams(size, size));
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

    /** Tiempos rapidos; el que coincide con lo escrito se ve naranja. */
    private void addPresets() {
        LinearLayout row = new LinearLayout(this);
        for (int i = 0; i < PRESETS.length; i++) {
            String value = String.valueOf(PRESETS[i]);
            Button b = new Button(this);
            b.setText(value + " s");
            b.setAllCaps(false);
            b.setOnClickListener(v -> {
                seconds.setText(value);
                seconds.setSelection(value.length());
            });
            row.addView(b, new LinearLayout.LayoutParams(
                    0, LinearLayout.LayoutParams.WRAP_CONTENT, 1));
            presetButtons[i] = b;
        }
        form.addView(row);
        seconds.addTextChangedListener(new TextWatcher() {
            @Override public void beforeTextChanged(CharSequence s, int a, int b, int c) { }
            @Override public void onTextChanged(CharSequence s, int a, int b, int c) { }
            @Override public void afterTextChanged(Editable s) { markPreset(); }
        });
        markPreset();
    }

    private void markPreset() {
        String current = seconds.getText().toString().trim();
        for (int i = 0; i < PRESETS.length; i++) {
            paint(presetButtons[i], current.equals(String.valueOf(PRESETS[i])) ? ORANGE : GRAY);
        }
    }

    /** Resumen temporal de lo guardado. La clave no se muestra a proposito. */
    private void showSummary() {
        if (summary != null) summary.dismiss();
        AlertDialog dialog = new AlertDialog.Builder(this)
                .setTitle(R.string.saved_title)
                .setMessage(getString(R.string.saved_summary,
                        settings.user(), settings.host(), settings.seconds(),
                        getString(settings.highQuality()
                                ? R.string.quality_high : R.string.quality_normal),
                        getString(settings.direct() ? R.string.yes : R.string.no)))
                .setPositiveButton(R.string.got_it, null)
                .create();
        summary = dialog;
        dialog.show();
        // Este dialogo es otra ventana, asi que tambien hay que protegerla de capturas.
        dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        form.postDelayed(dialog::dismiss, SUMMARY_MS);
    }

    private static void paint(Button b, int color) {
        b.setBackgroundTintList(ColorStateList.valueOf(color));
        b.setTextColor(Color.BLACK);
    }

    private boolean save() {
        String h = host.getText().toString().trim();
        String u = user.getText().toString().trim();
        String p = password.getText().toString();
        if (u.isEmpty() || !Settings.isLocalAddress(h)) {
            toast(R.string.check_fields);
            return false;
        }
        // Al cambiar de camara o de usuario se pide la clave otra vez, para que
        // nadie pueda desviar la clave guardada hacia otro aparato.
        boolean sameCamera = h.equals(settings.host()) && u.equals(settings.user());
        if (p.isEmpty() && !(settings.hasPassword() && sameCamera)) {
            toast(R.string.enter_password);
            return false;
        }
        int s;
        try {
            s = Integer.parseInt(seconds.getText().toString().trim());
        } catch (NumberFormatException e) {
            s = 90;
        }
        s = Math.max(MIN_SECONDS, Math.min(MAX_SECONDS, s));
        seconds.setText(String.valueOf(s));
        try {
            settings.save(h, u, p.isEmpty() ? null : p, highQuality.isChecked(), s,
                    direct.isChecked());
        } catch (java.security.GeneralSecurityException | java.io.IOException
                 | RuntimeException e) {
            toast(R.string.encrypt_failed);
            return false;
        }
        password.setText("");
        showPassword(false);
        updatePasswordHint();
        DirectService.sync(this);
        return true;
    }

    private void updatePasswordHint() {
        password.setHint(settings.hasPassword()
                ? getString(R.string.password_saved_hint) : "");
    }

    private EditText field(int label, String value, int inputType) {
        TextView title = new TextView(this);
        title.setText(label);
        form.addView(title);
        EditText edit = new EditText(this);
        edit.setInputType(inputType);
        edit.setSingleLine(true);
        // setSingleLine puede quitar el ocultamiento de la clave; se vuelve a fijar el tipo.
        edit.setInputType(inputType);
        edit.setText(value);
        form.addView(edit);
        return edit;
    }

    private void button(int label, View.OnClickListener action) {
        Button b = new Button(this);
        b.setText(label);
        b.setOnClickListener(action);
        // Alterna gris y naranja.
        paint(b, buttonCount++ % 2 == 0 ? GRAY : ORANGE);
        form.addView(b);
    }

    private void toast(int text) {
        Toast.makeText(this, text, Toast.LENGTH_SHORT).show();
    }
}
