using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AsomateWebcam
{
    /// <summary>
    /// Permiso para que los celulares de la red de casa lleguen al motor. Crear la regla exige
    /// administrador, asi que este programa se abre otra vez con ese permiso, la crea y se cierra.
    /// </summary>
    static class Firewall
    {
        const string RuleName = "Asomate Webcam (ventana)";

        public static bool IsAllowed(Settings settings)
        {
            string output;
            return Netsh("show rule name=\"" + RuleName + "\" verbose", out output) == 0
                && output.IndexOf(Engine.FilePath, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Pide el permiso; false si la persona dijo que no o algo fallo.</summary>
        public static bool Request()
        {
            try
            {
                ProcessStartInfo info = new ProcessStartInfo(Application.ExecutablePath, "/cortafuegos \"" + Engine.FilePath + "\"");
                info.Verb = "runas";
                info.UseShellExecute = true;
                using (Process p = Process.Start(info))
                {
                    p.WaitForExit();
                    if (p.ExitCode != 0) Log.Write("Cortafuegos: codigo " + p.ExitCode);
                    return p.ExitCode == 0;
                }
            }
            catch (Win32Exception)
            {
                Log.Write("Cortafuegos: no se dio el permiso");
                return false;
            }
        }

        /// <summary>Ya como administrador. Solo los puertos de la camara y solo desde la misma red.</summary>
        public static int Allow(string program)
        {
            if (!File.Exists(program) || program.IndexOf('"') >= 0
                || !Path.GetFileName(program).Equals("asomate-webcam.exe", StringComparison.OrdinalIgnoreCase)) return 2;
            string ignored;
            // Tambien quita el bloqueo que deja Windows si alguien cancelo su propia pregunta.
            Netsh("delete rule name=all program=\"" + program + "\"", out ignored);
            return Netsh("add rule name=\"" + RuleName + "\" dir=in action=allow protocol=TCP localport=8899,8554"
                + " remoteip=localsubnet profile=any program=\"" + program + "\"", out ignored);
        }

        static int Netsh(string arguments, out string output)
        {
            ProcessStartInfo info = new ProcessStartInfo(
                Path.Combine(Environment.SystemDirectory, "netsh.exe"), "advfirewall firewall " + arguments);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            info.StandardOutputEncoding = Encoding.GetEncoding(
                System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            using (Process p = Process.Start(info))
            {
                output = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                return p.ExitCode;
            }
        }
    }

    static class Startup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "Asomate Webcam";

        /// <summary>Solo para este usuario. Se arregla sola si el programa cambio de carpeta.</summary>
        public static void Sync(bool wanted)
        {
            if (Settings.TestFolder != null) return;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    string command = "\"" + Application.ExecutablePath + "\" /bandeja";
                    if (!wanted) key.DeleteValue(RunName, false);
                    else if (!command.Equals(key.GetValue(RunName))) key.SetValue(RunName, command);
                }
            }
            catch (Exception e)
            {
                Log.Write("Inicio con Windows: " + e.GetType().Name);
            }
        }
    }

    static class Pc
    {
        /// <summary>Direccion de esta PC en la red de casa, o null. Solo redes con router (no las de maquinas virtuales).</summary>
        public static string Address()
        {
            try
            {
                foreach (NetworkInterface card in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (card.OperationalStatus != OperationalStatus.Up) continue;
                    if (card.NetworkInterfaceType != NetworkInterfaceType.Ethernet
                        && card.NetworkInterfaceType != NetworkInterfaceType.GigabitEthernet
                        && card.NetworkInterfaceType != NetworkInterfaceType.Wireless80211) continue;
                    IPInterfaceProperties ip = card.GetIPProperties();
                    bool router = false;
                    foreach (GatewayIPAddressInformation g in ip.GatewayAddresses)
                        if (g.Address.AddressFamily == AddressFamily.InterNetwork && g.Address.ToString() != "0.0.0.0") router = true;
                    if (!router) continue;
                    foreach (UnicastIPAddressInformation a in ip.UnicastAddresses)
                        if (a.Address.AddressFamily == AddressFamily.InterNetwork && IsPrivate(a.Address.GetAddressBytes()))
                            return a.Address.ToString();
                }
            }
            catch (NetworkInformationException)
            {
                // Cambiando de red; se vuelve a mirar en un momento.
            }
            return null;
        }

        static bool IsPrivate(byte[] n)
        {
            return n[0] == 10 || (n[0] == 192 && n[1] == 168) || (n[0] == 172 && n[1] >= 16 && n[1] <= 31);
        }

        /// <summary>Que la PC no se suspenda sola; la pantalla si puede apagarse.</summary>
        public static void KeepAwake(bool on)
        {
            const uint Continuous = 0x80000000, SystemRequired = 1;
            SetThreadExecutionState(on ? Continuous | SystemRequired : Continuous);
        }

        [DllImport("kernel32")]
        static extern uint SetThreadExecutionState(uint flags);
    }
}
