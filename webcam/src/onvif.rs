//! Lo minimo de ONVIF para que las apps encuentren el video y reciban los avisos.
use crate::hub::{Event, Hub, Kind};
use crate::net::{escape, same, Message};
use base64::{engine::general_purpose::STANDARD, Engine};
use roxmltree::{Document, Node};
use sha1::{Digest, Sha1};
use std::collections::HashMap;
use std::io::{BufReader, Write};
use std::net::{IpAddr, TcpStream};
use std::sync::Mutex;
use std::time::{Duration, SystemTime, UNIX_EPOCH};

pub struct Device {
    pub user: String,
    pub password: String,
    pub rtsp_port: u16,
    pub width: usize,
    pub height: usize,
    pub fps: u32,
    pub kbps: u32,
    /// Identificaciones ya usadas: no se aceptan dos veces.
    pub used: Mutex<HashMap<String, u64>>,
}

/// Diferencia de hora aceptada, en segundos. Las apps usan la hora de este equipo.
const CLOCK_SLACK: u64 = 300;
const MAX_USED: usize = 10_000;
const MAX_LIFE: u64 = 3600;
const PERSON: &str = "tns1:RuleEngine/HumanShapeDetector/People";
const MOTION: &str = "tns1:RuleEngine/CellMotionDetector/Motion";

fn seconds(t: SystemTime) -> u64 {
    t.duration_since(UNIX_EPOCH).map(|d| d.as_secs()).unwrap_or(0)
}

/// (anio, mes, dia, hora, minuto, segundo) en UTC.
fn date(t: u64) -> (i64, u64, u64, u64, u64, u64) {
    let (days, rest) = ((t / 86_400) as i64, t % 86_400);
    let z = days + 719_468;
    let era = z / 146_097;
    let doe = z - era * 146_097;
    let yoe = (doe - doe / 1460 + doe / 36_524 - doe / 146_096) / 365;
    let doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
    let mp = (5 * doy + 2) / 153;
    let month = if mp < 10 { mp + 3 } else { mp - 9 };
    let year = yoe + era * 400 + (month <= 2) as i64;
    (year, month as u64, (doy - (153 * mp + 2) / 5 + 1) as u64, rest / 3600, rest / 60 % 60, rest % 60)
}

pub fn iso(t: SystemTime) -> String {
    let (y, m, d, h, min, s) = date(seconds(t));
    format!("{y:04}-{m:02}-{d:02}T{h:02}:{min:02}:{s:02}Z")
}

/// Segundos de una fecha "2026-12-25T17:00:00.123Z".
fn parse_iso(s: &str) -> Option<u64> {
    let n = |r: std::ops::Range<usize>| s.get(r)?.parse::<i64>().ok();
    if !s.is_ascii() || !s.ends_with('Z') {
        return None;
    }
    let (y, m, d) = (n(0..4)?, n(5..7)?, n(8..10)?);
    if !(1970..=9999).contains(&y) || !(1..=12).contains(&m) || !(1..=31).contains(&d) {
        return None;
    }
    let y2 = if m <= 2 { y - 1 } else { y };
    let era = y2 / 400;
    let yoe = y2 - era * 400;
    let doy = (153 * (if m > 2 { m - 3 } else { m + 9 }) + 2) / 5 + d - 1;
    let days = era * 146_097 + yoe * 365 + yoe / 4 - yoe / 100 + doy - 719_468;
    u64::try_from(days * 86_400 + n(11..13)? * 3600 + n(14..16)? * 60 + n(17..19)?).ok()
}

/// "PT20S", "PT10M" o "PT1H" en segundos.
fn duration(s: &str) -> Option<u64> {
    let mut total = 0u64;
    let mut number = String::new();
    for c in s.trim().strip_prefix("PT")?.chars() {
        let unit = match c {
            'H' => 3600.0,
            'M' => 60.0,
            'S' => 1.0,
            _ => {
                number.push(c);
                continue;
            }
        };
        let n: f64 = number.parse().ok()?;
        if !(0.0..1e6).contains(&n) {
            return None;
        }
        total += (n * unit) as u64;
        number.clear();
    }
    number.is_empty().then_some(total)
}

fn text<'a>(node: Node<'a, '_>, name: &str) -> Option<&'a str> {
    node.descendants().find(|n| n.tag_name().name() == name).and_then(|n| n.text()).map(str::trim)
}

impl Device {
    /// WS-Security con resumen: la clave nunca viaja. No se acepta la clave tal cual.
    fn authorized(&self, root: Node, now: u64) -> bool {
        (|| {
            let token = root.descendants().find(|n| n.tag_name().name() == "UsernameToken")?;
            let password = token.descendants().find(|n| n.tag_name().name() == "Password")?;
            if !password.attribute("Type")?.ends_with("#PasswordDigest") {
                return None;
            }
            let nonce = text(token, "Nonce")?;
            let created = text(token, "Created")?;
            let mut sha = Sha1::new();
            sha.update(STANDARD.decode(nonce).ok()?);
            sha.update(created.as_bytes());
            sha.update(self.password.as_bytes());
            let good = STANDARD.encode(sha.finalize());
            let reason = if text(token, "Username")? != self.user {
                "el usuario no es el correcto"
            } else if !same(good.as_bytes(), password.text()?.trim().as_bytes()) {
                "la clave no es la correcta"
            } else if parse_iso(created)?.abs_diff(now) > CLOCK_SLACK {
                "la hora no coincide"
            } else {
                ""
            };
            if !reason.is_empty() {
                crate::log(&format!("Acceso rechazado: {reason}"));
                return None;
            }
            let mut used = self.used.lock().unwrap_or_else(|e| e.into_inner());
            used.retain(|_, t| t.abs_diff(now) <= 2 * CLOCK_SLACK);
            (used.len() < MAX_USED && used.insert(format!("{nonce} {created}"), now).is_none()).then_some(())
        })()
        .is_some()
    }

    fn answer(&self, m: &Message, here: (IpAddr, u16), from: IpAddr, hub: &Hub) -> (u16, String) {
        let fault = |code: u16, sub: &str| {
            (code, format!("<s:Fault><s:Code><s:Value>s:Sender</s:Value><s:Subcode><s:Value>ter:{sub}</s:Value></s:Subcode></s:Code><s:Reason><s:Text xml:lang=\"en\">{sub}</s:Text></s:Reason></s:Fault>"))
        };
        let mut first = m.first.split(' ');
        let (method, path) = (first.next().unwrap_or(""), first.next().unwrap_or(""));
        if method != "POST" {
            return fault(405, "ActionNotSupported");
        }
        let Ok(xml) = std::str::from_utf8(&m.body) else { return fault(400, "WellFormed") };
        let Ok(doc) = Document::parse(xml) else { return fault(400, "WellFormed") };
        let root = doc.root_element();
        let body = root.children().find(|n| n.tag_name().name() == "Body");
        let Some(request) = body.and_then(|b| b.children().find(|n| n.is_element())) else {
            return fault(400, "WellFormed");
        };
        let now = SystemTime::now();
        let name = request.tag_name().name();
        if name == "GetSystemDateAndTime" {
            let (y, mo, d, h, mi, s) = date(seconds(now));
            return (200, format!("<tds:GetSystemDateAndTimeResponse><tds:SystemDateAndTime><tt:DateTimeType>NTP</tt:DateTimeType><tt:DaylightSavings>false</tt:DaylightSavings><tt:UTCDateTime><tt:Time><tt:Hour>{h}</tt:Hour><tt:Minute>{mi}</tt:Minute><tt:Second>{s}</tt:Second></tt:Time><tt:Date><tt:Year>{y}</tt:Year><tt:Month>{mo}</tt:Month><tt:Day>{d}</tt:Day></tt:Date></tt:UTCDateTime></tds:SystemDateAndTime></tds:GetSystemDateAndTimeResponse>"));
        }
        if !self.authorized(root, seconds(now)) {
            std::thread::sleep(Duration::from_millis(500));
            return fault(400, "NotAuthorized");
        }
        let (ip, port) = here;
        let base = format!("http://{ip}:{port}/onvif");
        let life = |tag| text(request, tag).and_then(duration).unwrap_or(600).clamp(10, MAX_LIFE);
        let until = |secs| format!("<wsnt:CurrentTime>{}</wsnt:CurrentTime><wsnt:TerminationTime>{}</wsnt:TerminationTime>", iso(now), iso(now + Duration::from_secs(secs)));
        let subscription = path.rsplit_once("/onvif/sub/").map(|(_, id)| id).unwrap_or("");
        let reply = match name {
            "GetDeviceInformation" => format!("<tds:GetDeviceInformationResponse><tds:Manufacturer>Asomate</tds:Manufacturer><tds:Model>Webcam</tds:Model><tds:FirmwareVersion>{}</tds:FirmwareVersion><tds:SerialNumber>0</tds:SerialNumber><tds:HardwareId>webcam</tds:HardwareId></tds:GetDeviceInformationResponse>", env!("CARGO_PKG_VERSION")),
            "GetCapabilities" => format!("<tds:GetCapabilitiesResponse><tds:Capabilities><tt:Device><tt:XAddr>{base}/device_service</tt:XAddr></tt:Device><tt:Events><tt:XAddr>{base}/events</tt:XAddr><tt:WSSubscriptionPolicySupport>false</tt:WSSubscriptionPolicySupport><tt:WSPullPointSupport>true</tt:WSPullPointSupport><tt:WSPausableSubscriptionManagerInterfaceSupport>false</tt:WSPausableSubscriptionManagerInterfaceSupport></tt:Events><tt:Media><tt:XAddr>{base}/media</tt:XAddr><tt:StreamingCapabilities><tt:RTPMulticast>false</tt:RTPMulticast><tt:RTP_TCP>false</tt:RTP_TCP><tt:RTP_RTSP_TCP>true</tt:RTP_RTSP_TCP></tt:StreamingCapabilities></tt:Media></tds:Capabilities></tds:GetCapabilitiesResponse>"),
            "GetServices" => {
                let one = |ns: &str, path: &str| format!("<tds:Service><tds:Namespace>http://www.onvif.org/ver10/{ns}/wsdl</tds:Namespace><tds:XAddr>{base}/{path}</tds:XAddr><tds:Version><tt:Major>2</tt:Major><tt:Minor>0</tt:Minor></tds:Version></tds:Service>");
                format!("<tds:GetServicesResponse>{}{}{}</tds:GetServicesResponse>", one("device", "device_service"), one("media", "media"), one("events", "events"))
            }
            "GetProfiles" => format!("<trt:GetProfilesResponse><trt:Profiles token=\"video\" fixed=\"true\"><tt:Name>video</tt:Name><tt:VideoSourceConfiguration token=\"vs\"><tt:Name>webcam</tt:Name><tt:UseCount>1</tt:UseCount><tt:SourceToken>webcam</tt:SourceToken><tt:Bounds x=\"0\" y=\"0\" width=\"{w}\" height=\"{h}\"/></tt:VideoSourceConfiguration><tt:VideoEncoderConfiguration token=\"ve\"><tt:Name>h264</tt:Name><tt:UseCount>1</tt:UseCount><tt:Encoding>H264</tt:Encoding><tt:Resolution><tt:Width>{w}</tt:Width><tt:Height>{h}</tt:Height></tt:Resolution><tt:Quality>5</tt:Quality><tt:RateControl><tt:FrameRateLimit>{f}</tt:FrameRateLimit><tt:EncodingInterval>1</tt:EncodingInterval><tt:BitrateLimit>{k}</tt:BitrateLimit></tt:RateControl></tt:VideoEncoderConfiguration></trt:Profiles></trt:GetProfilesResponse>", w = self.width, h = self.height, f = self.fps, k = self.kbps),
            "GetStreamUri" => format!("<trt:GetStreamUriResponse><trt:MediaUri><tt:Uri>rtsp://{ip}:{}/video</tt:Uri><tt:InvalidAfterConnect>false</tt:InvalidAfterConnect><tt:InvalidAfterReboot>false</tt:InvalidAfterReboot><tt:Timeout>PT0S</tt:Timeout></trt:MediaUri></trt:GetStreamUriResponse>", self.rtsp_port),
            "CreatePullPointSubscription" => {
                let secs = life("InitialTerminationTime");
                let Some(id) = hub.subscribe(from, Duration::from_secs(secs)) else { return fault(500, "MaxSubscriptions") };
                format!("<tev:CreatePullPointSubscriptionResponse><tev:SubscriptionReference><wsa:Address>{base}/sub/{id}</wsa:Address></tev:SubscriptionReference>{}</tev:CreatePullPointSubscriptionResponse>", until(secs))
            }
            "PullMessages" => {
                let wait = text(request, "Timeout").and_then(duration).unwrap_or(10).min(60);
                let limit = text(request, "MessageLimit").and_then(|n| n.parse().ok()).unwrap_or(10usize).clamp(1, 50);
                let Some(events) = hub.pull(subscription, Duration::from_secs(wait), limit) else { return fault(400, "InvalidSubscription") };
                let times = format!("<tev:CurrentTime>{0}</tev:CurrentTime><tev:TerminationTime>{0}</tev:TerminationTime>", iso(SystemTime::now()));
                format!("<tev:PullMessagesResponse>{times}{}</tev:PullMessagesResponse>", events.iter().map(message).collect::<String>())
            }
            "Renew" => {
                let secs = life("TerminationTime");
                if !hub.renew(subscription, Duration::from_secs(secs)) { return fault(400, "InvalidSubscription") }
                format!("<wsnt:RenewResponse>{}</wsnt:RenewResponse>", until(secs))
            }
            "Unsubscribe" => {
                hub.unsubscribe(subscription);
                "<wsnt:UnsubscribeResponse/>".into()
            }
            _ => return fault(500, "ActionNotSupported"),
        };
        (200, reply)
    }

    pub fn session(&self, mut stream: TcpStream, hub: &Hub) {
        let (Ok(here), Ok(from)) = (stream.local_addr(), stream.peer_addr()) else { return };
        let Ok(copy) = stream.try_clone() else { return };
        let Ok(m) = Message::read(&mut BufReader::new(copy)) else { return };
        let (code, body) = self.answer(&m, (here.ip(), here.port()), from.ip(), hub);
        // Las respuestas incluyen el mismo MessageID de la pregunta, como pide el protocolo.
        let relates = std::str::from_utf8(&m.body).ok()
            .and_then(|x| Document::parse(x).ok().and_then(|d| text(d.root_element(), "MessageID").map(escape)))
            .map(|id| format!("<wsa:RelatesTo>{id}</wsa:RelatesTo>")).unwrap_or_default();
        let xml = format!("<?xml version=\"1.0\" encoding=\"UTF-8\"?><s:Envelope xmlns:s=\"http://www.w3.org/2003/05/soap-envelope\" xmlns:tt=\"http://www.onvif.org/ver10/schema\" xmlns:tds=\"http://www.onvif.org/ver10/device/wsdl\" xmlns:trt=\"http://www.onvif.org/ver10/media/wsdl\" xmlns:tev=\"http://www.onvif.org/ver10/events/wsdl\" xmlns:wsnt=\"http://docs.oasis-open.org/wsn/b-2\" xmlns:wsa=\"http://www.w3.org/2005/08/addressing\" xmlns:tns1=\"http://www.onvif.org/ver10/topics\" xmlns:ter=\"http://www.onvif.org/ver10/error\"><s:Header>{relates}</s:Header><s:Body>{body}</s:Body></s:Envelope>");
        let status = match code { 200 => "200 OK", 400 => "400 Bad Request", 405 => "405 Method Not Allowed", _ => "500 Internal Server Error" };
        let _ = stream.write_all(format!("HTTP/1.1 {status}\r\nContent-Type: application/soap+xml; charset=utf-8\r\nContent-Length: {}\r\nConnection: close\r\n\r\n{xml}", xml.len()).as_bytes());
    }
}

fn message(e: &Event) -> String {
    let (topic, item) = match e.kind {
        Kind::Person => (PERSON, "IsPeople"),
        Kind::Motion => (MOTION, "IsMotion"),
    };
    format!("<wsnt:NotificationMessage><wsnt:Topic Dialect=\"http://www.onvif.org/ver10/tev/topicExpression/ConcreteSet\">{topic}</wsnt:Topic><wsnt:Message><tt:Message UtcTime=\"{}\" PropertyOperation=\"{}\"><tt:Source><tt:SimpleItem Name=\"VideoSourceConfigurationToken\" Value=\"vs\"/></tt:Source><tt:Data><tt:SimpleItem Name=\"{item}\" Value=\"{}\"/></tt:Data></tt:Message></wsnt:Message></wsnt:NotificationMessage>",
        iso(e.at), if e.initial { "Initialized" } else { "Changed" }, e.on)
}

#[cfg(test)]
mod tests {
    use super::*;

    fn device() -> Device {
        Device { user: "ana".into(), password: "secreta12".into(), rtsp_port: 8554, width: 1280, height: 720, fps: 15, kbps: 1800, used: Default::default() }
    }

    fn signed(pass: &str, created: &str, kind: &str) -> String {
        let mut sha = Sha1::new();
        sha.update(b"0123456789");
        sha.update(created);
        sha.update(pass);
        format!("<E><Security><UsernameToken><Username>ana</Username><Password Type=\"x#{kind}\">{}</Password><Nonce>{}</Nonce><Created>{created}</Created></UsernameToken></Security></E>",
            STANDARD.encode(sha.finalize()), STANDARD.encode(b"0123456789"))
    }

    #[test]
    fn dates() {
        for (t, s) in [(0, "1970-01-01T00:00:00Z"), (951_782_400, "2000-02-29T00:00:00Z"), (1_798_218_296, "2026-12-25T17:04:56Z")] {
            assert_eq!(iso(UNIX_EPOCH + Duration::from_secs(t)), s);
            assert_eq!(parse_iso(s), Some(t));
        }
        assert_eq!(parse_iso("2026-12-25T17:04:56.123Z"), Some(1_798_218_296));
        for bad in ["", "2026", "2026-13-01T00:00:00Z", "ñ026-12-25T17:04:56Z", "2026-12-25T17:04:56"] {
            assert_eq!(parse_iso(bad), None, "{bad}");
        }
        assert_eq!((duration("PT20S"), duration("PT1H10M"), duration("PT"), duration("20"), duration("PT9")), (Some(20), Some(4200), Some(0), None, None));
    }

    #[test]
    fn password_digest() {
        let d = device();
        let now = parse_iso("2026-12-25T17:00:00Z").unwrap();
        let check = |x: &str| d.authorized(Document::parse(x).unwrap().root_element(), now);
        assert!(!check(&signed("mala", "2026-12-25T17:00:01Z", "PasswordDigest")));
        assert!(!check(&signed("secreta12", "2026-12-25T17:00:01Z", "PasswordText")));
        assert!(!check(&signed("secreta12", "2026-12-25T18:00:01Z", "PasswordDigest")), "hora vieja");
        let good = signed("secreta12", "2026-12-25T17:00:01Z", "PasswordDigest");
        assert!(check(&good));
        assert!(!check(&good), "repetida");
        assert!(!check("<E/>"));
    }

    #[test]
    fn asks_for_password() {
        let ask = |body: &str| {
            let raw = format!("POST /onvif/media HTTP/1.1\r\nContent-Length: {}\r\n\r\n{body}", body.len());
            device().answer(&Message::read(&mut raw.as_bytes()).unwrap(), ("127.0.0.1".parse().unwrap(), 1), "127.0.0.1".parse().unwrap(), &Hub::default())
        };
        assert_eq!(ask("<E><Body><GetSystemDateAndTime/></Body></E>").0, 200);
        for private in ["GetProfiles", "GetStreamUri", "CreatePullPointSubscription", "PullMessages", "GetCapabilities"] {
            let (code, text) = ask(&format!("<E><Body><{private}/></Body></E>"));
            assert!(code == 400 && text.contains("NotAuthorized"), "{private}");
        }
        assert_eq!(ask("<!DOCTYPE a [<!ENTITY b \"c\">]><E/>").0, 400);
        assert_eq!(ask("no es xml").0, 400);
    }
}
