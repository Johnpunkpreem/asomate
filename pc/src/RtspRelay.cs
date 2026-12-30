using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Asomate
{
    /// <summary>
    /// Intermediario entre VLC y la camara, solo dentro de esta PC (127.0.0.1).
    /// VLC entrega la clave tal cual si quien contesta se la pide asi, y a veces la escribe en la
    /// direccion. Por eso VLC nunca la recibe: la app se identifica aqui, y solo con Digest.
    /// </summary>
    sealed class RtspRelay : IDisposable
    {
        const int MaxHeader = 16 * 1024;
        const int MaxBody = 256 * 1024;
        const int MaxPending = 64;
        const int ConnectMs = 5000;
        const int CameraSilenceMs = 15000;

        readonly string cameraHost;
        readonly int cameraPort;
        readonly string user;
        readonly string password;
        readonly TcpListener listener;
        readonly List<TcpClient> open = new List<TcpClient>();
        volatile bool closed;
        volatile bool insecure;
        volatile bool rejected;

        /// <summary>Direccion para VLC: sin clave y con un codigo al azar que otros programas no conocen.</summary>
        public readonly string Url;
        readonly string localBase;

        /// <summary>Quien contesta pide la clave sin proteccion: no se envio.</summary>
        public bool Insecure { get { return insecure; } }

        /// <summary>La camara no acepto el usuario o la clave.</summary>
        public bool Rejected { get { return rejected; } }

        public RtspRelay(string host, int port, string user, string password, string path)
        {
            cameraHost = host;
            cameraPort = port;
            this.user = user;
            this.password = password;
            byte[] token = new byte[16];
            using (RandomNumberGenerator random = RandomNumberGenerator.Create()) random.GetBytes(token);
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Server.ExclusiveAddressUse = true;
            listener.Start();
            localBase = "rtsp://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/"
                + BitConverter.ToString(token).Replace("-", "").ToLowerInvariant() + "/";
            Url = localBase + path;
            StartThread(Accept);
        }

        public void Dispose()
        {
            closed = true;
            try { listener.Stop(); } catch (Exception) { }
            lock (open)
            {
                foreach (TcpClient c in open) c.Close();
                open.Clear();
            }
        }

        static void StartThread(ThreadStart work)
        {
            Thread t = new Thread(work);
            t.IsBackground = true;
            t.Name = "video";
            t.Start();
        }

        /// <summary>Falso si ya se cerro todo: esa conexion no debe seguir.</summary>
        bool Track(TcpClient c)
        {
            lock (open)
            {
                if (closed) return false;
                open.Add(c);
                return true;
            }
        }

        void Untrack(TcpClient c)
        {
            lock (open) open.Remove(c);
            c.Close();
        }

        void Accept()
        {
            while (!closed)
            {
                TcpClient client;
                try { client = listener.AcceptTcpClient(); }
                catch (Exception) { return; }
                // VLC prueba otras veces por su cuenta: con la clave mala no llegan a la camara.
                if (rejected) { client.Close(); continue; }
                StartThread(delegate
                {
                    if (!Track(client)) { client.Close(); return; }
                    try { new Session(this, client).Run(); }
                    catch (Exception) { }
                    finally { Untrack(client); }
                });
            }
        }

        sealed class Request
        {
            public string Method;
            public string Uri;
            public string ClientCSeq;
            public List<string> Headers;
            public byte[] Body;
            public bool Answered401;
        }

        sealed class Challenge
        {
            public string Realm;
            public string Nonce;
            public string Opaque;
        }

        /// <summary>Una conexion de VLC con su propia conexion a la camara.</summary>
        sealed class Session
        {
            readonly RtspRelay relay;
            readonly TcpClient client;
            readonly TcpClient camera = new TcpClient();
            readonly object cameraLock = new object();
            readonly object clientLock = new object();
            readonly Dictionary<int, Request> pending = new Dictionary<int, Request>();
            Challenge challenge;
            int cseq;
            NetworkStream toClient;
            NetworkStream toCamera;

            public Session(RtspRelay relay, TcpClient client)
            {
                this.relay = relay;
                this.client = client;
            }

            public void Run()
            {
                client.NoDelay = true;
                toClient = client.GetStream();
                Stream input = new BufferedStream(toClient, 8192);
                // El primer pedido debe traer el codigo; si no, es otro programa y no se atiende.
                client.ReceiveTimeout = ConnectMs;
                int first = input.ReadByte();
                if (first < 0 || first == '$') return;
                Request request = ReadRequest(input, first);
                if (!request.Uri.StartsWith(relay.localBase, StringComparison.Ordinal)) return;
                request.Uri = CameraUri(request.Uri);
                client.ReceiveTimeout = 0;

                if (!relay.Track(camera)) { camera.Close(); return; }
                try
                {
                    IAsyncResult connecting = camera.BeginConnect(relay.cameraHost, relay.cameraPort, null, null);
                    if (!connecting.AsyncWaitHandle.WaitOne(ConnectMs)) return;
                    camera.EndConnect(connecting);
                    camera.NoDelay = true;
                    camera.ReceiveTimeout = CameraSilenceMs;
                    camera.SendTimeout = CameraSilenceMs;
                    client.SendTimeout = CameraSilenceMs;
                    toCamera = camera.GetStream();
                    StartThread(FromCamera);
                    while (true)
                    {
                        Forward(request);
                        while (true)
                        {
                            first = input.ReadByte();
                            if (first < 0) return;
                            if (first != '$') break;
                            byte[] frame = ReadFrame(input);
                            lock (cameraLock) toCamera.Write(frame, 0, frame.Length);
                        }
                        request = ReadRequest(input, first);
                    }
                }
                finally
                {
                    relay.Untrack(camera);
                }
            }

            /// <summary>Video y respuestas de la camara hacia VLC.</summary>
            void FromCamera()
            {
                try
                {
                    Stream input = new BufferedStream(toCamera, 64 * 1024);
                    while (true)
                    {
                        int first = input.ReadByte();
                        if (first < 0) return;
                        if (first == '$')
                        {
                            byte[] frame = ReadFrame(input);
                            lock (clientLock) toClient.Write(frame, 0, frame.Length);
                            continue;
                        }
                        List<string> lines = ReadLines(input, first);
                        byte[] body = ReadBody(input, lines);
                        if (lines[0].StartsWith("RTSP/", StringComparison.Ordinal)) Answer(lines, body);
                    }
                }
                catch (Exception)
                {
                    // Se corto o contesto algo raro: VLC ve la conexion cerrada y la app reintenta.
                }
                finally
                {
                    camera.Close();
                    client.Close();
                }
            }

            void Forward(Request r)
            {
                lock (cameraLock)
                {
                    if (pending.Count >= MaxPending) throw new IOException("demasiados pedidos");
                    int number = ++cseq;
                    pending[number] = r;
                    StringBuilder b = new StringBuilder();
                    b.Append(r.Method).Append(' ').Append(r.Uri).Append(" RTSP/1.0\r\n");
                    b.Append("CSeq: ").Append(number.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
                    if (challenge != null) b.Append("Authorization: ").Append(Digest(r)).Append("\r\n");
                    foreach (string h in r.Headers) b.Append(h).Append("\r\n");
                    b.Append("\r\n");
                    Send(toCamera, b.ToString(), r.Body);
                }
            }

            void Answer(List<string> lines, byte[] body)
            {
                int number;
                if (!int.TryParse(Header(lines, "CSeq"), NumberStyles.None, CultureInfo.InvariantCulture, out number)) return;
                Request r;
                bool again = false;
                string[] status = lines[0].Split(' ');
                int code;
                if (status.Length < 2 || !int.TryParse(status[1], out code)) throw new IOException("respuesta rara");
                lock (cameraLock)
                {
                    if (!pending.TryGetValue(number, out r)) return;
                    if (code >= 200) pending.Remove(number);
                    if (code == 401 && !r.Answered401)
                    {
                        r.Answered401 = true;
                        challenge = FindDigest(lines);
                        if (challenge != null) again = true;
                        else relay.insecure = true;
                    }
                    else if (code == 401) relay.rejected = true;
                }
                if (again)
                {
                    Forward(r);
                    return;
                }
                // VLC no debe ver pedidos de clave ni seguir desvios hacia otro aparato.
                if (code == 401 || (code >= 300 && code < 400))
                {
                    lock (clientLock) Send(toClient, "RTSP/1.0 403 Forbidden\r\nCSeq: " + r.ClientCSeq + "\r\n\r\n", null);
                    return;
                }
                StringBuilder b = new StringBuilder(lines[0]).Append("\r\n");
                b.Append("CSeq: ").Append(r.ClientCSeq).Append("\r\n");
                for (int i = 1; i < lines.Count; i++)
                {
                    if (!Is(lines[i], "CSeq") && !Is(lines[i], "WWW-Authenticate")) b.Append(lines[i]).Append("\r\n");
                }
                b.Append("\r\n");
                lock (clientLock) Send(toClient, b.ToString(), body);
            }

            Request ReadRequest(Stream input, int first)
            {
                List<string> lines = ReadLines(input, first);
                string[] parts = lines[0].Split(' ');
                if (parts.Length != 3) throw new IOException("pedido raro");
                Request r = new Request();
                r.Method = parts[0];
                r.Uri = parts[1];
                r.ClientCSeq = Header(lines, "CSeq") ?? "0";
                r.Body = ReadBody(input, lines);
                r.Headers = lines.GetRange(1, lines.Count - 1);
                r.Headers.RemoveAll(h => Is(h, "CSeq") || Is(h, "Authorization"));
                // El primer pedido se revisa con la direccion local; el resto ya va a la camara.
                if (toCamera != null) r.Uri = CameraUri(r.Uri);
                return r;
            }

            string CameraUri(string uri)
            {
                return uri.StartsWith(relay.localBase, StringComparison.Ordinal)
                    ? "rtsp://" + relay.cameraHost + ":" + relay.cameraPort + "/" + uri.Substring(relay.localBase.Length)
                    : uri;
            }

            string Digest(Request r)
            {
                string ha1 = Md5(relay.user + ":" + challenge.Realm + ":" + relay.password);
                string ha2 = Md5(r.Method + ":" + r.Uri);
                return "Digest username=\"" + relay.user.Replace("\\", "\\\\").Replace("\"", "\\\"")
                    + "\", realm=\"" + challenge.Realm + "\", nonce=\"" + challenge.Nonce
                    + "\", uri=\"" + r.Uri + "\", response=\"" + Md5(ha1 + ":" + challenge.Nonce + ":" + ha2) + "\""
                    + (challenge.Opaque == null ? "" : ", opaque=\"" + challenge.Opaque + "\"");
            }
        }

        static Challenge FindDigest(List<string> lines)
        {
            foreach (string line in lines)
            {
                if (!Is(line, "WWW-Authenticate")) continue;
                string value = line.Substring(line.IndexOf(':') + 1).Trim();
                if (!value.StartsWith("Digest ", StringComparison.OrdinalIgnoreCase)) continue;
                string algorithm = Parameter(value, "algorithm");
                if (algorithm != null && !algorithm.Equals("MD5", StringComparison.OrdinalIgnoreCase)) continue;
                Challenge c = new Challenge();
                c.Realm = Parameter(value, "realm");
                c.Nonce = Parameter(value, "nonce");
                c.Opaque = Parameter(value, "opaque");
                if (c.Realm != null && !string.IsNullOrEmpty(c.Nonce)) return c;
            }
            return null;
        }

        static string Parameter(string header, string name)
        {
            Match m = Regex.Match(header, "[\\s,]" + name + "\\s*=\\s*(?:\"([^\"]*)\"|([^\\s,\"]+))", RegexOptions.IgnoreCase);
            return !m.Success ? null : m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
        }

        static string Md5(string text)
        {
            using (MD5 md5 = MD5.Create())
            {
                return BitConverter.ToString(md5.ComputeHash(Encoding.UTF8.GetBytes(text)))
                    .Replace("-", "").ToLowerInvariant();
            }
        }

        static bool Is(string line, string name)
        {
            return line.Length > name.Length && line[name.Length] == ':'
                && line.StartsWith(name, StringComparison.OrdinalIgnoreCase);
        }

        static string Header(List<string> lines, string name)
        {
            foreach (string line in lines) if (Is(line, name)) return line.Substring(name.Length + 1).Trim();
            return null;
        }

        static void Send(Stream output, string head, byte[] body)
        {
            byte[] h = Encoding.UTF8.GetBytes(head);
            int extra = body == null ? 0 : body.Length;
            byte[] all = new byte[h.Length + extra];
            Buffer.BlockCopy(h, 0, all, 0, h.Length);
            if (extra > 0) Buffer.BlockCopy(body, 0, all, h.Length, extra);
            output.Write(all, 0, all.Length);
        }

        /// <summary>Primera linea y encabezados, sin la linea vacia final.</summary>
        static List<string> ReadLines(Stream input, int first)
        {
            List<string> lines = new List<string>();
            MemoryStream line = new MemoryStream();
            int total = 0;
            for (int b = first; ; b = input.ReadByte())
            {
                if (b < 0) throw new EndOfStreamException();
                if (++total > MaxHeader) throw new IOException("encabezado muy grande");
                if (b == '\r') continue;
                if (b != '\n') { line.WriteByte((byte)b); continue; }
                if (line.Length > 0)
                {
                    lines.Add(Encoding.UTF8.GetString(line.ToArray()));
                    line.SetLength(0);
                }
                else if (lines.Count > 0) return lines;
            }
        }

        static byte[] ReadBody(Stream input, List<string> lines)
        {
            string text = Header(lines, "Content-Length");
            if (text == null) return null;
            int length;
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out length) || length > MaxBody)
            {
                throw new IOException("largo no aceptado");
            }
            byte[] body = new byte[length];
            Fill(input, body, 0);
            return body;
        }

        /// <summary>Un trozo de video dentro de la misma conexion: '$', canal y largo.</summary>
        static byte[] ReadFrame(Stream input)
        {
            byte[] head = new byte[4];
            head[0] = (byte)'$';
            Fill(input, head, 1);
            byte[] frame = new byte[4 + (head[2] << 8 | head[3])];
            Buffer.BlockCopy(head, 0, frame, 0, 4);
            Fill(input, frame, 4);
            return frame;
        }

        static void Fill(Stream input, byte[] data, int from)
        {
            while (from < data.Length)
            {
                int n = input.Read(data, from, data.Length - from);
                if (n <= 0) throw new EndOfStreamException();
                from += n;
            }
        }
    }
}