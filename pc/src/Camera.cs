using System;
using System.Xml.Linq;

namespace Asomate
{
    /// <summary>Los datos de una camara. La clave y las direcciones de video van cifradas.</summary>
    sealed class Camera
    {
        /// <summary>0 mientras es nueva. No se reutiliza: un aviso atrasado no puede caer en otra.</summary>
        public int Id;
        public string Name = "";
        public string Host = "";
        public string User = "";
        public string Secret = "";
        public bool Enabled = true;
        public bool HighQuality = true;
        /// <summary>Avisar tambien por movimiento: para camaras que no distinguen personas.</summary>
        public bool AnyMotion;
        // Lo que se averiguo de la camara generica. Las direcciones de video van cifradas
        // porque algunas camaras ponen la clave dentro.
        string foundHost = "";
        int foundPort;
        string videoLow = "";
        string videoHigh = "";

        public string DisplayName
        {
            get { return Name.Length > 0 ? Name : Texts.Format("camera_name", Id); }
        }

        /// <summary>Puerto ONVIF que funciono con esta camara, o 0 si todavia no se sabe.</summary>
        public int OnvifPort { get { return foundHost == Host ? foundPort : 0; } }

        public bool HasPassword { get { return Secret.Length > 0; } }

        public bool IsComplete
        {
            get { return HasPassword && User.Length > 0 && Settings.IsLocalAddress(Host); }
        }

        public Camera Copy()
        {
            return (Camera)MemberwiseClone();
        }

        /// <summary>low y high son null en las Tapo (rutas conocidas).</summary>
        public void SetFound(string host, int port, VideoAddress low, VideoAddress high)
        {
            foundHost = host;
            foundPort = port;
            videoLow = low == null ? "" : Settings.Protect(low.Port + "/" + low.Path);
            videoHigh = high == null ? "" : Settings.Protect(high.Port + "/" + high.Path);
        }

        VideoAddress Video()
        {
            string stored = OnvifPort == 0 ? "" : HighQuality ? videoHigh : videoLow;
            try
            {
                if (stored.Length > 0) return VideoAddress.Parse("rtsp://camara:" + Settings.Unprotect(stored));
            }
            catch (Exception)
            {
                // Se vuelve a averiguar en la proxima conexion.
            }
            return new VideoAddress(554, HighQuality ? "stream1" : "stream2");
        }

        public void SetPassword(string password)
        {
            Secret = Settings.Protect(password);
        }

        /// <summary>No escribir nunca en el registro ni en pantalla. Null si falta algun dato.</summary>
        public string Password()
        {
            if (!IsComplete) return null;
            try
            {
                return Settings.Unprotect(Secret);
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
            VideoAddress video = Video();
            return new RtspRelay(Host, video.Port, User, password, video.Path);
        }

        /// <summary>Sirve tambien para leer la unica camara que guardaban las versiones hasta la 1.2.</summary>
        public static Camera Read(XElement x)
        {
            Camera c = new Camera();
            int.TryParse(Settings.Text(x, "id", "0"), out c.Id);
            c.Name = Settings.Text(x, "name", "");
            c.Host = Settings.Text(x, "host", "");
            c.User = Settings.Text(x, "user", "");
            c.Secret = Settings.Text(x, "secret", "");
            c.Enabled = Settings.Text(x, "on", "true") == "true";
            c.HighQuality = Settings.Text(x, "hq", "true") == "true";
            c.AnyMotion = Settings.Text(x, "motion", "false") == "true";
            c.foundHost = Settings.Text(x, "camhost", "");
            int.TryParse(Settings.Text(x, "camport", "0"), out c.foundPort);
            c.videoLow = Settings.Text(x, "camlow", "");
            c.videoHigh = Settings.Text(x, "camhigh", "");
            return c;
        }

        public XElement Write()
        {
            return new XElement("camera",
                new XElement("id", Id),
                new XElement("name", Name),
                new XElement("host", Host),
                new XElement("user", User),
                new XElement("secret", Secret),
                new XElement("on", Enabled ? "true" : "false"),
                new XElement("hq", HighQuality ? "true" : "false"),
                new XElement("motion", AnyMotion ? "true" : "false"),
                new XElement("camhost", foundHost),
                new XElement("camport", foundPort),
                new XElement("camlow", videoLow),
                new XElement("camhigh", videoHigh));
        }
    }
}
