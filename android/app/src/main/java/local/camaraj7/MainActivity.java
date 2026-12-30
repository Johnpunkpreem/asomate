package local.camaraj7;

import android.app.AlertDialog;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import android.text.Editable;
import android.text.InputType;
import android.text.TextWatcher;
import android.util.TypedValue;
import android.view.Gravity;
import android.view.Menu;
import android.view.MenuItem;
import android.view.View;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.Switch;
import android.widget.TextView;

import java.util.ArrayList;
import java.util.List;
import java.util.function.IntConsumer;

/** Pantalla de inicio: las camaras, cada una con su interruptor, y lo comun a todas. */
public class MainActivity extends FormActivity {
    private static final int MIN_SECONDS = 10;
    private static final int MAX_SECONDS = 600;
    private static final int[] PRESETS = {25, 50, 75, 100};
    /** Mientras uno este vacio, su boton solo dice que llegara pronto. */
    private static final String DONATE_URL = "https://ko-fi.com/johnpunkpreem";
    private static final String GITHUB_URL = "https://github.com/Johnpunkpreem/asomate";

    private LinearLayout list;
    /** El estado de cada camara, en el mismo orden que la lista. */
    private final List<TextView> states = new ArrayList<>();
    private EditText seconds;
    private TextView permissions;
    private final Button[] presetButtons = new Button[PRESETS.length];
    private AlertDialog languages;
    private AlertDialog adding;
    private AlertDialog mains;
    private Switch work;
    private LinearLayout workOptions;
    private Button mainCamera;
    private Button[] corners;
    private final Runnable refresh = this::refreshStatus;

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        TextView tagline = new TextView(this);
        tagline.setText(R.string.tagline);
        tagline.setTextSize(18);
        tagline.setTypeface(null, android.graphics.Typeface.BOLD);
        form.addView(tagline);
        list = new LinearLayout(this);
        list.setOrientation(LinearLayout.VERTICAL);
        form.addView(list);
        button(R.string.add_camera, v -> chooseType());
        button(R.string.history, v -> startActivity(new Intent(this, HistoryActivity.class)));

        View gap = new View(this);
        form.addView(gap, new LinearLayout.LayoutParams(1, dp(16)));
        seconds = field(R.string.seconds_label, String.valueOf(settings.seconds()),
                InputType.TYPE_CLASS_NUMBER);
        addPresets();
        addWork();

        permissions = new TextView(this);
        permissions.setPadding(0, dp(16), 0, 0);
        form.addView(permissions);
        button(R.string.allow_listen, v -> startActivity(
                new Intent(android.provider.Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS)));
        button(R.string.allow_overlay, v -> startActivity(
                new Intent(android.provider.Settings.ACTION_MANAGE_OVERLAY_PERMISSION,
                        Uri.parse("package:" + getPackageName()))));

        View end = new View(this);
        form.addView(end, new LinearLayout.LayoutParams(1, dp(16)));
        button(R.string.donate, v -> openLink(DONATE_URL));
        button(R.string.github_star, v -> openLink(GITHUB_URL));
    }

    /** La webcam se agrega con su QR; las demas, escribiendo sus datos. */
    private void chooseType() {
        if (adding != null) adding.dismiss();
        int[] types = {Camera.WEBCAM, Camera.TAPO, Camera.GENERIC};
        String[] names = {getString(R.string.add_webcam), getString(R.string.add_tapo),
                getString(R.string.add_other)};
        adding = new AlertDialog.Builder(this)
                .setTitle(R.string.add_question)
                .setItems(names, (dialog, which) -> {
                    if (types[which] == Camera.WEBCAM && ScanActivity.possible(this)) {
                        ScanActivity.open(this, 0);
                    } else {
                        EditActivity.add(this, types[which]);
                    }
                })
                .setNegativeButton(android.R.string.cancel, null)
                .create();
        adding.show();
    }

    private void openLink(String url) {
        if (url.isEmpty()) {
            toast(R.string.link_soon);
            return;
        }
        try {
            startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse(url)));
        } catch (ActivityNotFoundException e) {
            toast(R.string.no_browser);
        }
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

    @Override
    protected void onResume() {
        super.onResume();
        DirectService.sync(this);
        showCameras();
        refreshStatus();
    }

    private void showCameras() {
        list.removeAllViews();
        states.clear();
        List<Camera> cameras = settings.cameras();
        for (Camera camera : cameras) list.addView(row(camera));
        if (cameras.size() > 1) {
            Button all = new Button(this);
            all.setText(cameras.size() > CameraActivity.MAX_TILES
                    ? getString(R.string.view_first, CameraActivity.MAX_TILES) : getString(R.string.view_all));
            paint(all, GRAY);
            all.setOnClickListener(v -> viewAll());
            list.addView(all);
        }
        showMainCamera();
        if (cameras.isEmpty()) {
            TextView empty = new TextView(this);
            empty.setText(R.string.no_cameras);
            empty.setPadding(0, dp(8), 0, dp(16));
            list.addView(empty);
        }
    }

    private void viewAll() {
        List<Camera> cameras = settings.cameras();
        int[] ids = new int[Math.min(cameras.size(), CameraActivity.MAX_TILES)];
        for (int i = 0; i < ids.length; i++) ids[i] = cameras.get(i).id;
        CameraActivity.show(this, ids);
    }

    /** Tocar el nombre abre sus datos; el interruptor la vigila o la deja en pausa. */
    private View row(Camera camera) {
        LinearLayout texts = new LinearLayout(this);
        texts.setOrientation(LinearLayout.VERTICAL);
        texts.setPadding(0, dp(12), dp(12), dp(12));
        TypedValue touch = new TypedValue();
        getTheme().resolveAttribute(android.R.attr.selectableItemBackground, touch, true);
        texts.setBackgroundResource(touch.resourceId);
        texts.setOnClickListener(v -> EditActivity.open(this, camera.id));
        TextView title = new TextView(this);
        title.setText(camera.name);
        title.setTextAppearance(android.R.style.TextAppearance_Material_Subhead);
        texts.addView(title);
        TextView state = new TextView(this);
        states.add(state);
        texts.addView(state);

        Button see = new Button(this);
        see.setText(R.string.view);
        see.setContentDescription(getString(R.string.view_camera, camera.name));
        see.setOnClickListener(v -> CameraActivity.show(this, camera.id));
        paint(see, GRAY);

        Switch on = new Switch(this);
        on.setChecked(camera.enabled);
        on.setContentDescription(getString(R.string.watch_camera, camera.name));
        on.setMinimumHeight(dp(48));
        on.setOnCheckedChangeListener((v, checked) -> {
            settings.enable(camera.id, checked);
            DirectService.sync(this);
            refreshStatus();
        });

        LinearLayout row = new LinearLayout(this);
        row.setGravity(Gravity.CENTER_VERTICAL);
        row.addView(texts, new LinearLayout.LayoutParams(
                0, LinearLayout.LayoutParams.WRAP_CONTENT, 1));
        row.addView(see);
        row.addView(on);
        return row;
    }

    /** Se actualiza cada segundo mientras la pantalla esta abierta. */
    private void refreshStatus() {
        List<Camera> cameras = settings.cameras();
        for (int i = 0; i < states.size() && i < cameras.size(); i++) {
            Camera camera = cameras.get(i);
            int status = camera.enabled ? DirectService.status(camera.id) : R.string.status_paused;
            String text = getString(Settings.typeName(camera.type)) + " · " + getString(status);
            // Sin cambios no se toca, para no interrumpir a los lectores de pantalla.
            if (!text.contentEquals(states.get(i).getText())) states.get(i).setText(text);
        }

        // Arrastrarla con esta pantalla abierta deja sin elegir la esquina.
        if (settings.workMoved()) mark(corners, -1);

        String listeners = android.provider.Settings.Secure.getString(
                getContentResolver(), "enabled_notification_listeners");
        boolean canListen = listeners != null && listeners.contains(getPackageName() + "/");
        boolean canShow = android.provider.Settings.canDrawOverlays(this);
        permissions.setText(getString(R.string.permissions_status,
                getString(canListen ? R.string.yes : R.string.missing),
                getString(canShow ? R.string.yes : R.string.missing)));
        permissions.removeCallbacks(refresh);
        permissions.postDelayed(refresh, 1_000);
    }

    @Override
    protected void onPause() {
        permissions.removeCallbacks(refresh);
        // Lo que quedo a medias o fuera de los limites se corrige al salir.
        seconds.setText(String.valueOf(settings.seconds()));
        super.onPause();
    }

    @Override
    protected void onDestroy() {
        if (languages != null) languages.dismiss();
        if (adding != null) adding.dismiss();
        if (mains != null) mains.dismiss();
        super.onDestroy();
    }

    /** Modo Trabajo: el interruptor y, al encenderlo, como se ve el aviso en la esquina. */
    private void addWork() {
        work = new Switch(this);
        work.setText(R.string.work_mode);
        work.setTextAppearance(android.R.style.TextAppearance_Material_Subhead);
        work.setChecked(settings.work());
        work.setMinimumHeight(dp(48));
        LinearLayout.LayoutParams place = new LinearLayout.LayoutParams(-1, -2);
        place.topMargin = dp(16);
        form.addView(work, place);
        TextView explained = new TextView(this);
        explained.setText(R.string.work_explained);
        form.addView(explained);

        workOptions = new LinearLayout(this);
        workOptions.setOrientation(LinearLayout.VERTICAL);
        workOptions.setVisibility(settings.work() ? View.VISIBLE : View.GONE);
        form.addView(workOptions);
        choice(R.string.work_show, new int[] {R.string.work_icon, R.string.work_video}, null,
                settings.workVideo() ? 1 : 0, i -> settings.saveWorkVideo(i == 1));
        corners = choice(R.string.work_corner, new int[] {R.string.corner_top_left, R.string.corner_top_right,
                R.string.corner_bottom_left, R.string.corner_bottom_right},
                new String[] {"↖", "↗", "↙", "↘"}, settings.workMoved() ? -1 : settings.workCorner(),
                settings::saveWorkCorner);
        TextView drag = new TextView(this);
        drag.setText(R.string.work_drag);
        workOptions.addView(drag);
        choice(R.string.work_size, new int[] {R.string.size_small, R.string.size_medium,
                R.string.size_large}, null, settings.workSize(), settings::saveWorkSize);
        mainCamera = new Button(this);
        mainCamera.setAllCaps(false);
        paint(mainCamera, GRAY);
        mainCamera.setOnClickListener(v -> chooseMain());
        workOptions.addView(mainCamera);
        Button test = new Button(this);
        test.setText(R.string.test_now);
        paint(test, ORANGE);
        test.setOnClickListener(v -> {
            if (!android.provider.Settings.canDrawOverlays(this)) askOverlay();
            else if (settings.mainCamera() == 0) toast(R.string.no_cameras);
            else Corner.preview(this, settings.mainCamera());
        });
        workOptions.addView(test);

        work.setOnCheckedChangeListener((v, on) -> {
            settings.saveWork(on);
            workOptions.setVisibility(on ? View.VISIBLE : View.GONE);
            if (!on) Corner.workOff(this);
            else if (!android.provider.Settings.canDrawOverlays(this)) askOverlay();
        });
    }

    private void askOverlay() {
        toast(R.string.allow_overlay);
        startActivity(new Intent(android.provider.Settings.ACTION_MANAGE_OVERLAY_PERMISSION,
                Uri.parse("package:" + getPackageName())));
    }

    /** Una fila de botones; el elegido se ve naranja. Con dibujos, el texto queda para los lectores. */
    private Button[] choice(int title, int[] names, String[] signs, int current, IntConsumer save) {
        TextView label = new TextView(this);
        label.setText(title);
        label.setPadding(0, dp(8), 0, 0);
        workOptions.addView(label);
        LinearLayout row = new LinearLayout(this);
        Button[] all = new Button[names.length];
        for (int i = 0; i < names.length; i++) {
            int index = i;
            Button b = new Button(this);
            b.setAllCaps(false);
            b.setText(signs == null ? getString(names[i]) : signs[i]);
            if (signs != null) {
                b.setContentDescription(getString(names[i]));
                b.setTextSize(24);
            }
            b.setSelected(i == current);
            paint(b, i == current ? ORANGE : GRAY);
            b.setOnClickListener(v -> {
                save.accept(index);
                mark(all, index);
            });
            all[i] = b;
            row.addView(b, new LinearLayout.LayoutParams(0, -1, 1));
        }
        workOptions.addView(row);
        return all;
    }

    private static void mark(Button[] all, int chosen) {
        for (int i = 0; i < all.length; i++) {
            all[i].setSelected(i == chosen);
            paint(all[i], i == chosen ? ORANGE : GRAY);
        }
    }

    /** Con una sola camara no hay nada que elegir. */
    private void showMainCamera() {
        Camera main = settings.camera(settings.mainCamera());
        mainCamera.setVisibility(settings.cameras().size() > 1 ? View.VISIBLE : View.GONE);
        if (main != null) mainCamera.setText(getString(R.string.main_camera, main.name));
    }

    private void chooseMain() {
        if (mains != null) mains.dismiss();
        List<Camera> cameras = settings.cameras();
        String[] names = new String[cameras.size()];
        int current = -1;
        for (int i = 0; i < names.length; i++) {
            names[i] = cameras.get(i).name;
            if (cameras.get(i).id == settings.mainCamera()) current = i;
        }
        mains = new AlertDialog.Builder(this)
                .setTitle(R.string.main_camera_title)
                .setSingleChoiceItems(names, current, (dialog, which) -> {
                    dialog.dismiss();
                    settings.saveMainCamera(cameras.get(which).id);
                    showMainCamera();
                })
                .create();
        mains.show();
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
            @Override public void afterTextChanged(Editable s) {
                saveSeconds();
                markPreset();
            }
        });
        markPreset();
    }

    /** Se guarda al escribirlo, si es un tiempo valido. */
    private void saveSeconds() {
        try {
            int s = Integer.parseInt(seconds.getText().toString().trim());
            if (s >= MIN_SECONDS && s <= MAX_SECONDS && s != settings.seconds()) {
                settings.saveSeconds(s);
            }
        } catch (NumberFormatException e) {
            // Todavia lo esta escribiendo.
        }
    }

    private void markPreset() {
        String current = seconds.getText().toString().trim();
        for (int i = 0; i < PRESETS.length; i++) {
            paint(presetButtons[i], current.equals(String.valueOf(PRESETS[i])) ? ORANGE : GRAY);
        }
    }
}
