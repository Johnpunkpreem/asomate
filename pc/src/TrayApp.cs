using System;
using System.Drawing;
using System.Linq;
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

        public static readonly Icon AppIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

        readonly NotifyIcon tray = new NotifyIcon();
        readonly ToolStripMenuItem showItem = new ToolStripMenuItem();
        readonly ToolStripMenuItem settingsItem = new ToolStripMenuItem();
        readonly ToolStripMenuItem exitItem = new ToolStripMenuItem();
        readonly VideoForm video = new VideoForm();
        readonly System.Windows.Forms.Timer statusTimer = new System.Windows.Forms.Timer();
        readonly RegisteredWaitHandle showWait;
        Settings settings;
        Detector detector;
        SettingsForm form;
        long lastShown = -RepeatMs;

        public TrayApp(Settings settings, EventWaitHandle showRequest, bool openSettings)
        {
            this.settings = settings;
            video.Settings = settings;
            video.BoundsChosen += OnVideoMoved;
            // Crea la ventana ya, para poder recibir avisos de otros hilos.
            IntPtr unused = video.Handle;

            tray.Icon = AppIcon;
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(showItem);
            menu.Items.Add(settingsItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);
            showItem.Click += delegate { ShowVideo(); };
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

            SyncStartup();
            SyncDetector();
            Log.Write("Inicio de Asómate para PC " + Application.ProductVersion);
            if (openSettings) video.BeginInvoke((MethodInvoker)ShowSettings);
        }

        public Settings Current { get { return settings; } }

        public string DetectorStatus { get { return detector == null ? "status_off" : detector.Status; } }

        public bool Save(Settings next)
        {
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
            video.Settings = next;
            video.Replace();
            SyncStartup();
            SyncDetector();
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
        public void ShowVideo()
        {
            lastShown = Detector.Now;
            video.ShowAlert();
        }

        /// <summary>Se movio o se cambio el tamano del video: ese lugar queda para las proximas veces.</summary>
        void OnVideoMoved(Rectangle bounds)
        {
            Settings next = settings.Copy();
            next.Position = "saved";
            next.SavedBounds = VideoForm.Format(bounds);
            Screen screen = Screen.FromRectangle(bounds);
            next.Monitor = screen.Primary ? "" : screen.DeviceName;
            settings = next;
            video.Settings = next;
            try { next.Save(); } catch (Exception e) { Log.Write("No se guardo el lugar: " + e.GetType().Name); }
            if (form != null && !form.IsDisposed) form.ShowPosition(next);
        }

        void OnPerson()
        {
            long now = Detector.Now;
            if (now - lastShown < RepeatMs) return;
            lastShown = now;
            video.ShowAlert();
        }

        void SyncDetector()
        {
            string password = settings.Password();
            if (password != null && detector != null && detector.Matches(settings.Host, settings.User, password))
            {
                return;
            }
            if (detector != null) detector.Stop();
            detector = null;
            if (password == null) return;
            detector = new Detector(settings.Host, settings.User, password);
            detector.PersonDetected += delegate { video.BeginInvoke((MethodInvoker)OnPerson); };
            detector.Start();
        }

        /// <summary>Solo para este usuario; no necesita permisos de administrador.</summary>
        void SyncStartup()
        {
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
            settingsItem.Text = Texts.Get("menu_settings");
            exitItem.Text = Texts.Get("menu_exit");
            UpdateTip();
        }

        void UpdateTip()
        {
            string tip = Texts.Format("tray_tip", Texts.Get(DetectorStatus));
            // Windows corta el texto a 63 letras.
            tray.Text = tip.Length > 63 ? tip.Substring(0, 60) + "…" : tip;
        }

        void Exit()
        {
            Log.Write("Salida");
            statusTimer.Stop();
            showWait.Unregister(null);
            if (detector != null) detector.Stop();
            video.HideVideo();
            if (form != null && !form.IsDisposed) form.Close();
            tray.Visible = false;
            tray.Dispose();
            ExitThread();
        }
    }
}
