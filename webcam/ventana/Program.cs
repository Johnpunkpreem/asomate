using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Asómate Webcam")]
[assembly: AssemblyProduct("Asómate Webcam")]
[assembly: AssemblyDescription("Convierte la webcam en cámara de vigilancia")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace AsomateWebcam
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            // Esta misma app, abierta con permiso de administrador solo para esto.
            if (args.Length == 2 && args[0] == "/cortafuegos") return Firewall.Allow(args[1]);

            string name = @"Local\Asomate.Webcam";
            bool trayOnly = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "/bandeja") trayOnly = true;
                // Para probar: otra carpeta de datos, sin tocar el cortafuegos ni el inicio de Windows.
                if (args[i] == "/carpeta" && i + 1 < args.Length)
                {
                    Settings.TestFolder = System.IO.Path.GetFullPath(args[++i]);
                    name += ".prueba";
                }
                // Video grabado en lugar de la webcam; solo junto con /carpeta.
                else if (args[i] == "/video" && i + 1 < args.Length) Engine.TestVideo = System.IO.Path.GetFullPath(args[++i]);
            }
            if (Settings.TestFolder == null) Engine.TestVideo = null;

            bool first;
            using (Mutex mutex = new Mutex(true, name, out first))
            {
                if (!first)
                {
                    // Ya esta abierta: se le pide que muestre su ventana.
                    try
                    {
                        using (EventWaitHandle other = EventWaitHandle.OpenExisting(name + ".mostrar")) other.Set();
                    }
                    catch (Exception)
                    {
                        // Se esta cerrando; no hay nada que hacer.
                    }
                    return 0;
                }
                using (EventWaitHandle showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".mostrar"))
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Settings settings = Settings.Load();
                    Texts.Use(settings.Language);
                    Application.Run(new TrayApp(settings, showRequest, !trayOnly));
                }
                GC.KeepAlive(mutex);
            }
            return 0;
        }
    }
}
