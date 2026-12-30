using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace Asomate
{
    /// <summary>
    /// Ajustes guardados solo en esta PC, en la carpeta del usuario.
    /// La contrasena se cifra con la proteccion de Windows (DPAPI): solo este usuario puede leerla.
    /// </summary>
    sealed class Settings
    {
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Asomate.PC.camara");

        public List<Camera> Cameras = new List<Camera>();
        int lastId;
        public string Language = "";
        /// <summary>br, bl, tr, tl, center, full o saved (donde la dejo el usuario).</summary>
        public string Position = "br";
        /// <summary>Nombre del monitor (Screen.DeviceName); vacio = el principal.</summary>
        public string Monitor = "";
        /// <summary>"x,y,ancho,alto" del ultimo lugar donde se dejo el video.</summary>
        public string SavedBounds = "";
        /// <summary>Lo mismo para la segunda ventana; vacio = la esquina de enfrente.</summary>
        public string SecondBounds = "";
        public bool StartWithWindows = true;
        public int Seconds = 90;

        /// <summary>Otra carpeta de datos (/carpeta), para probar sin tocar los ajustes de siempre.</summary>
        public static string CustomFolder;

        public static string Folder
        {
            get
            {
                return CustomFolder ?? Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.ApplicationData), "Asomate");
            }
        }

        static string FilePath { get { return Path.Combine(Folder, "ajustes.xml"); } }

        /// <summary>Hay al menos una camara con todos sus datos.</summary>
        public bool IsComplete { get { return Cameras.Exists(c => c.IsComplete); } }

        /// <summary>Null si no existe o se elimino.</summary>
        public Camera Find(int id)
        {
            return Cameras.Find(c => c.Id == id);
        }

        /// <summary>Cambia la camara con ese numero o, si es nueva, le da uno y la agrega.</summary>
        public void Put(Camera camera)
        {
            int index = Cameras.FindIndex(c => c.Id == camera.Id);
            if (index >= 0)
            {
                Cameras[index] = camera;
                return;
            }
            camera.Id = ++lastId;
            Cameras.Add(camera);
        }

        /// <summary>Las camaras no se modifican: se reemplazan, asi que basta con copiar la lista.</summary>
        public Settings Copy()
        {
            Settings copy = (Settings)MemberwiseClone();
            copy.Cameras = new List<Camera>(Cameras);
            return copy;
        }

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                XElement x = XElement.Load(FilePath);
                XElement cameras = x.Element("cameras");
                if (cameras != null)
                {
                    foreach (XElement c in cameras.Elements("camera")) s.Cameras.Add(Camera.Read(c));
                    int.TryParse(Text(x, "lastid", "0"), out s.lastId);
                }
                else
                {
                    // Hasta la 1.2 habia una sola camara. Se deja una copia por si hay que volver.
                    File.Copy(FilePath, FilePath + ".1.2", true);
                    Camera only = Camera.Read(x);
                    if (only.IsComplete) s.Put(only);
                }
                s.Language = Text(x, "language", s.Language);
                // La version anterior solo tenia "pantalla completa: si o no".
                string old = Text(x, "fullscreen", "false") == "true" ? "full" : s.Position;
                s.Position = Text(x, "position", old);
                s.Monitor = Text(x, "monitor", s.Monitor);
                s.SavedBounds = Text(x, "bounds", s.SavedBounds);
                s.SecondBounds = Text(x, "bounds2", s.SecondBounds);
                s.StartWithWindows = Text(x, "startup", "true") == "true";
                int seconds;
                if (int.TryParse(Text(x, "seconds", "90"), out seconds)) s.Seconds = seconds;
            }
            catch (Exception e)
            {
                Log.Write("Ajustes ilegibles: " + e.GetType().Name);
            }
            return s;
        }

        public static string Text(XElement x, string name, string fallback)
        {
            XElement e = x.Element(name);
            return e == null ? fallback : e.Value;
        }

        public void Save()
        {
            Directory.CreateDirectory(Folder);
            XElement cameras = new XElement("cameras");
            foreach (Camera c in Cameras) cameras.Add(c.Write());
            XElement x = new XElement("asomate",
                cameras,
                new XElement("lastid", lastId),
                new XElement("language", Language),
                new XElement("position", Position),
                new XElement("monitor", Monitor),
                new XElement("bounds", SavedBounds),
                new XElement("bounds2", SecondBounds),
                new XElement("startup", StartWithWindows ? "true" : "false"),
                new XElement("seconds", Seconds));
            // Se escribe aparte y se reemplaza, para no dejar el archivo a medias.
            string temp = FilePath + ".tmp";
            x.Save(temp);
            if (File.Exists(FilePath)) File.Replace(temp, FilePath, null);
            else File.Move(temp, FilePath);
        }

        public static string Protect(string text)
        {
            byte[] plain = Encoding.UTF8.GetBytes(text);
            string stored = Convert.ToBase64String(
                ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser));
            Array.Clear(plain, 0, plain.Length);
            return stored;
        }

        public static string Unprotect(string stored)
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(
                Convert.FromBase64String(stored), Entropy, DataProtectionScope.CurrentUser));
        }

        /// <summary>Solo direcciones de red local: la clave nunca puede salir a Internet.</summary>
        public static bool IsLocalAddress(string host)
        {
            string[] parts = host.Split('.');
            if (parts.Length != 4) return false;
            int[] n = new int[4];
            for (int i = 0; i < 4; i++)
            {
                if (parts[i].Length < 1 || parts[i].Length > 3) return false;
                foreach (char c in parts[i]) if (c < '0' || c > '9') return false;
                n[i] = int.Parse(parts[i]);
                if (n[i] > 255) return false;
            }
            return n[0] == 10 || (n[0] == 192 && n[1] == 168)
                || (n[0] == 172 && n[1] >= 16 && n[1] <= 31);
        }
    }

    static class Log
    {
        const long MaxBytes = 512 * 1024;
        static readonly object Gate = new object();

        /// <summary>Registro en %APPDATA%\Asomate\registro.txt. Nunca escribir claves.</summary>
        public static void Write(string message)
        {
            // Una linea por aviso: lo que mande la camara no puede inventar otras.
            message = message.Replace('\r', ' ').Replace('\n', ' ');
            if (message.Length > 500) message = message.Substring(0, 500);
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(Settings.Folder);
                    string file = Path.Combine(Settings.Folder, "registro.txt");
                    FileInfo info = new FileInfo(file);
                    if (info.Exists && info.Length > MaxBytes)
                    {
                        string old = file + ".anterior";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(file, old);
                    }
                    File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff ")
                        + message + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch (Exception)
            {
                // Sin registro la app sigue funcionando.
            }
        }
    }
}
