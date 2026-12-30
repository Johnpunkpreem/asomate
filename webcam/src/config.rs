//! Ajustes en un archivo de texto "nombre = valor". La clave queda ahi: ONVIF y RTSP la
//! necesitan para comprobar los resumenes, asi que solo la protegen los permisos del archivo.
use std::path::{Path, PathBuf};
use std::{fs, io};

pub struct Config {
    pub user: String,
    pub password: String,
    pub camera: u32,
    pub width: u32,
    pub height: u32,
    pub fps: u32,
    pub kbps: u32,
    /// Certeza minima (0 a 1) para aceptar que es una persona.
    pub threshold: f32,
    pub onvif_port: u16,
    pub rtsp_port: u16,
    /// Video grabado en lugar de la webcam. Solo por la opcion --video; no se guarda.
    pub video: Option<PathBuf>,
}

impl Default for Config {
    fn default() -> Self {
        Config {
            user: "asomate".into(),
            password: String::new(),
            camera: 0,
            width: 1280,
            height: 720,
            fps: 15,
            kbps: 1800,
            threshold: 0.5,
            onvif_port: 8899,
            rtsp_port: 8554,
            video: None,
        }
    }
}

pub fn default_path() -> PathBuf {
    let base = if cfg!(windows) {
        std::env::var_os("APPDATA").map(PathBuf::from)
    } else {
        std::env::var_os("XDG_CONFIG_HOME")
            .map(PathBuf::from)
            .or_else(|| std::env::var_os("HOME").map(|h| PathBuf::from(h).join(".config")))
    };
    base.unwrap_or_else(|| PathBuf::from("."))
        .join("AsomateWebcam")
        .join("ajustes.txt")
}

impl Config {
    /// Lee los ajustes; la primera vez los crea con una clave al azar. Devuelve si es nueva.
    pub fn load(path: &Path) -> io::Result<(Config, bool)> {
        let text = match fs::read_to_string(path) {
            Ok(t) => t,
            Err(e) if e.kind() == io::ErrorKind::NotFound => {
                let c = Config { password: random_password(), ..Config::default() };
                c.save(path)?;
                return Ok((c, true));
            }
            Err(e) => return Err(e),
        };
        Config::parse(&text)
            .map(|c| (c, false))
            .map_err(|m| io::Error::new(io::ErrorKind::InvalidData, m))
    }

    pub fn parse(text: &str) -> Result<Config, String> {
        fn num<T: std::str::FromStr>(key: &str, v: &str) -> Result<T, String> {
            v.parse().map_err(|_| format!("valor no valido en \"{key}\""))
        }
        let mut c = Config::default();
        for line in text.trim_start_matches('\u{feff}').lines() {
            let line = line.trim();
            if line.is_empty() || line.starts_with('#') {
                continue;
            }
            let (key, v) = line.split_once('=').ok_or("hay una linea sin \"=\"")?;
            let (key, v) = (key.trim(), v.trim());
            match key {
                "usuario" => c.user = v.into(),
                "clave" => c.password = v.into(),
                "camara" => c.camera = num(key, v)?,
                "ancho" => c.width = num(key, v)?,
                "alto" => c.height = num(key, v)?,
                "cuadros" => c.fps = num(key, v)?,
                "kbps" => c.kbps = num(key, v)?,
                "certeza" => c.threshold = num(key, v)?,
                "puerto_onvif" => c.onvif_port = num(key, v)?,
                "puerto_video" => c.rtsp_port = num(key, v)?,
                _ => return Err(format!("ajuste desconocido \"{key}\"")),
            }
        }
        if c.user.is_empty() || c.user.contains(['"', ':', '\\']) {
            return Err("usuario no valido".into());
        }
        if c.password.len() < 8 {
            return Err("la clave debe tener al menos 8 letras".into());
        }
        if !(160..=1920).contains(&c.width) || !(120..=1080).contains(&c.height) {
            return Err("tamano de video no valido".into());
        }
        if !(1..=30).contains(&c.fps) || !(100..=20_000).contains(&c.kbps) {
            return Err("cuadros o kbps no validos".into());
        }
        if !(0.05..=0.99).contains(&c.threshold) {
            return Err("certeza no valida".into());
        }
        Ok(c)
    }

    fn save(&self, path: &Path) -> io::Result<()> {
        if let Some(dir) = path.parent() {
            fs::create_dir_all(dir)?;
        }
        let text = format!(
            "# Asomate Webcam. Este archivo contiene la clave: no lo compartas.\n\
             usuario = {}\nclave = {}\ncamara = {}\nancho = {}\nalto = {}\ncuadros = {}\n\
             kbps = {}\ncerteza = {}\npuerto_onvif = {}\npuerto_video = {}\n",
            self.user, self.password, self.camera, self.width, self.height, self.fps,
            self.kbps, self.threshold, self.onvif_port, self.rtsp_port
        );
        let mut options = fs::OpenOptions::new();
        options.write(true).create_new(true);
        #[cfg(unix)]
        std::os::unix::fs::OpenOptionsExt::mode(&mut options, 0o600);
        io::Write::write_all(&mut options.open(path)?, text.as_bytes())
    }
}

/// Sin letras que se confunden al copiarla a mano en el telefono.
fn random_password() -> String {
    const LETTERS: &[u8; 32] = b"abcdefghjkmnpqrstuvwxyz234567892";
    crate::random::<14>()
        .iter()
        .map(|b| LETTERS[(b % 32) as usize] as char)
        .collect()
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn reads_and_rejects() {
        let c = Config::parse("usuario = ana\n# nota\nclave = a=b=cdefg\ncerteza = 0.6\n").unwrap();
        assert_eq!((c.user.as_str(), c.password.as_str(), c.threshold), ("ana", "a=b=cdefg", 0.6));
        for bad in [
            "clave = corta",
            "clave = 12345678\nancho = x",
            "clave = 12345678\nancho = 99999",
            "clave = 12345678\nusuario = a\"b",
            "clave = 12345678\notra = 1",
            "nada",
        ] {
            assert!(Config::parse(bad).is_err(), "{bad}");
        }
    }
}
