//! Una imagen en YUV 4:2:0 (lo que usa el compresor de video) y como llegar a ella
//! desde los formatos que entregan las webcams.
use openh264::formats::YUVSource;
use std::time::Instant;

pub struct Frame {
    pub width: usize,
    pub height: usize,
    pub y: Vec<u8>,
    pub u: Vec<u8>,
    pub v: Vec<u8>,
    pub at: Instant,
}

impl YUVSource for Frame {
    fn dimensions(&self) -> (usize, usize) {
        (self.width, self.height)
    }
    fn strides(&self) -> (usize, usize, usize) {
        (self.width, self.width / 2, self.width / 2)
    }
    fn y(&self) -> &[u8] {
        &self.y
    }
    fn u(&self) -> &[u8] {
        &self.u
    }
    fn v(&self) -> &[u8] {
        &self.v
    }
}

impl Frame {
    /// Los dos lados deben ser pares.
    pub fn gray(width: usize, height: usize) -> Frame {
        Frame {
            width,
            height,
            y: vec![128; width * height],
            u: vec![128; width * height / 4],
            v: vec![128; width * height / 4],
            at: Instant::now(),
        }
    }

    pub fn from_nv12(width: usize, height: usize, d: &[u8]) -> Option<Frame> {
        let n = width * height;
        if width % 2 != 0 || height % 2 != 0 || d.len() < n * 3 / 2 {
            return None;
        }
        let mut f = Frame::gray(width, height);
        f.y.copy_from_slice(&d[..n]);
        for (i, uv) in d[n..n * 3 / 2].chunks_exact(2).enumerate() {
            f.u[i] = uv[0];
            f.v[i] = uv[1];
        }
        Some(f)
    }

    pub fn from_yuyv(width: usize, height: usize, d: &[u8]) -> Option<Frame> {
        if width % 2 != 0 || height % 2 != 0 || d.len() < width * height * 2 {
            return None;
        }
        let mut f = Frame::gray(width, height);
        for (row, line) in d.chunks_exact(width * 2).take(height).enumerate() {
            for (i, p) in line.chunks_exact(4).enumerate() {
                f.y[row * width + i * 2] = p[0];
                f.y[row * width + i * 2 + 1] = p[2];
                if row % 2 == 0 {
                    f.u[row / 2 * (width / 2) + i] = p[1];
                    f.v[row / 2 * (width / 2) + i] = p[3];
                }
            }
        }
        Some(f)
    }

    pub fn from_jpeg(d: &[u8]) -> Option<Frame> {
        use zune_jpeg::zune_core::bytestream::ZCursor;
        use zune_jpeg::zune_core::colorspace::ColorSpace;
        use zune_jpeg::zune_core::options::DecoderOptions;
        let options = DecoderOptions::default().jpeg_set_out_colorspace(ColorSpace::YCbCr);
        let mut decoder = zune_jpeg::JpegDecoder::new_with_options(ZCursor::new(d), options);
        let px = decoder.decode().ok()?;
        let info = decoder.info()?;
        let (w, h) = (info.width as usize, info.height as usize);
        // Lados pares: el video 4:2:0 lo exige.
        let (width, height) = (w & !1, h & !1);
        if px.len() < w * h * 3 || width == 0 || height == 0 {
            return None;
        }
        let mut f = Frame::gray(width, height);
        for row in 0..height {
            for col in 0..width {
                let p = &px[(row * w + col) * 3..][..3];
                // JPEG usa 0-255 y el video 16-235.
                f.y[row * width + col] = 16 + (p[0] as u32 * 219 / 255) as u8;
                if row % 2 == 0 && col % 2 == 0 {
                    let i = row / 2 * (width / 2) + col / 2;
                    f.u[i] = (128 + (p[1] as i32 - 128) * 224 / 255) as u8;
                    f.v[i] = (128 + (p[2] as i32 - 128) * 224 / 255) as u8;
                }
            }
        }
        Some(f)
    }

    /// Azul, verde y rojo (0 a 255) de un punto.
    pub fn bgr(&self, x: usize, y: usize) -> [f32; 3] {
        let c = y / 2 * (self.width / 2) + x / 2;
        let l = 1.164 * (self.y[y * self.width + x] as f32 - 16.0);
        let u = self.u[c] as f32 - 128.0;
        let v = self.v[c] as f32 - 128.0;
        [l + 2.017 * u, l - 0.392 * u - 0.813 * v, l + 1.596 * v].map(|n| n.clamp(0.0, 255.0))
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn formats_agree() {
        // 4x2 puntos: brillo 10 a 17, color 90 y 200.
        let nv12 = [10, 11, 12, 13, 14, 15, 16, 17, 90, 200, 90, 200];
        let yuyv = [10, 90, 11, 200, 12, 90, 13, 200, 14, 90, 15, 200, 16, 90, 17, 200];
        let a = Frame::from_nv12(4, 2, &nv12).unwrap();
        let b = Frame::from_yuyv(4, 2, &yuyv).unwrap();
        assert_eq!((&a.y, &a.u, &a.v), (&b.y, &b.u, &b.v));
        assert!(Frame::from_nv12(4, 2, &nv12[..11]).is_none());
        assert!(Frame::from_yuyv(4, 2, &yuyv[..15]).is_none());
        assert!(Frame::from_jpeg(b"no es jpeg").is_none());
    }

    #[test]
    fn colors() {
        let mut f = Frame::gray(2, 2);
        f.y.fill(235);
        assert!(f.bgr(1, 1).iter().all(|c| *c > 253.0));
        f.y.fill(81);
        f.u.fill(90);
        f.v.fill(240);
        let [b, g, r] = f.bgr(0, 0);
        assert!(r > 245.0 && g < 10.0 && b < 10.0, "{b} {g} {r}");
    }
}
