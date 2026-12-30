package local.camaraj7;

import android.app.Activity;
import android.content.Context;
import android.content.res.ColorStateList;
import android.content.res.Configuration;
import android.graphics.Color;
import android.os.Bundle;
import android.text.InputType;
import android.view.Gravity;
import android.view.View;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;

/** Lo comun de las pantallas de ajustes: idioma, proteccion y una columna de controles. */
abstract class FormActivity extends Activity {
    static final int GRAY = Color.rgb(0xD6, 0xD7, 0xD7);
    static final int ORANGE = Color.rgb(0xFF, 0xA7, 0x26);
    static final int PLAIN = InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS;

    Settings settings;
    LinearLayout form;
    private int buttonCount;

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
        form.setPadding(dp(16), dp(16), dp(16), dp(16));
        form.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        ScrollView scroll = new ScrollView(this);
        scroll.addView(form);
        setContentView(scroll);
    }

    int dp(int value) {
        return (int) (value * getResources().getDisplayMetrics().density);
    }

    EditText field(int label, String value, int inputType) {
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
        edit.setTag(title);
        return edit;
    }

    /** Boton sin fondo, para lo que casi nunca hace falta. */
    Button link(int label, View.OnClickListener action) {
        Button b = new Button(this, null, android.R.attr.borderlessButtonStyle);
        b.setText(label);
        b.setAllCaps(false);
        b.setGravity(Gravity.START | Gravity.CENTER_VERTICAL);
        b.setTextColor(getColor(android.R.color.holo_blue_dark));
        b.setPadding(0, 0, 0, 0);
        b.setOnClickListener(action);
        form.addView(b);
        return b;
    }

    CheckBox check(int label, boolean checked) {
        CheckBox box = new CheckBox(this);
        box.setText(label);
        box.setChecked(checked);
        form.addView(box);
        return box;
    }

    Button button(int label, View.OnClickListener action) {
        Button b = new Button(this);
        b.setText(label);
        b.setOnClickListener(action);
        // Alterna gris y naranja.
        paint(b, buttonCount++ % 2 == 0 ? GRAY : ORANGE);
        form.addView(b);
        return b;
    }

    static void paint(Button b, int color) {
        b.setBackgroundTintList(ColorStateList.valueOf(color));
        b.setTextColor(Color.BLACK);
    }

    void toast(int text) {
        Toast.makeText(this, text, Toast.LENGTH_SHORT).show();
    }
}
