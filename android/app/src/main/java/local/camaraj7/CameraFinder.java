package local.camaraj7;

import android.content.Context;
import android.net.ConnectivityManager;
import android.net.LinkAddress;
import android.net.LinkProperties;
import android.net.Network;
import android.net.NetworkCapabilities;
import android.os.Handler;
import android.os.Looper;

import java.net.Inet4Address;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.atomic.AtomicInteger;

/**
 * Pregunta a cada direccion de la red wifi si es una camara ONVIF. Solo pide la hora:
 * no envia usuarios ni claves. Se usa cuando la persona lo pide, nunca solo.
 */
final class CameraFinder {
    static final class Found {
        final String host;
        final int port;
        Found(String host, int port) { this.host = host; this.port = port; }
    }

    interface Listener { void onFinished(List<Found> cameras); }

    private static final int THREADS = 48;

    private final Handler main = new Handler(Looper.getMainLooper());
    private final ExecutorService pool = Executors.newFixedThreadPool(THREADS);
    private final List<Found> found = Collections.synchronizedList(new ArrayList<>());
    private volatile boolean cancelled;

    /** Principio de la direccion de este telefono ("192.168.1."), o null si no hay wifi. */
    static String network(Context context) {
        ConnectivityManager manager = context.getSystemService(ConnectivityManager.class);
        for (Network network : manager.getAllNetworks()) {
            NetworkCapabilities can = manager.getNetworkCapabilities(network);
            LinkProperties link = manager.getLinkProperties(network);
            if (can == null || link == null) continue;
            if (can.hasTransport(NetworkCapabilities.TRANSPORT_VPN)) continue;
            if (!can.hasTransport(NetworkCapabilities.TRANSPORT_WIFI)
                    && !can.hasTransport(NetworkCapabilities.TRANSPORT_ETHERNET)) continue;
            for (LinkAddress address : link.getLinkAddresses()) {
                String ip = address.getAddress().getHostAddress();
                if (address.getAddress() instanceof Inet4Address && Settings.isLocalAddress(ip)) {
                    return ip.substring(0, ip.lastIndexOf('.') + 1);
                }
            }
        }
        return null;
    }

    /** Las 254 direcciones vecinas; el resultado llega en el hilo principal. */
    void start(String network, Listener listener) {
        AtomicInteger left = new AtomicInteger(254);
        for (int i = 1; i <= 254; i++) {
            String host = network + i;
            pool.execute(() -> {
                try {
                    int port = cancelled ? 0 : Onvif.find(host);
                    if (port > 0) found.add(new Found(host, port));
                } finally {
                    if (left.decrementAndGet() == 0) {
                        main.post(() -> { if (!cancelled) listener.onFinished(sorted()); });
                    }
                }
            });
        }
        pool.shutdown();
    }

    private List<Found> sorted() {
        List<Found> all = new ArrayList<>(found);
        all.sort((a, b) -> last(a.host) - last(b.host));
        return all;
    }

    private static int last(String host) {
        return Integer.parseInt(host.substring(host.lastIndexOf('.') + 1));
    }

    void cancel() {
        cancelled = true;
    }
}
