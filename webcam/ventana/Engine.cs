using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace AsomateWebcam
{
    /// <summary>
    /// El motor (asomate-webcam.exe, en Rust) va comprimido dentro de este programa y trabaja oculto.
    /// Los ajustes y la clave le llegan por su entrada, no por la linea de ordenes ni por un archivo.
    /// Si esta ventana se cierra de golpe, su entrada se corta y el motor termina solo.
    /// </summary>
    sealed class Engine
    {
        /// <summary>Solo para probar (/video).</summary>
        public static string TestVideo;

        readonly Process process = new Process();
        readonly object writing = new object();
        volatile bool stopped;

        /// <summary>Nombre y valor de cada aviso. Llega desde otro hilo.</summary>
        public event Action<Engine, string, string> Told;
        /// <summary>Se cerro sin que se le pidiera. Llega desde otro hilo.</summary>
        public event Action<Engine> Died;

        public static string FilePath { get { return Path.Combine(Settings.EngineFolder, "asomate-webcam.exe"); } }

        /// <summary>Lo saca si falta o si no es exactamente el que trae esta version.</summary>
        public static void Extract()
        {
            Assembly self = Assembly.GetExecutingAssembly();
            string wanted;
            using (StreamReader r = new StreamReader(self.GetManifestResourceStream("motor.sha256"))) wanted = r.ReadToEnd().Trim();
            if (File.Exists(FilePath) && Hash(FilePath) == wanted) return;
            Directory.CreateDirectory(Settings.EngineFolder);
            string temp = FilePath + ".tmp";
            using (Stream packed = self.GetManifestResourceStream("motor.gz"))
            using (GZipStream unpacked = new GZipStream(packed, CompressionMode.Decompress))
            using (FileStream file = File.Create(temp)) unpacked.CopyTo(file);
            if (File.Exists(FilePath)) File.Delete(FilePath);
            File.Move(temp, FilePath);
        }

        static string Hash(string file)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream data = File.OpenRead(file))
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }

        static ProcessStartInfo Hidden(string arguments)
        {
            ProcessStartInfo info = new ProcessStartInfo(FilePath, arguments);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            info.StandardOutputEncoding = Encoding.UTF8;
            return info;
        }

        /// <summary>Nombres de las webcams, en el orden en que las numera el motor. Puede tardar un poco.</summary>
        public static List<string> Cameras()
        {
            List<string> names = new List<string>();
            if (TestVideo != null)
            {
                names.Add("Video de prueba");
                return names;
            }
            using (Process p = Process.Start(Hidden("--listar")))
            {
                string line;
                while ((line = p.StandardOutput.ReadLine()) != null)
                {
                    // "0: Nombre"
                    int colon = line.IndexOf(": ", StringComparison.Ordinal), number;
                    if (colon > 0 && int.TryParse(line.Substring(0, colon), out number) && number == names.Count)
                        names.Add(line.Substring(colon + 2));
                }
                p.WaitForExit();
            }
            return names;
        }

        public void Start(Settings settings, int camera, bool network)
        {
            process.StartInfo = Hidden("--ventana" + (TestVideo == null ? "" : " --video \"" + TestVideo + "\""));
            process.StartInfo.RedirectStandardInput = true;
            process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                if (e.Data != null) Read(e.Data);
                else if (!stopped && Died != null) Died(this);
            };
            process.Start();
            process.BeginOutputReadLine();
            Send("red = " + (network ? "si" : "no"));
            Send("usuario = " + Settings.User);
            Send("clave = " + settings.Password());
            Send("camara = " + camera);
            Send("puerto_onvif = " + settings.OnvifPort);
            Send("puerto_video = " + settings.VideoPort);
            Send("fin");
        }

        void Read(string line)
        {
            if (stopped) return;
            if (!line.StartsWith("@", StringComparison.Ordinal))
            {
                Log.Write(line);
                return;
            }
            int space = line.IndexOf(' ');
            string name = space < 0 ? line.Substring(1) : line.Substring(1, space - 1);
            if (Told != null) Told(this, name, space < 0 ? "" : line.Substring(space + 1));
        }

        public void Send(string line)
        {
            try
            {
                lock (writing)
                {
                    process.StandardInput.WriteLine(line);
                    process.StandardInput.Flush();
                }
            }
            catch (Exception)
            {
                // Se cerro; ya lo avisa Died.
            }
        }

        /// <summary>Espera a que suelte la webcam y los puertos, para poder abrir otro enseguida.</summary>
        public void Stop()
        {
            stopped = true;
            try
            {
                process.StandardInput.Close();
                if (!process.WaitForExit(1500))
                {
                    process.Kill();
                    process.WaitForExit(1500);
                }
            }
            catch (Exception)
            {
                // Ya se habia cerrado.
            }
        }
    }
}
