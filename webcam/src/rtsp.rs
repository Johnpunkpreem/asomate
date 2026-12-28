//! Envio del video (RTSP). Solo dentro de la misma conexion TCP y solo con clave Digest.
use crate::hub::{Encoded, Hub};
use crate::net::{same, Message};
use base64::{engine::general_purpose::STANDARD, Engine};
use md5::{Digest, Md5};
use std::io::{BufRead, BufReader, Read, Write};
use std::net::TcpStream;
use std::sync::{Arc, Mutex};
use std::time::Duration;

const REALM: &str = "Asomate Webcam";
const MAX_PACKET: usize = 1400;
const MAX_FAILURES: u32 = 5;
/// Cuanto puede callar un reproductor que esta recibiendo video.
const QUIET: Duration = Duration::from_secs(90);

pub struct Video {
    pub user: String,
    pub password: String,
    pub sps: Vec<u8>,
    pub pps: Vec<u8>,
}

fn md5(text: &str) -> String {
    Md5::digest(text.as_bytes()).iter().map(|b| format!("{b:02x}")).collect()
}

/// Un valor de 'Digest nombre="valor", ...'.
fn parameter<'a>(header: &'a str, name: &str) -> Option<&'a str> {
    let mut rest = header;
    while let Some(eq) = rest.find('=') {
        let key = rest[..eq].trim_matches([' ', ',']);
        let after = rest[eq + 1..].trim_start();
        let (value, next) = if let Some(quoted) = after.strip_prefix('"') {
            let end = quoted.find('"')?;
            (&quoted[..end], &quoted[end + 1..])
        } else {
            let end = after.find(',').unwrap_or(after.len());
            (after[..end].trim(), &after[end..])
        };
        if key.eq_ignore_ascii_case(name) {
            return Some(value);
        }
        rest = next;
    }
    None
}

fn authorized(v: &Video, nonce: &str, method: &str, header: Option<&str>) -> bool {
    let Some(h) = header.and_then(|h| h.strip_prefix("Digest ")) else { return false };
    let get = |n| parameter(h, n).unwrap_or("");
    if get("username") != v.user || get("nonce") != nonce || get("realm") != REALM {
        return false;
    }
    let ha1 = md5(&format!("{}:{REALM}:{}", v.user, v.password));
    let ha2 = md5(&format!("{method}:{}", get("uri")));
    same(md5(&format!("{ha1}:{nonce}:{ha2}")).as_bytes(), get("response").to_lowercase().as_bytes())
}

/// Parte un cuadro en paquetes RTP ya listos para la conexion ('$', canal, largo).
fn packets(e: &Encoded, channel: u8, ssrc: u32, sequence: &mut u16) -> Vec<u8> {
    let mut out = Vec::new();
    let mut add = |marker: bool, head: &[u8], data: &[u8]| {
        out.extend([b'$', channel]);
        out.extend(((12 + head.len() + data.len()) as u16).to_be_bytes());
        out.extend([0x80, 96 | (marker as u8) << 7]);
        out.extend(sequence.to_be_bytes());
        out.extend(e.time.to_be_bytes());
        out.extend(ssrc.to_be_bytes());
        out.extend(head);
        out.extend(data);
        *sequence = sequence.wrapping_add(1);
    };
    for (i, nal) in e.nals.iter().enumerate() {
        let last_nal = i + 1 == e.nals.len();
        if nal.len() <= MAX_PACKET {
            add(last_nal, &[], nal);
            continue;
        }
        // Muy grande para un paquete: va en trozos (FU-A).
        let (indicator, kind) = (nal[0] & 0x60 | 28, nal[0] & 31);
        let count = nal[1..].len().div_ceil(MAX_PACKET);
        for (n, part) in nal[1..].chunks(MAX_PACKET).enumerate() {
            let (first, last) = (n == 0, n + 1 == count);
            let header = kind | (first as u8) << 7 | (last as u8) << 6;
            add(last_nal && last, &[indicator, header], part);
        }
    }
    out
}

fn channel(transport: &str) -> Option<u8> {
    if !transport.to_ascii_uppercase().contains("RTP/AVP/TCP") {
        return None;
    }
    let pair = transport.split(';').find_map(|p| p.trim().strip_prefix("interleaved="));
    match pair {
        None => Some(0),
        Some(p) => p.split('-').next()?.parse().ok().filter(|c| *c < 255),
    }
}

pub fn session(stream: TcpStream, v: &Video, hub: &Hub) {
    let _ = talk(stream, v, hub);
}

fn talk(stream: TcpStream, v: &Video, hub: &Hub) -> std::io::Result<()> {
    let hex = |b: &[u8]| b.iter().map(|b| format!("{b:02x}")).collect::<String>();
    let nonce = hex(&crate::random::<16>());
    let session = hex(&crate::random::<8>());
    let address = stream.local_addr()?;
    let mut input = BufReader::new(stream.try_clone()?);
    // El video y las respuestas comparten la conexion: nunca a la vez.
    let output = Arc::new(Mutex::new(stream.try_clone()?));
    let mut selected = None;
    let mut playing = false;
    let mut failures = 0;
    std::thread::scope(|scope| {
        let result = (|| loop {
            let first = match input.fill_buf()?.first() {
                None => return Ok(()),
                Some(b) => *b,
            };
            if first == b'$' {
                let mut head = [0; 4];
                input.read_exact(&mut head)?;
                let length = u16::from_be_bytes([head[2], head[3]]) as u64;
                std::io::copy(&mut input.by_ref().take(length), &mut std::io::sink())?;
                continue;
            }
            let m = Message::read(&mut input)?;
            let method = m.first.split(' ').next().unwrap_or("").to_string();
            let cseq: u32 = m.header("CSeq").and_then(|c| c.parse().ok()).unwrap_or(0);
            let answer = |status: &str, extra: &str, body: &str| {
                let length = if body.is_empty() { String::new() } else { format!("Content-Length: {}\r\n", body.len()) };
                let text = format!("RTSP/1.0 {status}\r\nCSeq: {cseq}\r\n{extra}{length}\r\n{body}");
                output.lock().unwrap_or_else(|e| e.into_inner()).write_all(text.as_bytes())
            };
            if method == "OPTIONS" {
                answer("200 OK", "Public: OPTIONS, DESCRIBE, SETUP, PLAY, GET_PARAMETER, TEARDOWN\r\n", "")?;
                continue;
            }
            if !authorized(v, &nonce, &method, m.header("Authorization")) {
                failures += 1;
                if failures > 1 {
                    // La primera vez es normal: el reproductor aun no sabe que hace falta clave.
                    std::thread::sleep(Duration::from_millis(500));
                }
                answer("401 Unauthorized", &format!("WWW-Authenticate: Digest realm=\"{REALM}\", nonce=\"{nonce}\"\r\n"), "")?;
                if failures >= MAX_FAILURES {
                    return Ok(());
                }
                continue;
            }
            match method.as_str() {
                "DESCRIBE" => {
                    let sdp = format!(
                        "v=0\r\no=- 1 1 IN IP4 {ip}\r\ns=Asomate\r\nc=IN IP4 0.0.0.0\r\nt=0 0\r\na=control:*\r\n\
                         m=video 0 RTP/AVP 96\r\na=rtpmap:96 H264/90000\r\n\
                         a=fmtp:96 packetization-mode=1;profile-level-id={level};sprop-parameter-sets={sps},{pps}\r\n\
                         a=control:trackID=0\r\n",
                        ip = address.ip(), level = hex(&v.sps[1..4]),
                        sps = STANDARD.encode(&v.sps), pps = STANDARD.encode(&v.pps));
                    answer("200 OK", &format!("Content-Type: application/sdp\r\nContent-Base: rtsp://{address}/video/\r\n"), &sdp)?;
                }
                "SETUP" => match channel(m.header("Transport").unwrap_or("")) {
                    Some(c) => {
                        selected = Some(c);
                        answer("200 OK", &format!("Transport: RTP/AVP/TCP;unicast;interleaved={c}-{}\r\nSession: {session};timeout=60\r\n", c + 1), "")?;
                    }
                    None => answer("461 Unsupported Transport", "", "")?,
                },
                "PLAY" => {
                    let Some(c) = selected else {
                        answer("455 Method Not Valid in This State", "", "")?;
                        continue;
                    };
                    let frames = if playing { None } else { hub.add_viewer() };
                    if !playing && frames.is_none() {
                        answer("453 Not Enough Bandwidth", "", "")?;
                        return Ok(());
                    }
                    answer("200 OK", &format!("Session: {session}\r\nRange: npt=0.000-\r\n"), "")?;
                    let Some(frames) = frames else { continue };
                    playing = true;
                    // El reproductor puede pasar un rato sin decir nada. Se cambia justo donde se lee:
                    // en Windows cada copia de la conexion tiene su propio limite.
                    input.get_ref().set_read_timeout(Some(QUIET))?;
                    let (output, stream) = (output.clone(), &stream);
                    scope.spawn(move || {
                        let ssrc = u32::from_be_bytes(crate::random::<4>());
                        let mut sequence = u16::from_be_bytes(crate::random::<2>());
                        while let Ok(e) = frames.recv() {
                            let data = packets(&e, c, ssrc, &mut sequence);
                            if output.lock().unwrap_or_else(|e| e.into_inner()).write_all(&data).is_err() {
                                break;
                            }
                        }
                        // Se atraso o se corto: que el reproductor vuelva a entrar.
                        let _ = stream.shutdown(std::net::Shutdown::Both);
                    });
                }
                "GET_PARAMETER" | "SET_PARAMETER" => answer("200 OK", &format!("Session: {session}\r\n"), "")?,
                "TEARDOWN" => {
                    answer("200 OK", "", "")?;
                    return Ok(());
                }
                _ => answer("501 Not Implemented", "", "")?,
            }
        })();
        // Al cerrar, el hilo del video falla al escribir y termina.
        let _ = stream.shutdown(std::net::Shutdown::Both);
        result
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    fn video() -> Video {
        Video { user: "ana".into(), password: "secreta12".into(), sps: vec![0x67, 66, 0, 31], pps: vec![0x68] }
    }

    #[test]
    fn digest() {
        let v = video();
        let make = |pass: &str, method: &str| {
            let r = md5(&format!("{}:n1:{}", md5(&format!("ana:{REALM}:{pass}")), md5(&format!("{method}:rtsp://x/a=b,c"))));
            format!("Digest username=\"ana\", realm=\"{REALM}\", nonce=\"n1\", uri=\"rtsp://x/a=b,c\", response=\"{r}\"")
        };
        assert!(authorized(&v, "n1", "PLAY", Some(&make("secreta12", "PLAY"))));
        assert!(!authorized(&v, "n2", "PLAY", Some(&make("secreta12", "PLAY"))));
        assert!(!authorized(&v, "n1", "PLAY", Some(&make("secreta12", "SETUP"))));
        assert!(!authorized(&v, "n1", "PLAY", Some(&make("otra", "PLAY"))));
        assert!(!authorized(&v, "n1", "PLAY", Some("Basic YW5hOnNlY3JldGExMg==")));
        assert!(!authorized(&v, "n1", "PLAY", None));
        assert!(!authorized(&v, "n1", "PLAY", Some("Digest username=\"ana")));
    }

    #[test]
    fn splits_big_frames() {
        let big: Vec<u8> = std::iter::once(0x65).chain((0..3000).map(|i| i as u8)).collect();
        let e = Encoded { nals: vec![vec![0x67, 1], big.clone()], time: 7, key: true };
        let mut sequence = 65535;
        let data = packets(&e, 0, 1, &mut sequence);
        let (mut at, mut rebuilt, mut markers) = (0, vec![0x65], Vec::new());
        while at < data.len() {
            assert_eq!(data[at], b'$');
            let length = u16::from_be_bytes([data[at + 2], data[at + 3]]) as usize;
            let p = &data[at + 4..at + 4 + length];
            markers.push(p[1] >> 7);
            if p[12] & 31 == 28 {
                rebuilt.extend(&p[14..]);
            }
            at += 4 + length;
        }
        assert_eq!((markers, sequence), (vec![0, 0, 0, 1], 3));
        assert_eq!(rebuilt, big);
    }

    /// El limite corto de la entrada no debe cortar a quien ya esta mirando.
    #[test]
    fn quiet_player_keeps_watching() {
        let listener = std::net::TcpListener::bind("127.0.0.1:0").unwrap();
        let mut player = TcpStream::connect(listener.local_addr().unwrap()).unwrap();
        let server = listener.accept().unwrap().0;
        server.set_read_timeout(Some(Duration::from_secs(1))).unwrap();
        let hub = Arc::new(Hub::default());
        let h = hub.clone();
        std::thread::spawn(move || session(server, &video(), &h));
        player.set_read_timeout(Some(Duration::from_secs(5))).unwrap();
        let mut input = BufReader::new(player.try_clone().unwrap());
        player.write_all(b"DESCRIBE rtsp://x/ RTSP/1.0\r\nCSeq: 1\r\n\r\n").unwrap();
        let m = Message::read(&mut input).unwrap();
        let nonce = parameter(m.header("WWW-Authenticate").unwrap(), "nonce").unwrap().to_string();
        for (method, extra) in [("SETUP", "Transport: RTP/AVP/TCP;interleaved=0-1\r\n"), ("PLAY", "")] {
            let r = md5(&format!("{}:{nonce}:{}", md5(&format!("ana:{REALM}:secreta12")), md5(&format!("{method}:u"))));
            let text = format!("{method} u RTSP/1.0\r\nCSeq: 2\r\n{extra}Authorization: Digest username=\"ana\", realm=\"{REALM}\", nonce=\"{nonce}\", uri=\"u\", response=\"{r}\"\r\n\r\n");
            player.write_all(text.as_bytes()).unwrap();
            assert!(Message::read(&mut input).unwrap().first.contains("200"), "{method}");
        }
        std::thread::sleep(Duration::from_millis(2500));
        hub.send(Arc::new(Encoded { nals: vec![vec![0x65, 1, 2]], time: 0, key: true }));
        let mut got = [0; 19];
        input.read_exact(&mut got).expect("se corto el video");
        assert_eq!((got[0], &got[16..]), (b'$', &[0x65, 1, 2][..]));
    }

    #[test]
    fn only_tcp() {
        assert_eq!(channel("RTP/AVP/TCP;unicast;interleaved=2-3"), Some(2));
        assert_eq!(channel("RTP/AVP;unicast;client_port=5000-5001"), None);
        assert_eq!(channel("RTP/AVP/TCP;interleaved=999-1000"), None);
    }
}
