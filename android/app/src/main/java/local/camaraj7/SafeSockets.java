package local.camaraj7;

import java.io.FilterOutputStream;
import java.io.IOException;
import java.io.OutputStream;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.Socket;
import java.nio.charset.StandardCharsets;
import java.util.Locale;

import javax.net.SocketFactory;

/**
 * Conexiones de video que solo van a la camara configurada y nunca llevan la clave tal cual.
 * Media3 la envia sin proteccion (Basic) si quien contesta se la pide asi; aqui se corta antes
 * de que salga del telefono. Con Digest solo viaja un resumen y pasa sin cambios.
 */
final class SafeSockets extends SocketFactory {
    private static final int CONNECT_MS = 5_000;

    private final String camera;
    private final Runnable onBlocked;

    /** onBlocked se llama desde otro hilo cuando se impide enviar la clave. */
    SafeSockets(String camera, Runnable onBlocked) {
        this.camera = camera;
        this.onBlocked = onBlocked;
    }

    @Override
    public Socket createSocket(String host, int port) throws IOException {
        // Un desvio hacia otro aparato no se sigue.
        if (!camera.equals(host)) throw new IOException("direccion inesperada");
        Socket socket = new SafeSocket();
        try {
            socket.connect(new InetSocketAddress(host, port), CONNECT_MS);
        } catch (IOException e) {
            socket.close();
            throw e;
        }
        return socket;
    }

    @Override
    public Socket createSocket(InetAddress host, int port) throws IOException {
        return createSocket(host.getHostAddress(), port);
    }

    @Override
    public Socket createSocket(String host, int port, InetAddress local, int localPort)
            throws IOException {
        throw new IOException("no se usa");
    }

    @Override
    public Socket createSocket(InetAddress host, int port, InetAddress local, int localPort)
            throws IOException {
        throw new IOException("no se usa");
    }

    /** Solo se admite Digest: cualquier otra forma de identificarse se considera insegura. */
    static boolean isUnsafe(String message) {
        for (String line : message.split("\r?\n")) {
            String s = line.trim().toLowerCase(Locale.ROOT);
            if (s.startsWith("authorization:")
                    && !s.substring("authorization:".length()).trim().startsWith("digest ")) {
                return true;
            }
        }
        return false;
    }

    private final class SafeSocket extends Socket {
        @Override
        public OutputStream getOutputStream() throws IOException {
            // Media3 escribe cada mensaje RTSP completo en una sola llamada.
            return new FilterOutputStream(super.getOutputStream()) {
                @Override
                public void write(byte[] data, int offset, int length) throws IOException {
                    if (isUnsafe(new String(data, offset, length, StandardCharsets.UTF_8))) {
                        SafeSocket.this.close();
                        onBlocked.run();
                        throw new IOException("clave sin proteccion");
                    }
                    out.write(data, offset, length);
                }
            };
        }
    }
}
