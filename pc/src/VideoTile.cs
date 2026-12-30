using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace Asomate
{
    /// <summary>El video de una camara dentro de la ventana, con su propio tiempo y sus reintentos.</summary>
    sealed class VideoTile : Panel
    {
        const long RetryMs = 2000;
        const long OpeningLimitMs = 20000;
        const int SmallWidth = 500;

        readonly Panel surface = new Panel();
        readonly Label status = new Label();
        readonly Label title = new Label();
        readonly Font bigFont = new Font("Segoe UI", 16f);
        readonly Font smallFont = new Font("Segoe UI", 10f);
        IntPtr player = IntPtr.Zero;
        RtspRelay relay;
        long openedAt;
        long retryAt = -1;
        bool pictureShown;

        /// <summary>Null mientras el cuadro no se usa.</summary>
        public Camera Camera { get; private set; }
        public long Deadline;

        public VideoTile()
        {
            BackColor = Color.Black;
            Visible = false;
            surface.Dock = DockStyle.Fill;
            surface.BackColor = Color.Black;
            Controls.Add(surface);
            status.AutoSize = true;
            status.TextAlign = ContentAlignment.MiddleCenter;
            status.ForeColor = Color.White;
            status.BackColor = Color.Black;
            status.Font = bigFont;
            Controls.Add(status);
            title.TextAlign = ContentAlignment.MiddleLeft;
            title.UseMnemonic = false;
            title.AutoEllipsis = true;
            title.ForeColor = Color.White;
            title.BackColor = Color.FromArgb(0x20, 0x20, 0x20);
            title.Font = smallFont;
            title.Visible = false;
            Controls.Add(title);
            status.BringToFront();
            title.BringToFront();
            Resize += delegate { CenterStatus(); };
        }

        /// <summary>Lo que se puede tomar con el mouse.</summary>
        public Control[] Handles { get { return new Control[] { surface, status, title }; } }

        public void Open(Camera camera)
        {
            Use(camera);
            Connect();
            Visible = true;
        }

        /// <summary>Otro aviso de la misma camara: si se habia dejado de insistir, se prueba una vez mas.</summary>
        public void Again()
        {
            if (player == IntPtr.Zero && retryAt < 0) Connect();
        }

        /// <summary>Datos nuevos de la misma camara.</summary>
        public void Use(Camera camera)
        {
            Camera = camera;
            title.Text = camera.DisplayName;
            CenterStatus();
        }

        /// <summary>El cuadro no se destruye: VLC puede tardar en soltarlo, y se reutiliza despues.</summary>
        public void CloseVideo()
        {
            ReleasePlayer();
            retryAt = -1;
            Camera = null;
            Visible = false;
        }

        /// <summary>Con una sola camara no hace falta el nombre.</summary>
        public void ShowTitle(bool show)
        {
            title.Visible = show;
        }

        public void Tick(long now)
        {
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
                Log.Write("Video en pantalla, camara " + Camera.Id);
            }
            else if (state == Vlc.Error || state == Vlc.Ended || state == Vlc.Stopped
                    || (!pictureShown && now - openedAt > OpeningLimitMs))
            {
                Log.Write("Error de video, camara " + Camera.Id + ": estado " + state);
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
                relay = Camera.OpenVideo();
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
            status.Font = Width < SmallWidth ? smallFont : bigFont;
            status.MaximumSize = new Size(Math.Max(1, Width - 12), 0);
            status.Location = new Point(Math.Max(0, (Width - status.Width) / 2),
                Math.Max(0, (Height - status.Height) / 2));
            // Un nombre muy largo se corta antes del boton de pantalla completa.
            title.Size = new Size(Math.Max(1, Math.Min(Width - 56,
                TextRenderer.MeasureText(title.Text, title.Font, Size.Empty, TextFormatFlags.NoPrefix).Width + 8)), title.Font.Height + 4);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (player != IntPtr.Zero) Vlc.Release(player);
                player = IntPtr.Zero;
                if (relay != null) relay.Dispose();
                relay = null;
            }
            base.Dispose(disposing);
            if (disposing)
            {
                bigFont.Dispose();
                smallFont.Dispose();
            }
        }
    }
}
