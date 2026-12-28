using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Asomate
{
    /// <summary>Ventana de ajustes. La clave guardada nunca se vuelve a mostrar.</summary>
    sealed class SettingsForm : Form
    {
        const int MinSeconds = 10;
        const int MaxSeconds = 600;
        static readonly int[] Presets = { 25, 50, 75, 100 };
        static readonly Color Gray = Color.FromArgb(0xD6, 0xD7, 0xD7);
        static readonly Color Orange = Color.FromArgb(0xFF, 0xA7, 0x26);

        readonly TrayApp app;
        readonly TableLayoutPanel layout = new TableLayoutPanel();
        readonly Label languageIcon = new Label();
        readonly ComboBox language = new ComboBox();
        readonly Label userLabel = new Label();
        readonly TextBox user = new TextBox();
        readonly Label passwordLabel = new Label();
        readonly TextBox password = new TextBox();
        readonly CheckBox showPassword = new CheckBox();
        readonly Label hostLabel = new Label();
        readonly TextBox host = new TextBox();
        readonly Label secondsLabel = new Label();
        readonly NumericUpDown seconds = new NumericUpDown();
        readonly Button[] presetButtons = new Button[Presets.Length];
        readonly CheckBox highQuality = new CheckBox();
        static readonly string[] Positions = { "br", "bl", "tr", "tl", "center", "full", "saved" };
        readonly Label positionLabel = new Label();
        readonly ComboBox position = new ComboBox();
        readonly Label positionHint = new Label();
        readonly Label monitorLabel = new Label();
        readonly ComboBox monitor = new ComboBox();
        readonly Screen[] screens = Screen.AllScreens;
        readonly CheckBox startup = new CheckBox();
        readonly Button save = new Button();
        readonly Button test = new Button();
        readonly Label status = new Label();
        readonly LinkLabel vlcLink = new LinkLabel();
        readonly Timer refresh = new Timer();
        readonly ToolTip tips = new ToolTip();
        string cueBanner = "";

        public SettingsForm(TrayApp app, Settings settings)
        {
            this.app = app;
            Icon = TrayApp.AppIcon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Font = new Font("Segoe UI", 10f);
            Padding = new Padding(16);

            layout.ColumnCount = 1;
            layout.AutoSize = true;
            layout.Dock = DockStyle.Fill;
            Controls.Add(layout);

            // Idioma arriba a la derecha, como en el telefono.
            FlowLayoutPanel languageRow = Row();
            languageRow.FlowDirection = FlowDirection.RightToLeft;
            languageRow.Anchor = AnchorStyles.Right;
            language.DropDownStyle = ComboBoxStyle.DropDownList;
            language.Width = 230;
            languageRow.Controls.Add(language);
            languageIcon.Text = "\U0001F310";
            languageIcon.AutoSize = true;
            languageIcon.Margin = new Padding(0, 6, 0, 0);
            languageRow.Controls.Add(languageIcon);
            layout.Controls.Add(languageRow);

            AddField(userLabel, user);
            user.Text = settings.User;
            AddField(passwordLabel, password);
            password.UseSystemPasswordChar = true;
            password.HandleCreated += delegate { SetCueBanner(); };
            showPassword.AutoSize = true;
            showPassword.CheckedChanged += delegate { password.UseSystemPasswordChar = !showPassword.Checked; };
            layout.Controls.Add(showPassword);
            AddField(hostLabel, host);
            host.Text = settings.Host;

            AddLabel(secondsLabel);
            FlowLayoutPanel secondsRow = Row();
            seconds.Minimum = MinSeconds;
            seconds.Maximum = MaxSeconds;
            seconds.Width = 80;
            seconds.Value = Math.Max(MinSeconds, Math.Min(MaxSeconds, settings.Seconds));
            seconds.ValueChanged += delegate { MarkPreset(); };
            secondsRow.Controls.Add(seconds);
            for (int i = 0; i < Presets.Length; i++)
            {
                int value = Presets[i];
                Button b = new Button();
                b.Text = value + " s";
                b.Width = 64;
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 0;
                b.Click += delegate { seconds.Value = value; };
                presetButtons[i] = b;
                secondsRow.Controls.Add(b);
            }
            layout.Controls.Add(secondsRow);
            MarkPreset();

            AddLabel(positionLabel);
            position.DropDownStyle = ComboBoxStyle.DropDownList;
            position.Width = 380;
            layout.Controls.Add(position);
            positionHint.AutoSize = true;
            positionHint.MaximumSize = new Size(380, 0);
            positionHint.ForeColor = SystemColors.GrayText;
            layout.Controls.Add(positionHint);
            // El monitor solo se pregunta si hay mas de uno.
            AddLabel(monitorLabel);
            monitor.DropDownStyle = ComboBoxStyle.DropDownList;
            monitor.Width = 380;
            layout.Controls.Add(monitor);
            monitorLabel.Visible = monitor.Visible = screens.Length > 1;

            foreach (CheckBox c in new[] { highQuality, startup })
            {
                c.AutoSize = true;
                layout.Controls.Add(c);
            }
            highQuality.Checked = settings.HighQuality;
            startup.Checked = settings.StartWithWindows;

            foreach (Button b in new[] { save, test })
            {
                b.Dock = DockStyle.Fill;
                b.Height = 36;
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 0;
                layout.Controls.Add(b);
            }
            save.BackColor = Gray;
            test.BackColor = Orange;
            save.Click += delegate { if (Save()) ShowSummary(); };
            test.Click += delegate { if (Save()) app.ShowVideo(); };

            status.AutoSize = true;
            status.Margin = new Padding(3, 12, 3, 0);
            layout.Controls.Add(status);
            vlcLink.Text = "https://www.videolan.org";
            vlcLink.AutoSize = true;
            vlcLink.LinkClicked += delegate { Process.Start("https://www.videolan.org/vlc/"); };
            layout.Controls.Add(vlcLink);

            FillLanguages(settings.Language);
            language.SelectedIndexChanged += delegate { ChangeLanguage(); };
            ApplyTexts();
            ShowPosition(settings);
            UpdatePasswordHint(settings);

            refresh.Interval = 1000;
            refresh.Tick += delegate { RefreshStatus(); };
            refresh.Start();
            RefreshStatus();
        }

        /// <summary>Impide capturas de pantalla de esta ventana (la clave y los datos de la camara).</summary>
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            const uint ExcludeFromCapture = 0x11, Monitor = 0x1;
            if (!SetWindowDisplayAffinity(Handle, ExcludeFromCapture)) SetWindowDisplayAffinity(Handle, Monitor);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            refresh.Stop();
            password.Text = "";
            base.OnFormClosed(e);
        }

        static FlowLayoutPanel Row()
        {
            FlowLayoutPanel row = new FlowLayoutPanel();
            row.AutoSize = true;
            row.WrapContents = false;
            row.Margin = new Padding(0);
            return row;
        }

        void AddLabel(Label label)
        {
            label.AutoSize = true;
            label.Margin = new Padding(3, 10, 3, 0);
            layout.Controls.Add(label);
        }

        void AddField(Label label, TextBox box)
        {
            AddLabel(label);
            box.Width = 380;
            layout.Controls.Add(box);
        }

        void FillLanguages(string current)
        {
            language.Items.Clear();
            for (int i = 0; i < Texts.Codes.Length; i++)
            {
                language.Items.Add(i == 0 ? Texts.Get("language_auto") : Texts.Names[i]);
            }
            language.SelectedIndex = Math.Max(0, Array.IndexOf(Texts.Codes, current));
        }

        bool changingLanguage;

        void ChangeLanguage()
        {
            if (changingLanguage) return;
            changingLanguage = true;
            int index = language.SelectedIndex;
            app.SaveLanguage(Texts.Codes[index]);
            ApplyTexts();
            // El nombre de "Automatico" tambien cambia de idioma.
            language.Items[0] = Texts.Get("language_auto");
            language.SelectedIndex = index;
            changingLanguage = false;
        }

        void ApplyTexts()
        {
            Text = Texts.Get("app_name");
            languageIcon.Text = "\U0001F310";
            tips.SetToolTip(language, Texts.Get("language_title"));
            userLabel.Text = Texts.Get("user_label");
            passwordLabel.Text = Texts.Get("password_label");
            showPassword.Text = Texts.Get("show_password");
            hostLabel.Text = Texts.Get("host_label");
            secondsLabel.Text = Texts.Get("seconds_label");
            highQuality.Text = Texts.Get("high_quality");
            positionLabel.Text = Texts.Get("position_label");
            positionHint.Text = Texts.Get("position_hint");
            monitorLabel.Text = Texts.Get("monitor_label");
            int selectedPosition = position.SelectedIndex;
            position.Items.Clear();
            foreach (string p in Positions) position.Items.Add(Texts.Get("pos_" + p));
            position.SelectedIndex = selectedPosition;
            int selectedMonitor = monitor.SelectedIndex;
            monitor.Items.Clear();
            for (int i = 0; i < screens.Length; i++)
            {
                monitor.Items.Add(Texts.Format(screens[i].Primary ? "monitor_primary" : "monitor_name", i + 1)
                    + "  " + screens[i].Bounds.Width + "×" + screens[i].Bounds.Height);
            }
            monitor.SelectedIndex = selectedMonitor;
            startup.Text = Texts.Get("start_windows");
            save.Text = Texts.Get("save");
            test.Text = Texts.Get("test_now");
            UpdatePasswordHint(app.Current);
            RefreshStatus();
        }

        void UpdatePasswordHint(Settings settings)
        {
            cueBanner = settings.HasPassword ? Texts.Get("password_saved_hint") : "";
            if (password.IsHandleCreated) SetCueBanner();
        }

        /// <summary>Texto gris dentro del campo vacio de la clave.</summary>
        void SetCueBanner()
        {
            const int EmSetCueBanner = 0x1501;
            SendMessage(password.Handle, EmSetCueBanner, (IntPtr)1, cueBanner);
        }

        void RefreshStatus()
        {
            bool vlc = Vlc.Load();
            status.Text = Texts.Format("direct_status", Texts.Get(app.DetectorStatus)) + "\n"
                + (vlc ? Texts.Format("player_ok", Vlc.Version) : Texts.Get("player_missing"));
            vlcLink.Visible = !vlc;
        }

        /// <summary>Muestra la posicion guardada (tambien despues de arrastrar el video).</summary>
        public void ShowPosition(Settings settings)
        {
            position.SelectedIndex = Math.Max(0, Array.IndexOf(Positions, settings.Position));
            int screen = Array.FindIndex(screens, x => settings.Monitor.Length == 0 ? x.Primary : x.DeviceName == settings.Monitor);
            monitor.SelectedIndex = Math.Max(0, screen);
        }

        void MarkPreset()
        {
            for (int i = 0; i < Presets.Length; i++)
            {
                presetButtons[i].BackColor = seconds.Value == Presets[i] ? Orange : Gray;
            }
        }

        bool Save()
        {
            Settings current = app.Current;
            string h = host.Text.Trim();
            string u = user.Text.Trim();
            string p = password.Text;
            if (u.Length == 0 || !Settings.IsLocalAddress(h))
            {
                Warn("check_fields");
                return false;
            }
            // Al cambiar de camara o de usuario se pide la clave otra vez, para que
            // nadie pueda desviar la clave guardada hacia otro aparato.
            bool sameCamera = h == current.Host && u == current.User;
            if (p.Length == 0 && !(current.HasPassword && sameCamera))
            {
                Warn("enter_password");
                return false;
            }
            Settings next = current.Copy();
            next.Host = h;
            next.User = u;
            next.Seconds = (int)seconds.Value;
            next.HighQuality = highQuality.Checked;
            next.Position = Positions[Math.Max(0, position.SelectedIndex)];
            Screen chosen = screens[Math.Max(0, monitor.SelectedIndex)];
            next.Monitor = chosen.Primary ? "" : chosen.DeviceName;
            next.StartWithWindows = startup.Checked;
            try
            {
                if (p.Length > 0) next.SetPassword(p);
            }
            catch (Exception)
            {
                Warn("encrypt_failed");
                return false;
            }
            if (!app.Save(next))
            {
                Warn("save_failed");
                return false;
            }
            password.Text = "";
            showPassword.Checked = false;
            UpdatePasswordHint(next);
            return true;
        }

        void ShowSummary()
        {
            Settings s = app.Current;
            MessageBox.Show(this, Texts.Format("saved_summary", s.User, s.Host, s.Seconds,
                    Texts.Get(s.HighQuality ? "quality_high" : "quality_normal"),
                    Texts.Get("pos_" + s.Position),
                    Texts.Get(s.StartWithWindows ? "yes" : "no")),
                Texts.Get("saved_title"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void Warn(string key)
        {
            MessageBox.Show(this, Texts.Get(key), Texts.Get("app_name"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        [DllImport("user32")]
        static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);

        [DllImport("user32", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, string lParam);
    }
}
