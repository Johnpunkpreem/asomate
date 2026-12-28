//! Comprime el video en H.264, solo mientras alguien lo mira.
use crate::config::Config;
use crate::frame::Frame;
use crate::hub::{Encoded, Hub};
use openh264::encoder::{BitRate, Encoder, EncoderConfig, FrameRate, UsageType};
use openh264::OpenH264API;
use std::sync::Arc;
use std::time::{Duration, Instant};

fn encoder(c: &Config) -> Result<Encoder, openh264::Error> {
    let settings = EncoderConfig::new()
        .bitrate(BitRate::from_bps(c.kbps * 1000))
        .max_frame_rate(FrameRate::from_hz(c.fps as f32))
        .usage_type(UsageType::CameraVideoRealTime);
    Encoder::with_api_config(OpenH264API::from_source(), settings)
}

/// Separa las partes de un bloque H.264 y quita los prefijos 00 00 01.
fn split(data: &[u8]) -> Vec<Vec<u8>> {
    let mut starts = Vec::new();
    let mut i = 0;
    while i + 3 <= data.len() {
        if data[i..i + 3] == [0, 0, 1] {
            starts.push(i);
            i += 3;
        } else {
            i += 1;
        }
    }
    let mut nals = Vec::new();
    for (n, s) in starts.iter().enumerate() {
        let mut end = starts.get(n + 1).copied().unwrap_or(data.len());
        while end > s + 3 && data[end - 1] == 0 {
            end -= 1;
        }
        if end > s + 3 {
            nals.push(data[s + 3..end].to_vec());
        }
    }
    nals
}

/// SPS y PPS: el reproductor los pide antes de recibir video.
pub fn parameters(c: &Config, width: usize, height: usize) -> Result<(Vec<u8>, Vec<u8>), String> {
    let data = encoder(c)
        .and_then(|mut e| e.encode(&Frame::gray(width, height)).map(|b| b.to_vec()))
        .map_err(|e| e.to_string())?;
    let nals = split(&data);
    let find = |kind| nals.iter().find(|n| n[0] & 31 == kind).cloned();
    match (find(7), find(8)) {
        (Some(sps), Some(pps)) if sps.len() > 3 => Ok((sps, pps)),
        _ => Err("el compresor no dio sus parametros".into()),
    }
}

/// No termina nunca.
pub fn run(c: &Config, hub: &Hub) {
    let step = Duration::from_secs_f64(1.0 / c.fps as f64);
    let epoch = Instant::now();
    loop {
        hub.wait_for_viewers();
        let mut current: Option<(Encoder, usize, usize)> = None;
        let mut last = None;
        let mut next = Instant::now();
        while hub.has_viewers() {
            let Some(f) = hub.frame_after(last, Duration::from_secs(1)) else { continue };
            last = Some(f.at);
            // La webcam da 30 por segundo; se descartan los que sobran.
            if f.at + step / 4 < next {
                continue;
            }
            next = if f.at > next + step { f.at + step } else { next + step };
            if !matches!(&current, Some((_, w, h)) if (*w, *h) == (f.width, f.height)) {
                match encoder(c) {
                    Ok(e) => current = Some((e, f.width, f.height)),
                    Err(e) => {
                        crate::log(&format!("Video: {e}"));
                        std::thread::sleep(Duration::from_secs(2));
                        continue;
                    }
                }
            }
            let Some((e, _, _)) = &mut current else { continue };
            if hub.needs_key() {
                e.force_intra_frame();
            }
            let nals = match e.encode(&*f) {
                Ok(b) => split(&b.to_vec()),
                Err(e) => {
                    crate::log(&format!("Video: {e}"));
                    current = None;
                    continue;
                }
            };
            // El compresor puede saltarse un cuadro para no pasarse del tamano.
            if nals.is_empty() {
                continue;
            }
            let ticks = f.at.saturating_duration_since(epoch).as_micros() * 9 / 100;
            let key = nals.iter().any(|n| n[0] & 31 == 5);
            hub.send(Arc::new(Encoded { nals, time: ticks as u32, key }));
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn splits_both_prefixes() {
        let got = split(&[0, 0, 0, 1, 0x67, 1, 2, 0, 0, 1, 0x68, 3, 0, 0, 0, 1, 0x65, 0, 0, 3, 9]);
        assert_eq!(got, [vec![0x67, 1, 2], vec![0x68, 3], vec![0x65, 0, 0, 3, 9]]);
        assert!(split(&[1, 2, 3]).is_empty());
    }

    #[test]
    fn has_parameters() {
        let (sps, pps) = parameters(&Config::default(), 1280, 720).unwrap();
        assert_eq!((sps[0] & 31, pps[0] & 31), (7, 8));
    }
}
