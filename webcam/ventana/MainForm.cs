using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AsomateWebcam
{
    /// <summary>La unica ventana: a la izquierda la imagen, a la derecha encender y conectar el celular.</summary>
    sealed class MainForm : Form
    {
        static readonly Color Gray = Color.FromArgb(0xD6, 0xD7, 0xD7);
        static readonly Color Orange = Color.FromArgb(0xFF, 0xA7, 0x26);
        /// <summary>El color de esta app; Asomate, la de ver camaras, es la naranja.</summary>
        static readonly Color Blue = Color.FromArgb(0x15, 0x65, 0xC0);
        static readonly Color Green = Color.FromArgb(0x2E, 0x7D, 0x32);
        const int LeftWidth = 480, RightWidth = 330;
        /// <summary>El codigo lleva la clave: no se queda a la vista para siempre.</summary>
        const int CodeSeconds = 180;

        readonly TrayApp app;
        readonly Label tagline = new Label();
        readonly PictureBox picture = new PictureBox();
        readonly Label person = new Label();
        readonly Label cameraLabel = new Label();
        readonly ComboBox cameras = new ComboBox();
        readonly Button refresh = new Button();
        readonly Label status = new Label();
        readonly ComboBox language = new ComboBox();
        readonly Button active = new Button();
        readonly CheckBox startup = new CheckBox();
        readonly CheckBox awake = new CheckBox();
        readonly Label nameLabel = new Label();
        readonly TextBox name = new TextBox();
        readonly Button pair = new Button();
        readonly Label steps = new Label();
        readonly PictureBox code = new PictureBox();
        /// <summary>El codigo y sus pasos ocupan el sitio de la imagen: asi cabe en pantallas bajas.</summary>
        readonly FlowLayoutPanel pairing = Row();
        readonly TextBox manual = new TextBox();
        readonly Button copy = new Button();
        /// <summary>Lo ultimo que se copio, para borrarlo del portapapeles pasado un rato.</summary>
        string copied;
        readonly Timer copiedTimer = new Timer();
        readonly Label warning = new Label();
        readonly LinkLabel newKey = new LinkLabel();
        readonly Timer codeTimer = new Timer();
        bool filling, showing;

        public MainForm(TrayApp app)
        {
            this.app = app;
            SuspendLayout();
            Icon = TrayApp.AppIcon;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Font = new Font("Segoe UI", 10f);
            Padding = new Padding(16);
            // Las listas calculan su alto con su propia letra.
            cameras.Font = language.Font = Font;

            FlowLayoutPanel columns = Row();
            columns.Dock = DockStyle.Fill;
            Controls.Add(columns);
            TableLayoutPanel left = Column(columns), right = Column(columns);
            right.Margin = new Padding(24, 0, 0, 0);

            tagline.AutoSize = true;
            tagline.Font = new Font("Segoe UI", 13f, FontStyle.Bold);
            tagline.ForeColor = Blue;
            tagline.Margin = new Padding(3, 0, 3, 6);
            left.Controls.Add(tagline);
            picture.Size = new Size(LeftWidth, 270);
            picture.BackColor = Color.FromArgb(0x21, 0x21, 0x21);
            picture.SizeMode = PictureBoxSizeMode.Zoom;
            left.Controls.Add(picture);
            left.Controls.Add(pairing);
            person.AutoSize = true;
            person.BackColor = Orange;
            person.Padding = new Padding(6, 3, 6, 3);
            person.Location = new Point(8, 8);
            person.Visible = false;
            picture.Controls.Add(person);
            AddLabel(left, cameraLabel);
            FlowLayoutPanel cameraRow = Row();
            cameras.DropDownStyle = ComboBoxStyle.DropDownList;
            cameras.Width = 360;
            cameraRow.Controls.Add(cameras);
            Tint(refresh, Gray);
            refresh.Size = new Size(108, 27);
            refresh.Click += delegate { app.FindCameras(); };
            cameraRow.Controls.Add(refresh);
            left.Controls.Add(cameraRow);
            status.AutoSize = true;
            status.MaximumSize = new Size(LeftWidth, 0);
            status.Margin = new Padding(3, 14, 3, 0);
            status.Font = new Font(Font, FontStyle.Bold);
            left.Controls.Add(status);

            language.DropDownStyle = ComboBoxStyle.DropDownList;
            language.Width = RightWidth;
            right.Controls.Add(language);
            BigButton(right, active);
            active.Click += delegate { app.SetActive(!app.Settings.Active); ShowActive(); };
            foreach (CheckBox c in new[] { startup, awake })
            {
                c.AutoSize = true;
                c.MaximumSize = new Size(RightWidth, 0);
                right.Controls.Add(c);
            }
            startup.Checked = app.Settings.StartWithWindows;
            awake.Checked = app.Settings.KeepAwake;
            startup.Click += delegate { app.Settings.StartWithWindows = startup.Checked; app.Changed(); };
            awake.Click += delegate { app.Settings.KeepAwake = awake.Checked; app.Changed(); };
            AddLabel(right, nameLabel);
            name.Width = RightWidth;
            name.MaxLength = 30;
            name.Text = app.Settings.Name;
            name.TextChanged += delegate { HideCode(); };
            right.Controls.Add(name);
            BigButton(right, pair);
            pair.Click += delegate { if (showing) HideCode(); else StartCode(); };

            code.Size = new Size(270, 270);
            code.BackColor = Color.White;
            code.SizeMode = PictureBoxSizeMode.CenterImage;
            pairing.Controls.Add(code);
            TableLayoutPanel words = Column(pairing);
            int wordsWidth = LeftWidth - 270 - 12;
            steps.AutoSize = true;
            steps.MaximumSize = new Size(wordsWidth, 0);
            words.Controls.Add(steps);
            manual.ReadOnly = true;
            manual.BorderStyle = BorderStyle.None;
            manual.Multiline = true;
            manual.TabStop = false;
            manual.Margin = new Padding(6, 12, 3, 0);
            manual.Size = new Size(wordsWidth, 100);
            words.Controls.Add(manual);
            Tint(copy, Gray);
            copy.Size = new Size(RightWidth, 34);
            copy.Click += delegate { CopyLink(); };
            right.Controls.Add(copy);
            copiedTimer.Interval = CodeSeconds * 1000;
            copiedTimer.Tick += delegate { ForgetLink(); };
            warning.AutoSize = true;
            warning.MaximumSize = new Size(RightWidth, 0);
            warning.ForeColor = SystemColors.GrayText;
            right.Controls.Add(warning);
            newKey.AutoSize = true;
            newKey.LinkClicked += delegate { ChangeKey(); };
            right.Controls.Add(newKey);
            ShowPairing(false);
            codeTimer.Interval = CodeSeconds * 1000;
            codeTimer.Tick += delegate { HideCode(); };

            cameras.SelectedIndexChanged += delegate
            {
                if (filling || cameras.SelectedIndex < 0 || cameras.SelectedIndex >= app.Cameras.Count) return;
                app.Settings.Camera = app.Cameras[cameras.SelectedIndex];
                app.Changed();
            };
            language.SelectedIndexChanged += delegate
            {
                if (!filling) app.ChangeLanguage(Texts.Codes[language.SelectedIndex]);
            };

            // Las letras ya crecen con la escala de Windows; las medidas se ajustan aqui, una vez.
            float scale;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            if (scale != 1f) Scale(new SizeF(scale, scale));
            ResumeLayout(false);
            PerformLayout();
        }

        static FlowLayoutPanel Row()
        {
            FlowLayoutPanel row = new FlowLayoutPanel();
            row.AutoSize = true;
            row.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            row.WrapContents = false;
            row.Margin = Padding.Empty;
            return row;
        }

        static TableLayoutPanel Column(Control parent)
        {
            TableLayoutPanel column = new TableLayoutPanel();
            column.AutoSize = true;
            column.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            column.ColumnCount = 1;
            column.Margin = Padding.Empty;
            parent.Controls.Add(column);
            return column;
        }

        static void AddLabel(Control parent, Label label)
        {
            label.AutoSize = true;
            label.Margin = new Padding(3, 10, 3, 0);
            parent.Controls.Add(label);
        }

        static void Tint(Button b, Color color)
        {
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = color;
            b.ForeColor = color == Blue ? Color.White : SystemColors.ControlText;
        }

        static void BigButton(Control parent, Button b)
        {
            Tint(b, Blue);
            b.Size = new Size(RightWidth, 42);
            b.Margin = new Padding(3, 12, 3, 6);
            parent.Controls.Add(b);
        }

        /// <summary>Impide capturas de pantalla: se ven la casa y la clave.</summary>
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (Settings.TestFolder != null) return;
            const uint ExcludeFromCapture = 0x11, Monitor = 0x1;
            if (!SetWindowDisplayAffinity(Handle, ExcludeFromCapture)) SetWindowDisplayAffinity(Handle, Monitor);
        }

        [DllImport("user32")]
        static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);

        public bool IsLooking { get { return Visible && WindowState != FormWindowState.Minimized; } }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Cerrarla (con la "x" o desde otro programa) solo la guarda; el resto lo decide TrayApp.
            // Todo lo demas necesita que la ventana siga existiendo, aunque no se vea.
            if (e.CloseReason != CloseReason.WindowsShutDown)
            {
                e.Cancel = true;
                SaveName();
                HideCode();
                Hide();
                app.WindowClosed();
            }
            else app.Exit();
            base.OnFormClosing(e);
        }

        bool wasMinimized;

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            bool now = WindowState == FormWindowState.Minimized;
            if (now == wasMinimized) return;
            wasMinimized = now;
            if (now) HideCode();
            app.Sync();
        }

        void SaveName()
        {
            string n = name.Text.Trim();
            if (n.Length == 0) n = "Webcam";
            if (n == app.Settings.Name) return;
            app.Settings.Name = n;
            app.Settings.Save();
        }

        public void ApplyTexts()
        {
            Text = Texts.Get("app_name");
            tagline.Text = Texts.Get("tagline");
            cameraLabel.Text = Texts.Get("camera_label");
            refresh.Text = Texts.Get("refresh");
            startup.Text = Texts.Get("startup");
            awake.Text = Texts.Get("awake");
            nameLabel.Text = Texts.Get("name_label");
            person.Text = Texts.Get("person");
            steps.Text = Texts.Get("steps");
            copy.Text = Texts.Get("copy_link");
            warning.Text = Texts.Get("qr_private");
            newKey.Text = Texts.Get("new_key");
            HideCode();
            ShowActive();
            filling = true;
            language.Items.Clear();
            foreach (string n in Texts.Names) language.Items.Add(n ?? Texts.Get("language_auto"));
            language.SelectedIndex = Math.Max(0, Array.IndexOf(Texts.Codes, app.Settings.Language));
            filling = false;
            ShowCameras();
        }

        public void ShowCameras()
        {
            filling = true;
            cameras.Items.Clear();
            foreach (string c in app.Cameras) cameras.Items.Add(c);
            int index = app.Cameras.IndexOf(app.Settings.Camera);
            if (app.Cameras.Count == 0) cameras.Items.Add(Texts.Get("no_cameras"));
            cameras.Enabled = app.Cameras.Count > 0;
            cameras.SelectedIndex = app.Cameras.Count == 0 ? 0 : index;
            filling = false;
        }

        void ShowActive()
        {
            active.Text = Texts.Get(app.Settings.Active ? "deactivate" : "activate");
            Tint(active, app.Settings.Active ? Gray : Blue);
        }

        public void ShowStatus(string text, bool good)
        {
            if (status.Text != text) status.Text = text;
            status.ForeColor = good ? Green : ForeColor;
            ShowActive();
            // Solo se conecta un celular cuando ya hay algo que ver.
            pair.Enabled = app.Settings.Active && app.Address != null;
            Tint(pair, pair.Enabled && !showing ? Blue : Gray);
            if (!pair.Enabled && showing) HideCode();
        }

        /// <summary>Null deja el recuadro oscuro.</summary>
        public void ShowPicture(Bitmap next)
        {
            Image old = picture.Image;
            picture.Image = next;
            if (old != null) old.Dispose();
        }

        public void ShowPerson(bool there) { person.Visible = there; }

        void StartCode()
        {
            SaveName();
            app.AskCode();
        }

        /// <summary>"lado puntos", tal como lo manda el motor.</summary>
        public void ShowCode(string drawing)
        {
            int space = drawing.IndexOf(' '), side;
            if (space < 1 || !int.TryParse(drawing.Substring(0, space), out side)
                || drawing.Length != space + 1 + side * side || !IsLooking) return;
            // Cuadros enteros y el margen blanco de 4 que pide la norma.
            int dot = Math.Max(2, code.Width / (side + 8)), size = dot * (side + 8);
            Bitmap image = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(image))
            {
                g.Clear(Color.White);
                for (int i = 0; i < side * side; i++)
                    if (drawing[space + 1 + i] == '1')
                        g.FillRectangle(Brushes.Black, (i % side + 4) * dot, (i / side + 4) * dot, dot, dot);
            }
            SetCode(image);
            manual.Text = Texts.Format("manual", app.Address, Settings.User, app.Settings.Password());
            ShowPairing(true);
            codeTimer.Stop();
            codeTimer.Start();
        }

        public void HideCode()
        {
            codeTimer.Stop();
            SetCode(null);
            manual.Text = "";
            ShowPairing(false);
        }

        void SetCode(Image next)
        {
            Image old = code.Image;
            code.Image = next;
            if (old != null) old.Dispose();
        }

        void ShowPairing(bool on)
        {
            showing = on;
            picture.Visible = !on;
            foreach (Control c in new Control[] { pairing, copy, warning, newKey }) c.Visible = on;
            pair.Text = Texts.Get(on ? "pair_hide" : "pair");
            copy.Text = Texts.Get("copy_link");
        }

        /// <summary>Para Asomate de PC, que no puede escanear. Lleva la clave: no debe quedar en el historial ni en la nube.</summary>
        void CopyLink()
        {
            string link = app.Link();
            DataObject data = new DataObject();
            data.SetText(link);
            // Estos nombres son los que mira el historial del portapapeles de Windows.
            foreach (string name in new[] { "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard" })
                data.SetData(name, new System.IO.MemoryStream(new byte[4]));
            data.SetData("ExcludeClipboardContentFromMonitorProcessing", new System.IO.MemoryStream(new byte[4]));
            try
            {
                Clipboard.SetDataObject(data, true, 5, 100);
            }
            catch (ExternalException)
            {
                MessageBox.Show(this, Texts.Get("copy_failed"), Texts.Get("app_name"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            copied = link;
            copiedTimer.Stop();
            copiedTimer.Start();
            copy.Text = Texts.Get("copied");
        }

        /// <summary>Borra lo copiado, si nadie copio otra cosa despues.</summary>
        public void ForgetLink()
        {
            copiedTimer.Stop();
            if (copied == null) return;
            try
            {
                if (Clipboard.GetText() == copied) Clipboard.Clear();
            }
            catch (ExternalException)
            {
                // Lo tiene ocupado otro programa.
            }
            copied = null;
            copy.Text = Texts.Get("copy_link");
        }

        void ChangeKey()
        {
            if (MessageBox.Show(this, Texts.Get("new_key_question"), Texts.Get("app_name"),
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            HideCode();
            app.Settings.NewPassword();
            Log.Write("Clave nueva");
            app.Changed();
        }
    }
}
