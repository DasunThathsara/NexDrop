package com.nexdrop.app;

import android.os.SystemClock;
import java.io.IOException;
import java.security.SecureRandom;
import java.util.Locale;

public final class PairingPin {
    private final SecureRandom random = new SecureRandom();
    private final java.util.function.LongSupplier clock;
    private final long lifetime;
    private String pin = "";
    private long expires, lockedUntil;
    private int failures;
    public PairingPin() { this(() -> SystemClock.elapsedRealtime(), 600000); }
    public PairingPin(java.util.function.LongSupplier clock, long lifetime) { this.clock = clock; this.lifetime = lifetime; rotate(); }
    private void rotate() { String next; do { next = String.format(Locale.ROOT, "%04d", random.nextInt(10000)); } while (next.equals(pin)); pin = next; expires = clock.getAsLong() + lifetime; }
    private void renewExpired() { if (clock.getAsLong() >= expires) rotate(); }
    public synchronized String current() { renewExpired(); return pin; }
    public synchronized int secondsRemaining() { renewExpired(); return (int)Math.max(0, (expires - clock.getAsLong() + 999) / 1000); }
    public synchronized int lockedSeconds() { return (int)Math.max(0, (lockedUntil - clock.getAsLong() + 999) / 1000); }
    public synchronized void refresh() throws IOException { if (lockedSeconds() > 0) throw new IOException("Pairing is paused. Try again in " + lockedSeconds() + " seconds."); rotate(); }
    public synchronized String begin() throws IOException { if (lockedSeconds() > 0) throw new IOException("Too many incorrect PIN attempts. Try again in " + lockedSeconds() + " seconds."); renewExpired(); return pin; }
    public synchronized void confirm(String snapshot) throws IOException { if (!pin.equals(snapshot) || clock.getAsLong() >= expires || lockedSeconds() > 0) throw new IOException("The PIN changed or expired. Enter the receiver's current PIN."); failures = 0; }
    public synchronized void failed() { if (++failures >= 3) { failures = 0; lockedUntil = clock.getAsLong() + 30000; rotate(); } }
}
