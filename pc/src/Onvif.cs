using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Asomate
{
    sealed class OnvifEvent
    {
        public string Topic = "";
        public string Operation = "";
        public string Name = "";
        public string Value = "";
    }

    /// <summary>
    /// Que significa un evento ONVIF. Cada fabricante usa sus nombres; Tapo manda "IsPeople" y las
    /// genericas suelen poner la persona en el tema (PeopleDetect, HumanShapeDetect) o solo movimiento.
    /// </summary>
    enum Detection { None, Person, Motion }

    static class Detections
    {
        public static Detection Of(string topic, string name, string value)
        {
            // Solo interesan los "si o no"; asi se descartan contadores e identificadores.
            if (!IsTrue(value) && value != "0" && !value.Equals("false", StringComparison.OrdinalIgnoreCase)) return Detection.None;
            string all = (topic + " " + name).ToLowerInvariant();
            if (all.Contains("count")) return Detection.None;
            if (all.Contains("people") || all.Contains("person") || all.Contains("human")) return Detection.Person;
            // IsInside: alguien entro en una zona marcada en la camara.
            if (all.Contains("motion") || name.Equals("IsInside", StringComparison.OrdinalIgnoreCase)) return Detection.Motion;
            return Detection.None;
        }

        public static bool IsTrue(string value)
        {
            return value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>Direccion de video dentro de la camara: puerto y ruta (con lo que siga al "?").</summary>
    sealed class VideoAddress
    {
        public readonly int Port;
        public readonly string Path;

        public VideoAddress(int port, string path)
        {
            Port = port;
            Path = path;
        }

        /// <summary>Solo se aceptan el puerto y la ruta: ni otra direccion IP ni un usuario ajeno.</summary>
        public static VideoAddress Parse(string address)
        {
            string url = (address ?? "").Trim();
            if (!url.StartsWith("rtsp://", StringComparison.OrdinalIgnoreCase) || url.Length > 1000
                || url.Any(c => c <= 32 || c >= 127))
            {
                throw new IOException("direccion de video no aceptada");
            }
            int slash = url.IndexOf('/', 7);
            string server = slash < 0 ? url.Substring(7) : url.Substring(7, slash - 7);
            server = server.Substring(server.LastIndexOf('@') + 1);
            int colon = server.LastIndexOf(':');
            int port = 554;
            if (colon >= 0 && !int.TryParse(server.Substring(colon + 1), NumberStyles.None,
                CultureInfo.InvariantCulture, out port)) port = 0;
            if (port < 1 || port > 65535) throw new IOException("puerto de video no aceptado");
            return new VideoAddress(port, slash < 0 ? "" : url.Substring(slash + 1));
        }
    }

    /// <summary>La camara rechazo el usuario o la clave.</summary>
    sealed class AuthException : IOException
    {
        public AuthException() : base("no autorizado") { }
    }

    /// <summary>
    /// Cliente ONVIF minimo: encontrar el puerto, pedir las direcciones de video y recibir eventos.
    /// La clave nunca viaja tal cual; se envia un resumen (WS-Security PasswordDigest).
    /// </summary>
    sealed class Onvif
    {
        /// <summary>Tapo usa 2020 y rutas de video conocidas; no hace falta preguntarle nada mas.</summary>
        public const int TapoPort = 2020;
        /// <summary>Puertos ONVIF usuales en camaras genericas, del mas comun al menos comun.</summary>
        static readonly int[] Ports = { TapoPort, 80, 8899, 8000, 8080, 5000, 8999, 6688 };
        const int MaxResponse = 256 * 1024;
        const string Events = "http://www.onvif.org/ver10/events/wsdl/";
        const string Media = "http://www.onvif.org/ver10/media/wsdl";
        const string Schema = "http://www.onvif.org/ver10/schema";

        readonly string host;
        readonly string user;
        readonly string password;
        readonly RandomNumberGenerator random = RandomNumberGenerator.Create();
        double clockOffsetMs;
        Uri device;
        Uri subscription;
        volatile HttpWebRequest current;
        volatile bool closed;

        public Onvif(string host, string user, string password)
        {
            this.host = host;
            this.user = user;
            this.password = password;
        }

        /// <summary>Corta cualquier espera en curso.</summary>
        public void Close()
        {
            closed = true;
            HttpWebRequest c = current;
            if (c != null)
            {
                try { c.Abort(); } catch (Exception) { }
            }
        }

        /// <summary>
        /// Busca en que puerto habla ONVIF la camara y toma su hora. Primero prueba el que funciono
        /// la ultima vez (0 si no hay). Sin clave: solo se pregunta la hora.
        /// </summary>
        public int Connect(int lastPort)
        {
            int first = lastPort > 0 ? lastPort : TapoPort;
            Exception failure = null;
            Uri locked = null;
            foreach (int port in new[] { first }.Concat(Ports.Where(p => p != first)))
            {
                if (closed) throw new IOException("cerrado");
                Uri url = new Uri("http://" + host + ":" + port + "/onvif/device_service");
                try
                {
                    Probe(port, port == first ? 5000 : 1500);
                    ReadClock(url);
                    device = url;
                    return port;
                }
                catch (AuthException)
                {
                    // Puede ser una camara que pide clave hasta para la hora, u otro servicio web.
                    if (locked == null) locked = url;
                }
                catch (IOException e)
                {
                    if (failure == null) failure = e;
                }
            }
            if (locked == null) throw new IOException(failure.Message, failure);
            clockOffsetMs = 0;
            device = locked;
            return locked.Port;
        }

        /// <summary>Para buscar camaras: el puerto en que contesta ONVIF, o 0. No envia usuario ni clave.</summary>
        public static int Find(string host)
        {
            foreach (int port in Ports)
            {
                try
                {
                    Onvif camera = new Onvif(host, "", "");
                    camera.Probe(port, 400);
                    camera.ReadClock(new Uri("http://" + host + ":" + port + "/onvif/device_service"));
                    return port;
                }
                catch (AuthException)
                {
                    // En estos puertos suele haber paginas web con clave que no son camaras.
                    if (port != 80 && port != 8080) return port;
                }
                catch (Exception)
                {
                    // Cerrado, u otro servicio usa ese puerto.
                }
            }
            return 0;
        }

        void Probe(int port, int timeout)
        {
            using (TcpClient probe = new TcpClient())
            {
                try
                {
                    if (!probe.ConnectAsync(host, port).Wait(timeout)) throw new IOException("no responde");
                }
                catch (AggregateException)
                {
                    throw new IOException("puerto cerrado");
                }
            }
        }

        sealed class Profile
        {
            public string Token;
            public string Source;
            public string Encoding;
            public long Pixels;
        }

        /// <summary>Direcciones de video que da la camara: la mas liviana y la de mejor calidad.</summary>
        public VideoAddress[] Streams()
        {
            Uri media = Service("Media");
            List<Profile> all = Parse(Call(media, null, "<GetProfiles xmlns=\"" + Media + "\"/>", 8000))
                .Descendants().Where(e => e.Name.LocalName == "Profiles").Select(ReadProfile).ToList();
            if (all.Count == 0) throw new IOException("sin perfiles de video");
            // Con varios lentes o canales se usa el primero.
            List<Profile> usable = all.Where(p => p.Source == all[0].Source && p.Pixels > 0
                && !p.Encoding.Equals("JPEG", StringComparison.OrdinalIgnoreCase)).OrderBy(p => p.Pixels).ToList();
            Profile low = usable.FirstOrDefault() ?? all[0];
            Profile high = usable.LastOrDefault() ?? all[0];
            VideoAddress best = StreamOf(media, high);
            return new[] { low == high ? best : StreamOf(media, low), best };
        }

        static Profile ReadProfile(XElement e)
        {
            // El sonido tambien tiene "Encoding": solo interesa lo que esta dentro del video.
            XElement encoder = Child(e, "VideoEncoderConfiguration");
            long width, height;
            long.TryParse(Value(encoder, "Width"), NumberStyles.None, CultureInfo.InvariantCulture, out width);
            long.TryParse(Value(encoder, "Height"), NumberStyles.None, CultureInfo.InvariantCulture, out height);
            Profile p = new Profile();
            p.Token = (string)e.Attribute("token") ?? "";
            p.Source = Value(Child(e, "VideoSourceConfiguration"), "SourceToken");
            p.Encoding = Value(encoder, "Encoding");
            p.Pixels = width * height;
            return p;
        }

        static XElement Child(XElement parent, string name)
        {
            return parent == null ? null : parent.Descendants().FirstOrDefault(x => x.Name.LocalName == name);
        }

        static string Value(XElement parent, string name)
        {
            XElement e = Child(parent, name);
            return e == null ? "" : e.Value.Trim();
        }

        VideoAddress StreamOf(Uri media, Profile profile)
        {
            string reply = Call(media, null, "<GetStreamUri xmlns=\"" + Media + "\"><StreamSetup>"
                + "<Stream xmlns=\"" + Schema + "\">RTP-Unicast</Stream>"
                + "<Transport xmlns=\"" + Schema + "\"><Protocol>RTSP</Protocol></Transport>"
                + "</StreamSetup><ProfileToken>" + Escape(profile.Token)
                + "</ProfileToken></GetStreamUri>", 8000);
            return VideoAddress.Parse(TextOf(reply, null, "Uri"));
        }

        /// <summary>Direccion de un servicio de la camara. Algunas ignoran la categoria y mandan todos.</summary>
        Uri Service(string category)
        {
            string caps = Call(device, null,
                "<GetCapabilities xmlns=\"http://www.onvif.org/ver10/device/wsdl\">"
                + "<Category>" + category + "</Category></GetCapabilities>", 8000);
            string address = TextOf(caps, category, "XAddr");
            return string.IsNullOrWhiteSpace(address) ? device : SameHost(address);
        }

        /// <summary>Antes hay que llamar a Connect().</summary>
        public void Subscribe(int minutes)
        {
            Uri events = Service("Events");
            string reply = Call(events, Events + "EventPortType/CreatePullPointSubscriptionRequest",
                "<CreatePullPointSubscription xmlns=\"http://www.onvif.org/ver10/events/wsdl\">"
                + "<InitialTerminationTime>PT" + minutes + "M</InitialTerminationTime>"
                + "</CreatePullPointSubscription>", 8000);
            string where = TextOf(reply, "SubscriptionReference", "Address");
            if (where == null) throw new IOException("sin direccion de suscripcion");
            subscription = SameHost(where);
        }

        /// <summary>Espera eventos hasta "seconds" segundos; vuelve antes si la camara envia alguno.</summary>
        public List<OnvifEvent> Pull(int seconds)
        {
            string reply = Call(subscription,
                Events + "PullPointSubscription/PullMessagesRequest",
                "<PullMessages xmlns=\"http://www.onvif.org/ver10/events/wsdl\">"
                + "<Timeout>PT" + seconds + "S</Timeout>"
                + "<MessageLimit>20</MessageLimit></PullMessages>",
                (seconds + 10) * 1000);
            return ParseEvents(reply);
        }

        public void Unsubscribe()
        {
            if (subscription == null || closed) return;
            try
            {
                Call(subscription,
                    "http://docs.oasis-open.org/wsn/bw-2/SubscriptionManager/UnsubscribeRequest",
                    "<Unsubscribe xmlns=\"http://docs.oasis-open.org/wsn/b-2\"/>", 4000);
            }
            catch (Exception)
            {
                // Caduca sola en pocos minutos.
            }
            subscription = null;
        }

        /// <summary>Puerto donde contesto la camara, despues de Connect().</summary>
        public int FoundPort { get { return device.Port; } }

        /// <summary>Sin clave: sirve para comprobar que la camara responde.</summary>
        public DateTime CameraClockUtc()
        {
            Connect(0);
            return DateTime.UtcNow.AddMilliseconds(clockOffsetMs);
        }

        /// <summary>La camara puede anunciar otra direccion; solo se aceptan su puerto y su ruta.</summary>
        Uri SameHost(string address)
        {
            Uri url = new Uri(address.Trim());
            if (url.Scheme != "http") throw new IOException("protocolo inesperado");
            int port = url.IsDefaultPort ? 80 : url.Port;
            return new Uri("http://" + host + ":" + port + url.PathAndQuery);
        }

        /// <summary>La firma incluye la hora, asi que hay que usar la hora de la camara.</summary>
        void ReadClock(Uri url)
        {
            string xml = Send(url, null, "",
                "<GetSystemDateAndTime xmlns=\"http://www.onvif.org/ver10/device/wsdl\"/>", 8000);
            // En el puerto 80 puede contestar una pagina web cualquiera.
            if (!xml.Contains("GetSystemDateAndTimeResponse")) throw new IOException("no es ONVIF");
            XElement utc = Parse(xml).Descendants().FirstOrDefault(e => e.Name.LocalName == "UTCDateTime");
            if (utc == null)
            {
                clockOffsetMs = 0;
                return;
            }
            try
            {
                int year = Part(utc, "Year");
                if (year < 2000)
                {
                    clockOffsetMs = 0;
                    return;
                }
                DateTime camera = new DateTime(year, Part(utc, "Month"), Part(utc, "Day"),
                    Part(utc, "Hour"), Part(utc, "Minute"), Part(utc, "Second"), DateTimeKind.Utc);
                clockOffsetMs = (camera - DateTime.UtcNow).TotalMilliseconds;
            }
            catch (Exception)
            {
                throw new IOException("hora ilegible");
            }
        }

        static int Part(XElement parent, string name)
        {
            XElement e = parent.Descendants().First(x => x.Name.LocalName == name);
            return int.Parse(e.Value.Trim(), CultureInfo.InvariantCulture);
        }

        string Call(Uri url, string action, string body, int timeout)
        {
            return Send(url, action, SecurityHeader(), body, timeout);
        }

        string Send(Uri url, string action, string security, string body, int timeout)
        {
            if (closed) throw new IOException("cerrado");
            string addressing = action == null ? ""
                : "<a:Action s:mustUnderstand=\"1\">" + action + "</a:Action>"
                + "<a:MessageID>urn:uuid:" + Guid.NewGuid() + "</a:MessageID>"
                + "<a:To s:mustUnderstand=\"1\">" + Escape(url.ToString()) + "</a:To>";
            byte[] data = Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?>"
                + "<s:Envelope xmlns:s=\"http://www.w3.org/2003/05/soap-envelope\""
                + " xmlns:a=\"http://www.w3.org/2005/08/addressing\">"
                + "<s:Header>" + security + addressing + "</s:Header>"
                + "<s:Body>" + body + "</s:Body></s:Envelope>");

            HttpWebRequest c = (HttpWebRequest)WebRequest.Create(url);
            current = c;
            try
            {
                c.Method = "POST";
                c.Proxy = null;
                c.AllowAutoRedirect = false;
                // La camara corta las conexiones reutilizadas; se abre una nueva por peticion.
                c.KeepAlive = false;
                c.Timeout = timeout + 5000;
                c.ReadWriteTimeout = timeout;
                c.ContentType = "application/soap+xml; charset=utf-8"
                    + (action == null ? "" : "; action=\"" + action + "\"");
                c.ContentLength = data.Length;
                using (Stream output = c.GetRequestStream())
                {
                    output.Write(data, 0, data.Length);
                }
                HttpWebResponse response;
                try
                {
                    response = (HttpWebResponse)c.GetResponse();
                }
                catch (WebException e)
                {
                    response = e.Response as HttpWebResponse;
                    if (response == null) throw new IOException(e.Status.ToString(), e);
                }
                using (response)
                {
                    int code = (int)response.StatusCode;
                    string reply = Read(response.GetResponseStream());
                    if (code == 200) return reply;
                    if (code == 401 || reply.Contains("NotAuthorized")
                            || reply.Contains("FailedAuthentication"))
                    {
                        throw new AuthException();
                    }
                    throw new IOException("respuesta " + code);
                }
            }
            finally
            {
                current = null;
            }
        }

        string SecurityHeader()
        {
            byte[] nonce = new byte[16];
            random.GetBytes(nonce);
            string created = DateTime.UtcNow.AddMilliseconds(clockOffsetMs)
                .ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
            byte[] createdBytes = Encoding.UTF8.GetBytes(created);
            byte[] passwordBytes = Encoding.UTF8.GetBytes(password);
            byte[] all = new byte[nonce.Length + createdBytes.Length + passwordBytes.Length];
            Buffer.BlockCopy(nonce, 0, all, 0, nonce.Length);
            Buffer.BlockCopy(createdBytes, 0, all, nonce.Length, createdBytes.Length);
            Buffer.BlockCopy(passwordBytes, 0, all, nonce.Length + createdBytes.Length, passwordBytes.Length);
            string digest;
            using (SHA1 sha = SHA1.Create())
            {
                digest = Convert.ToBase64String(sha.ComputeHash(all));
            }
            Array.Clear(all, 0, all.Length);
            Array.Clear(passwordBytes, 0, passwordBytes.Length);
            const string Base = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-";
            return "<w:Security s:mustUnderstand=\"1\" xmlns:w=\"" + Base + "wssecurity-secext-1.0.xsd\""
                + " xmlns:u=\"" + Base + "wssecurity-utility-1.0.xsd\"><w:UsernameToken>"
                + "<w:Username>" + Escape(user) + "</w:Username>"
                + "<w:Password Type=\"" + Base + "username-token-profile-1.0#PasswordDigest\">"
                + digest + "</w:Password>"
                + "<w:Nonce EncodingType=\"" + Base + "soap-message-security-1.0#Base64Binary\">"
                + Convert.ToBase64String(nonce) + "</w:Nonce>"
                + "<u:Created>" + created + "</u:Created></w:UsernameToken></w:Security>";
        }

        static List<OnvifEvent> ParseEvents(string xml)
        {
            List<OnvifEvent> events = new List<OnvifEvent>();
            foreach (XElement message in Parse(xml).Descendants()
                    .Where(e => e.Name.LocalName == "NotificationMessage"))
            {
                XElement topicElement = message.Descendants().FirstOrDefault(e => e.Name.LocalName == "Topic");
                string topic = topicElement == null ? "" : topicElement.Value.Trim();
                string operation = "";
                foreach (XElement m in message.Descendants().Where(e => e.Name.LocalName == "Message"))
                {
                    XAttribute op = m.Attribute("PropertyOperation");
                    if (op != null) operation = op.Value;
                }
                foreach (XElement data in message.Descendants().Where(e => e.Name.LocalName == "Data"))
                {
                    foreach (XElement item in data.Elements().Where(e => e.Name.LocalName == "SimpleItem"))
                    {
                        OnvifEvent ev = new OnvifEvent();
                        ev.Topic = topic;
                        ev.Operation = operation;
                        ev.Name = (string)item.Attribute("Name") ?? "";
                        ev.Value = (string)item.Attribute("Value") ?? "";
                        events.Add(ev);
                    }
                }
            }
            return events;
        }

        /// <summary>Texto de la primera etiqueta "tag"; si "inside" no es null, solo dentro de esa otra.</summary>
        static string TextOf(string xml, string inside, string tag)
        {
            XElement root = Parse(xml).Root;
            XElement e = Child(inside == null ? root : Child(root, inside), tag);
            return e == null ? null : e.Value;
        }

        /// <summary>Sin DTD: evita que una respuesta rara lea archivos o haga peticiones.</summary>
        static XDocument Parse(string xml)
        {
            try
            {
                XmlReaderSettings safe = new XmlReaderSettings();
                safe.DtdProcessing = DtdProcessing.Prohibit;
                safe.XmlResolver = null;
                using (XmlReader reader = XmlReader.Create(new StringReader(xml), safe)) return XDocument.Load(reader);
            }
            catch (Exception)
            {
                throw new IOException("respuesta ilegible");
            }
        }

        static string Read(Stream input)
        {
            if (input == null) return "";
            using (input)
            using (MemoryStream output = new MemoryStream())
            {
                byte[] buffer = new byte[4096];
                int n;
                while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, n);
                    if (output.Length > MaxResponse) throw new IOException("respuesta muy grande");
                }
                return Encoding.UTF8.GetString(output.ToArray());
            }
        }

        static string Escape(string s)
        {
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
                .Replace("\"", "&quot;");
        }
    }
}
