using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Asomate
{
    /// <summary>
    /// Las ventanas de video: hasta 4 camaras en la primera y otras 4 en la segunda, que se abre solo si hace falta.
    /// Cada una se mueve, se agranda y se cierra por separado.
    /// </summary>
    sealed class VideoWindows
    {
        public const int MaxCameras = 2 * VideoForm.MaxTiles;

        readonly VideoForm first = new VideoForm();
        readonly VideoForm second = new VideoForm();
        readonly VideoForm[] both;

        /// <summary>Se dejo una ventana en otro lugar; el segundo dato dice si es la segunda.</summary>
        public event Action<Rectangle, bool> BoundsChosen;

        public VideoWindows()
        {
            both = new[] { first, second };
            first.Other = second;
            second.Other = first;
            second.IsSecond = true;
            first.BoundsChosen += bounds => Moved(bounds, false);
            second.BoundsChosen += bounds => Moved(bounds, true);
            // Crea la ventana ya, para poder recibir avisos de otros hilos.
            IntPtr unused = first.Handle;
        }

        void Moved(Rectangle bounds, bool isSecond)
        {
            Action<Rectangle, bool> handler = BoundsChosen;
            if (handler != null) handler(bounds, isSecond);
        }

        public void BeginInvoke(Delegate work)
        {
            first.BeginInvoke(work);
        }

        public void Use(Settings settings)
        {
            foreach (VideoForm window in both) window.Use(settings);
        }

        public void Replace()
        {
            foreach (VideoForm window in both) window.Replace();
        }

        public void HideVideo()
        {
            foreach (VideoForm window in both) window.HideVideo();
        }

        /// <summary>Llego un aviso: la camara se suma o, si ya se ve, se alarga su tiempo.</summary>
        public void ShowAlert(Camera camera)
        {
            VideoForm window = both.FirstOrDefault(w => w.Shows(camera.Id)) ?? both.FirstOrDefault(w => !w.IsFull);
            if (window == null)
            {
                // Con las dos llenas, la nueva ocupa el lugar de la que iba a cerrarse antes.
                window = first.NextDeadline <= second.NextDeadline ? first : second;
                window.RemoveNext();
            }
            window.ShowAlert(camera);
        }

        /// <summary>La pidio el usuario: se ve solo esa.</summary>
        public void ShowCamera(Camera camera)
        {
            VideoForm window = second.Shows(camera.Id) ? second : first;
            window.Other.HideVideo();
            window.ShowCamera(camera);
        }

        /// <summary>Todas a la vez, hasta el limite.</summary>
        public void ShowAll(IEnumerable<Camera> cameras)
        {
            Camera[] chosen = cameras.Take(MaxCameras).ToArray();
            foreach (VideoForm window in both) window.KeepOnly(chosen);
            foreach (Camera camera in chosen) ShowAlert(camera);
        }
    }
}
