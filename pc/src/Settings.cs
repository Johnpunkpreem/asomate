using System;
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

        public string Host = "";
        public string User = "";
        public string Secret = "";
        public string Language = "";
        public bool HighQuality = true;
        /// <summary>br, bl, tr, tl, center, full o saved (donde la dejo el usuario).</summary>
        public string Position = "br";
        /// <summary>Nombre del monitor (Screen.DeviceName); vacio = el principal.</summary>
        public string Monitor = "";
        /// <summary>"x,y,ancho,alto" del ultimo lugar donde se dejo el video.</summary>
        public string SavedBounds = "";
        public bool StartWithWindows = true;
        public int Seconds = 90;

        public static string Folder
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.ApplicationData), "Asomate");
            }
        }

        static string FilePath { get { return Path.Combine(Folder, "ajustes.xml"); } }

        public bool HasPassword { get { return Secret.Length > 0; } }

        public bool IsComplete
        {
            get { return HasPassword && User.Length > 0 && IsLocalAddress(Host); }
        }

        public Settings Copy()
        {
            return (Settings)MemberwiseClone();
        }

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                XElement x = XElement.Load(FilePath);
                s.Host = Text(x, "host", s.Host);
                s.User = Text(x, "user", s.User);
                s.Secret = Text(x, "secret", s.Secret);
                s.Language = Text(x, "language", s.Language);
                s.HighQuality = Text(x, "hq", "true") == "true";
                // La version anterior solo tenia "pantalla completa: si o no".
                string old = Text(x, "fullscreen", "false") == "true" ? "full" : s.Position;
                s.Position = Text(x, "position", old);
                s.Monitor = Text(x, "monitor", s.Monitor);
                s.SavedBounds = Text(x, "bounds", s.SavedBounds);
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

        static string Text(XElement x, string name, string fallback)
        {
            XElement e = x.Element(name);
            return e == null ? fallback : e.Value;
        }

        public void Save()
        {
            Directory.CreateDirectory(Folder);
            XElement x = new XElement("asomate",
                new XElement("host", Host),
                new XElement("user", User),
                new XElement("secret", Secret),
                new XElement("language", Language),
                new XElement("hq", HighQuality ? "true" : "false"),
                new XElement("position", Position),
                new XElement("monitor", Monitor),
                new XElement("bounds", SavedBounds),
                new XElement("startup", StartWithWindows ? "true" : "false"),
                new XElement("seconds", Seconds));
            // Se escribe aparte y se reemplaza, para no dejar el archivo a medias.
            string temp = FilePath + ".tmp";
            x.Save(temp);
            if (File.Exists(FilePath)) File.Replace(temp, FilePath, null);
            else File.Move(temp, FilePath);
        }

        public void SetPassword(string password)
        {
            byte[] plain = Encoding.UTF8.GetBytes(password);
            Secret = Convert.ToBase64String(
                ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser));
            Array.Clear(plain, 0, plain.Length);
        }

        /// <summary>No escribir nunca en el registro ni en pantalla. Null si falta algun dato.</summary>
        public string Password()
        {
            if (!IsComplete) return null;
            try
            {
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(
                    Convert.FromBase64String(Secret), Entropy, DataProtectionScope.CurrentUser));
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Abre el paso hacia el video de la camara. Null si falta algun dato.</summary>
        public RtspRelay OpenVideo()
        {
            string password = Password();
            if (password == null) return null;
            return new RtspRelay(Host, 554, User, password, HighQuality ? "stream1" : "stream2");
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
