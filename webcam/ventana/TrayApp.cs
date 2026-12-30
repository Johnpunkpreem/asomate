using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace AsomateWebcam
{
    /// <summary>
    /// Vive junto al reloj. Mantiene el motor abierto mientras se vigila o mientras se ve la ventana,
    /// y lo vuelve a abrir si se cae.
    /// </summary>
    sealed class TrayApp : ApplicationContext
    {
        public static readonly Icon AppIcon = new Icon(typeof(TrayApp).Assembly.GetManifestResourceStream("icono.ico"));

        readonly NotifyIcon tray = new NotifyIcon();
        readonly ToolStripMenuItem openItem = new ToolStripMenuItem();
        readonly ToolStripMenuItem activeItem = new ToolStripMenuItem();
        readonly ToolStripMenuItem exitItem = new ToolStripMenuItem();
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
        readonly RegisteredWaitHandle showWait;
        readonly MainForm form;
        public readonly Settings Settings;

        List<string> cameras = new List<string>();
        bool listing;
        Engine engine;
        /// <summary>Con que se abrio el motor; si cambia, hay que abrirlo de nuevo.</summary>
        string running = "";
        DateTime retryAt = DateTime.MinValue;
        /// <summary>"starting", "ready", "no_camera" o "port".</summary>
        string state = "starting";
        int connected;
        string address;
        int addressAge;
        bool hinted;

        public TrayApp(Settings settings, EventWaitHandle showRequest, bool open)
        {
            Settings = settings;
            try
            {
                Engine.Extract();
            }
            catch (Exception e)
            {
                Log.Write("Motor: " + e.GetType().Name + " " + e.Message);
                MessageBox.Show(Texts.Get("engine_failed"), Texts.Get("app_name"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                Environment.Exit(1);
            }
            address = Pc.Address();
            form = new MainForm(this);
            // Crea la ventana ya, para poder recibir avisos de otros hilos.
            IntPtr unused = form.Handle;

            // El dibujo pequeno es mas simple: el grande, encogido, seria una mancha.
            tray.Icon = new Icon(AppIcon, SystemInformation.SmallIconSize);
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.AddRange(new ToolStripItem[] { openItem, activeItem, new ToolStripSeparator(), exitItem });
            openItem.Font = new Font(openItem.Font, FontStyle.Bold);
            openItem.Click += delegate { ShowWindow(); };
            activeItem.Click += delegate { SetActive(!Settings.Active); };
            exitItem.Click += delegate { Exit(); };
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { ShowWindow(); };
            tray.Visible = true;

            showWait = ThreadPool.RegisterWaitForSingleObject(showRequest,
                delegate { OnWindow(ShowWindow); }, null, -1, false);
            Startup.Sync(settings.Active && settings.StartWithWindows);
            Pc.KeepAwake(settings.Active && settings.KeepAwake);
            Log.Write("Inicio de Asómate Webcam " + Application.ProductVersion);
            ApplyTexts();
            FindCameras();
            tick.Interval = 1000;
            tick.Tick += delegate { Tick(); };
            tick.Start();
            if (open || !settings.Active) form.BeginInvoke((MethodInvoker)ShowWindow);
        }

        public List<string> Cameras { get { return cameras; } }
        public string Address { get { return address; } }

        /// <summary>Un clic en la casilla de la bandeja o en el boton grande.</summary>
        public void SetActive(bool on)
        {
            if (on && Settings.TestFolder == null && !Firewall.IsAllowed(Settings))
            {
                ShowWindow();
                if (MessageBox.Show(form, Texts.Get("firewall_ask"), Texts.Get("app_name"),
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
                if (!Firewall.Request())
                {
                    MessageBox.Show(form, Texts.Get("firewall_no"), Texts.Get("app_name"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }
            Settings.Active = on;
            Log.Write(on ? "Vigilancia activada" : "Vigilancia desactivada");
            Changed();
        }

        /// <summary>Guarda y aplica lo que se haya cambiado en Settings.</summary>
        public void Changed()
        {
            if (!Settings.Save())
                MessageBox.Show(form, Texts.Get("save_failed"), Texts.Get("app_name"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            Startup.Sync(Settings.Active && Settings.StartWithWindows);
            Pc.KeepAwake(Settings.Active && Settings.KeepAwake);
            retryAt = DateTime.MinValue;
            Sync();
            ShowStatus();
        }

        /// <summary>Pregunta por las webcams en otro hilo: Windows puede tardar en contestar.</summary>
        public void FindCameras()
        {
            if (listing) return;
            listing = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<string> found = new List<string>();
                try { found = Engine.Cameras(); }
                catch (Exception e) { Log.Write("Lista de webcams: " + e.GetType().Name); }
                OnWindow(delegate
                {
                    listing = false;
                    cameras = found;
                    // La primera vez se queda con la primera; despues solo cambia si la persona elige otra.
                    if (Settings.Camera.Length == 0 && found.Count > 0)
                    {
                        Settings.Camera = found[0];
                        Settings.Save();
                    }
                    form.ShowCameras();
                    Sync();
                    ShowStatus();
                });
            });
        }

        /// <summary>Abre, cierra o reabre el motor segun lo que haga falta ahora.</summary>
        public void Sync()
        {
            int camera = cameras.IndexOf(Settings.Camera);
            bool wanted = camera >= 0 && (Settings.Active || form.IsLooking);
            string spec = wanted ? camera + "|" + Settings.Active + "|" + Settings.Password() : "";
            if (spec != running)
            {
                StopEngine();
                if (wanted && DateTime.Now >= retryAt)
                {
                    try
                    {
                        Engine next = new Engine();
                        next.Told += (who, name, value) => Post(who, delegate { OnTold(name, value); }, name == "imagen" ? value : null);
                        next.Died += who => Post(who, OnDied, null);
                        next.Start(Settings, camera, Settings.Active);
                        engine = next;
                        running = spec;
                        state = "starting";
                    }
                    catch (Exception e)
                    {
                        Log.Write("No abrio el motor: " + e.GetType().Name);
                        state = "no_camera";
                        retryAt = DateTime.Now.AddSeconds(10);
                    }
                }
            }
            if (engine != null) engine.Send("ver " + (form.IsLooking ? "1" : "0"));
        }

        /// <summary>Desde otro hilo, hace algo en el de la ventana; nada si la app se esta cerrando.</summary>
        void OnWindow(MethodInvoker work)
        {
            try { form.BeginInvoke(work); }
            catch (InvalidOperationException) { }
        }

        int pendingImage;

        /// <summary>Pasa un aviso al hilo de la ventana. De las imagenes, solo una a la vez.</summary>
        void Post(Engine who, MethodInvoker work, string image)
        {
            Bitmap picture = null;
            if (image != null)
            {
                if (Interlocked.Exchange(ref pendingImage, 1) == 1) return;
                picture = Decode(image);
            }
            OnWindow(delegate
            {
                if (image != null) Interlocked.Exchange(ref pendingImage, 0);
                if (who != engine)
                {
                    if (picture != null) picture.Dispose();
                }
                else if (image == null) work();
                else if (picture != null) form.ShowPicture(picture);
            });
        }

        static Bitmap Decode(string text)
        {
            string[] parts = text.Split(' ');
            int width, height;
            if (parts.Length != 3 || !int.TryParse(parts[0], out width) || !int.TryParse(parts[1], out height)) return null;
            byte[] dots = Convert.FromBase64String(parts[2]);
            if (width < 1 || height < 1 || dots.Length != width * height * 3) return null;
            Bitmap picture = new Bitmap(width, height, PixelFormat.Format24bppRgb);
            BitmapData data = picture.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
            for (int y = 0; y < height; y++)
                Marshal.Copy(dots, y * width * 3, IntPtr.Add(data.Scan0, y * data.Stride), width * 3);
            picture.UnlockBits(data);
            return picture;
        }

        void OnTold(string name, string value)
        {
            switch (name)
            {
                case "camara": if (!Settings.Active) state = "ready"; break;
                case "lista": state = "ready"; break;
                case "sin_camara": state = "no_camera"; form.ShowPicture(null); break;
                case "conectados": int.TryParse(value, out connected); break;
                case "persona": form.ShowPerson(value == "1"); break;
                case "qr": form.ShowCode(value); return;
                case "error":
                    Log.Write("Motor: " + value);
                    state = value.StartsWith("puerto", StringComparison.Ordinal) ? "port" : "no_camera";
                    break;
            }
            ShowStatus();
        }

        void OnDied()
        {
            Log.Write("El motor se cerro; se abre de nuevo en 5 s");
            string why = state == "port" ? "port" : "no_camera";
            StopEngine();
            state = why;
            retryAt = DateTime.Now.AddSeconds(5);
            // Pudo cambiar de numero al desconectarla y conectarla.
            FindCameras();
            ShowStatus();
        }

        void StopEngine()
        {
            Engine old = engine;
            engine = null;
            running = "";
            connected = 0;
            form.ShowPicture(null);
            form.ShowPerson(false);
            if (old != null) old.Stop();
        }

        void Tick()
        {
            if (++addressAge >= 5)
            {
                addressAge = 0;
                string now = Pc.Address();
                if (now != address)
                {
                    address = now;
                    form.HideCode();
                }
            }
            if (cameras.IndexOf(Settings.Camera) < 0 && addressAge == 0) FindCameras();
            if (engine == null && DateTime.Now >= retryAt) Sync();
            ShowStatus();
        }

        string Status()
        {
            if (cameras.IndexOf(Settings.Camera) < 0) return Texts.Get(listing && cameras.Count == 0 ? "status_starting" : "status_no_camera");
            if (state == "port") return Texts.Get("status_port");
            if (state == "no_camera") return Texts.Get("status_no_camera");
            if (!Settings.Active) return Texts.Get("status_off");
            if (state != "ready") return Texts.Get("status_starting");
            if (address == null) return Texts.Get("status_no_network");
            if (connected == 0 && Settings.SharedHost.Length > 0 && Settings.SharedHost != address) return Texts.Get("status_moved");
            return connected == 0 ? Texts.Get("status_waiting") : connected == 1 ? Texts.Get("status_one")
                : Texts.Format("status_many", connected);
        }

        void ShowStatus()
        {
            string status = Status();
            form.ShowStatus(status, Settings.Active && state == "ready" && connected > 0);
            activeItem.Text = Texts.Get(Settings.Active ? "deactivate" : "activate");
            string tip = Texts.Get("app_name") + ": " + status;
            // Windows corta el texto a 63 letras.
            tip = tip.Length > 63 ? tip.Substring(0, 60) + "…" : tip;
            if (tray.Text != tip) tray.Text = tip;
        }

        /// <summary>Pide al motor el dibujo del QR; llega a MainForm.ShowCode.</summary>
        public void AskCode()
        {
            if (engine == null || address == null) return;
            if (Settings.SharedHost != address)
            {
                Settings.SharedHost = address;
                Settings.Save();
            }
            engine.Send("qr " + Link());
        }

        /// <summary>Lo que lleva el QR. Contiene la clave: no escribirlo en el registro.</summary>
        public string Link()
        {
            return "asomate://webcam?v=1&h=" + address + "&u=" + Settings.User
                + "&p=" + Settings.Password() + "&n=" + Uri.EscapeDataString(Settings.Name);
        }

        public void ChangeLanguage(string code)
        {
            Settings.Language = code;
            Settings.Save();
            Texts.Use(code);
            ApplyTexts();
        }

        void ApplyTexts()
        {
            openItem.Text = Texts.Get("menu_open");
            exitItem.Text = Texts.Get("menu_exit");
            form.ApplyTexts();
            ShowStatus();
        }

        void ShowWindow()
        {
            form.Show();
            if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal;
            form.Activate();
            Sync();
        }

        /// <summary>Se cerro la ventana: si se vigila, sigue junto al reloj; si no, no hay nada que hacer aqui.</summary>
        public void WindowClosed()
        {
            if (!Settings.Active)
            {
                Exit();
                return;
            }
            Sync();
            if (hinted) return;
            hinted = true;
            tray.ShowBalloonTip(6000, Texts.Get("app_name"), Texts.Get("tray_hint"), ToolTipIcon.Info);
        }

        public void Exit()
        {
            Log.Write("Salida");
            form.ForgetLink();
            tick.Stop();
            showWait.Unregister(null);
            StopEngine();
            Pc.KeepAwake(false);
            tray.Visible = false;
            tray.Dispose();
            ExitThread();
        }
    }
}
