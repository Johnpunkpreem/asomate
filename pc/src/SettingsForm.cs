using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Asomate
{
    /// <summary>Boton bajo: Windows deja tan poco sitio al texto que lo baja o lo corta, asi que se dibuja aqui.</summary>
    sealed class LowButton : Button
    {
        bool painting;

        public override string Text
        {
            get { return painting ? "" : base.Text; }
            set { base.Text = value; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            painting = true;
            try { base.OnPaint(e); }
            finally { painting = false; }
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle,
                Enabled ? ForeColor : ControlPaint.Dark(BackColor),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    /// <summary>Casilla con forma de interruptor, como la del telefono.</summary>
    sealed class SwitchBox : CheckBox
    {
        Size Track { get { return new Size(Font.Height * 2, Font.Height); } }

        public override Size GetPreferredSize(Size proposed)
        {
            Size text = TextRenderer.MeasureText(Text, Font);
            return new Size(Track.Width + 4 + text.Width, Track.Height + 4);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int h = Track.Height, top = (Height - h) / 2, knob = h - 6;
            using (Brush track = new SolidBrush(Checked ? Color.FromArgb(0xFF, 0xA7, 0x26) : Color.FromArgb(0x9E, 0x9E, 0x9E)))
            {
                g.FillEllipse(track, 0, top, h - 1, h - 1);
                g.FillEllipse(track, Track.Width - h, top, h - 1, h - 1);
                g.FillRectangle(track, h / 2f, top, Track.Width - h, h - 1);
            }
            g.FillEllipse(Brushes.White, Checked ? Track.Width - h + 2.5f : 2.5f, top + 2.5f, knob, knob);
            Rectangle text = new Rectangle(Track.Width + 4, 0, Width - Track.Width - 4, Height);
            TextRenderer.DrawText(g, Text, Font, text, ForeColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, text);
        }
    }

    /// <summary>Ventana de ajustes. La clave guardada nunca se vuelve a mostrar.</summary>
    sealed class SettingsForm : Form
    {
        const int MinSeconds = 10;
        const int MaxSeconds = 600;
        static readonly int[] Presets = { 25, 50, 75, 100 };
        static readonly Color Gray = Color.FromArgb(0xD6, 0xD7, 0xD7);
        static readonly Color Orange = Color.FromArgb(0xFF, 0xA7, 0x26);

        readonly TrayApp app;
        /// <summary>La columna que se esta llenando: a la izquierda la camara, a la derecha lo general.</summary>
        TableLayoutPanel layout;
        readonly Label languageIcon = new Label();
        readonly ComboBox language = new ComboBox();
        /// <summary>Mientras uno este vacio, su enlace solo dice que llegara pronto.</summary>
        const string DonateUrl = "https://ko-fi.com/johnpunkpreem";
        const string GitHubUrl = "https://github.com/Johnpunkpreem/asomate";
        readonly LinkLabel donate = new LinkLabel();
        readonly LinkLabel star = new LinkLabel();
        /// <summary>La camara que se esta editando, tal como esta guardada; Id 0 si es nueva.</summary>
        Camera editing;
        readonly Label cameraLabel = new Label();
        readonly ComboBox cameras = new ComboBox();
        readonly Button delete = new LowButton();
        readonly Label nameLabel = new Label();
        readonly TextBox name = new TextBox();
        readonly CheckBox watch = new SwitchBox();
        readonly Label userLabel = new Label();
        readonly TextBox user = new TextBox();
        readonly Label passwordLabel = new Label();
        readonly TextBox password = new TextBox();
        readonly CheckBox showPassword = new CheckBox();
        readonly Label hostLabel = new Label();
        readonly TextBox host = new TextBox();
        readonly Button search = new LowButton();
        readonly Button paste = new LowButton();
        readonly LinkLabel accountHelp = new LinkLabel();
        readonly Label tagline = new Label();
        bool searching;
        readonly Label secondsLabel = new Label();
        readonly NumericUpDown seconds = new NumericUpDown();
        readonly Button[] presetButtons = new Button[Presets.Length];
        readonly CheckBox highQuality = new CheckBox();
        readonly CheckBox anyMotion = new CheckBox();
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
            SuspendLayout();
            Icon = TrayApp.AppIcon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Font = new Font("Segoe UI", 10f);
            Padding = new Padding(16);
            // Las listas calculan su alto con su propia letra; sin esto tapaban lo de abajo.
            foreach (ComboBox c in new[] { language, cameras, position, monitor }) c.Font = Font;

            FlowLayoutPanel columns = Row();
            columns.Dock = DockStyle.Fill;
            Controls.Add(columns);
            TableLayoutPanel left = Column(columns), right = Column(columns);
            right.Margin = new Padding(24, 0, 0, 0);

            layout = right;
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

            layout = left;
            AddLabel(tagline);
            tagline.Font = new Font("Segoe UI", 13f, FontStyle.Bold);
            tagline.Margin = new Padding(3, 0, 3, 0);
            AddLabel(cameraLabel);
            FlowLayoutPanel cameraRow = Row();
            cameras.DropDownStyle = ComboBoxStyle.DropDownList;
            cameras.Width = 280;
            cameraRow.Controls.Add(cameras);
            delete.Width = 94;
            MatchHeight(delete, cameras);
            delete.FlatStyle = FlatStyle.Flat;
            delete.FlatAppearance.BorderSize = 0;
            delete.BackColor = Gray;
            delete.Click += delegate { DeleteCamera(); };
            cameraRow.Controls.Add(delete);
            layout.Controls.Add(cameraRow);
            paste.Size = new Size(380, 30);
            paste.FlatStyle = FlatStyle.Flat;
            paste.FlatAppearance.BorderSize = 0;
            paste.BackColor = Orange;
            paste.Click += delegate { PasteWebcam(); };
            layout.Controls.Add(paste);
            watch.AutoSize = true;
            watch.Margin = new Padding(3, 8, 3, 0);
            watch.Click += delegate { SwitchWatch(); };
            layout.Controls.Add(watch);
            AddField(nameLabel, name);
            AddField(userLabel, user);
            AddField(passwordLabel, password);
            password.UseSystemPasswordChar = true;
            password.HandleCreated += delegate { SetCueBanner(); };
            showPassword.AutoSize = true;
            showPassword.CheckedChanged += delegate { password.UseSystemPasswordChar = !showPassword.Checked; };
            layout.Controls.Add(showPassword);
            accountHelp.AutoSize = true;
            accountHelp.MaximumSize = new Size(380, 0);
            accountHelp.Margin = new Padding(3, 4, 3, 0);
            accountHelp.LinkClicked += delegate { MessageBox.Show(this, Texts.Get("account_text"), Texts.Get("account_help")); };
            layout.Controls.Add(accountHelp);
            AddLabel(hostLabel);
            FlowLayoutPanel hostRow = Row();
            host.Width = 280;
            hostRow.Controls.Add(host);
            search.Width = 94;
            MatchHeight(search, host);
            search.FlatStyle = FlatStyle.Flat;
            search.FlatAppearance.BorderSize = 0;
            search.BackColor = Orange;
            search.Click += delegate { SearchCameras(); };
            hostRow.Controls.Add(search);
            layout.Controls.Add(hostRow);
            AddChecks(highQuality, anyMotion);
            status.AutoSize = true;
            status.MaximumSize = new Size(380, 0);
            status.Margin = new Padding(3, 12, 3, 0);
            layout.Controls.Add(status);

            layout = right;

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
                Button b = new LowButton();
                b.Text = value + " s";
                b.Width = 69;
                MatchHeight(b, seconds);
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

            AddChecks(startup);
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
            test.Click += delegate { if (Save()) app.ShowVideo(editing.Id); };

            vlcLink.Text = "https://www.videolan.org";
            vlcLink.AutoSize = true;
            vlcLink.LinkClicked += delegate { Process.Start("https://www.videolan.org/vlc/"); };
            layout.Controls.Add(vlcLink);
            FlowLayoutPanel support = Row();
            support.Margin = new Padding(0, 8, 0, 0);
            foreach (LinkLabel link in new[] { donate, star })
            {
                link.AutoSize = true;
                support.Controls.Add(link);
            }
            donate.LinkClicked += delegate { OpenLink(DonateUrl); };
            star.LinkClicked += delegate { OpenLink(GitHubUrl); };
            layout.Controls.Add(support);

            editing = settings.Cameras.Count > 0 ? settings.Cameras[0] : new Camera();
            FillLanguages(settings.Language);
            language.SelectedIndexChanged += delegate { ChangeLanguage(); };
            ApplyTexts();
            ShowPosition(settings);
            ShowCamera(editing);
            cameras.SelectedIndexChanged += delegate { ChooseCamera(); };

            // Las letras ya crecen con la escala de Windows; las medidas se ajustan aqui, una vez.
            float scale;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            if (scale != 1f) Scale(new SizeF(scale, scale));
            ResumeLayout(false);
            PerformLayout();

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

        bool fillingCameras;

        /// <summary>Las guardadas y, al final, "Agregar camara".</summary>
        void FillCameras()
        {
            fillingCameras = true;
            cameras.Items.Clear();
            List<Camera> all = app.Current.Cameras;
            foreach (Camera c in all) cameras.Items.Add(c.DisplayName);
            cameras.Items.Add(Texts.Get("add_camera"));
            int index = all.FindIndex(c => c.Id == editing.Id);
            cameras.SelectedIndex = index < 0 ? all.Count : index;
            fillingCameras = false;
        }

        void ChooseCamera()
        {
            if (fillingCameras) return;
            int index = cameras.SelectedIndex;
            List<Camera> all = app.Current.Cameras;
            Camera chosen = index < all.Count ? all[index] : new Camera();
            if (chosen.Id == editing.Id) return;
            if (HasChanges() && MessageBox.Show(this, Texts.Get("discard_question"), Texts.Get("app_name"),
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                FillCameras();
                return;
            }
            ShowCamera(chosen);
        }

        bool HasChanges()
        {
            return name.Text.Trim() != editing.Name || user.Text.Trim() != editing.User
                || host.Text.Trim() != editing.Host || password.Text.Length > 0
                || watch.Checked != editing.Enabled || highQuality.Checked != editing.HighQuality
                || anyMotion.Checked != editing.AnyMotion;
        }

        void ShowCamera(Camera camera)
        {
            editing = camera;
            name.Text = camera.Name;
            user.Text = camera.User;
            host.Text = camera.Host;
            password.Text = "";
            showPassword.Checked = false;
            watch.Checked = camera.Enabled;
            highQuality.Checked = camera.HighQuality;
            anyMotion.Checked = camera.AnyMotion;
            delete.Enabled = camera.Id != 0;
            FillCameras();
            UpdatePasswordHint();
            RefreshStatus();
        }

        /// <summary>Como en el telefono, el interruptor actua sin pulsar Guardar; en una camara nueva espera a guardarla.</summary>
        void SwitchWatch()
        {
            if (editing.Id == 0) return;
            if (app.Watch(editing.Id, watch.Checked)) editing = app.Current.Find(editing.Id);
            else
            {
                watch.Checked = editing.Enabled;
                Warn("save_failed");
            }
            RefreshStatus();
        }

        /// <summary>Se cambio desde el menu del icono.</summary>
        public void ShowWatch(int id)
        {
            if (editing.Id != id) return;
            editing = app.Current.Find(id);
            watch.Checked = editing.Enabled;
            RefreshStatus();
        }

        /// <summary>Agrega o actualiza la webcam con lo que copio Asomate Webcam, sin escribir nada.</summary>
        void PasteWebcam()
        {
            Pairing link = null;
            try
            {
                link = Pairing.Parse(Clipboard.GetText());
            }
            catch (ExternalException)
            {
                // Otro programa tiene ocupado el portapapeles.
            }
            if (link == null)
            {
                MessageBox.Show(this, Texts.Get("paste_none"), Texts.Get("app_name"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (HasChanges() && MessageBox.Show(this, Texts.Get("discard_question"), Texts.Get("app_name"),
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Camera old = link.Saved(app.Current);
            if (app.Current.Cameras.Exists(c => c.Host == link.Host && (old == null || c.Id != old.Id)))
            {
                Warn("same_address");
                return;
            }
            string shown = old != null ? old.DisplayName : link.Name;
            if (MessageBox.Show(this, Texts.Format(old == null ? "paste_new" : "paste_update", shown, link.Host),
                    Texts.Get("app_name"), MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            Settings next = app.Current.Copy();
            Camera camera = old == null ? new Camera() : old.Copy();
            if (old == null) camera.Name = link.Name;
            camera.Host = link.Host;
            camera.User = link.User;
            camera.Enabled = true;
            try
            {
                camera.SetPassword(link.Password);
                next.Put(camera);
            }
            catch (Exception)
            {
                Warn("encrypt_failed");
                return;
            }
            if (!app.Save(next))
            {
                Warn("save_failed");
                return;
            }
            // Llevaba la clave: ya no hace falta que siga ahi.
            try { Clipboard.Clear(); }
            catch (ExternalException) { }
            ShowCamera(camera);
            // La mejor prueba de que quedo bien es verla.
            app.ShowVideo(camera.Id);
        }

        void DeleteCamera()
        {
            if (MessageBox.Show(this, Texts.Format("delete_question", editing.DisplayName), Texts.Get("app_name"),
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            Settings next = app.Current.Copy();
            next.Cameras.RemoveAll(c => c.Id == editing.Id);
            if (!app.Save(next))
            {
                Warn("save_failed");
                return;
            }
            ShowCamera(next.Cameras.Count > 0 ? next.Cameras[0] : new Camera());
        }

        /// <summary>Busca camaras en la red y ofrece las que todavia no estan guardadas.</summary>
        void SearchCameras()
        {
            searching = true;
            search.Enabled = false;
            search.Text = Texts.Get("searching");
            CameraFinder.Start(found =>
            {
                try
                {
                    BeginInvoke((MethodInvoker)delegate { ShowFound(found); });
                }
                catch (InvalidOperationException)
                {
                    // Se cerro la ventana mientras buscaba.
                }
            });
        }

        void ShowFound(List<string> found)
        {
            searching = false;
            search.Enabled = true;
            search.Text = Texts.Get("search");
            if (found == null)
            {
                Warn("search_no_network");
                return;
            }
            found.RemoveAll(h => app.Current.Cameras.Exists(c => c.Host == h));
            if (found.Count == 0)
            {
                MessageBox.Show(this, Texts.Get("search_none"), Texts.Get("app_name"));
                return;
            }
            ContextMenuStrip menu = new ContextMenuStrip();
            foreach (string address in found)
            {
                string chosen = address;
                menu.Items.Add(chosen, null, delegate { host.Text = chosen; });
            }
            menu.Show(search, new Point(0, search.Height));
        }

        void OpenLink(string url)
        {
            if (url.Length > 0) Process.Start(url);
            else MessageBox.Show(this, Texts.Get("link_soon"), Texts.Get("app_name"));
        }

        /// <summary>El boton mide siempre lo mismo que el campo de al lado, que cambia de alto al mostrarse.</summary>
        static void MatchHeight(Button button, Control field)
        {
            button.Height = field.Height;
            field.SizeChanged += delegate { button.Height = field.Height; };
            button.SizeChanged += delegate { button.Height = field.Height; };
        }

        static FlowLayoutPanel Row()
        {
            FlowLayoutPanel row = new FlowLayoutPanel();
            row.AutoSize = true;
            row.WrapContents = false;
            row.Margin = new Padding(0);
            return row;
        }

        static TableLayoutPanel Column(Control parent)
        {
            TableLayoutPanel column = new TableLayoutPanel();
            column.ColumnCount = 1;
            column.AutoSize = true;
            column.Margin = new Padding(0);
            parent.Controls.Add(column);
            return column;
        }

        void AddChecks(params CheckBox[] boxes)
        {
            foreach (CheckBox c in boxes)
            {
                c.AutoSize = true;
                c.MaximumSize = new Size(380, 0);
                layout.Controls.Add(c);
            }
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
            tagline.Text = Texts.Get("tagline");
            languageIcon.Text = "\U0001F310";
            tips.SetToolTip(language, Texts.Get("language_title"));
            cameraLabel.Text = Texts.Get("camera_label");
            delete.Text = Texts.Get("delete_camera");
            paste.Text = Texts.Get("paste");
            accountHelp.Text = Texts.Get("account_help");
            nameLabel.Text = Texts.Get("name_label");
            watch.Text = Texts.Get("watch_camera");
            donate.Text = Texts.Get("donate");
            star.Text = Texts.Get("github_star");
            FillCameras();
            userLabel.Text = Texts.Get("user_label");
            passwordLabel.Text = Texts.Get("password_label");
            showPassword.Text = Texts.Get("show_password");
            hostLabel.Text = Texts.Get("host_label");
            search.Text = Texts.Get(searching ? "searching" : "search");
            secondsLabel.Text = Texts.Get("seconds_label");
            highQuality.Text = Texts.Get("high_quality");
            anyMotion.Text = Texts.Get("motion_option");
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
            UpdatePasswordHint();
            RefreshStatus();
        }

        void UpdatePasswordHint()
        {
            cueBanner = editing.HasPassword ? Texts.Get("password_saved_hint") : "";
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
            status.Text = Texts.Format("direct_status", Texts.Get(app.DetectorStatus(editing.Id))) + "\n"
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
            // Pudo averiguarse algo de la camara desde que se abrio esta ventana.
            Camera current = app.Current.Find(editing.Id) ?? new Camera();
            string h = host.Text.Trim();
            string u = user.Text.Trim();
            string p = password.Text;
            if (u.Length == 0 || !Settings.IsLocalAddress(h))
            {
                Warn("check_fields");
                return false;
            }
            if (app.Current.Cameras.Exists(c => c.Id != current.Id && c.Host == h))
            {
                Warn("same_address");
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
            Settings next = app.Current.Copy();
            Camera camera = current.Copy();
            camera.Name = name.Text.Trim();
            camera.Host = h;
            camera.User = u;
            camera.Enabled = watch.Checked;
            camera.HighQuality = highQuality.Checked;
            camera.AnyMotion = anyMotion.Checked;
            next.Seconds = (int)seconds.Value;
            next.Position = Positions[Math.Max(0, position.SelectedIndex)];
            Screen chosen = screens[Math.Max(0, monitor.SelectedIndex)];
            next.Monitor = chosen.Primary ? "" : chosen.DeviceName;
            next.StartWithWindows = startup.Checked;
            try
            {
                if (p.Length > 0) camera.SetPassword(p);
                next.Put(camera);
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
            ShowCamera(camera);
            return true;
        }

        void ShowSummary()
        {
            Settings s = app.Current;
            MessageBox.Show(this, Texts.Format("saved_summary", editing.User, editing.Host, s.Seconds,
                    Texts.Get(editing.HighQuality ? "quality_high" : "quality_normal"),
                    Texts.Get("pos_" + s.Position),
                    Texts.Get(s.StartWithWindows ? "yes" : "no"), editing.DisplayName),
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
