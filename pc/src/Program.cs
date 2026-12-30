using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Asómate")]
[assembly: AssemblyProduct("Asómate")]
[assembly: AssemblyDescription("Muestra la cámara cuando llega alguien")]
[assembly: AssemblyVersion("1.5.2.0")]
[assembly: AssemblyFileVersion("1.5.2.0")]

namespace Asomate
{
    static class Program
    {
        static string MutexName = @"Local\Asomate.PC";
        static string ShowEventName = @"Local\Asomate.PC.mostrar";

        [STAThread]
        static int Main(string[] args)
        {
            bool trayOnly = false;
            // Para probar: otra carpeta de datos, sin tocar la app instalada ni el inicio de Windows.
            int folder = Array.IndexOf(args, "/carpeta");
            if (folder >= 0 && folder + 1 < args.Length)
            {
                Settings.CustomFolder = System.IO.Path.GetFullPath(args[folder + 1]);
                MutexName += ".prueba";
                ShowEventName += ".prueba";
                int network = Array.IndexOf(args, "/red");
                if (network >= 0 && network + 1 < args.Length) CameraFinder.CustomNetwork = args[network + 1];
            }
            foreach (string a in args)
            {
                if (a == "/bandeja") trayOnly = true;
                if (a == "/diagnostico") return Diagnose(args);
            }

            bool first;
            using (Mutex mutex = new Mutex(true, MutexName, out first))
            {
                if (!first)
                {
                    // Ya esta abierta: se le pide que muestre los ajustes.
                    try
                    {
                        using (EventWaitHandle other = EventWaitHandle.OpenExisting(ShowEventName)) other.Set();
                    }
                    catch (Exception)
                    {
                        // Se esta cerrando; no hay nada que hacer.
                    }
                    return 0;
                }
                using (EventWaitHandle showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName))
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Settings settings = Settings.Load();
                    Texts.Use(settings.Language);
                    Application.Run(new TrayApp(settings, showRequest, !trayOnly || !settings.IsComplete));
                }
                GC.KeepAlive(mutex);
            }
            return 0;
        }

        /// <summary>
        /// Comprueba VLC y que la camara responda, sin usar la clave ni abrir ventanas.
        /// Uso: Asomate.exe /diagnostico [ip]
        /// </summary>
        static int Diagnose(string[] args)
        {
            Settings settings = Settings.Load();
            string host = settings.Cameras.Count > 0 ? settings.Cameras[0].Host : "";
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "/diagnostico") host = args[i + 1];
            int failures = 0;
            if (Vlc.Load())
            {
                Console.WriteLine("VLC: " + Vlc.Version);
            }
            else
            {
                Console.WriteLine("VLC: no encontrado");
                failures++;
            }
            if (!Settings.IsLocalAddress(host))
            {
                Console.WriteLine("Cámara: " + host + " no es una dirección de red local");
                return failures + 1;
            }
            try
            {
                Onvif camera = new Onvif(host, "", "");
                DateTime clock = camera.CameraClockUtc();
                Console.WriteLine("Cámara " + host + ": responde por ONVIF en el puerto " + camera.FoundPort + ", hora UTC " + clock.ToString("u"));
            }
            catch (Exception e)
            {
                Console.WriteLine("Cámara " + host + ": no responde (" + e.Message + ")");
                failures++;
            }
            return failures;
        }
    }
}
