using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

// Las dll se buscan solo en System32 (libvlc ya esta cargada con su ruta), no junto al programa.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace Asomate
{
    /// <summary>
    /// Reproduce el video con el VLC instalado en la PC (libvlc 3).
    /// Solo se usan unas pocas funciones; la app no trae su propia copia de VLC.
    /// </summary>
    static class Vlc
    {
        public const int Opening = 1, Buffering = 2, Playing = 3, Paused = 4, Stopped = 5,
            Ended = 6, Error = 7;

        static IntPtr instance;
        static string version;

        public static string Version { get { return version; } }

        public static bool Load()
        {
            if (instance != IntPtr.Zero) return true;
            string folder = FindFolder();
            if (folder == null) return false;
            try
            {
                // Con la ruta completa: un libvlc.dll puesto junto a Asomate.exe no se usa.
                SetDllDirectory(folder);
                if (LoadLibraryEx(Path.Combine(folder, "libvlc.dll"), IntPtr.Zero, AlteredSearchPath) == IntPtr.Zero)
                {
                    Log.Write("VLC no se pudo cargar: error " + Marshal.GetLastWin32Error());
                    return false;
                }
                version = Marshal.PtrToStringAnsi(libvlc_get_version());
                string[] args = { "--quiet", "--no-video-title-show", "--no-snapshot-preview",
                    "--no-stats", "--no-osd" };
                instance = libvlc_new(args.Length, args);
            }
            catch (Exception e)
            {
                Log.Write("VLC no se pudo cargar: " + e.GetType().Name);
                return false;
            }
            return instance != IntPtr.Zero;
        }

        static string FindFolder()
        {
            try
            {
                using (RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey key = root.OpenSubKey(@"SOFTWARE\VideoLAN\VLC"))
                {
                    string dir = key == null ? null : key.GetValue("InstallDir") as string;
                    if (dir != null && File.Exists(Path.Combine(dir, "libvlc.dll"))) return dir;
                }
            }
            catch (Exception)
            {
                // Se prueba la carpeta de siempre.
            }
            string usual = Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.ProgramFiles), "VideoLAN", "VLC");
            return File.Exists(Path.Combine(usual, "libvlc.dll")) ? usual : null;
        }

        /// <summary>Empieza a reproducir dentro de la ventana indicada. La url no debe llevar la clave.</summary>
        public static IntPtr Play(string url, IntPtr window)
        {
            IntPtr media = libvlc_media_new_location(instance, url);
            if (media == IntPtr.Zero) return IntPtr.Zero;
            // Por TCP es mas estable en wifi; sin sonido ahorra trabajo.
            libvlc_media_add_option(media, ":rtsp-tcp");
            libvlc_media_add_option(media, ":network-caching=500");
            libvlc_media_add_option(media, ":no-audio");
            IntPtr player = libvlc_media_player_new_from_media(media);
            libvlc_media_release(media);
            if (player == IntPtr.Zero) return IntPtr.Zero;
            libvlc_media_player_set_hwnd(player, window);
            // Los clics llegan a la ventana de la app, que se cierra al tocarla.
            libvlc_video_set_mouse_input(player, 0);
            libvlc_video_set_key_input(player, 0);
            libvlc_media_player_play(player);
            return player;
        }

        public static int State(IntPtr player)
        {
            return libvlc_media_player_get_state(player);
        }

        public static bool HasPicture(IntPtr player)
        {
            uint width, height;
            return libvlc_video_get_size(player, 0, out width, out height) == 0 && width > 0;
        }

        /// <summary>Puede tardar; conviene llamarlo fuera de la ventana.</summary>
        public static void Release(IntPtr player)
        {
            libvlc_media_player_stop(player);
            libvlc_media_player_release(player);
        }

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SetDllDirectory(string path);

        const uint AlteredSearchPath = 0x8;

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibraryEx(string path, IntPtr reserved, uint flags);

        const CallingConvention C = CallingConvention.Cdecl;

        [DllImport("libvlc", CallingConvention = C)]
        static extern IntPtr libvlc_get_version();

        [DllImport("libvlc", CallingConvention = C)]
        static extern IntPtr libvlc_new(int argc,
            [MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPStr)] string[] argv);

        [DllImport("libvlc", CallingConvention = C)]
        static extern IntPtr libvlc_media_new_location(IntPtr instance,
            [MarshalAs(UnmanagedType.LPStr)] string mrl);

        [DllImport("libvlc", CallingConvention = C)]
        static extern void libvlc_media_add_option(IntPtr media,
            [MarshalAs(UnmanagedType.LPStr)] string option);

        [DllImport("libvlc", CallingConvention = C)]
        static extern void libvlc_media_release(IntPtr media);

        [DllImport("libvlc", CallingConvention = C)]
        static extern IntPtr libvlc_media_player_new_from_media(IntPtr media);

        [DllImport("libvlc", CallingConvention = C)]
        static extern void libvlc_media_player_set_hwnd(IntPtr player, IntPtr hwnd);

        [DllImport("libvlc", CallingConvention = C)]
        static extern void libvlc_video_set_mouse_input(IntPtr player, uint on);

        [DllImport("libvlc", CallingConvention = C)]
        static extern void libvlc_video_set_key_input(IntPtr player, uint on);

        [DllImport("libvlc", CallingConvention = C)]
        static extern int libvlc_media_player_play(IntPtr player);

        [DllImport("libvlc", CallingConvention = C)]
        static extern void libvlc_media_player_stop(IntPtr player);

        [DllImport("libvlc", CallingConvention = C)]
        static extern void libvlc_media_player_release(IntPtr player);

        [DllImport("libvlc", CallingConvention = C)]
        static extern int libvlc_media_player_get_state(IntPtr player);

        [DllImport("libvlc", CallingConvention = C)]
        static extern int libvlc_video_get_size(IntPtr player, uint num, out uint width, out uint height);
    }

    /// <summary>Encender y mantener la pantalla mientras se ve el video.</summary>
    static class Power
    {
        const uint EsContinuous = 0x80000000, EsSystemRequired = 1, EsDisplayRequired = 2;

        public static void KeepDisplayOn(bool on)
        {
            SetThreadExecutionState(on ? EsContinuous | EsSystemRequired | EsDisplayRequired : EsContinuous);
        }

        /// <summary>Si nadie uso la PC en un rato, el monitor puede estar apagado: se despierta.</summary>
        public static void WakeDisplay()
        {
            LASTINPUTINFO info = new LASTINPUTINFO();
            info.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref info)) return;
            uint idle = (uint)Environment.TickCount - info.dwTime;
            if (idle < 30000) return;
            // Un movimiento de un punto, ida y vuelta: Windows lo toma como actividad.
            mouse_event(MouseMove, 1, 0, 0, UIntPtr.Zero);
            mouse_event(MouseMove, -1, 0, 0, UIntPtr.Zero);
        }

        const uint MouseMove = 0x0001;

        [StructLayout(LayoutKind.Sequential)]
        struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("kernel32")]
        static extern uint SetThreadExecutionState(uint flags);

        [DllImport("user32")]
        static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

        [DllImport("user32")]
        static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
    }
}
