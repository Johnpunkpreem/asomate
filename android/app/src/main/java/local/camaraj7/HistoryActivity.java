package local.camaraj7;

import android.app.AlertDialog;
import android.os.Bundle;
import android.text.format.DateFormat;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.TextView;

import java.text.SimpleDateFormat;
import java.util.Date;
import java.util.List;
import java.util.Locale;

/** Que camara aviso y cuando, y los cortes de conexion. */
public class HistoryActivity extends FormActivity {
    private static final int[] NAMES = {R.string.history_person, R.string.history_motion,
            R.string.history_lost, R.string.history_back};

    private LinearLayout list;
    private Button clear;
    private AlertDialog question;

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        setTitle(R.string.history);
        if (getActionBar() != null) getActionBar().setDisplayHomeAsUpEnabled(true);
        clear = button(R.string.history_clear, v -> confirmClear());
        list = new LinearLayout(this);
        list.setOrientation(LinearLayout.VERTICAL);
        form.addView(list);
    }

    @Override
    protected void onResume() {
        super.onResume();
        show();
    }

    private void show() {
        List<History.Entry> entries = History.all(this);
        clear.setEnabled(!entries.isEmpty());
        list.removeAllViews();
        if (entries.isEmpty()) addLine(getString(R.string.history_empty));
        // En el idioma elegido en la app, que puede no ser el del telefono.
        Locale locale = getResources().getConfiguration().getLocales().get(0);
        SimpleDateFormat format = new SimpleDateFormat(DateFormat.getBestDateTimePattern(locale,
                DateFormat.is24HourFormat(this) ? "EEEdMMMHm" : "EEEdMMMhm"), locale);
        for (History.Entry entry : entries) {
            if (entry.kind < 0 || entry.kind >= NAMES.length) continue;
            addLine(getString(NAMES[entry.kind], entry.name) + "\n"
                    + format.format(new Date(entry.time)));
        }
    }

    private void addLine(String text) {
        TextView line = new TextView(this);
        line.setText(text);
        line.setPadding(0, dp(8), 0, dp(8));
        list.addView(line);
    }

    private void confirmClear() {
        question = new AlertDialog.Builder(this)
                .setMessage(R.string.history_clear_question)
                .setNegativeButton(android.R.string.cancel, null)
                .setPositiveButton(R.string.history_clear, (dialog, which) -> {
                    History.clear(this);
                    show();
                })
                .show();
    }

    @Override
    protected void onDestroy() {
        if (question != null) question.dismiss();
        super.onDestroy();
    }
}
