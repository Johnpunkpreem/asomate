//! Asomate Webcam: convierte una webcam en camara de red con deteccion de personas.
//! Funciona en Windows y Linux; las apps de Asomate la ven como una camara ONVIF generica.
mod camera;
mod config;
mod detect;
mod frame;
mod hub;
mod net;
mod onvif;
mod rtsp;
mod video;
mod window;

use config::Config;
use detect::{Detector, Motion, Presence};
use hub::{Hub, Kind};
use std::io::{IsTerminal, Write};
use std::net::{IpAddr, Ipv4Addr, TcpListener};
use std::path::PathBuf;
use std::sync::{Arc, Mutex};
use std::time::{Duration, Instant};

const HELP: &str = "Asomate Webcam
  asomate-webcam --iniciar           camara para programas de este mismo equipo
  asomate-webcam --red               camara para toda la red de casa (con clave)
  asomate-webcam --listar            muestra las webcams
  asomate-webcam --probar SEGUNDOS   prueba la deteccion, sin red ni guardar imagenes
  asomate-webcam --imagen FOTO.jpg   busca una persona en una foto
Opciones: --ajustes ARCHIVO, --registro ARCHIVO
          --video ARCHIVO.mjpeg      usa un video grabado, repetido, en lugar de la webcam";

/// Archivo del registro cuando trabaja sin ventana.
static LOG: Mutex<Option<PathBuf>> = Mutex::new(None);
const MAX_LOG: u64 = 512 * 1024;

/// Nunca escribir claves.
pub fn log(message: &str) {
    println!("{message}");
    let file = LOG.lock().unwrap_or_else(|e| e.into_inner());
    let Some(path) = file.as_ref() else { return };
    // Una linea por aviso, venga lo que venga en el mensaje.
    let line = format!("{} {}\n", local_time(), message.replace(['\r', '\n'], " "));
    if std::fs::metadata(path).is_ok_and(|m| m.len() > MAX_LOG) {
        let _ = std::fs::rename(path, path.with_extension("anterior.txt"));
    }
    // Sin registro la camara sigue funcionando.
    let _ = std::fs::OpenOptions::new()
        .create(true)
        .append(true)
        .open(path)
        .and_then(|mut f| f.write_all(line.as_bytes()));
}

#[cfg(windows)]
fn local_time() -> String {
    #[link(name = "kernel32")]
    extern "system" {
        fn GetLocalTime(time: *mut [u16; 8]);
    }
    // Anio, mes, dia de la semana, dia, hora, minuto, segundo y milesimas.
    let mut t = [0u16; 8];
    unsafe { GetLocalTime(&mut t) };
    format!("{:04}-{:02}-{:02} {:02}:{:02}:{:02}.{:03}", t[0], t[1], t[3], t[4], t[5], t[6], t[7])
}

#[cfg(not(windows))]
fn local_time() -> String {
    onvif::iso(std::time::SystemTime::now())
}

pub fn random<const N: usize>() -> [u8; N] {
    let mut data = [0; N];
    getrandom::fill(&mut data).expect("el sistema no dio numeros al azar");
    data
}

fn main() {
    if let Err(e) = run() {
        log(&format!("Error: {e}"));
        std::process::exit(1);
    }
}

fn run() -> Result<(), String> {
    let mut path = config::default_path();
    let (mut command, mut video) = (None, None);
    let mut address = Ipv4Addr::LOCALHOST;
    let mut args = std::env::args().skip(1);
    while let Some(a) = args.next() {
        let mut value = || args.next().ok_or(format!("falta el valor de {a}"));
        match a.as_str() {
            "--registro" => *LOG.lock().unwrap_or_else(|e| e.into_inner()) = Some(value()?.into()),
            "--ajustes" => path = PathBuf::from(value()?),
            "--video" => video = Some(PathBuf::from(value()?)),
            "--probar" | "--imagen" => command = Some((a.clone(), value()?)),
            "--direccion" => address = value()?.parse().map_err(|_| "direccion no valida")?,
            "--red" => {
                address = Ipv4Addr::UNSPECIFIED;
                command = Some((a.clone(), String::new()));
            }
            "--listar" | "--iniciar" | "--ventana" => command = Some((a.clone(), String::new())),
            _ => {
                println!("{HELP}");
                return Ok(());
            }
        }
    }
    let Some((command, value)) = command else {
        println!("{HELP}");
        return Ok(());
    };
    match command.as_str() {
        "--red" | "--iniciar" => {
            let (mut config, new) = Config::load(&path).map_err(|e| format!("ajustes: {e}"))?;
            config.video = video;
            println!("ajustes: {}", path.display());
            // Como servicio, lo que se escribe aqui queda en el registro del sistema: sin clave.
            if new && std::io::stdout().is_terminal() {
                println!("Primera vez. Usuario: {}   Clave: {}", config.user, config.password);
            }
            start(config, Some(address))
        }
        // La usa el programa con ventana (webcam/ventana); no esta en la ayuda.
        "--ventana" => window::run(video),
        "--listar" => {
            for c in camera::list()? {
                println!("{c}");
            }
            Ok(())
        }
        "--imagen" => {
            let data = std::fs::read(&value).map_err(|e| e.to_string())?;
            let f = frame::Frame::from_jpeg(&data).ok_or("no es una foto JPEG valida")?;
            let d = Detector::new().map_err(|e| e.to_string())?;
            println!("certeza de persona: {:.2}", d.person(&f).map_err(|e| e.to_string())?);
            Ok(())
        }
        _ => {
            let seconds: u64 = value.parse().map_err(|_| "segundos no validos")?;
            let (mut config, _) = Config::load(&path).map_err(|e| format!("ajustes: {e}"))?;
            config.video = video;
            try_out(&config, Duration::from_secs(seconds))
        }
    }
}

/// Prueba en pantalla: que ve la deteccion y cuanto tarda.
fn try_out(config: &Config, length: Duration) -> Result<(), String> {
    let start = Instant::now();
    let detector = Detector::new().map_err(|e| e.to_string())?;
    println!("modelo listo en {} ms", start.elapsed().as_millis());
    let mut cam = camera::Webcam::open(config)?;
    println!("webcam: {}", cam.describe());
    let (mut motion, mut presence) = (Motion::default(), Presence::new(config.threshold));
    let begin = Instant::now();
    let (mut frames, mut bad, mut moves, mut looks) = (0, 0, 0, 0);
    let (mut spent, mut best) = (Duration::ZERO, 0f32);
    let mut checked = Instant::now();
    while begin.elapsed() < length {
        let Some(f) = cam.next()? else {
            bad += 1;
            continue;
        };
        frames += 1;
        if checked.elapsed() < Duration::from_millis(200) {
            continue;
        }
        checked = Instant::now();
        let moved = motion.moved(&f);
        moves += moved as u32;
        let score = if moved || presence.present {
            let t = Instant::now();
            let s = detector.person(&f).map_err(|e| e.to_string())?;
            spent += t.elapsed();
            looks += 1;
            best = best.max(s);
            Some(s)
        } else {
            None
        };
        if let Some(there) = presence.update(score, Instant::now()) {
            println!(
                "{:5.1} s: {}",
                begin.elapsed().as_secs_f32(),
                if there { "PERSONA" } else { "ya no hay nadie" }
            );
        }
    }
    println!(
        "{frames} cuadros ({bad} danados), {moves} con movimiento, {looks} revisados, {} ms cada uno, certeza maxima {best:.2}",
        spent.as_millis() / looks.max(1) as u128
    );
    Ok(())
}

/// Camara de red: un hilo toma imagenes, otro detecta, otro comprime y dos atienden la red.
/// Sin direccion no abre la red: solo mira y detecta, para probar desde la ventana.
fn start(config: Config, address: Option<Ipv4Addr>) -> Result<(), String> {
    let bind = |port| match address {
        Some(a) => TcpListener::bind((a, port)).map(Some).map_err(|e| format!("puerto {port}: {e}")),
        None => Ok(None),
    };
    let (for_onvif, for_video) = (bind(config.onvif_port)?, bind(config.rtsp_port)?);
    let detector = Detector::new().map_err(|e| e.to_string())?;
    let config = Arc::new(config);
    let hub = Arc::new(Hub::default());
    window::watch_hub(&hub);

    let (c, h) = (config.clone(), hub.clone());
    std::thread::spawn(move || capture(&c, &h));
    // Al encender el equipo la webcam puede tardar; tambien puede estar desconectada u ocupada.
    let waiting = Instant::now();
    let first = loop {
        match hub.frame_after(None, Duration::from_secs(20)) {
            Some(f) => break f,
            None => log("Esperando a la webcam; puede estar desconectada o en uso"),
        }
        if waiting.elapsed() > window::PATIENCE {
            window::give_up()?;
        }
    };
    let (Some(address), Some(for_onvif), Some(for_video)) = (address, for_onvif, for_video) else {
        return watch(&config, &hub, &detector);
    };
    let (sps, pps) = video::parameters(&config, first.width, first.height)?;

    let (c, h) = (config.clone(), hub.clone());
    std::thread::spawn(move || video::run(&c, &h));

    let video = rtsp::Video {
        user: config.user.clone(),
        password: config.password.clone(),
        sps,
        pps,
    };
    let h = hub.clone();
    std::thread::spawn(move || net::serve(for_video, 8, move |s| rtsp::session(s, &video, &h)));

    let device = onvif::Device {
        user: config.user.clone(),
        password: config.password.clone(),
        rtsp_port: config.rtsp_port,
        width: first.width,
        height: first.height,
        fps: config.fps,
        kbps: config.kbps,
        used: Default::default(),
    };
    let h = hub.clone();
    std::thread::spawn(move || net::serve(for_onvif, 32, move |s| device.session(s, &h)));

    let shown = if address.is_unspecified() { "esta IP".into() } else { IpAddr::V4(address).to_string() };
    window::tell("lista", "");
    log(&format!("Lista en {shown}: ONVIF {}, video {}", config.onvif_port, config.rtsp_port));
    watch(&config, &hub, &detector)
}

/// Toma imagenes sin parar; si la webcam se desconecta, la vuelve a abrir.
fn capture(config: &Config, hub: &Hub) {
    let mut said = String::new();
    loop {
        let problem = match camera::Webcam::open(config) {
            Err(e) => e,
            Ok(mut cam) => {
                log(&format!("Webcam: {}", cam.describe()));
                window::tell("camara", &cam.describe());
                said.clear();
                loop {
                    match cam.next() {
                        Ok(Some(f)) => hub.put_frame(Arc::new(f)),
                        Ok(None) => {}
                        Err(e) => break e,
                    }
                }
            }
        };
        window::tell("sin_camara", &problem);
        if problem != said {
            log(&format!("Webcam sin imagen, reintentando: {problem}"));
            said = problem;
        }
        std::thread::sleep(Duration::from_secs(3));
    }
}

fn watch(config: &Config, hub: &Hub, detector: &Detector) -> Result<(), String> {
    const LOOK: Duration = Duration::from_millis(200);
    let (mut motion, mut presence) = (Motion::default(), Presence::new(config.threshold));
    let (mut last, mut moved_at, mut looked_at) = (None, None::<Instant>, None::<Instant>);
    let mut seen = Instant::now();
    loop {
        let begin = Instant::now();
        let frame = hub.frame_after(last, Duration::from_secs(1));
        let now = Instant::now();
        let mut score = None;
        if let Some(f) = frame {
            last = Some(f.at);
            seen = now;
            if motion.moved(&f) {
                moved_at = Some(now);
            }
            // Alguien quieto sigue ahi: se confirma una vez por segundo.
            let still = presence.present && looked_at.is_none_or(|t| now - t >= Duration::from_secs(1));
            if moved_at == Some(now) || still {
                looked_at = Some(now);
                score = Some(detector.person(&f).map_err(|e| e.to_string())?);
            }
        }
        if now - seen > window::PATIENCE {
            window::give_up()?;
        }
        hub.set(Kind::Motion, moved_at.is_some_and(|t| now - t < Duration::from_secs(3)));
        if let Some(there) = presence.update(score, now) {
            hub.set(Kind::Person, there);
            window::tell("persona", if there { "1" } else { "0" });
            log(if there { "Persona detectada" } else { "Ya no hay nadie" });
        }
        std::thread::sleep(LOOK.saturating_sub(begin.elapsed()));
    }
}
