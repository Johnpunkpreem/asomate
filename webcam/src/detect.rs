//! Primero se mira si algo se movio, que casi no cuesta; solo entonces se busca a una persona.
use crate::frame::Frame;
use std::sync::Arc;
use std::time::{Duration, Instant};
use tract_onnx::prelude::*;

const SIDE: usize = 416;
static MODEL: &[u8] = include_bytes!("../modelo/yolox_nano.onnx");

pub struct Detector {
    model: Arc<TypedRunnableModel>,
}

impl Detector {
    pub fn new() -> TractResult<Detector> {
        let model = tract_onnx::onnx()
            .model_for_read(&mut std::io::Cursor::new(MODEL))?
            .with_input_fact(0, f32::fact([1, 3, SIDE, SIDE]).into())?
            .into_optimized()?
            .into_runnable()?;
        Ok(Detector { model })
    }

    /// Certeza (0 a 1) de la persona mas clara que haya en la imagen.
    pub fn person(&self, f: &Frame) -> TractResult<f32> {
        // Se reduce sin deformar; lo que sobra queda gris, como en el entrenamiento.
        let scale = (SIDE as f32 / f.width as f32).min(SIDE as f32 / f.height as f32);
        let w = ((f.width as f32 * scale) as usize).min(SIDE);
        let h = ((f.height as f32 * scale) as usize).min(SIDE);
        let mut input = vec![114f32; 3 * SIDE * SIDE];
        for y in 0..h {
            for x in 0..w {
                // Promedio de 4 puntos: menos ruido que tomar uno solo.
                let mut sum = [0f32; 3];
                for (dx, dy) in [(0.25, 0.25), (0.75, 0.25), (0.25, 0.75), (0.75, 0.75)] {
                    let sx = ((x as f32 + dx) / scale) as usize;
                    let sy = ((y as f32 + dy) / scale) as usize;
                    let c = f.bgr(sx.min(f.width - 1), sy.min(f.height - 1));
                    for i in 0..3 {
                        sum[i] += c[i] / 4.0;
                    }
                }
                for i in 0..3 {
                    input[(i * SIDE + y) * SIDE + x] = sum[i];
                }
            }
        }
        let tensor = Tensor::from_shape(&[1, 3, SIDE, SIDE], &input)?;
        let out = self.model.run(tvec!(tensor.into()))?;
        let values = out[0].cast_to::<f32>()?;
        let values = unsafe { values.as_slice_unchecked::<f32>() };
        // Cada fila: caja (4), certeza de que hay algo y una por cada clase; la 0 es "persona".
        Ok(values.chunks_exact(85).map(|r| r[4] * r[5]).fold(0f32, f32::max))
    }
}

const GRID_W: usize = 64;
const GRID_H: usize = 36;

/// Compara cuadritos de brillo con un fondo que se va adaptando.
#[derive(Default)]
pub struct Motion {
    background: Vec<f32>,
}

impl Motion {
    pub fn moved(&mut self, f: &Frame) -> bool {
        let (cw, ch) = (f.width / GRID_W, f.height / GRID_H);
        if cw == 0 || ch == 0 {
            return true;
        }
        let mut now = Vec::with_capacity(GRID_W * GRID_H);
        for gy in 0..GRID_H {
            for gx in 0..GRID_W {
                let (mut sum, mut n) = (0u32, 0u32);
                for y in (gy * ch..(gy + 1) * ch).step_by(2) {
                    for x in (gx * cw..(gx + 1) * cw).step_by(2) {
                        sum += f.y[y * f.width + x] as u32;
                        n += 1;
                    }
                }
                now.push(sum as f32 / n as f32);
            }
        }
        if self.background.len() != now.len() {
            self.background = now;
            return false;
        }
        // Si toda la imagen se aclara u oscurece (una luz, la camara ajustandose) no es movimiento.
        let diffs: Vec<f32> = now.iter().zip(&self.background).map(|(a, b)| a - b).collect();
        let mut sorted = diffs.clone();
        sorted.sort_by(f32::total_cmp);
        let shift = sorted[sorted.len() / 2];
        let changed = diffs.iter().filter(|d| (**d - shift).abs() > 10.0).count();
        for (b, n) in self.background.iter_mut().zip(&now) {
            *b += (n - *b) * 0.1;
        }
        // 12 cuadritos de 2304: una persona lejos ya los supera.
        changed >= 12
    }
}

/// Tiempo sin ver a nadie para darlo por ido.
const GONE: Duration = Duration::from_secs(5);

/// Convierte certezas sueltas en "hay alguien" o "ya no hay nadie".
pub struct Presence {
    threshold: f32,
    hits: u32,
    last: Option<Instant>,
    pub present: bool,
}

impl Presence {
    pub fn new(threshold: f32) -> Presence {
        Presence { threshold, hits: 0, last: None, present: false }
    }

    /// Devuelve Some cuando cambia. Se piden dos cuadros seguidos para no avisar por uno raro.
    pub fn update(&mut self, score: Option<f32>, now: Instant) -> Option<bool> {
        if let Some(s) = score {
            // Quien ya fue visto cuenta con un poco menos de certeza.
            let needed = if self.present { self.threshold * 0.7 } else { self.threshold };
            if s >= needed {
                self.hits += 1;
                self.last = Some(now);
            } else {
                self.hits = 0;
            }
        }
        let next = if self.present {
            self.last.is_some_and(|l| now.duration_since(l) < GONE)
        } else {
            self.hits >= 2
        };
        if next == self.present {
            return None;
        }
        self.present = next;
        self.hits = 0;
        Some(next)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn motion_ignores_light() {
        let mut m = Motion::default();
        let mut f = Frame::gray(1280, 720);
        assert!(!m.moved(&f));
        f.y.fill(170);
        assert!(!m.moved(&f), "un cambio de luz no es movimiento");
        for y in 200..500 {
            f.y[y * 1280 + 600..y * 1280 + 720].fill(30);
        }
        assert!(m.moved(&f));
    }

    #[test]
    fn presence_needs_two_and_expires() {
        let t = Instant::now();
        let s = Duration::from_secs;
        let mut p = Presence::new(0.5);
        assert_eq!(p.update(Some(0.9), t), None);
        assert_eq!(p.update(Some(0.1), t), None);
        assert_eq!(p.update(Some(0.9), t), None);
        assert_eq!(p.update(Some(0.6), t + s(1)), Some(true));
        assert_eq!(p.update(Some(0.4), t + s(4)), None);
        assert_eq!(p.update(None, t + s(8)), None);
        assert_eq!(p.update(Some(0.1), t + s(10)), Some(false));
    }

    #[test]
    fn empty_image_has_nobody() {
        let score = Detector::new().unwrap().person(&Frame::gray(1280, 720)).unwrap();
        assert!(score < 0.2, "{score}");
    }
}
