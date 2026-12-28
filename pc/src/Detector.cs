using System;
using System.Collections.Generic;
using System.Diagnostics;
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

        static readonly Stopwatch Clock = Stopwatch.StartNew();
        public static long Now { get { return Clock.ElapsedMilliseconds; } }

        readonly string host;
        readonly string user;
        readonly string password;
        readonly HashSet<string> known = new HashSet<string>();
        Thread thread;
        volatile bool running;
        volatile Onvif onvif;
        volatile string status = "status_off";
        bool person;
        long lastTrue;
        long connectedAt;

        /// <summary>Se llama desde otro hilo cuando aparece una persona.</summary>
        public event Action PersonDetected;

        public Detector(string host, string user, string password)
        {
            this.host = host;
            this.user = user;
            this.password = password;
        }

        /// <summary>Clave de texto (Texts) del estado actual.</summary>
        public string Status { get { return status; } }

        public bool Matches(string h, string u, string p)
        {
            return running && host == h && user == u && password == p;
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

        void SetStatus(string key)
        {
            if (running) status = key;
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
                    onvif.Subscribe(SubscriptionMin);
                    if (status != "status_connected") Log.Write("Directo: conectado");
                    SetStatus("status_connected");
                    retry = 5000;
                    connectedAt = Now;
                    long end = connectedAt + RenewMs;
                    while (running && Now < end)
                    {
                        long before = Now;
                        List<OnvifEvent> events = onvif.Pull(PullSeconds);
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
                    Log.Write("Directo: usuario o clave rechazados");
                    SetStatus("status_rejected");
                    wait = AuthRetryMs;
                }
                catch (Exception e)
                {
                    if (!running) break;
                    Log.Write("Directo: " + e.GetType().Name + " " + e.Message);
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
                    Thread.Sleep((int)wait);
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
                Log.Write("Directo: tipo de evento " + e.Topic + " " + e.Name);
            }
            if (e.Name != "IsPeople") return;
            bool now = string.Equals(e.Value, "true", StringComparison.OrdinalIgnoreCase) || e.Value == "1";
            long time = Now;
            // Solo los cambios: la camara repite el mismo estado muchas veces por segundo.
            if (now != person) Log.Write("Directo: IsPeople=" + now + " " + e.Operation);
            // Solo cuenta cuando alguien aparece, no mientras sigue ahi.
            bool appeared = now && (!person || time - lastTrue > StuckMs);
            person = now;
            if (now) lastTrue = time;
            // "Initialized" recien conectado es el estado previo, no una deteccion nueva.
            bool oldState = e.Operation == "Initialized" && time - connectedAt < 3000;
            if (!appeared || oldState) return;
            Log.Write("Directo: persona detectada");
            Action handler = PersonDetected;
            if (handler != null) handler();
        }
    }
}
