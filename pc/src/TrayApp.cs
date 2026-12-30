using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Asomate
{
    /// <summary>La app vive junto al reloj de Windows; no tiene ventana principal.</summary>
    sealed class TrayApp : ApplicationContext
    {
        // Tapo y la camara repiten el aviso; uno cada 3 s basta.
        const long RepeatMs = 3000;
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "Asomate";

        public static readonly Icon AppIcon = new Icon(typeof(TrayApp).Assembly.GetManifestResourceStream("icono.ico"));

        readonly NotifyIcon tray = new NotifyIcon();
        readonly ToolStripMenuItem showItem = new ToolStripMenuItem();
        readonly ToolStripMenuItem watchItem = new ToolStripMenuItem();
        readonly ToolStripMenuItem settingsItem = new ToolStripMenuItem();
        readonly ToolStripMenuItem exitItem = new ToolStripMenuItem();
        readonly VideoWindows video = new VideoWindows();
        readonly System.Windows.Forms.Timer statusTimer = new System.Windows.Forms.Timer();
        readonly RegisteredWaitHandle showWait;
        Settings settings;
        /// <summary>Uno por camara activa; si una falla, las demas siguen.</summary>
        readonly Dictionary<int, Detector> detectors = new Dictionary<int, Detector>();
        readonly Dictionary<int, long> lastShown = new Dictionary<int, long>();
        SettingsForm form;

        public TrayApp(Settings settings, EventWaitHandle showRequest, bool openSettings)
        {
            this.settings = settings;
            video.Use(settings);
            video.BoundsChosen += OnVideoMoved;

            // El dibujo pequeno es mas simple: el grande, encogido, seria una mancha.
            tray.Icon = new Icon(AppIcon, SystemInformation.SmallIconSize);
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(showItem);
            menu.Items.Add(watchItem);
            menu.Items.Add(settingsItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);
            showItem.Click += delegate { if (this.settings.Cameras.Count == 1) ShowVideo(this.settings.Cameras[0].Id); };
            watchItem.Click += delegate { if (this.settings.Cameras.Count == 1) ToggleWatch(this.settings.Cameras[0].Id); };
            settingsItem.Click += delegate { ShowSettings(); };
            exitItem.Click += delegate { Exit(); };
            settingsItem.Font = new Font(settingsItem.Font, FontStyle.Bold);
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { ShowSettings(); };
            tray.Visible = true;
            ApplyTexts();

            // Si se abre Asomate otra vez, la que ya esta corriendo muestra sus ajustes.
            showWait = ThreadPool.RegisterWaitForSingleObject(showRequest,
                delegate { video.BeginInvoke((MethodInvoker)ShowSettings); }, null, -1, false);

            statusTimer.Interval = 1000;
            statusTimer.Tick += delegate { UpdateTip(); };
            statusTimer.Start();

            NetworkChange.NetworkAddressChanged += OnNetworkChanged;
            SyncStartup();
            SyncDetectors();
            Log.Write("Inicio de Asómate para PC " + Application.ProductVersion);
            if (openSettings) video.BeginInvoke((MethodInvoker)ShowSettings);
        }

        public Settings Current { get { return settings; } }

        /// <summary>Clave de texto (Texts) de como va esa camara.</summary>
        public string DetectorStatus(int id)
        {
            Detector detector;
            if (detectors.TryGetValue(id, out detector)) return detector.Status;
            Camera camera = settings.Find(id);
            return camera != null && !camera.Enabled ? "status_paused" : "status_off";
        }

        /// <summary>El interruptor: vigila la camara o la deja en pausa, y queda guardado ya.</summary>
        public bool Watch(int id, bool on)
        {
            Camera camera = settings.Find(id);
            if (camera == null) return false;
            Settings next = settings.Copy();
            camera = camera.Copy();
            camera.Enabled = on;
            next.Put(camera);
            if (!Save(next)) return false;
            Log.Write("Camara " + id + (on ? ": se vigila" : ": en pausa"));
            UpdateTip();
            return true;
        }

        void ToggleWatch(int id)
        {
            // Despues de cerrarse el menu, porque al guardar se vuelve a llenar.
            video.BeginInvoke((MethodInvoker)delegate
            {
                Camera camera = settings.Find(id);
                if (camera != null && Watch(id, !camera.Enabled) && form != null && !form.IsDisposed) form.ShowWatch(id);
            });
        }

        public bool Save(Settings next)
        {
            // Otra posicion elegida en los ajustes: la segunda ventana vuelve a la esquina de enfrente.
            if (next.Position != settings.Position) next.SecondBounds = "";
            try
            {
                next.Save();
            }
            catch (Exception e)
            {
                Log.Write("No se guardaron los ajustes: " + e.GetType().Name);
                return false;
            }
            settings = next;
            video.Use(next);
            video.Replace();
            SyncStartup();
            SyncDetectors();
            FillShowMenu();
            return true;
        }

        public void SaveLanguage(string code)
        {
            Settings next = settings.Copy();
            next.Language = code;
            Texts.Use(code);
            Save(next);
            ApplyTexts();
        }

        /// <summary>Boton "Probar ahora" y opcion del menu.</summary>
        public void ShowVideo(int id)
        {
            Camera camera = settings.Find(id);
            if (camera == null) return;
            lastShown[id] = Detector.Now;
            video.ShowCamera(camera);
        }

        /// <summary>Todas las que tienen sus datos, esten vigiladas o no.</summary>
        void ShowAllVideos()
        {
            List<Camera> ready = settings.Cameras.FindAll(c => c.IsComplete);
            foreach (Camera camera in ready) lastShown[camera.Id] = Detector.Now;
            video.ShowAll(ready);
        }

        /// <summary>Se movio o se cambio el tamano del video: ese lugar queda para las proximas veces.</summary>
        void OnVideoMoved(Rectangle bounds, bool second)
        {
            Settings next = settings.Copy();
            if (second)
            {
                next.SecondBounds = VideoForm.Format(bounds);
            }
            else
            {
                next.Position = "saved";
                next.SavedBounds = VideoForm.Format(bounds);
                Screen screen = Screen.FromRectangle(bounds);
                next.Monitor = screen.Primary ? "" : screen.DeviceName;
            }
            settings = next;
            video.Use(next);
            try { next.Save(); } catch (Exception e) { Log.Write("No se guardo el lugar: " + e.GetType().Name); }
            if (form != null && !form.IsDisposed) form.ShowPosition(next);
        }

        void OnPerson(int id)
        {
            // Pudo eliminarse o apagarse mientras llegaba el aviso.
            Camera camera = settings.Find(id);
            if (camera == null || !camera.Enabled) return;
            long now = Detector.Now;
            long last;
            if (lastShown.TryGetValue(id, out last) && now - last < RepeatMs) return;
            lastShown[id] = now;
            video.ShowAlert(camera);
        }

        /// <summary>Se guarda para que el video no tenga que averiguarlo cada vez.</summary>
        void OnCameraFound(int id, string host, int port, VideoAddress low, VideoAddress high)
        {
            Camera camera = settings.Find(id);
            if (camera == null || camera.Host != host) return;
            try
            {
                Settings next = settings.Copy();
                camera = camera.Copy();
                camera.SetFound(host, port, low, high);
                next.Put(camera);
                settings = next;
                video.Use(next);
                next.Save();
            }
            catch (Exception e)
            {
                Log.Write("No se guardo la camara: " + e.GetType().Name);
            }
        }

        /// <summary>Llega desde otro hilo.</summary>
        void OnNetworkChanged(object sender, EventArgs e)
        {
            video.BeginInvoke((MethodInvoker)delegate
            {
                foreach (Detector detector in detectors.Values) detector.RetryNow();
            });
        }

        void OnLost(int id, string reason)
        {
            Camera camera = settings.Find(id);
            if (camera == null || !camera.Enabled) return;
            tray.ShowBalloonTip(10000, Texts.Format("lost_title", camera.DisplayName), Texts.Get(reason), ToolTipIcon.Warning);
        }

        void SyncDetectors()
        {
            foreach (int id in detectors.Keys.ToArray())
            {
                Camera camera = settings.Find(id);
                string password = camera == null || !camera.Enabled ? null : camera.Password();
                // Si nada cambio, se conserva la conexion que ya funciona.
                if (password != null && detectors[id].Matches(camera.Host, camera.User, password, camera.AnyMotion)) continue;
                detectors[id].Stop();
                detectors.Remove(id);
            }
            foreach (Camera camera in settings.Cameras)
            {
                string password = camera.Enabled ? camera.Password() : null;
                if (password != null && !detectors.ContainsKey(camera.Id)) StartDetector(camera, password);
            }
        }

        void StartDetector(Camera camera, string password)
        {
            int id = camera.Id;
            string host = camera.Host;
            Detector detector = new Detector(id, host, camera.User, password, camera.OnvifPort, camera.AnyMotion);
            detector.CameraFound += (port, low, high) =>
                video.BeginInvoke((MethodInvoker)delegate { OnCameraFound(id, host, port, low, high); });
            detector.PersonDetected += delegate { video.BeginInvoke((MethodInvoker)delegate { OnPerson(id); }); };
            detector.Lost += reason => video.BeginInvoke((MethodInvoker)delegate { OnLost(id, reason); });
            detectors[id] = detector;
            detector.Start();
        }

        /// <summary>Con varias camaras, el menu deja elegir cual ver.</summary>
        void FillShowMenu()
        {
            showItem.Enabled = settings.Cameras.Count > 0;
            showItem.DropDownItems.Clear();
            watchItem.Enabled = settings.Cameras.Count > 0;
            watchItem.DropDownItems.Clear();
            watchItem.Checked = settings.Cameras.Count == 1 && settings.Cameras[0].Enabled;
            if (settings.Cameras.Count < 2) return;
            showItem.DropDownItems.Add(settings.Cameras.Count > VideoWindows.MaxCameras
                ? Texts.Format("menu_first", VideoWindows.MaxCameras) : Texts.Get("menu_all"), null, delegate { ShowAllVideos(); });
            showItem.DropDownItems.Add(new ToolStripSeparator());
            foreach (Camera camera in settings.Cameras)
            {
                int id = camera.Id;
                // Un "&" en el nombre se veria como subrayado.
                showItem.DropDownItems.Add(camera.DisplayName.Replace("&", "&&"), null, delegate { ShowVideo(id); });
                ToolStripMenuItem one = new ToolStripMenuItem(camera.DisplayName.Replace("&", "&&"), null, delegate { ToggleWatch(id); });
                one.Checked = camera.Enabled;
                watchItem.DropDownItems.Add(one);
            }
        }

        /// <summary>Solo para este usuario; no necesita permisos de administrador.</summary>
        void SyncStartup()
        {
            if (Settings.CustomFolder != null) return;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    string wanted = "\"" + Application.ExecutablePath + "\" /bandeja";
                    if (settings.StartWithWindows)
                    {
                        if (!wanted.Equals(key.GetValue(RunName))) key.SetValue(RunName, wanted);
                    }
                    else if (key.GetValue(RunName) != null)
                    {
                        key.DeleteValue(RunName, false);
                    }
                }
            }
            catch (Exception e)
            {
                Log.Write("Inicio con Windows: " + e.GetType().Name);
            }
        }

        void ShowSettings()
        {
            if (form == null || form.IsDisposed) form = new SettingsForm(this, settings);
            form.Show();
            if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal;
            form.Activate();
        }

        void ApplyTexts()
        {
            showItem.Text = Texts.Get("menu_show");
            watchItem.Text = Texts.Get("menu_watch");
            settingsItem.Text = Texts.Get("menu_settings");
            exitItem.Text = Texts.Get("menu_exit");
            FillShowMenu();
            UpdateTip();
        }

        void UpdateTip()
        {
            List<Camera> watched = settings.Cameras.FindAll(c => c.Enabled);
            int connected = watched.Count(c => detectors.ContainsKey(c.Id) && detectors[c.Id].IsConnected);
            string tip = Texts.Format("tray_tip", watched.Count == 1
                ? Texts.Get(DetectorStatus(watched[0].Id))
                : watched.Count == 0 ? Texts.Get(settings.Cameras.Count > 0 ? "status_paused" : "status_off")
                : Texts.Format("connected_count", connected, watched.Count));
            // Windows corta el texto a 63 letras.
            tray.Text = tip.Length > 63 ? tip.Substring(0, 60) + "…" : tip;
        }

        void Exit()
        {
            Log.Write("Salida");
            statusTimer.Stop();
            showWait.Unregister(null);
            NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
            foreach (Detector detector in detectors.Values) detector.Stop();
            video.HideVideo();
            if (form != null && !form.IsDisposed) form.Close();
            tray.Visible = false;
            tray.Dispose();
            ExitThread();
        }
    }
}
