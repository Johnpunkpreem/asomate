using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace AsomateWebcam
{
    /// <summary>Ajustes en %APPDATA%\AsomateWebcam\ajustes.xml. La clave se guarda cifrada por Windows (DPAPI).</summary>
    sealed class Settings
    {
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Asomate Webcam");
        /// <summary>Solo para probar (/carpeta).</summary>
        public static string TestFolder;

        public const string User = "asomate";
        public string Camera = "";
        public string Name = "Webcam";
        public string Language = "";
        public bool Active;
        public bool StartWithWindows = true;
        public bool KeepAwake = true;
        public int OnvifPort = 8899;
        public int VideoPort = 8554;
        /// <summary>Direccion que llevaba el ultimo QR, para avisar si cambia.</summary>
        public string SharedHost = "";
        string secret = "";

        public static string Folder
        {
            get { return TestFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AsomateWebcam"); }
        }

        /// <summary>El motor se saca aqui; no va en la carpeta de datos que siguen al usuario entre equipos.</summary>
        public static string EngineFolder
        {
            get { return TestFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AsomateWebcam"); }
        }

        static string FilePath { get { return Path.Combine(Folder, "ajustes.xml"); } }

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                if (File.Exists(FilePath))
                {
                    XElement x = XDocument.Load(FilePath).Root;
                    s.Camera = Text(x, "camera", s.Camera);
                    s.Name = Text(x, "name", s.Name);
                    s.Language = Text(x, "language", s.Language);
                    s.Active = Text(x, "active", "false") == "true";
                    s.StartWithWindows = Text(x, "startup", "true") == "true";
                    s.KeepAwake = Text(x, "awake", "true") == "true";
                    s.OnvifPort = Port(x, "onvif", s.OnvifPort);
                    s.VideoPort = Port(x, "video", s.VideoPort);
                    s.SharedHost = Text(x, "shared", s.SharedHost);
                    s.secret = Text(x, "secret", "");
                }
            }
            catch (Exception e)
            {
                Log.Write("Ajustes ilegibles: " + e.GetType().Name);
            }
            // La primera vez, o si se copiaron los ajustes de otra PC y la clave no se puede leer.
            if (s.Password() == null) s.NewPassword();
            return s;
        }

        static string Text(XElement x, string name, string fallback)
        {
            XElement e = x.Element(name);
            return e == null ? fallback : e.Value;
        }

        static int Port(XElement x, string name, int fallback)
        {
            int n;
            return int.TryParse(Text(x, name, ""), out n) && n > 0 && n < 65536 ? n : fallback;
        }

        public bool Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                XElement x = new XElement("webcam",
                    new XElement("camera", Camera), new XElement("name", Name), new XElement("language", Language),
                    new XElement("active", Active ? "true" : "false"),
                    new XElement("startup", StartWithWindows ? "true" : "false"),
                    new XElement("awake", KeepAwake ? "true" : "false"),
                    new XElement("onvif", OnvifPort), new XElement("video", VideoPort),
                    new XElement("shared", SharedHost), new XElement("secret", secret));
                // Se escribe aparte y se reemplaza, para no dejar el archivo a medias.
                string temp = FilePath + ".tmp";
                x.Save(temp);
                if (File.Exists(FilePath)) File.Replace(temp, FilePath, null);
                else File.Move(temp, FilePath);
                return true;
            }
            catch (Exception e)
            {
                Log.Write("No se guardaron los ajustes: " + e.GetType().Name);
                return false;
            }
        }

        /// <summary>No escribir nunca en el registro. Null si no hay o no se puede leer.</summary>
        public string Password()
        {
            try
            {
                if (secret.Length == 0) return null;
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(
                    Convert.FromBase64String(secret), Entropy, DataProtectionScope.CurrentUser));
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Al azar y sin letras que se confundan, por si hay que copiarla a mano.</summary>
        public void NewPassword()
        {
            const string Letters = "abcdefghjkmnpqrstuvwxyz234567892";
            byte[] random = new byte[14];
            using (RandomNumberGenerator source = RandomNumberGenerator.Create()) source.GetBytes(random);
            StringBuilder text = new StringBuilder();
            foreach (byte b in random) text.Append(Letters[b % 32]);
            secret = Convert.ToBase64String(ProtectedData.Protect(
                Encoding.UTF8.GetBytes(text.ToString()), Entropy, DataProtectionScope.CurrentUser));
            // Los celulares de antes ya no sirven: el aviso de "cambio la direccion" sobra.
            SharedHost = "";
        }
    }

    static class Log
    {
        const long MaxBytes = 512 * 1024;
        static readonly object Gate = new object();

        /// <summary>Registro en la carpeta de datos. Nunca escribir claves.</summary>
        public static void Write(string message)
        {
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
