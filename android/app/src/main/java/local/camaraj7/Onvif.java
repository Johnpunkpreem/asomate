package local.camaraj7;

import android.util.Base64;
import android.util.Xml;

import org.xmlpull.v1.XmlPullParser;
import org.xmlpull.v1.XmlPullParserException;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.InetSocketAddress;
import java.net.Socket;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.security.GeneralSecurityException;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Calendar;
import java.util.Date;
import java.util.List;
import java.util.Locale;
import java.util.TimeZone;
import java.util.UUID;

/**
 * Cliente ONVIF minimo: encontrar el puerto, pedir las direcciones de video y recibir eventos.
 * La clave nunca viaja tal cual; se envia un resumen (WS-Security PasswordDigest).
 */
final class Onvif {
    static final class Event {
        String topic = "";
        String operation = "";
        String name = "";
        String value = "";
    }

    /** La camara rechazo el usuario o la clave. */
    static final class AuthException extends IOException {
        AuthException() { super("no autorizado"); }
    }

    /** Direccion de video dentro de la camara: puerto y ruta (con lo que siga al "?"). */
    static final class Stream {
        final int port;
        final String path;
        Stream(int port, String path) { this.port = port; this.path = path; }
    }

    /** Un perfil de video de la camara. */
    private static final class Profile {
        String token = "";
        String source = "";
        String encoding = "";
        long pixels;
    }

    /** Tapo usa 2020 y rutas de video conocidas; no hace falta preguntarle nada mas. */
    static final int TAPO_PORT = 2020;
    /** Puertos ONVIF usuales en camaras genericas, del mas comun al menos comun. */
    private static final int[] PORTS = {TAPO_PORT, 80, 8899, 8000, 8080, 5000, 8999, 6688};
    private static final int MAX_RESPONSE = 256 * 1024;
    private static final String EVENTS =
            "http://www.onvif.org/ver10/events/wsdl/";
    private static final String MEDIA = "http://www.onvif.org/ver10/media/wsdl";
    private static final String SCHEMA = "http://www.onvif.org/ver10/schema";

    private final String host;
    private final String user;
    private final String password;
    private final SecureRandom random = new SecureRandom();
    private long clockOffset;
    private URL device;
    private URL subscription;
    private volatile HttpURLConnection current;
    private volatile boolean closed;

    Onvif(String host, String user, String password) {
        this.host = host;
        this.user = user;
        this.password = password;
    }

    /** Corta cualquier espera en curso. */
    void close() {
        closed = true;
        HttpURLConnection c = current;
        if (c != null) c.disconnect();
    }

    /**
     * Busca en que puerto habla ONVIF la camara y toma su hora. Primero prueba el que funciono
     * la ultima vez (0 si no hay). Sin clave: solo se pregunta la hora.
     */
    int connect(int lastPort) throws IOException {
        int first = lastPort > 0 ? lastPort : TAPO_PORT;
        IOException failure = null;
        URL locked = null;
        for (int i = -1; i < PORTS.length; i++) {
            int port = i < 0 ? first : PORTS[i];
            if (i >= 0 && port == first) continue;
            if (closed) throw new IOException("cerrado");
            URL url = new URL("http", host, port, "/onvif/device_service");
            try (Socket probe = new Socket()) {
                probe.connect(new InetSocketAddress(host, port), i < 0 ? 5_000 : 1_500);
            } catch (IOException e) {
                if (failure == null) failure = e;
                continue;
            }
            try {
                readClock(url);
                device = url;
                return port;
            } catch (AuthException e) {
                // Puede ser una camara que pide clave hasta para la hora, u otro servicio web.
                if (locked == null) locked = url;
            } catch (IOException e) {
                if (failure == null) failure = e;
            }
        }
        if (locked == null) throw failure;
        clockOffset = 0;
        device = locked;
        return locked.getPort();
    }

    /** Para buscar camaras: el puerto en que contesta ONVIF, o 0. No envia usuario ni clave. */
    static int find(String host) {
        for (int port : PORTS) {
            try (Socket probe = new Socket()) {
                probe.connect(new InetSocketAddress(host, port), 400);
            } catch (IOException e) {
                continue;
            }
            try {
                new Onvif(host, "", "").readClock(new URL("http", host, port, "/onvif/device_service"));
                return port;
            } catch (AuthException e) {
                // En estos puertos suele haber paginas web con clave que no son camaras.
                if (port != 80 && port != 8080) return port;
            } catch (IOException e) {
                // Otro servicio usa ese puerto.
            }
        }
        return 0;
    }

    /** Direcciones de video que da la camara: {la mas liviana, la de mejor calidad}. */
    Stream[] streams() throws IOException {
        URL media = service("Media");
        List<Profile> profiles = parseProfiles(call(media, null,
                "<GetProfiles xmlns=\"" + MEDIA + "\"/>", 8_000));
        Profile low = null;
        Profile high = null;
        for (Profile p : profiles) {
            // Con varios lentes o canales se usa el primero.
            if (!p.source.equals(profiles.get(0).source)) continue;
            if (p.pixels == 0 || "JPEG".equalsIgnoreCase(p.encoding)) continue;
            if (low == null || p.pixels < low.pixels) low = p;
            if (high == null || p.pixels > high.pixels) high = p;
        }
        if (low == null) {
            if (profiles.isEmpty()) throw new IOException("sin perfiles de video");
            low = high = profiles.get(0);
        }
        Stream best = streamOf(media, high);
        return new Stream[] {low == high ? best : streamOf(media, low), best};
    }

    private Stream streamOf(URL media, Profile profile) throws IOException {
        String reply = call(media, null, "<GetStreamUri xmlns=\"" + MEDIA + "\"><StreamSetup>"
                + "<Stream xmlns=\"" + SCHEMA + "\">RTP-Unicast</Stream>"
                + "<Transport xmlns=\"" + SCHEMA + "\"><Protocol>RTSP</Protocol></Transport>"
                + "</StreamSetup><ProfileToken>" + escape(profile.token)
                + "</ProfileToken></GetStreamUri>", 8_000);
        return parseStream(textOf(reply, null, "Uri"));
    }

    /** Solo se aceptan el puerto y la ruta: ni otra direccion IP ni un usuario ajeno. */
    static Stream parseStream(String address) throws IOException {
        String url = address == null ? "" : address.trim();
        if (!url.regionMatches(true, 0, "rtsp://", 0, 7) || url.length() > 1_000) {
            throw new IOException("direccion de video no aceptada");
        }
        for (int i = 0; i < url.length(); i++) {
            if (url.charAt(i) <= 32 || url.charAt(i) >= 127) {
                throw new IOException("direccion de video no aceptada");
            }
        }
        int slash = url.indexOf('/', 7);
        String server = slash < 0 ? url.substring(7) : url.substring(7, slash);
        server = server.substring(server.lastIndexOf('@') + 1);
        int colon = server.lastIndexOf(':');
        int port = 554;
        if (colon >= 0) {
            try {
                port = Integer.parseInt(server.substring(colon + 1));
            } catch (NumberFormatException e) {
                port = 0;
            }
        }
        if (port < 1 || port > 65_535) throw new IOException("puerto de video no aceptado");
        return new Stream(port, slash < 0 ? "" : url.substring(slash + 1));
    }

    /** Direccion de un servicio de la camara. Algunas ignoran la categoria y mandan todos. */
    private URL service(String category) throws IOException {
        String caps = call(device, null,
                "<GetCapabilities xmlns=\"http://www.onvif.org/ver10/device/wsdl\">"
                        + "<Category>" + category + "</Category></GetCapabilities>", 8_000);
        String address = textOf(caps, category, "XAddr");
        return address == null || address.trim().isEmpty() ? device : sameHost(address);
    }

    /** Antes hay que llamar a connect(). */
    void subscribe(int minutes) throws IOException {
        URL events = service("Events");

        String reply = call(events, EVENTS + "EventPortType/CreatePullPointSubscriptionRequest",
                "<CreatePullPointSubscription xmlns=\"http://www.onvif.org/ver10/events/wsdl\">"
                        + "<InitialTerminationTime>PT" + minutes + "M</InitialTerminationTime>"
                        + "</CreatePullPointSubscription>", 8_000);
        String where = textOf(reply, "SubscriptionReference", "Address");
        if (where == null) throw new IOException("sin direccion de suscripcion");
        subscription = sameHost(where);
    }

    /** Espera eventos hasta "seconds" segundos; vuelve antes si la camara envia alguno. */
    List<Event> pull(int seconds) throws IOException {
        String reply = call(subscription,
                EVENTS + "PullPointSubscription/PullMessagesRequest",
                "<PullMessages xmlns=\"http://www.onvif.org/ver10/events/wsdl\">"
                        + "<Timeout>PT" + seconds + "S</Timeout>"
                        + "<MessageLimit>20</MessageLimit></PullMessages>",
                (seconds + 10) * 1000);
        return parseEvents(reply);
    }

    void unsubscribe() {
        if (subscription == null || closed) return;
        try {
            call(subscription,
                    "http://docs.oasis-open.org/wsn/bw-2/SubscriptionManager/UnsubscribeRequest",
                    "<Unsubscribe xmlns=\"http://docs.oasis-open.org/wsn/b-2\"/>", 4_000);
        } catch (IOException ignored) {
            // Caduca sola en pocos minutos.
        }
        subscription = null;
    }

    /** La camara puede anunciar otra direccion; solo se aceptan su puerto y su ruta. */
    private URL sameHost(String address) throws IOException {
        URL url = new URL(address.trim());
        if (!"http".equals(url.getProtocol())) throw new IOException("protocolo inesperado");
        return new URL("http", host, url.getPort() > 0 ? url.getPort() : 80, url.getFile());
    }

    /** La firma incluye la hora, asi que hay que usar la hora de la camara. */
    private void readClock(URL url) throws IOException {
        String xml = send(url, null, "",
                "<GetSystemDateAndTime xmlns=\"http://www.onvif.org/ver10/device/wsdl\"/>", 8_000);
        // En el puerto 80 puede contestar una pagina web cualquiera.
        if (!xml.contains("GetSystemDateAndTimeResponse")) throw new IOException("no es ONVIF");
        Calendar utc = Calendar.getInstance(TimeZone.getTimeZone("UTC"), Locale.US);
        utc.clear();
        int year = 0, month = 0, day = 0, hour = 0, minute = 0, second = 0;
        boolean inUtc = false;
        try {
            XmlPullParser p = parser(xml);
            for (int e = p.next(); e != XmlPullParser.END_DOCUMENT; e = p.next()) {
                if (e == XmlPullParser.END_TAG && "UTCDateTime".equals(p.getName())) inUtc = false;
                if (e != XmlPullParser.START_TAG) continue;
                String tag = p.getName();
                if ("UTCDateTime".equals(tag)) inUtc = true;
                if (!inUtc) continue;
                switch (tag) {
                    case "Year": year = Integer.parseInt(p.nextText().trim()); break;
                    case "Month": month = Integer.parseInt(p.nextText().trim()); break;
                    case "Day": day = Integer.parseInt(p.nextText().trim()); break;
                    case "Hour": hour = Integer.parseInt(p.nextText().trim()); break;
                    case "Minute": minute = Integer.parseInt(p.nextText().trim()); break;
                    case "Second": second = Integer.parseInt(p.nextText().trim()); break;
                    default: break;
                }
            }
        } catch (XmlPullParserException | NumberFormatException e) {
            throw new IOException("hora ilegible");
        }
        if (year < 2000) {
            clockOffset = 0;
            return;
        }
        utc.set(year, month - 1, day, hour, minute, second);
        clockOffset = utc.getTimeInMillis() - System.currentTimeMillis();
    }

    private String call(URL url, String action, String body, int timeout) throws IOException {
        return send(url, action, securityHeader(), body, timeout);
    }

    private String send(URL url, String action, String security, String body, int timeout)
            throws IOException {
        if (closed) throw new IOException("cerrado");
        String addressing = action == null ? ""
                : "<a:Action s:mustUnderstand=\"1\">" + action + "</a:Action>"
                + "<a:MessageID>urn:uuid:" + UUID.randomUUID() + "</a:MessageID>"
                + "<a:To s:mustUnderstand=\"1\">" + escape(url.toString()) + "</a:To>";
        byte[] data = ("<?xml version=\"1.0\" encoding=\"UTF-8\"?>"
                + "<s:Envelope xmlns:s=\"http://www.w3.org/2003/05/soap-envelope\""
                + " xmlns:a=\"http://www.w3.org/2005/08/addressing\">"
                + "<s:Header>" + security + addressing + "</s:Header>"
                + "<s:Body>" + body + "</s:Body></s:Envelope>").getBytes(StandardCharsets.UTF_8);

        HttpURLConnection c = (HttpURLConnection) url.openConnection();
        current = c;
        try {
            c.setInstanceFollowRedirects(false);
            c.setConnectTimeout(5_000);
            c.setReadTimeout(timeout);
            c.setRequestMethod("POST");
            c.setDoOutput(true);
            // La camara corta las conexiones reutilizadas; se abre una nueva por peticion.
            c.setRequestProperty("Connection", "close");
            c.setFixedLengthStreamingMode(data.length);
            c.setRequestProperty("Content-Type", "application/soap+xml; charset=utf-8"
                    + (action == null ? "" : "; action=\"" + action + "\""));
            try (OutputStream out = c.getOutputStream()) {
                out.write(data);
            }
            int code = c.getResponseCode();
            String reply = read(code >= 400 ? c.getErrorStream() : c.getInputStream());
            if (code == 200) return reply;
            if (code == 401 || reply.contains("NotAuthorized")
                    || reply.contains("FailedAuthentication")) {
                throw new AuthException();
            }
            throw new IOException("respuesta " + code);
        } finally {
            current = null;
            c.disconnect();
        }
    }

    private String securityHeader() throws IOException {
        byte[] nonce = new byte[16];
        random.nextBytes(nonce);
        SimpleDateFormat format = new SimpleDateFormat("yyyy-MM-dd'T'HH:mm:ss.SSS'Z'", Locale.US);
        format.setTimeZone(TimeZone.getTimeZone("UTC"));
        String created = format.format(new Date(System.currentTimeMillis() + clockOffset));
        String digest;
        try {
            MessageDigest sha = MessageDigest.getInstance("SHA-1");
            sha.update(nonce);
            sha.update(created.getBytes(StandardCharsets.UTF_8));
            sha.update(password.getBytes(StandardCharsets.UTF_8));
            digest = Base64.encodeToString(sha.digest(), Base64.NO_WRAP);
        } catch (GeneralSecurityException e) {
            throw new IOException("sin SHA-1");
        }
        String base = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-";
        return "<w:Security s:mustUnderstand=\"1\" xmlns:w=\"" + base + "wssecurity-secext-1.0.xsd\""
                + " xmlns:u=\"" + base + "wssecurity-utility-1.0.xsd\"><w:UsernameToken>"
                + "<w:Username>" + escape(user) + "</w:Username>"
                + "<w:Password Type=\"" + base + "username-token-profile-1.0#PasswordDigest\">"
                + digest + "</w:Password>"
                + "<w:Nonce EncodingType=\"" + base + "soap-message-security-1.0#Base64Binary\">"
                + Base64.encodeToString(nonce, Base64.NO_WRAP) + "</w:Nonce>"
                + "<u:Created>" + created + "</u:Created></w:UsernameToken></w:Security>";
    }

    private static List<Event> parseEvents(String xml) throws IOException {
        List<Event> events = new ArrayList<>();
        String topic = "";
        String operation = "";
        boolean inData = false;
        try {
            XmlPullParser p = parser(xml);
            for (int e = p.next(); e != XmlPullParser.END_DOCUMENT; e = p.next()) {
                String tag = p.getName();
                if (e == XmlPullParser.END_TAG && "Data".equals(tag)) inData = false;
                if (e != XmlPullParser.START_TAG) continue;
                if ("NotificationMessage".equals(tag)) {
                    topic = "";
                    operation = "";
                } else if ("Topic".equals(tag)) {
                    topic = p.nextText().trim();
                } else if ("Message".equals(tag)) {
                    String op = p.getAttributeValue(null, "PropertyOperation");
                    if (op != null) operation = op;
                } else if ("Data".equals(tag)) {
                    inData = true;
                } else if (inData && "SimpleItem".equals(tag)) {
                    Event event = new Event();
                    event.topic = topic;
                    event.operation = operation;
                    event.name = String.valueOf(p.getAttributeValue(null, "Name"));
                    event.value = String.valueOf(p.getAttributeValue(null, "Value"));
                    events.add(event);
                }
            }
        } catch (XmlPullParserException e) {
            throw new IOException("respuesta ilegible");
        }
        return events;
    }

    private static List<Profile> parseProfiles(String xml) throws IOException {
        List<Profile> profiles = new ArrayList<>();
        Profile current = null;
        // El sonido tambien tiene "Encoding": solo interesa lo que esta dentro del video.
        boolean inEncoder = false;
        boolean inSource = false;
        long width = 0;
        try {
            XmlPullParser p = parser(xml);
            for (int e = p.next(); e != XmlPullParser.END_DOCUMENT; e = p.next()) {
                String tag = p.getName();
                if (e == XmlPullParser.START_TAG && "Profiles".equals(tag)) {
                    current = new Profile();
                    current.token = String.valueOf(p.getAttributeValue(null, "token"));
                    profiles.add(current);
                } else if (current == null || tag == null) {
                    continue;
                } else if ("VideoEncoderConfiguration".equals(tag)) {
                    inEncoder = e == XmlPullParser.START_TAG;
                } else if ("VideoSourceConfiguration".equals(tag)) {
                    inSource = e == XmlPullParser.START_TAG;
                } else if (e != XmlPullParser.START_TAG) {
                    continue;
                } else if (inSource && "SourceToken".equals(tag)) {
                    current.source = p.nextText().trim();
                } else if (inEncoder && "Encoding".equals(tag)) {
                    current.encoding = p.nextText().trim();
                } else if (inEncoder && "Width".equals(tag)) {
                    width = Integer.parseInt(p.nextText().trim());
                } else if (inEncoder && "Height".equals(tag)) {
                    current.pixels = width * Integer.parseInt(p.nextText().trim());
                }
            }
        } catch (XmlPullParserException | NumberFormatException e) {
            throw new IOException("respuesta ilegible");
        }
        return profiles;
    }

    /** Texto de la primera etiqueta "tag"; si "inside" no es null, solo dentro de esa otra. */
    private static String textOf(String xml, String inside, String tag) throws IOException {
        boolean in = inside == null;
        try {
            XmlPullParser p = parser(xml);
            for (int e = p.next(); e != XmlPullParser.END_DOCUMENT; e = p.next()) {
                if (inside != null && inside.equals(p.getName())) in = e == XmlPullParser.START_TAG;
                else if (in && e == XmlPullParser.START_TAG && tag.equals(p.getName())) {
                    return p.nextText();
                }
            }
            return null;
        } catch (XmlPullParserException e) {
            throw new IOException("respuesta ilegible");
        }
    }

    private static XmlPullParser parser(String xml) throws XmlPullParserException {
        XmlPullParser p = Xml.newPullParser();
        p.setFeature(XmlPullParser.FEATURE_PROCESS_NAMESPACES, true);
        p.setInput(new ByteArrayInputStream(xml.getBytes(StandardCharsets.UTF_8)), "UTF-8");
        return p;
    }

    private static String read(InputStream in) throws IOException {
        if (in == null) return "";
        try (InputStream input = in) {
            ByteArrayOutputStream out = new ByteArrayOutputStream();
            byte[] buffer = new byte[4096];
            for (int n = input.read(buffer); n >= 0; n = input.read(buffer)) {
                out.write(buffer, 0, n);
                if (out.size() > MAX_RESPONSE) throw new IOException("respuesta muy grande");
            }
            return out.toString("UTF-8");
        }
    }

    private static String escape(String s) {
        return s.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")
                .replace("\"", "&quot;");
    }
}
