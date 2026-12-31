package com.nexdrop.tests;
import android.app.Instrumentation;
import android.os.Bundle;
import com.nexdrop.app.TransferEngine;
import java.io.*;
import java.util.concurrent.*;

public class InteropTest extends Instrumentation {
    private Bundle arguments;
    @Override public void onCreate(Bundle args) { arguments = args; start(); }
    @Override public void onStart() {
        TransferEngine engine = null;
        try {
            CountDownLatch received = new CountDownLatch(1);
            File[] saved = { null };
            engine = new TransferEngine(getTargetContext(), new TransferEngine.Events() {
                public void peersChanged() { }
                public void status(String s) { Bundle b = new Bundle(); b.putString("message", s); sendStatus(1, b); }
                public void progress(String s, long d, long t) { }
                public boolean approve(String sender, String name, long size) { return true; }
                public void saved(File f) { saved[0] = f; received.countDown(); }
                public void sent(String name, String peer) { }
            });
            engine.start();
            Bundle ready = new Bundle(); ready.putString("androidCode", engine.pairing.current()); sendStatus(1, ready);
            File file = new File(getTargetContext().getCacheDir(), "android-payload.bin");
            try (OutputStream out = new BufferedOutputStream(new FileOutputStream(file))) { for (int i = 0; i < 2097159; i++) out.write(i % 251); }
            TransferEngine.Peer peer = new TransferEngine.Peer(); peer.host = "10.0.2.2"; peer.port = 45874; peer.name = "Windows test";
            engine.beginSend(); engine.send(peer, file, file.getName(), arguments.getString("windowsCode")); file.delete();
            Bundle sent = new Bundle(); sent.putString("message", "PASS Android sender received Windows save confirmation"); sendStatus(1, sent);
            if (!received.await(180, TimeUnit.SECONDS)) throw new IOException("Timed out waiting for Windows upload");
            if (saved[0].length() != 2097159) throw new IOException("Wrong received size");
            try (InputStream in = new BufferedInputStream(new FileInputStream(saved[0]))) { for (int i = 0; i < 2097159; i++) if (in.read() != i % 251) throw new IOException("Byte mismatch at " + i); if (in.read() != -1) throw new IOException("Extra bytes"); }
            if (TransferEngine.safeName("../bad") || TransferEngine.safeName("CON.txt") || !TransferEngine.safeName("photo.jpg")) throw new IOException("Filename validation failure");
            long[] now = { 0 };
            com.nexdrop.app.PairingPin pins = new com.nexdrop.app.PairingPin(() -> now[0], 1000);
            String old = pins.current(); if (!old.matches("[0-9]{4}")) throw new IOException("PIN is not four digits");
            now[0] = 1001; if (old.equals(pins.current())) throw new IOException("PIN did not expire");
            boolean expired = false; try { pins.confirm(old); } catch (IOException e) { expired = true; }
            if (!expired) throw new IOException("Expired PIN accepted");
            pins.failed(); pins.failed(); pins.failed();
            boolean locked = false; try { pins.begin(); } catch (IOException e) { locked = true; }
            if (!locked || pins.lockedSeconds() != 30) throw new IOException("Attempt limit failed");
            now[0] += 30001; pins.confirm(pins.begin());
            Bundle pinResult = new Bundle(); pinResult.putString("message", "PASS Android PIN format, expiry, stale PIN rejection, attempt limit and recovery"); sendStatus(1, pinResult);
            Bundle result = new Bundle(); result.putString("result", "PASS Windows → Android exact binary integrity; Java filename validation"); finish(-1, result);
        } catch (Exception e) { Bundle error = new Bundle(); error.putString("error", e.toString()); finish(0, error); }
        finally { if (engine != null) engine.close(); }
    }
}
