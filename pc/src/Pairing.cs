using System;
using System.Collections.Generic;

namespace Asomate
{
    /// <summary>
    /// Lo que copia Asomate Webcam, igual que su QR: asomate://webcam?v=1&h=IP&u=usuario&p=clave&n=nombre
    /// Contiene la clave: no escribirlo en el registro.
    /// </summary>
    sealed class Pairing
    {
        const string Start = "asomate://webcam?";
        public string Host, User, Password, Name;

        /// <summary>Null si el texto no es de Asomate Webcam o le falta algo.</summary>
        public static Pairing Parse(string text)
        {
            text = (text ?? "").Trim();
            if (text.Length > 500 || !text.StartsWith(Start, StringComparison.Ordinal)) return null;
            Dictionary<string, string> values = new Dictionary<string, string>();
            foreach (string part in text.Substring(Start.Length).Split('&'))
            {
                int equal = part.IndexOf('=');
                if (equal > 0) values[part.Substring(0, equal)] = Uri.UnescapeDataString(part.Substring(equal + 1));
            }
            Pairing p = new Pairing();
            string version, name;
            if (!values.TryGetValue("v", out version) || version != "1"
                || !values.TryGetValue("h", out p.Host) || !Settings.IsLocalAddress(p.Host)
                || !values.TryGetValue("u", out p.User) || p.User.Length == 0
                || !values.TryGetValue("p", out p.Password) || p.Password.Length < 8) return null;
            char[] letters = (values.TryGetValue("n", out name) ? name : "").ToCharArray();
            for (int i = 0; i < letters.Length; i++) if (char.IsControl(letters[i])) letters[i] = ' ';
            p.Name = new string(letters).Trim();
            if (p.Name.Length == 0) p.Name = "Webcam";
            if (p.Name.Length > 30) p.Name = p.Name.Substring(0, 30);
            return p;
        }

        /// <summary>La que ya esta guardada: por su clave, que es distinta en cada webcam, o por su direccion. Null si es nueva.</summary>
        public Camera Saved(Settings settings)
        {
            return settings.Cameras.Find(c => c.User == User && c.Password() == Password)
                ?? settings.Cameras.Find(c => c.Host == Host);
        }
    }
}