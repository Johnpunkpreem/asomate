using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Asomate
{
    /// <summary>Escucha los eventos de la camara por la red local, sin pasar por Internet.</summary>
    sealed class Detector
    {
        const int SubscriptionMin = 10;
        const long RenewMs = 8 * 60000L;
        const int PullSeconds = 20;
        const long StuckMs = 60000;
        const long MaxRetryMs = 5 * 60000L;
        // La camara puede bloquear el acceso tras varios intentos con mala clave.
        const long AuthRetryMs = 30 * 60000L;
        // Un corte corto no molesta; pasado este tiempo se avisa.
        const long LostMs = 3 * 60000L;

        static readonly Stopwatch Clock = Stopwatch.StartNew();
        public static long Now { get { return Clock.ElapsedMilliseconds; } }

        /// <summary>Principio de cada linea del registro, con el numero de la camara.</summary>
        readonly string log;
        readonly string host;
        readonly string user;
        readonly string password;
        readonly HashSet<string> known = new HashSet<string>();
        Thread thread;
        volatile bool running;
        volatile Onvif onvif;
        volatile string status = "status_off";
        readonly bool anyMotion;
        readonly int lastPort;
        // Ultima vez que cada tipo de deteccion estuvo activa; sin entrada = inactiva.
        readonly Dictionary<string, long> active = new Dictionary<string, long>();
        int knownPort;
        bool seesPeople;
        bool generic;
        long connectedAt;
        // Ultima respuesta de la camara; -1 si aun no hubo ninguna.
        long lastContact = -1;
        // El corte fue corto: lo que se sabia de la camara sigue valiendo.
        bool resumed;
        /// <summary>Al volver la red se reintenta enseguida, sin esperar al proximo turno.</summary>
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        volatile bool rejected;
        // Desde cuando no hay conexion; -1 si la hay.
        long downSince = -1;
        string lostReason;

        /// <summary>Se llama desde otro hilo cuando aparece una persona.</summary>
        public event Action PersonDetected;

        /// <summary>Se llama desde otro hilo si lleva un rato sin conexion, con el motivo (Texts).</summary>
        public event Action<string> Lost;

        /// <summary>
        /// Se llama desde otro hilo con el puerto ONVIF y las direcciones de video
        /// (liviana y mejor; null en las Tapo, que usan rutas conocidas).
        /// </summary>
        public event Action<int, VideoAddress, VideoAddress> CameraFound;

        public Detector(int id, string host, string user, string password, int lastPort, bool anyMotion)
        {
            log = "Directo " + id + ": ";
            this.host = host;
            this.user = user;
            this.password = password;
            this.lastPort = lastPort;
            this.anyMotion = anyMotion;
        }

        /// <summary>Clave de texto (Texts) del estado actual.</summary>
        public string Status { get { return status; } }

        public bool IsConnected { get { return status == "status_connected" || status == "status_motion_only"; } }

        public bool Matches(string h, string u, string p, bool motion)
        {
            return running && host == h && user == u && password == p && anyMotion == motion;
        }

        public void Start()
        {
            running = true;
            thread = new Thread(Run);
            thread.IsBackground = true;
            thread.Name = "directo";
            thread.Start();
        }

        public void Stop()
        {
            running = false;
            status = "status_off";
            Onvif o = onvif;
            if (o != null) ThreadPool.QueueUserWorkItem(_ => o.Close());
            if (thread != null) thread.Interrupt();
        }

        /// <summary>Con la clave rechazada no se insiste: la camara podria bloquear el acceso.</summary>
        public void RetryNow()
        {
            if (!rejected) wake.Set();
        }

        /// <summary>Avisa si ya paso el limite; si no, acorta la espera para avisar a tiempo.</summary>
        long CheckLost(long wait)
        {
            if (downSince < 0) downSince = Now;
            long left = downSince + LostMs - Now;
            if (!rejected && left > 0) return lostReason != null ? wait : Math.Min(wait, left);
            string reason = rejected ? "status_rejected" : "lost_text";
            if (reason == lostReason) return wait;
            lostReason = reason;
            Log.Write(log + "aviso de camara sin conexion");
            Action<string> handler = Lost;
            if (running && handler != null) handler(reason);
            return wait;
        }

        void SetStatus(string key)
        {
            if (running) status = key;
        }

        /// <summary>Averigua el puerto y, si no es una Tapo, de donde sacar el video.</summary>
        void FindCamera()
        {
            int port = onvif.Connect(knownPort > 0 ? knownPort : lastPort);
            generic = port != Onvif.TapoPort;
            if (port == knownPort) return;
            VideoAddress[] streams = { null, null };
            if (generic)
            {
                try
                {
                    streams = onvif.Streams();
                    // La ruta no se anota: en algunas camaras incluye la clave.
                    Log.Write(log + "camara generica, ONVIF " + port + ", video " + streams[1].Port);
                }
                catch (AuthException)
                {
                    throw;
                }
                catch (IOException e)
                {
                    // Los avisos pueden funcionar igual; se conserva lo que ya se sabia.
                    Log.Write(log + "sin direccion de video: " + e.Message);
                    return;
                }
            }
            knownPort = port;
            Action<int, VideoAddress, VideoAddress> handler = CameraFound;
            if (running && handler != null) handler(port, streams[0], streams[1]);
        }

        void Run()
        {
            long retry = 5000;
            while (running)
            {
                long wait;
                try
                {
                    SetStatus("status_connecting");
                    onvif = new Onvif(host, user, password);
                    FindCamera();
                    onvif.Subscribe(SubscriptionMin);
                    if (status != "status_connected" && status != "status_motion_only") Log.Write(log + "conectado");
                    SetStatus("status_connected");
                    retry = 5000;
                    rejected = false;
                    downSince = -1;
                    lostReason = null;
                    connectedAt = Now;
                    resumed = lastContact >= 0 && connectedAt - lastContact < StuckMs;
                    lastContact = connectedAt;
                    long end = connectedAt + RenewMs;
                    while (running && Now < end)
                    {
                        long before = Now;
                        List<OnvifEvent> events = onvif.Pull(PullSeconds);
                        lastContact = Now;
                        foreach (OnvifEvent e in events) Handle(e);
                        // Algunas camaras contestan al instante aunque no haya nada.
                        if (events.Count == 0 && Now - before < 300) Thread.Sleep(300);
                    }
                    onvif.Unsubscribe();
                    continue;
                }
                catch (ThreadInterruptedException)
                {
                    break;
                }
                catch (AuthException)
                {
                    Log.Write(log + "usuario o clave rechazados");
                    SetStatus("status_rejected");
                    rejected = true;
                    wait = AuthRetryMs;
                }
                catch (Exception e)
                {
                    if (!running) break;
                    rejected = false;
                    Log.Write(log + "" + e.GetType().Name + " " + e.Message);
                    SetStatus("status_retrying");
                    if (connectedAt > 0 && Now - connectedAt > 30000)
                    {
                        // Funcionaba y se corto: se vuelve a conectar casi al instante.
                        wait = 200;
                    }
                    else
                    {
                        wait = retry;
                        retry = Math.Min(retry * 2, MaxRetryMs);
                    }
                    connectedAt = 0;
                }
                try
                {
                    wait = CheckLost(wait);
                    // Un aviso de red anterior al rechazo no debe gastar otro intento.
                    if (rejected) wake.Reset();
                    if (wake.WaitOne((int)wait)) retry = 5000;
                }
                catch (ThreadInterruptedException)
                {
                    break;
                }
            }
        }

        void Handle(OnvifEvent e)
        {
            if (known.Count < 50 && known.Add(e.Topic + e.Name))
            {
                Log.Write(log + "tipo de evento " + e.Topic + " " + e.Name);
            }
            Detection kind = Detections.Of(e.Topic, e.Name, e.Value);
            if (kind == Detection.None) return;
            if (kind == Detection.Person && !seesPeople)
            {
                seesPeople = true;
                SetStatus("status_connected");
            }
            if (kind == Detection.Motion && !anyMotion)
            {
                // Se avisa en los ajustes: asi como esta, esta camara no abriria el video nunca.
                if (generic && !seesPeople) SetStatus("status_motion_only");
                return;
            }
            bool now = Detections.IsTrue(e.Value);
            long time = Now;
            // Cada tipo de movimiento lleva su propio estado; las personas comparten uno.
            string key = kind == Detection.Person ? "persona" : e.Topic + " " + e.Name;
            long lastTrue;
            bool wasActive = active.TryGetValue(key, out lastTrue);
            if (!wasActive && active.Count >= 50) return;
            // Solo los cambios: la camara repite el mismo estado muchas veces por segundo.
            if (now != wasActive) Log.Write(log + "" + e.Name + "=" + now + " " + e.Operation);
            // Solo cuenta cuando alguien aparece, no mientras sigue ahi.
            bool appeared = now && (!wasActive || time - lastTrue > StuckMs);
            if (now) active[key] = time;
            else active.Remove(key);
            // "Initialized" recien conectado puede ser el estado previo. Pero la Tapo marca todo asi:
            // si el corte fue corto y antes no habia nadie, es alguien que acaba de llegar.
            bool oldState = e.Operation == "Initialized" && time - connectedAt < 3000
                && (wasActive || !resumed);
            if (!appeared || oldState) return;
            Log.Write(log + (kind == Detection.Person ? "persona detectada" : "movimiento detectado"));
            Action handler = PersonDetected;
            if (handler != null) handler();
        }
    }
}
