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
 * Cliente ONVIF minimo: solo lo necesario para recibir eventos de la camara.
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

    private static final int PORT = 2020;
    private static final int MAX_RESPONSE = 256 * 1024;
    private static final String EVENTS =
            "http://www.onvif.org/ver10/events/wsdl/";

    private final String host;
    private final String user;
    private final String password;
    private final SecureRandom random = new SecureRandom();
    private long clockOffset;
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

    void subscribe(int minutes) throws IOException {
        URL device = new URL("http", host, PORT, "/onvif/device_service");
        readClock(device);
        URL events = device;
        String caps = call(device, null,
                "<GetCapabilities xmlns=\"http://www.onvif.org/ver10/device/wsdl\">"
                        + "<Category>Events</Category></GetCapabilities>", 8_000);
        String address = textOf(caps, "XAddr");
        if (address != null) events = sameHost(address);

        String reply = call(events, EVENTS + "EventPortType/CreatePullPointSubscriptionRequest",
                "<CreatePullPointSubscription xmlns=\"http://www.onvif.org/ver10/events/wsdl\">"
                        + "<InitialTerminationTime>PT" + minutes + "M</InitialTerminationTime>"
                        + "</CreatePullPointSubscription>", 8_000);
        String where = textOf(reply, "Address");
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
    private void readClock(URL device) throws IOException {
        String xml = send(device, null, "",
                "<GetSystemDateAndTime xmlns=\"http://www.onvif.org/ver10/device/wsdl\"/>", 8_000);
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

    private static String textOf(String xml, String tag) throws IOException {
        try {
            XmlPullParser p = parser(xml);
            for (int e = p.next(); e != XmlPullParser.END_DOCUMENT; e = p.next()) {
                if (e == XmlPullParser.START_TAG && tag.equals(p.getName())) return p.nextText();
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
