//! Lo comun de los dos servidores: quien puede entrar, limites de lectura y comparar claves.
use std::io::{self, BufRead, Read};
use std::net::{IpAddr, TcpListener, TcpStream};
use std::sync::atomic::{AtomicUsize, Ordering};
use std::sync::Arc;
use std::time::Duration;

const MAX_LINE: u64 = 4096;
const MAX_LINES: usize = 64;
pub const MAX_BODY: usize = 64 * 1024;

/// Solo la red de casa: aunque el router abra el puerto por error, desde Internet no se entra.
pub fn is_local(ip: IpAddr) -> bool {
    match ip {
        IpAddr::V4(a) => a.is_loopback() || a.is_private(),
        IpAddr::V6(a) => a.is_loopback() || a.to_ipv4_mapped().is_some_and(|a| is_local(a.into())),
    }
}

/// Atiende cada conexion en su hilo, con un maximo a la vez. No termina.
pub fn serve(listener: TcpListener, limit: usize, work: impl Fn(TcpStream) + Send + Sync + 'static) {
    struct Slot(Arc<AtomicUsize>);
    impl Drop for Slot {
        fn drop(&mut self) {
            self.0.fetch_sub(1, Ordering::SeqCst);
        }
    }
    let work = Arc::new(work);
    let open = Arc::new(AtomicUsize::new(0));
    for stream in listener.incoming() {
        let Ok(stream) = stream else {
            std::thread::sleep(Duration::from_millis(100));
            continue;
        };
        if !stream.peer_addr().is_ok_and(|a| is_local(a.ip())) {
            continue;
        }
        open.fetch_add(1, Ordering::SeqCst);
        let slot = Slot(open.clone());
        if open.load(Ordering::SeqCst) > limit {
            continue;
        }
        let _ = stream.set_nodelay(true);
        let _ = stream.set_read_timeout(Some(Duration::from_secs(10)));
        let _ = stream.set_write_timeout(Some(Duration::from_secs(10)));
        let work = work.clone();
        let _ = std::thread::Builder::new().spawn(move || {
            let _slot = slot;
            work(stream);
        });
    }
}

pub struct Message {
    pub first: String,
    headers: Vec<(String, String)>,
    pub body: Vec<u8>,
}

impl Message {
    pub fn header(&self, name: &str) -> Option<&str> {
        self.headers.iter().find(|(n, _)| n.eq_ignore_ascii_case(name)).map(|(_, v)| v.as_str())
    }

    /// Primera linea, encabezados y cuerpo (HTTP y RTSP se escriben igual).
    pub fn read(input: &mut impl BufRead) -> io::Result<Message> {
        let bad = |m| io::Error::new(io::ErrorKind::InvalidData, m);
        let mut line = || -> io::Result<String> {
            let mut raw = Vec::new();
            input.by_ref().take(MAX_LINE).read_until(b'\n', &mut raw)?;
            if raw.last() != Some(&b'\n') {
                return Err(bad("linea cortada o muy larga"));
            }
            let text = String::from_utf8(raw).map_err(|_| bad("texto raro"))?;
            Ok(text.trim_end().to_string())
        };
        let first = line()?;
        let mut headers = Vec::new();
        loop {
            let l = line()?;
            if l.is_empty() {
                break;
            }
            if headers.len() >= MAX_LINES {
                return Err(bad("demasiados encabezados"));
            }
            let (n, v) = l.split_once(':').ok_or_else(|| bad("encabezado raro"))?;
            headers.push((n.trim().to_string(), v.trim().to_string()));
        }
        let mut m = Message { first, headers, body: Vec::new() };
        if let Some(length) = m.header("Content-Length") {
            let length: usize = length.parse().map_err(|_| bad("largo raro"))?;
            if length > MAX_BODY {
                return Err(bad("mensaje muy grande"));
            }
            m.body = vec![0; length];
            input.read_exact(&mut m.body)?;
        }
        Ok(m)
    }
}

/// Tarda lo mismo acierte o no, para no dar pistas.
pub fn same(a: &[u8], b: &[u8]) -> bool {
    a.len() == b.len() && a.iter().zip(b).fold(0, |n, (x, y)| n | (x ^ y)) == 0
}

pub fn escape(s: &str) -> String {
    s.replace('&', "&amp;").replace('<', "&lt;").replace('>', "&gt;").replace('"', "&quot;")
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn only_local() {
        for ip in ["127.0.0.1", "192.168.1.5", "10.1.1.1", "172.16.0.1", "::ffff:192.168.1.5"] {
            assert!(is_local(ip.parse().unwrap()), "{ip}");
        }
        for ip in ["8.8.8.8", "172.32.0.1", "2001:db8::1", "::ffff:8.8.8.8"] {
            assert!(!is_local(ip.parse().unwrap()), "{ip}");
        }
    }

    #[test]
    fn reads_messages() {
        let m = Message::read(&mut &b"POST / HTTP/1.1\r\ncontent-length: 3\r\nA: b:c\r\n\r\nxyz"[..]).unwrap();
        assert_eq!((m.first.as_str(), m.header("a"), m.body.as_slice()), ("POST / HTTP/1.1", Some("b:c"), &b"xyz"[..]));
        for bad in ["", "GET", "GET /\r\nA: b", "GET /\r\nraro\r\n\r\n", "P\r\nContent-Length: 99999999\r\n\r\n", "P\r\nContent-Length: -1\r\n\r\n"] {
            assert!(Message::read(&mut bad.as_bytes()).is_err(), "{bad}");
        }
        assert!(Message::read(&mut vec![b'a'; 9000].as_slice()).is_err());
    }
}
