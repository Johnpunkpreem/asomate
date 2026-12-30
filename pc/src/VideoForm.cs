using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Asomate
{
    /// <summary>
    /// Video en vivo sin bordes, encima de las demas ventanas y sin quitarles el foco.
    /// Se oculta solo. Un clic lo cierra; arrastrarlo lo mueve y sus bordes cambian el tamano.
    /// </summary>
    sealed class VideoForm : Form
    {
        const long RetryMs = 2000;
        const long OpeningLimitMs = 20000;
        const int Gap = 12;
        // Marco de los bordes para cambiar el tamano con el mouse.
        const int Grip = 6;
        // Lo minimo que debe quedar a la vista para reusar el lugar guardado.
        const int MinVisible = 120;

        readonly Panel surface = new Panel();
        readonly Label status = new Label();
        /// <summary>Aviso de otra camara mientras se ve esta; un clic pasa a ella.</summary>
        readonly Label other = new Label();
        Camera camera;
        Camera waiting;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        IntPtr player = IntPtr.Zero;
        RtspRelay relay;
        long deadline;
        long openedAt;
        long retryAt = -1;
        bool pictureShown;
        bool fullScreen;
        bool pressed;
        bool dragging;
        Point pressAt;
        Point startLocation;

        public Settings Settings { get; private set; }

        /// <summary>El usuario dejo el video en otro lugar o con otro tamano.</summary>
        public event Action<Rectangle> BoundsChosen;

        public VideoForm()
        {
            Text = Texts.Get("app_name");
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            MinimumSize = new Size(320, 180);
            // Un marco fino gris: deja ver que se puede tomar por el borde.
            BackColor = Color.FromArgb(0x40, 0x40, 0x40);

            surface.Dock = DockStyle.Fill;
            surface.BackColor = Color.Black;
            Controls.Add(surface);

            other.Dock = DockStyle.Top;
            other.Visible = false;
            other.TextAlign = ContentAlignment.MiddleCenter;
            other.BackColor = Color.FromArgb(0xFF, 0xA7, 0x26);
            other.ForeColor = Color.Black;
            other.Font = new Font("Segoe UI", 11f, FontStyle.Bold);
            other.Height = other.Font.Height + 16;
            other.Cursor = Cursors.Hand;
            other.Click += delegate { if (waiting != null) SwitchTo(waiting); };
            Controls.Add(other);

            status.AutoSize = true;
            status.TextAlign = ContentAlignment.MiddleCenter;
            status.ForeColor = Color.White;
            status.BackColor = Color.Black;
            status.Font = new Font("Segoe UI", 16f);
            Controls.Add(status);
            status.BringToFront();

            foreach (Control c in new Control[] { surface, status })
            {
                c.MouseDown += OnPress;
                c.MouseMove += OnDrag;
                c.MouseUp += OnRelease;
                c.Cursor = Cursors.SizeAll;
            }
            Resize += delegate { CenterStatus(); FitOther(); };

            timer.Interval = 250;
            timer.Tick += delegate { Tick(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                const int NoActivate = 0x08000000, ToolWindow = 0x80, Topmost = 0x8;
                CreateParams p = base.CreateParams;
                p.ExStyle |= NoActivate | ToolWindow | Topmost;
                return p;
            }
        }

        /// <summary>
        /// Llego un aviso: se muestra el video o, si ya esta a la vista, se alarga.
        /// Si se esta viendo otra camara no se interrumpe: se ofrece pasar a la nueva.
        /// </summary>
        public void ShowAlert(Camera alert)
        {
            if (Visible && camera != null && camera.Id != alert.Id && pictureShown)
            {
                waiting = alert;
                FitOther();
                other.Visible = true;
                return;
            }
            ShowCamera(alert);
        }

        /// <summary>La muestra ya, aunque se este viendo otra.</summary>
        public void ShowCamera(Camera wanted)
        {
            if (Visible && camera != null && camera.Id != wanted.Id)
            {
                SwitchTo(wanted);
                return;
            }
            camera = wanted;
            deadline = Detector.Now + Settings.Seconds * 1000L;
            Power.KeepDisplayOn(true);
            if (!Visible)
            {
                Place();
                Show();
                Power.WakeDisplay();
                timer.Start();
            }
            if (player == IntPtr.Zero && retryAt < 0) Connect();
        }

        void SwitchTo(Camera next)
        {
            Log.Write("Video: se pasa a la camara " + next.Id);
            camera = next;
            ForgetWaiting();
            deadline = Detector.Now + Settings.Seconds * 1000L;
            Connect();
        }

        /// <summary>Acorta un nombre largo para que "Ver" siempre quepa en una linea.</summary>
        void FitOther()
        {
            if (waiting == null) return;
            string name = waiting.DisplayName, text = Texts.Format("other_alert", name);
            int room = ClientSize.Width - 2 * Grip - 12;
            while (name.Length > 1 && TextRenderer.MeasureText(text, other.Font).Width > room)
            {
                name = name.Substring(0, name.Length - 1);
                text = Texts.Format("other_alert", name.TrimEnd() + "…");
            }
            other.Text = text;
        }

        void ForgetWaiting()
        {
            waiting = null;
            other.Visible = false;
        }

        /// <summary>Ajustes nuevos. Si se elimino la camara que se esta viendo, se cierra.</summary>
        public void Use(Settings settings)
        {
            Settings = settings;
            if (waiting != null && (waiting = settings.Find(waiting.Id)) == null) ForgetWaiting();
            if (camera != null && (camera = settings.Find(camera.Id)) == null) HideVideo();
        }

        /// <summary>Cambiaron los ajustes de posicion: si se esta viendo, se mueve ya.</summary>
        public void Replace()
        {
            if (Visible && !dragging) Place();
        }

        public void HideVideo()
        {
            if (!Visible) return;
            timer.Stop();
            ReleasePlayer();
            retryAt = -1;
            ForgetWaiting();
            pressed = false;
            dragging = false;
            Hide();
            Power.KeepDisplayOn(false);
        }

        void Place()
        {
            Screen screen = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == Settings.Monitor)
                ?? Screen.PrimaryScreen;
            Rectangle work = screen.WorkingArea;
            string position = Settings.Position;
            fullScreen = position == "full";
            Padding = fullScreen ? Padding.Empty : new Padding(Grip);
            if (fullScreen)
            {
                Bounds = screen.Bounds;
                return;
            }
            if (position == "saved")
            {
                Rectangle saved;
                if (TryParse(Settings.SavedBounds, out saved) && IsVisibleSomewhere(saved))
                {
                    Bounds = saved;
                    return;
                }
                // El lugar guardado ya no se ve (por ejemplo, se quito un monitor).
                work = Screen.PrimaryScreen.WorkingArea;
                position = "br";
            }
            int width = Math.Max(MinimumSize.Width, work.Width * 2 / 5);
            int height = width * 9 / 16;
            int left = position == "bl" || position == "tl" ? work.Left + Gap
                : position == "center" ? work.Left + (work.Width - width) / 2
                : work.Right - width - Gap;
            int top = position == "tl" || position == "tr" ? work.Top + Gap
                : position == "center" ? work.Top + (work.Height - height) / 2
                : work.Bottom - height - Gap;
            Bounds = new Rectangle(left, top, width, height);
        }

        static bool IsVisibleSomewhere(Rectangle r)
        {
            foreach (Screen s in Screen.AllScreens)
            {
                Rectangle seen = Rectangle.Intersect(s.WorkingArea, r);
                if (seen.Width >= MinVisible && seen.Height >= MinVisible) return true;
            }
            return false;
        }

        public static string Format(Rectangle r)
        {
            return string.Join(",", new[] { r.X, r.Y, r.Width, r.Height }
                .Select(n => n.ToString(CultureInfo.InvariantCulture)));
        }

        static bool TryParse(string text, out Rectangle r)
        {
            r = Rectangle.Empty;
            string[] parts = (text ?? "").Split(',');
            if (parts.Length != 4) return false;
            int[] n = new int[4];
            for (int i = 0; i < 4; i++)
            {
                if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out n[i])) return false;
            }
            if (n[2] < 100 || n[3] < 60) return false;
            r = new Rectangle(n[0], n[1], n[2], n[3]);
            return true;
        }

        // Un clic sin mover cierra; mantener y arrastrar mueve.
        void OnPress(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            pressed = true;
            dragging = false;
            pressAt = ((Control)sender).PointToScreen(e.Location);
            startLocation = Location;
        }

        void OnDrag(object sender, MouseEventArgs e)
        {
            if (!pressed || fullScreen) return;
            Point now = ((Control)sender).PointToScreen(e.Location);
            int dx = now.X - pressAt.X;
            int dy = now.Y - pressAt.Y;
            if (!dragging)
            {
                Size slack = SystemInformation.DragSize;
                if (Math.Abs(dx) < slack.Width && Math.Abs(dy) < slack.Height) return;
                dragging = true;
            }
            Location = new Point(startLocation.X + dx, startLocation.Y + dy);
        }

        void OnRelease(object sender, MouseEventArgs e)
        {
            if (!pressed || e.Button != MouseButtons.Left) return;
            pressed = false;
            if (dragging)
            {
                dragging = false;
                Remember();
            }
            else
            {
                HideVideo();
            }
        }

        /// <summary>Termino de cambiar el tamano desde un borde.</summary>
        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            if (Visible && !fullScreen) Remember();
        }

        void Remember()
        {
            Action<Rectangle> handler = BoundsChosen;
            if (handler != null) handler(Bounds);
        }

        /// <summary>Los bordes se comportan como los de una ventana normal.</summary>
        protected override void WndProc(ref Message m)
        {
            const int NcHitTest = 0x84;
            base.WndProc(ref m);
            if (m.Msg != NcHitTest || fullScreen) return;
            Point p = PointToClient(new Point(unchecked((short)(long)m.LParam),
                unchecked((short)((long)m.LParam >> 16))));
            bool left = p.X < Grip, right = p.X >= ClientSize.Width - Grip;
            bool top = p.Y < Grip, bottom = p.Y >= ClientSize.Height - Grip;
            int hit = top && left ? 13 : top && right ? 14 : bottom && left ? 16 : bottom && right ? 17
                : left ? 10 : right ? 11 : top ? 12 : bottom ? 15 : 0;
            if (hit != 0) m.Result = (IntPtr)hit;
        }

        void Tick()
        {
            long now = Detector.Now;
            if (now >= deadline && !pressed)
            {
                if (waiting != null)
                {
                    SwitchTo(waiting);
                    return;
                }
                Log.Write("Tiempo cumplido");
                HideVideo();
                return;
            }
            if (retryAt >= 0)
            {
                if (now >= retryAt) Connect();
                return;
            }
            if (player == IntPtr.Zero) return;
            int state = Vlc.State(player);
            if (state == Vlc.Playing && !pictureShown && Vlc.HasPicture(player))
            {
                pictureShown = true;
                status.Visible = false;
                Log.Write("Video en pantalla");
            }
            else if (state == Vlc.Error || state == Vlc.Ended || state == Vlc.Stopped
                    || (!pictureShown && now - openedAt > OpeningLimitMs))
            {
                Log.Write("Error de video: estado " + state);
                bool insecure = relay != null && relay.Insecure;
                if (insecure) Log.Write("Se pidio la clave sin proteccion: no se envio");
                // Si ya se vio el video la clave sirve: solo caduco la conexion.
                bool rejected = relay != null && relay.Rejected && !pictureShown;
                ShowStatus(insecure ? "video_insecure" : rejected ? "video_rejected" : "video_retrying");
                ReleasePlayer();
                // Con la clave mala no se insiste: la camara podria bloquear el acceso.
                if (rejected) Log.Write("Video: usuario o clave rechazados, no se reintenta");
                else retryAt = now + RetryMs;
            }
        }

        void Connect()
        {
            ReleasePlayer();
            retryAt = -1;
            pictureShown = false;
            if (!Vlc.Load())
            {
                ShowStatus("vlc_missing");
                return;
            }
            try
            {
                relay = camera.OpenVideo();
            }
            catch (Exception e)
            {
                Log.Write("Video: " + e.GetType().Name);
                ShowStatus("video_retrying");
                retryAt = Detector.Now + RetryMs;
                return;
            }
            if (relay == null)
            {
                ShowStatus("not_configured");
                return;
            }
            ShowStatus("video_connecting");
            player = Vlc.Play(relay.Url, surface.Handle);
            openedAt = Detector.Now;
            if (player == IntPtr.Zero) retryAt = openedAt + RetryMs;
        }

        void ReleasePlayer()
        {
            RtspRelay oldRelay = relay;
            relay = null;
            if (player == IntPtr.Zero)
            {
                if (oldRelay != null) oldRelay.Dispose();
                return;
            }
            IntPtr old = player;
            player = IntPtr.Zero;
            pictureShown = false;
            // Detener una camara puede tardar un poco; no debe congelar la ventana.
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Vlc.Release(old);
                if (oldRelay != null) oldRelay.Dispose();
            });
            surface.Invalidate();
        }

        void ShowStatus(string key)
        {
            status.Text = Texts.Get(key);
            status.Visible = true;
            CenterStatus();
        }

        void CenterStatus()
        {
            status.MaximumSize = new Size(ClientSize.Width - 2 * Grip, 0);
            status.Location = new Point(Math.Max(0, (ClientSize.Width - status.Width) / 2),
                Math.Max(0, (ClientSize.Height - status.Height) / 2));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
                if (player != IntPtr.Zero) Vlc.Release(player);
                player = IntPtr.Zero;
                if (relay != null) relay.Dispose();
                relay = null;
            }
            base.Dispose(disposing);
        }
    }
}
