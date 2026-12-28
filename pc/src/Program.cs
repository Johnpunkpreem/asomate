using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Asómate")]
[assembly: AssemblyProduct("Asómate")]
[assembly: AssemblyDescription("Muestra la cámara cuando llega alguien")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]

namespace Asomate
{
    static class Program
    {
        const string MutexName = @"Local\Asomate.PC";
        const string ShowEventName = @"Local\Asomate.PC.mostrar";

        [STAThread]
        static int Main(string[] args)
        {
            bool trayOnly = false;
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
            string host = Settings.Load().Host;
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
                DateTime clock = new Onvif(host, "", "").CameraClockUtc();
                Console.WriteLine("Cámara " + host + ": responde, hora UTC " + clock.ToString("u"));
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
