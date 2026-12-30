//! Lo que comparten los hilos: la ultima imagen, quien esta mirando y los avisos pendientes.
use crate::frame::Frame;
use std::collections::VecDeque;
use std::net::IpAddr;
use std::sync::mpsc::{sync_channel, Receiver, SyncSender};
use std::sync::{Arc, Condvar, Mutex, MutexGuard};
use std::time::{Duration, Instant};

/// Un cuadro comprimido: sus partes (NAL, sin prefijo) y su hora en ticks de 90 kHz.
pub struct Encoded {
    pub nals: Vec<Vec<u8>>,
    pub time: u32,
    pub key: bool,
}

struct Viewer {
    out: SyncSender<Arc<Encoded>>,
    started: bool,
}

#[derive(Clone, Copy, PartialEq, Debug)]
pub enum Kind {
    Person,
    Motion,
}

#[derive(Clone, Copy, PartialEq, Debug)]
pub struct Event {
    pub kind: Kind,
    pub on: bool,
    /// Estado que ya habia al suscribirse, no algo que acaba de pasar.
    pub initial: bool,
    pub at: std::time::SystemTime,
}

struct Subscription {
    id: String,
    queue: VecDeque<Event>,
    until: Instant,
    /// Ultima vez que pregunto si habia avisos.
    seen: Instant,
    from: IpAddr,
}

#[derive(Default)]
struct Events {
    person: bool,
    motion: bool,
    subscriptions: Vec<Subscription>,
}

#[derive(Default)]
pub struct Hub {
    latest: Mutex<Option<Arc<Frame>>>,
    fresh: Condvar,
    viewers: Mutex<Vec<Viewer>>,
    watched: Condvar,
    events: Mutex<Events>,
    happened: Condvar,
}

/// Unos 4 segundos: quien se atrasa mas queda desconectado y vuelve a entrar.
const VIEWER_QUEUE: usize = 60;
const MAX_VIEWERS: usize = 8;
const MAX_SUBSCRIPTIONS: usize = 16;
const MAX_QUEUE: usize = 50;

fn lock<T>(m: &Mutex<T>) -> MutexGuard<'_, T> {
    m.lock().unwrap_or_else(|e| e.into_inner())
}

impl Hub {
    pub fn put_frame(&self, f: Arc<Frame>) {
        *lock(&self.latest) = Some(f);
        self.fresh.notify_all();
    }

    /// Espera una imagen mas nueva que "after".
    pub fn frame_after(&self, after: Option<Instant>, wait: Duration) -> Option<Arc<Frame>> {
        let old = |f: &Option<Arc<Frame>>| match (f, after) {
            (None, _) => true,
            (Some(f), Some(t)) => f.at <= t,
            (Some(_), None) => false,
        };
        let (latest, result) = self
            .fresh
            .wait_timeout_while(lock(&self.latest), wait, |f| old(f))
            .unwrap_or_else(|e| e.into_inner());
        if result.timed_out() { None } else { latest.clone() }
    }

    pub fn add_viewer(&self) -> Option<Receiver<Arc<Encoded>>> {
        let mut viewers = lock(&self.viewers);
        if viewers.len() >= MAX_VIEWERS {
            return None;
        }
        let (out, input) = sync_channel(VIEWER_QUEUE);
        viewers.push(Viewer { out, started: false });
        self.watched.notify_all();
        Some(input)
    }

    /// Sin nadie mirando no se comprime nada.
    pub fn wait_for_viewers(&self) {
        let _guard = self
            .watched
            .wait_while(lock(&self.viewers), |v| v.is_empty())
            .unwrap_or_else(|e| e.into_inner());
    }

    pub fn has_viewers(&self) -> bool {
        !lock(&self.viewers).is_empty()
    }

    /// Alguien acaba de llegar y necesita una imagen completa para empezar.
    pub fn needs_key(&self) -> bool {
        lock(&self.viewers).iter().any(|v| !v.started)
    }

    pub fn send(&self, e: Arc<Encoded>) {
        lock(&self.viewers).retain_mut(|v| {
            if !v.started && !e.key {
                return true;
            }
            v.started = true;
            v.out.try_send(e.clone()).is_ok()
        });
    }

    pub fn set(&self, kind: Kind, on: bool) {
        let mut events = lock(&self.events);
        let state = match kind {
            Kind::Person => &mut events.person,
            Kind::Motion => &mut events.motion,
        };
        if *state == on {
            return;
        }
        *state = on;
        let event = Event { kind, on, initial: false, at: std::time::SystemTime::now() };
        for s in &mut events.subscriptions {
            if s.queue.len() < MAX_QUEUE {
                s.queue.push_back(event);
            }
        }
        self.happened.notify_all();
    }

    /// None si ya hay demasiadas.
    pub fn subscribe(&self, from: IpAddr, life: Duration) -> Option<String> {
        let mut events = lock(&self.events);
        let now = Instant::now();
        events.subscriptions.retain(|s| s.until > now);
        if events.subscriptions.len() >= MAX_SUBSCRIPTIONS {
            return None;
        }
        let id: String = crate::random::<16>().iter().map(|b| format!("{b:02x}")).collect();
        let at = std::time::SystemTime::now();
        let queue = [(Kind::Person, events.person), (Kind::Motion, events.motion)]
            .map(|(kind, on)| Event { kind, on, initial: true, at })
            .into();
        events.subscriptions.push(Subscription { id: id.clone(), queue, until: now + life, seen: now, from });
        Some(id)
    }

    pub fn renew(&self, id: &str, life: Duration) -> bool {
        let mut events = lock(&self.events);
        let found = events.subscriptions.iter_mut().find(|s| s.id == id);
        found.map(|s| s.until = Instant::now() + life).is_some()
    }

    pub fn unsubscribe(&self, id: &str) {
        lock(&self.events).subscriptions.retain(|s| s.id != id);
        self.happened.notify_all();
    }

    /// Cuantos aparatos estan pendientes de los avisos. Uno que se fue sin despedirse deja de contar.
    pub fn listeners(&self) -> usize {
        const GONE: Duration = Duration::from_secs(75);
        let now = Instant::now();
        let events = lock(&self.events);
        let here = events.subscriptions.iter().filter(|s| s.until > now && now - s.seen < GONE);
        // Al reconectarse, un aparato puede tener por un rato dos suscripciones.
        here.map(|s| s.from).collect::<std::collections::HashSet<_>>().len()
    }

    /// Espera avisos hasta "wait". None si la suscripcion no existe o vencio.
    pub fn pull(&self, id: &str, wait: Duration, limit: usize) -> Option<Vec<Event>> {
        let end = Instant::now() + wait;
        let mut events = lock(&self.events);
        loop {
            let now = Instant::now();
            let s = events.subscriptions.iter_mut().find(|s| s.id == id && s.until > now)?;
            s.seen = now;
            if !s.queue.is_empty() || now >= end {
                let n = s.queue.len().min(limit);
                return Some(s.queue.drain(..n).collect());
            }
            events = self
                .happened
                .wait_timeout(events, end - now)
                .unwrap_or_else(|e| e.into_inner())
                .0;
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn events_reach_each_subscriber_once() {
        let hub = Hub::default();
        let minute = Duration::from_secs(60);
        let home: IpAddr = "192.168.1.5".parse().unwrap();
        let other: IpAddr = "192.168.1.6".parse().unwrap();
        let (a, b) = (hub.subscribe(home, minute).unwrap(), hub.subscribe(home, minute).unwrap());
        assert_eq!(hub.listeners(), 1);
        let c = hub.subscribe(other, minute).unwrap();
        assert_eq!(hub.listeners(), 2);
        hub.unsubscribe(&c);
        let first = hub.pull(&a, Duration::ZERO, 20).unwrap();
        assert!(first.len() == 2 && first.iter().all(|e| e.initial && !e.on));
        hub.set(Kind::Person, true);
        hub.set(Kind::Person, true);
        let got = hub.pull(&a, minute, 20).unwrap();
        assert!(got.len() == 1 && got[0].on && !got[0].initial && got[0].kind == Kind::Person);
        assert_eq!(hub.pull(&b, minute, 1).unwrap().len(), 1);
        assert_eq!(hub.pull(&b, minute, 20).unwrap().len(), 2);
        assert!(hub.pull(&a, Duration::ZERO, 20).unwrap().is_empty());
        hub.unsubscribe(&a);
        assert!(hub.pull(&a, minute, 20).is_none());
        let late = hub.subscribe(home, minute).unwrap();
        assert!(hub.pull(&late, minute, 1).unwrap()[0].on);
        let expired = hub.subscribe(home, Duration::ZERO).unwrap();
        assert!(hub.pull(&expired, minute, 1).is_none());
    }

    #[test]
    fn viewers_start_on_key_and_slow_ones_leave() {
        let hub = Hub::default();
        let input = hub.add_viewer().unwrap();
        let e = |key| Arc::new(Encoded { nals: vec![], time: 0, key });
        hub.send(e(false));
        assert!(hub.needs_key() && input.try_recv().is_err());
        hub.send(e(true));
        assert!(!hub.needs_key() && input.try_recv().unwrap().key);
        for _ in 0..=VIEWER_QUEUE {
            hub.send(e(false));
        }
        assert!(!hub.has_viewers());
    }
}
