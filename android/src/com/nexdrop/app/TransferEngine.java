package com.nexdrop.app;

import android.content.Context;
import android.content.SharedPreferences;
import android.net.wifi.WifiManager;
import android.os.Build;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import org.json.JSONObject;
import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.security.*;
import java.security.cert.X509Certificate;
import java.util.*;
import java.util.concurrent.*;
import java.util.concurrent.atomic.AtomicBoolean;
import javax.net.ssl.*;
import javax.security.auth.x500.X500Principal;

public final class TransferEngine implements AutoCloseable {
    public static final int DISCOVERY_PORT = 45872, TRANSFER_PORT = 45873;
    public static class Peer {
        public String id, name, host, platform; public int port; public long seen;
        @Override public String toString() { return name + "  ·  " + platform + "\n" + host; }
    }
    public interface Events {
        void peersChanged(); void status(String text); void progress(String label, long done, long size);
        boolean approve(String sender, String name, long size) throws Exception;
        void saved(File file); void sent(String name, String peer);
    }
    public final String id;
    public final PairingPin pairing = new PairingPin();
    private final String certificateHash;
    public volatile String name;
    public final File receiveDir;
    private final SharedPreferences prefs;
    private final Events events;
    private final SSLContext serverContext;
    private final ExecutorService pool = Executors.newCachedThreadPool();
    private final ScheduledExecutorService timer = Executors.newSingleThreadScheduledExecutor();
    private final ConcurrentHashMap<String, Peer> peers = new ConcurrentHashMap<>();
    private final Set<Socket> connections = ConcurrentHashMap.newKeySet();
    private final AtomicBoolean incoming = new AtomicBoolean(false);
    private volatile boolean closed;
    private SSLServerSocket server;
    private MulticastSocket udp;
    private WifiManager.MulticastLock multicast;
    private volatile Socket outgoing;
    private volatile boolean cancelSend;

    public TransferEngine(Context context, Events events) throws Exception {
        this.events = events;
        prefs = context.getSharedPreferences("nexdrop", Context.MODE_PRIVATE);
        id = prefs.getString("id", UUID.randomUUID().toString());
        name = prefs.getString("name", Build.MODEL);
        if (name.length() > 40) name = name.substring(0, 40);
        prefs.edit().putString("id", id).putString("name", name).apply();
        receiveDir = new File(context.getFilesDir(), "received");
        if (!receiveDir.isDirectory() && !receiveDir.mkdirs()) throw new IOException("Cannot create receive folder.");
        // Remove interrupted transfers from a previous process. Completed files are retained.
        File[] leftovers = receiveDir.listFiles((dir, filename) -> filename.startsWith(".") && filename.endsWith(".part"));
        if (leftovers != null) for (File f : leftovers) f.delete();
        KeyStore store = KeyStore.getInstance("AndroidKeyStore"); store.load(null);
        if (!store.containsAlias("nexdrop-ec-v1")) {
            KeyPairGenerator gen = KeyPairGenerator.getInstance(KeyProperties.KEY_ALGORITHM_EC, "AndroidKeyStore");
            Calendar expiry = Calendar.getInstance(); expiry.add(Calendar.YEAR, 10);
            gen.initialize(new KeyGenParameterSpec.Builder("nexdrop-ec-v1", KeyProperties.PURPOSE_SIGN | KeyProperties.PURPOSE_VERIFY)
                .setAlgorithmParameterSpec(new java.security.spec.ECGenParameterSpec("secp256r1"))
                .setDigests(KeyProperties.DIGEST_NONE, KeyProperties.DIGEST_SHA256, KeyProperties.DIGEST_SHA384, KeyProperties.DIGEST_SHA512)
                .setCertificateSubject(new X500Principal("CN=NexDrop")).setCertificateSerialNumber(java.math.BigInteger.ONE)
                .setCertificateNotBefore(new Date(System.currentTimeMillis() - 86400000L)).setCertificateNotAfter(expiry.getTime()).build());
            gen.generateKeyPair();
        }
        PrivateKey key = (PrivateKey) store.getKey("nexdrop-ec-v1", null);
        X509Certificate cert = (X509Certificate) store.getCertificate("nexdrop-ec-v1");
        certificateHash = fingerprint(cert);
        final X509Certificate[] chain = new X509Certificate[] { cert };
        serverContext = SSLContext.getInstance("TLS");
        serverContext.init(new KeyManager[] { new X509ExtendedKeyManager() {
            public String[] getClientAliases(String k, java.security.Principal[] p) { return null; }
            public String chooseClientAlias(String[] k, java.security.Principal[] p, Socket s) { return null; }
            public String[] getServerAliases(String k, java.security.Principal[] p) { return "EC".equals(k) ? new String[] { "identity" } : null; }
            public String chooseServerAlias(String k, java.security.Principal[] p, Socket s) { return "EC".equals(k) ? "identity" : null; }
            public String chooseEngineServerAlias(String k, java.security.Principal[] p, SSLEngine e) { return "EC".equals(k) ? "identity" : null; }
            public X509Certificate[] getCertificateChain(String a) { return chain; }
            public PrivateKey getPrivateKey(String a) { return key; }
        } }, null, new SecureRandom());
        WifiManager wifi = (WifiManager)context.getApplicationContext().getSystemService(Context.WIFI_SERVICE);
        if (wifi != null) { multicast = wifi.createMulticastLock("NexDrop discovery"); multicast.setReferenceCounted(false); }
    }
    public void rename(String value) {
        value = value.trim();
        if (value.length() < 1 || value.length() > 40) throw new IllegalArgumentException("Use 1–40 characters.");
        name = value; prefs.edit().putString("name", value).apply(); pool.execute(this::announce);
    }
    public List<Peer> peers() {
        List<Peer> result = new ArrayList<>(); long now = System.currentTimeMillis();
        for (Peer p : peers.values()) if (now - p.seen < 14000) result.add(p);
        result.sort((a, b) -> a.name.compareToIgnoreCase(b.name)); return result;
    }
    public void start() throws Exception {
        server = (SSLServerSocket)serverContext.getServerSocketFactory().createServerSocket();
        server.setReuseAddress(true); server.bind(new InetSocketAddress(TRANSFER_PORT));
        server.setEnabledProtocols(new String[] { "TLSv1.2" });
        server.setEnabledCipherSuites(new String[] { "TLS_ECDHE_ECDSA_WITH_AES_128_GCM_SHA256", "TLS_ECDHE_ECDSA_WITH_AES_256_GCM_SHA384" });
        pool.execute(() -> {
            while (!closed) try {
                final SSLSocket socket = (SSLSocket)server.accept();
                if (!incoming.compareAndSet(false, true)) { socket.close(); continue; }
                connections.add(socket);
                pool.execute(() -> { try { receive(socket); } finally { incoming.set(false); connections.remove(socket); } });
            } catch (Exception e) { if (!closed) events.status("Receive connection failed: " + message(e)); }
        });
        try {
            udp = new MulticastSocket(null); udp.setReuseAddress(true); udp.bind(new InetSocketAddress(DISCOVERY_PORT)); udp.setBroadcast(true);
            if (multicast != null) multicast.acquire();
            udp.joinGroup(InetAddress.getByName("239.255.77.77"));
            pool.execute(this::discover);
            timer.scheduleAtFixedRate(() -> { announce(); events.peersChanged(); }, 0, 3, TimeUnit.SECONDS);
        } catch (Exception e) { events.status("Discovery unavailable. Use Connect by IP. " + message(e)); }
    }
    private void announce() {
        if (closed || udp == null) return;
        try {
            byte[] data = new JSONObject().put("app", "nexdrop").put("version", 2).put("id", id).put("name", name).put("port", TRANSFER_PORT).put("platform", "Android").toString().getBytes(StandardCharsets.UTF_8);
            for (String host : new String[] { "255.255.255.255", "239.255.77.77" }) try { udp.send(new DatagramPacket(data, data.length, InetAddress.getByName(host), DISCOVERY_PORT)); } catch (IOException ignored) { }
        } catch (Exception ignored) { }
    }
    private void discover() {
        byte[] bytes = new byte[4096];
        while (!closed) try {
            DatagramPacket packet = new DatagramPacket(bytes, bytes.length); udp.receive(packet);
            if (packet.getLength() > 2048) continue;
            JSONObject obj = new JSONObject(new String(packet.getData(), 0, packet.getLength(), StandardCharsets.UTF_8));
            if (!"nexdrop".equals(obj.optString("app")) || obj.optInt("version") != 2) continue;
            Peer p = new Peer(); p.id = obj.getString("id"); p.name = obj.getString("name"); p.port = obj.getInt("port"); p.platform = obj.optString("platform", "Device");
            if (p.id.equals(id) || p.id.length() > 100 || p.name.trim().isEmpty() || p.name.length() > 40 || p.port < 1 || p.port > 65535) continue;
            if (p.platform.length() > 20) p.platform = p.platform.substring(0, 20);
            p.host = packet.getAddress().getHostAddress(); p.seen = System.currentTimeMillis();
            if (peers.size() > 256) for (Peer old : peers.values()) if (p.seen - old.seen > 14000) peers.remove(old.id);
            if (peers.size() <= 256 || peers.containsKey(p.id)) peers.put(p.id, p);
            events.peersChanged();
        } catch (Exception ignored) { }
    }
    private void receive(SSLSocket socket) {
        File partial = null;
        boolean pairingStarted = false, paired = false;
        try (SSLSocket connection = socket) {
            socket.setSoTimeout(120000); socket.startHandshake();
            InputStream input = new BufferedInputStream(socket.getInputStream(), 131072);
            OutputStream output = new BufferedOutputStream(socket.getOutputStream(), 131072);
            JSONObject hello = readJson(input);
            if (hello.optInt("protocol") != 2) { writeJson(output, new JSONObject().put("error", "Update NexDrop on both devices to use 4-digit PIN pairing.")); return; }
            String pin;
            try { pin = pairing.begin(); }
            catch (IOException e) { writeJson(output, new JSONObject().put("error", e.getMessage())); return; }
            pairingStarted = true;
            PinPairing.server(input, output, pin, certificateHash);
            pairing.confirm(pin); paired = true;
            writeJson(output, new JSONObject().put("status", "paired"));
            JSONObject offer = readJson(input);
            String filename = offer.getString("name"), sender = offer.getString("sender"); long size = offer.getLong("size");
            if (offer.optInt("version") != 2 || !safeName(filename) || size < 0 || sender.length() > 40) throw new IOException("Invalid file offer.");
            if (!events.approve(sender, filename, size)) { writeJson(output, new JSONObject().put("status", "rejected")); return; }
            if (receiveDir.getUsableSpace() < size || receiveDir.getUsableSpace() - size < 10485760L) throw new IOException("Not enough storage space.");
            partial = new File(receiveDir, "." + UUID.randomUUID() + ".part");
            try (FileOutputStream file = new FileOutputStream(partial)) {
                writeJson(output, new JSONObject().put("status", "accepted"));
                byte[] buffer = new byte[131072]; long done = 0, tick = 0;
                while (done < size) {
                    int count = input.read(buffer, 0, (int)Math.min(buffer.length, size - done));
                    if (count < 0) throw new IOException("Sender disconnected before the file was complete.");
                    file.write(buffer, 0, count); done += count;
                    if (System.currentTimeMillis() - tick > 150) { tick = System.currentTimeMillis(); events.progress("Receiving " + filename, done, size); }
                }
                file.getFD().sync();
            }
            File dest = uniqueDestination(filename);
            if (!partial.renameTo(dest)) throw new IOException("Could not save received file."); partial = null;
            writeJson(output, new JSONObject().put("status", "complete"));
            events.progress("Received " + filename, size, size); events.saved(dest); events.status("Received " + filename);
        } catch (Exception e) { if (!closed) events.status("Receive failed: " + message(e)); }
        finally { if (pairingStarted && !paired) pairing.failed(); if (partial != null) partial.delete(); }
    }
    public void beginSend() { cancelSend = false; }
    public void cancelSend() { cancelSend = true; Socket socket = outgoing; if (socket != null) try { socket.close(); } catch (IOException ignored) { } }
    public void send(Peer peer, File file, String originalName, String expectedCode) throws Exception {
        if (!safeName(originalName)) throw new IOException("Filename must be Windows-compatible, with at most 180 characters.");
        if (cancelSend) throw new IOException("Transfer cancelled.");
        final String expected = expectedCode.trim();
        if (!expected.matches("[0-9]{4}")) throw new IOException("Enter the receiver's 4-digit PIN.");
        final String[] remoteHash = { "" };
        SSLContext clientContext = SSLContext.getInstance("TLS");
        clientContext.init(null, new TrustManager[] { new X509TrustManager() {
            public X509Certificate[] getAcceptedIssuers() { return new X509Certificate[0]; }
            public void checkClientTrusted(X509Certificate[] c, String a) throws java.security.cert.CertificateException { throw new java.security.cert.CertificateException("Client certificates unsupported"); }
            public void checkServerTrusted(X509Certificate[] c, String a) throws java.security.cert.CertificateException {
                // The following J-PAKE exchange authenticates this exact certificate before sending file metadata.
                try { if (c.length == 0) throw new java.security.cert.CertificateException("Receiver certificate missing."); remoteHash[0] = fingerprint(c[0]); }
                catch (java.security.cert.CertificateException e) { throw e; }
                catch (Exception e) { throw new java.security.cert.CertificateException(e); }
            }
        } }, new SecureRandom());
        try (SSLSocket socket = (SSLSocket)clientContext.getSocketFactory().createSocket()) {
            outgoing = socket; if (cancelSend) throw new IOException("Transfer cancelled.");
            socket.connect(new InetSocketAddress(peer.host, peer.port), 15000); socket.setSoTimeout(120000); socket.setEnabledProtocols(new String[] { "TLSv1.2" }); socket.startHandshake();
            InputStream input = new BufferedInputStream(socket.getInputStream(), 131072);
            OutputStream output = new BufferedOutputStream(socket.getOutputStream(), 131072);
            writeJson(output, new JSONObject().put("protocol", 2));
            try { PinPairing.client(input, output, expected, remoteHash[0]); }
            catch (org.bouncycastle.crypto.CryptoException e) { throw new IOException("The PIN is incorrect or expired. Check the receiver's current PIN.", e); }
            if (!"paired".equals(readJson(input).optString("status"))) throw new IOException("PIN pairing was not confirmed.");
            long size = file.length();
            writeJson(output, new JSONObject().put("version", 2).put("name", originalName).put("size", size).put("sender", name));
            events.status("Waiting for " + peer.name + " to accept…");
            if (!"accepted".equals(readJson(input).optString("status"))) throw new IOException("The receiver declined the file.");
            try (InputStream source = new FileInputStream(file)) {
                byte[] buffer = new byte[131072]; int count; long done = 0, tick = 0;
                while ((count = source.read(buffer)) >= 0) {
                    if (cancelSend) throw new IOException("Transfer cancelled.");
                    output.write(buffer, 0, count); done += count;
                    if (System.currentTimeMillis() - tick > 150) { tick = System.currentTimeMillis(); events.progress("Sending " + originalName, done, size); }
                }
            }
            output.flush();
            if (!"complete".equals(readJson(input).optString("status"))) throw new IOException("Receiver did not confirm saving the file.");
            events.progress("Sent " + originalName, size, size); events.sent(originalName, peer.name); events.status("Sent " + originalName);
        } finally { outgoing = null; }
    }
    private File uniqueDestination(String filename) {
        File dest = new File(receiveDir, filename); int dot = filename.lastIndexOf('.');
        String stem = dot > 0 ? filename.substring(0, dot) : filename, ext = dot > 0 ? filename.substring(dot) : "";
        for (int i = 1; dest.exists(); i++) dest = new File(receiveDir, stem + " (" + i + ")" + ext); return dest;
    }
    public static boolean safeName(String value) {
        if (value.isEmpty() || value.length() > 180 || value.equals(".") || value.equals("..") || value.endsWith(".") || value.endsWith(" ")) return false;
        for (char c : value.toCharArray()) if (c < 32 || "<>:\"/\\|?*".indexOf(c) >= 0) return false;
        String stem = value.split("\\.", 2)[0].toUpperCase(Locale.ROOT);
        return !stem.matches("CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9]");
    }
    public static String fingerprint(X509Certificate cert) throws Exception {
        byte[] digest = MessageDigest.getInstance("SHA-256").digest(cert.getEncoded()); StringBuilder result = new StringBuilder();
        for (int i = 0; i < digest.length; i++) result.append(String.format(Locale.ROOT, "%02X", digest[i])); return result.toString();
    }
    public static JSONObject readJson(InputStream input) throws Exception {
        ByteArrayOutputStream bytes = new ByteArrayOutputStream();
        while (bytes.size() < 65536) { int b = input.read(); if (b < 0) throw new EOFException("Connection closed."); if (b == 10) return new JSONObject(bytes.toString("UTF-8")); bytes.write(b); }
        throw new IOException("Message too large.");
    }
    public static void writeJson(OutputStream output, JSONObject value) throws Exception { output.write((value.toString() + "\n").getBytes(StandardCharsets.UTF_8)); output.flush(); }
    public static String message(Exception e) { return e.getMessage() == null ? e.getClass().getSimpleName() : e.getMessage(); }
    @Override public void close() {
        closed = true; cancelSend(); timer.shutdownNow();
        if (udp != null) udp.close(); if (server != null) try { server.close(); } catch (IOException ignored) { }
        for (Socket socket : connections) try { socket.close(); } catch (IOException ignored) { }
        if (multicast != null && multicast.isHeld()) multicast.release(); pool.shutdownNow();
    }
}
