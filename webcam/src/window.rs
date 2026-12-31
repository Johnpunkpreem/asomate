//! Modo "--ventana": obedece al programa con ventana, que es quien guarda los ajustes y la clave.
//! Por la entrada llegan los ajustes ("nombre = valor", hasta una linea "fin") y luego ordenes;
//! por la salida van avisos "@nombre valor". Lo que no empieza con "@" es para el registro.
//! La clave no pasa por la linea de ordenes ni por un archivo. Si la ventana se cierra, termina.
use crate::config::Config;
use crate::frame::Frame;
use crate::hub::Hub;
use base64::{engine::general_purpose::STANDARD, Engine};
use std::io::Write;
use std::net::Ipv4Addr;
use std::path::PathBuf;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::Arc;
use std::time::Duration;

/// Si hay una ventana al otro lado.
static ACTIVE: AtomicBool = AtomicBool::new(false);
/// Si la ventana esta mostrando la imagen.
static PREVIEW: AtomicBool = AtomicBool::new(false);
const PREVIEW_WIDTH: usize = 480;
/// Lo que se espera a una webcam que no da imagen.
pub const PATIENCE: Duration = Duration::from_secs(60);

/// Sin imagen no se vigila nada: con ventana, el motor se cierra para que el telefono avise de que
/// perdio la conexion y para que la ventana lo abra de nuevo desde cero. Sin ventana, sigue esperando.
pub fn give_up() -> Result<(), String> {
    if ACTIVE.load(Ordering::Relaxed) { Err("la webcam no da imagen".into()) } else { Ok(()) }
}

/// Aviso para la ventana. No hace nada si se usa desde la linea de ordenes.
pub fn tell(name: &str, value: &str) {
    if ACTIVE.load(Ordering::Relaxed) {
        let line = format!("@{name} {}\n", value.replace(['\r', '\n'], " "));
        let mut out = std::io::stdout().lock();
        // Si la ventana ya no esta, no queda nadie para quien trabajar.
        if out.write_all(line.as_bytes()).and_then(|_| out.flush()).is_err() {
            std::process::exit(0);
        }
    }
}

pub fn run(video: Option<PathBuf>) -> Result<(), String> {
    ACTIVE.store(true, Ordering::Relaxed);
    let result = obey(video);
    if let Err(e) = &result {
        tell("error", e);
    }
    result
}

fn obey(video: Option<PathBuf>) -> Result<(), String> {
    let mut text = String::new();
    loop {
        let mut line = String::new();
        if std::io::stdin().read_line(&mut line).map_err(|e| e.to_string())? == 0 {
            return Err("faltan los ajustes".into());
        }
        if line.trim() == "fin" {
            break;
        }
        text.push_str(&line);
    }
    let (mut config, address) = settings(&text)?;
    config.video = video;
    std::thread::spawn(move || {
        for line in std::io::stdin().lines().map_while(Result::ok) {
            order(line.trim());
        }
        std::process::exit(0);
    });
    crate::start(config, address)
}

/// Ademas de los ajustes de siempre, "red": "no" (solo probar), "si" o una direccion de este equipo.
fn settings(text: &str) -> Result<(Config, Option<Ipv4Addr>), String> {
    let (mut rest, mut address) = (String::new(), None);
    // .NET antepone la marca de UTF-8 si Windows usa esa codificacion.
    for line in text.trim_start_matches('\u{feff}').lines() {
        match line.split_once('=').map(|(k, v)| (k.trim(), v.trim())) {
            Some(("red", "no")) => address = None,
            Some(("red", "si")) => address = Some(Ipv4Addr::UNSPECIFIED),
            Some(("red", a)) => address = Some(a.parse().map_err(|_| "direccion no valida")?),
            _ => {
                rest.push_str(line);
                rest.push('\n');
            }
        }
    }
    Ok((Config::parse(&rest)?, address))
}

fn order(line: &str) {
    match line.split_once(' ').unwrap_or((line, "")) {
        ("ver", v) => PREVIEW.store(v == "1", Ordering::Relaxed),
        ("qr", text) => tell("qr", &qr(text)),
        _ => {}
    }
}

/// El lado y luego cada punto, por filas: 1 oscuro, 0 claro. Vacio si no cabe.
fn qr(text: &str) -> String {
    let Ok(q) = qrcodegen::QrCode::encode_text(text, qrcodegen::QrCodeEcc::Medium) else {
        return String::new();
    };
    let n = q.size();
    let dots = (0..n * n).map(|i| if q.get_module(i % n, i / n) { '1' } else { '0' });
    format!("{n} {}", dots.collect::<String>())
}

/// Mantiene al dia a la ventana: la imagen (si la pide) y cuantos aparatos estan conectados.
pub fn watch_hub(hub: &Arc<Hub>) {
    if !ACTIVE.load(Ordering::Relaxed) {
        return;
    }
    let h = hub.clone();
    std::thread::spawn(move || {
        let mut last = None;
        loop {
            std::thread::sleep(Duration::from_millis(150));
            if !PREVIEW.load(Ordering::Relaxed) {
                continue;
            }
            if let Some(f) = h.frame_after(last, Duration::from_secs(1)) {
                last = Some(f.at);
                let (width, height, dots) = shrink(&f);
                tell("imagen", &format!("{width} {height} {}", STANDARD.encode(dots)));
            }
        }
    });
    let h = hub.clone();
    std::thread::spawn(move || {
        let mut said = 0;
        loop {
            std::thread::sleep(Duration::from_secs(1));
            let now = h.listeners();
            if now != said {
                tell("conectados", &now.to_string());
                said = now;
            }
        }
    });
}

/// Ancho, alto y puntos en azul, verde y rojo, sin pasar de PREVIEW_WIDTH.
fn shrink(f: &Frame) -> (usize, usize, Vec<u8>) {
    let width = f.width.min(PREVIEW_WIDTH);
    let height = (f.height * width / f.width).max(1);
    let mut dots = Vec::with_capacity(width * height * 3);
    for y in 0..height {
        for x in 0..width {
            dots.extend(f.bgr(x * f.width / width, y * f.height / height).map(|c| c as u8));
        }
    }
    (width, height, dots)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn reads_settings() {
        let key = "clave = 12345678\n";
        assert_eq!(settings(key).unwrap().1, None);
        assert_eq!(settings(&format!("red = no\n{key}")).unwrap().1, None);
        assert_eq!(settings(&format!("red = si\n{key}")).unwrap().1, Some(Ipv4Addr::UNSPECIFIED));
        assert_eq!(settings(&format!("{key}red = 127.0.0.1")).unwrap().1, Some(Ipv4Addr::LOCALHOST));
        assert_eq!(settings(&format!("\u{feff}red = si\n{key}")).unwrap().1, Some(Ipv4Addr::UNSPECIFIED));
        assert!(settings(&format!("{key}red = casa")).is_err());
        assert!(settings("red = si\nclave = corta").is_err());
    }

    #[test]
    fn draws_code() {
        let text = qr("asomate://webcam?v=1&h=192.168.1.5&p=abcdefgh234567&n=C%C3%A1mara");
        let (n, dots) = text.split_once(' ').unwrap();
        let n: usize = n.parse().unwrap();
        assert_eq!(dots.len(), n * n);
        // Esquina de arriba a la izquierda: el cuadro que tienen todos los QR.
        assert!(dots.starts_with("11111110"));
        assert_eq!(qr(&"x".repeat(5000)), "");
    }

    #[test]
    fn shrinks_keeping_shape() {
        let (w, h, dots) = shrink(&Frame::gray(1280, 720));
        assert_eq!((w, h, dots.len()), (480, 270, 480 * 270 * 3));
        let (w, h, _) = shrink(&Frame::gray(160, 120));
        assert_eq!((w, h), (160, 120));
    }
}
