using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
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

    /// <summary>La camara rechazo el usuario o la clave.</summary>
    sealed class AuthException : IOException
    {
        public AuthException() : base("no autorizado") { }
    }

    /// <summary>
    /// Cliente ONVIF minimo: solo lo necesario para recibir eventos de la camara.
    /// La clave nunca viaja tal cual; se envia un resumen (WS-Security PasswordDigest).
    /// </summary>
    sealed class Onvif
    {
        const int Port = 2020;
        const int MaxResponse = 256 * 1024;
        const string Events = "http://www.onvif.org/ver10/events/wsdl/";

        readonly string host;
        readonly string user;
        readonly string password;
        readonly RandomNumberGenerator random = RandomNumberGenerator.Create();
        double clockOffsetMs;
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

        public void Subscribe(int minutes)
        {
            Uri device = new Uri("http://" + host + ":" + Port + "/onvif/device_service");
            ReadClock(device);
            Uri events = device;
            string caps = Call(device, null,
                "<GetCapabilities xmlns=\"http://www.onvif.org/ver10/device/wsdl\">"
                + "<Category>Events</Category></GetCapabilities>", 8000);
            string address = TextOf(caps, "XAddr");
            if (address != null) events = SameHost(address);

            string reply = Call(events, Events + "EventPortType/CreatePullPointSubscriptionRequest",
                "<CreatePullPointSubscription xmlns=\"http://www.onvif.org/ver10/events/wsdl\">"
                + "<InitialTerminationTime>PT" + minutes + "M</InitialTerminationTime>"
                + "</CreatePullPointSubscription>", 8000);
            string where = TextOf(reply, "Address");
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

        /// <summary>Sin clave: sirve para comprobar que la camara responde.</summary>
        public DateTime CameraClockUtc()
        {
            Uri device = new Uri("http://" + host + ":" + Port + "/onvif/device_service");
            ReadClock(device);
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
        void ReadClock(Uri device)
        {
            string xml = Send(device, null, "",
                "<GetSystemDateAndTime xmlns=\"http://www.onvif.org/ver10/device/wsdl\"/>", 8000);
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

        static string TextOf(string xml, string tag)
        {
            XElement e = Parse(xml).Descendants().FirstOrDefault(x => x.Name.LocalName == tag);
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
