//! La webcam: Media Foundation en Windows y V4L2 en Linux, a traves de nokhwa.
use crate::config::Config;
use crate::frame::Frame;
use nokhwa::utils::{
    ApiBackend, CameraFormat, CameraIndex, FrameFormat, RequestedFormat, RequestedFormatType,
    Resolution,
};
use nokhwa::Camera;
use std::time::{Duration, Instant};

/// Del que menos trabajo da al que mas.
const FORMATS: [FrameFormat; 3] = [FrameFormat::NV12, FrameFormat::YUYV, FrameFormat::MJPEG];

pub fn list() -> Result<Vec<String>, String> {
    nokhwa::query(ApiBackend::Auto)
        .map(|all| all.iter().map(|c| format!("{}: {}", c.index(), c.human_name())).collect())
        .map_err(|e| e.to_string())
}

pub enum Webcam {
    Real(Camera),
    Recorded(Recording),
}

/// Un video grabado (JPEG uno tras otro) que se repite sin fin, para probar sin webcam.
pub struct Recording {
    data: Vec<u8>,
    /// Donde empieza y termina cada imagen.
    images: Vec<(usize, usize)>,
    turn: usize,
    pause: Duration,
    due: Instant,
}

impl Recording {
    fn new(data: Vec<u8>, fps: u32) -> Result<Recording, String> {
        let images = split_jpegs(&data);
        if images.is_empty() {
            return Err("el video no tiene imagenes JPEG; conviertelo a .mjpeg".into());
        }
        let pause = Duration::from_secs(1) / fps.max(1);
        Ok(Recording { data, images, turn: 0, pause, due: Instant::now() })
    }

    /// Al ritmo de una webcam. Si se atraso, no intenta recuperar.
    fn next(&mut self) -> Option<Frame> {
        std::thread::sleep(self.due.saturating_duration_since(Instant::now()));
        self.due = Instant::now().max(self.due + self.pause);
        let (from, to) = self.images[self.turn];
        self.turn = (self.turn + 1) % self.images.len();
        Frame::from_jpeg(&self.data[from..to])
    }
}

/// Cada imagen termina en FFD9 justo antes de la siguiente (FFD8) o del final.
fn split_jpegs(d: &[u8]) -> Vec<(usize, usize)> {
    let (mut found, mut from) = (Vec::new(), 0);
    if !d.starts_with(&[0xFF, 0xD8]) {
        return found;
    }
    for i in 2..d.len().saturating_sub(1) {
        let rest = &d[i + 2..];
        if d[i..i + 2] == [0xFF, 0xD9] && (rest.is_empty() || rest.starts_with(&[0xFF, 0xD8])) {
            found.push((from, i + 2));
            from = i + 2;
        }
    }
    found
}

impl Webcam {
    pub fn open(c: &Config) -> Result<Webcam, String> {
        if let Some(path) = &c.video {
            let data = std::fs::read(path).map_err(|e| format!("{}: {e}", path.display()))?;
            return Recording::new(data, c.fps).map(Webcam::Recorded);
        }
        let mut last = String::from("sin formatos compatibles");
        for format in FORMATS {
            let wanted = CameraFormat::new(Resolution::new(c.width, c.height), format, 30);
            let request =
                RequestedFormat::with_formats(RequestedFormatType::Closest(wanted), &FORMATS);
            match Camera::new(CameraIndex::Index(c.camera), request) {
                Ok(mut camera) => match camera.open_stream() {
                    Ok(()) => return Ok(Webcam::Real(camera)),
                    Err(e) => last = e.to_string(),
                },
                Err(e) => last = e.to_string(),
            }
        }
        Err(last)
    }

    pub fn describe(&self) -> String {
        match self {
            Webcam::Real(c) => format!("{} ({})", c.info().human_name(), c.camera_format()),
            Webcam::Recorded(r) => format!("video grabado ({} imagenes)", r.images.len()),
        }
    }

    /// Espera la siguiente imagen. None si llego danada.
    pub fn next(&mut self) -> Result<Option<Frame>, String> {
        let camera = match self {
            Webcam::Real(c) => c,
            Webcam::Recorded(r) => return Ok(r.next()),
        };
        let buffer = camera.frame().map_err(|e| e.to_string())?;
        let size = buffer.resolution();
        let (w, h) = (size.width() as usize, size.height() as usize);
        Ok(match buffer.source_frame_format() {
            FrameFormat::NV12 => Frame::from_nv12(w, h, buffer.buffer()),
            FrameFormat::YUYV => Frame::from_yuyv(w, h, buffer.buffer()),
            FrameFormat::MJPEG => Frame::from_jpeg(buffer.buffer()),
            _ => None,
        })
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn splits_recording() {
        let a = [0xFF, 0xD8, 1, 0xFF, 0xD9, 2, 0xFF, 0xD9];
        let b = [0xFF, 0xD8, 3, 0xFF, 0xD9];
        let both = [&a[..], &b[..]].concat();
        assert_eq!(split_jpegs(&both), [(0, 8), (8, 13)]);
        // Una imagen a medias al final no cuenta.
        assert_eq!(split_jpegs(&both[..11]), [(0, 8)]);
        assert!(split_jpegs(b"RIFF").is_empty() && split_jpegs(b"").is_empty());
        assert!(Recording::new(b"no es video".to_vec(), 15).is_err());
    }
}
