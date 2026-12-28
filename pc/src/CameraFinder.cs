using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;

namespace Asomate
{
    /// <summary>
    /// Pregunta a cada direccion de la red de casa si es una camara ONVIF. Solo pide la hora:
    /// no envia usuarios ni claves. Se usa cuando la persona lo pide, nunca solo.
    /// </summary>
    static class CameraFinder
    {
        const int Threads = 48;

        /// <summary>Para probar (/red), en lugar de la red de esta PC: "192.168.1.".</summary>
        public static string CustomNetwork;

        /// <summary>Principio de las direcciones de esta PC; solo redes con router (no las de maquinas virtuales).</summary>
        static List<string> Networks()
        {
            List<string> all = new List<string>();
            if (CustomNetwork != null)
            {
                all.Add(CustomNetwork);
                return all;
            }
            foreach (NetworkInterface card in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (card.OperationalStatus != OperationalStatus.Up) continue;
                if (card.NetworkInterfaceType != NetworkInterfaceType.Ethernet
                    && card.NetworkInterfaceType != NetworkInterfaceType.GigabitEthernet
                    && card.NetworkInterfaceType != NetworkInterfaceType.Wireless80211) continue;
                IPInterfaceProperties ip = card.GetIPProperties();
                if (!ip.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork
                    && g.Address.ToString() != "0.0.0.0")) continue;
                foreach (UnicastIPAddressInformation a in ip.UnicastAddresses)
                {
                    string text = a.Address.ToString();
                    if (a.Address.AddressFamily != AddressFamily.InterNetwork || !Settings.IsLocalAddress(text)) continue;
                    string network = text.Substring(0, text.LastIndexOf('.') + 1);
                    if (!all.Contains(network)) all.Add(network);
                }
            }
            return all;
        }

        /// <summary>Tarda unos segundos. "done" se llama desde otro hilo; null si no hay red.</summary>
        public static void Start(Action<List<string>> done)
        {
            Thread main = new Thread(() =>
            {
                List<string> hosts = new List<string>();
                try
                {
                    foreach (string network in Networks())
                        for (int i = 1; i <= 254; i++) hosts.Add(network + i);
                }
                catch (NetworkInformationException e)
                {
                    Log.Write("Buscar: " + e.Message);
                }
                if (hosts.Count == 0)
                {
                    done(null);
                    return;
                }
                List<string> found = new List<string>();
                int next = -1;
                Thread[] threads = new Thread[Threads];
                for (int t = 0; t < Threads; t++)
                {
                    threads[t] = new Thread(() =>
                    {
                        for (int i = Interlocked.Increment(ref next); i < hosts.Count; i = Interlocked.Increment(ref next))
                        {
                            if (Onvif.Find(hosts[i]) > 0) lock (found) found.Add(hosts[i]);
                        }
                    }, 256 * 1024);
                    threads[t].IsBackground = true;
                    threads[t].Start();
                }
                foreach (Thread t in threads) t.Join();
                done(found.OrderBy(h => hosts.IndexOf(h)).ToList());
            });
            main.IsBackground = true;
            main.Start();
        }
    }
}
