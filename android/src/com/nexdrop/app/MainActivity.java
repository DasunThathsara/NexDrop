package com.nexdrop.app;

import android.app.*;
import android.content.*;
import android.database.Cursor;
import android.graphics.Color;
import android.net.Uri;
import android.os.*;
import android.provider.OpenableColumns;
import android.view.*;
import android.widget.*;
import java.io.*;
import java.net.*;
import java.util.*;
import java.util.concurrent.*;

public final class MainActivity extends Activity implements TransferEngine.Events {
    private TransferEngine engine;
    private TextView identity, status, progressLabel, history;
    private EditText deviceName;
    private LinearLayout deviceList;
    private ProgressBar progress;
    private Button send, manual, cancel;
    private TransferEngine.Peer selected, sendTarget;
    private List<TransferEngine.Peer> visiblePeers = new ArrayList<>();
    private final ExecutorService worker = Executors.newSingleThreadExecutor();
    private final Handler handler = new Handler(Looper.getMainLooper());
    private final ArrayList<String> logs = new ArrayList<>();
    private boolean busy, destroyed;
    private volatile boolean cancelled;
    private File exportFile;
    private static final int PICK_FILES = 10, EXPORT_FILE = 11;

    private LinearLayout sendPage, receivePage, activityPage;
    private ScrollView pageScroll;
    private Button sendTab, receiveTab, activityTab;
    private TextView ipLabel, selectedLabel, pinStatus;
    private final int ink = Color.rgb(24, 39, 62), muted = Color.rgb(92, 108, 130), blue = Color.rgb(49, 94, 235);

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        getWindow().setStatusBarColor(Color.rgb(244, 247, 252));
        getWindow().setNavigationBarColor(Color.rgb(244, 247, 252));
        getWindow().getDecorView().setSystemUiVisibility(View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR | View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR);
        LinearLayout root = column(); root.setBackgroundColor(Color.rgb(244, 247, 252)); setContentView(root);
        root.setOnApplyWindowInsetsListener((view, insets) -> {
            view.setPadding(insets.getSystemWindowInsetLeft(), insets.getSystemWindowInsetTop(), insets.getSystemWindowInsetRight(), insets.getSystemWindowInsetBottom()); return insets;
        });
        LinearLayout header = column(); header.setPadding(dp(22), dp(16), dp(22), dp(8));
        TextView title = label("NexDrop", 30); title.setTypeface(null, 1); title.setTextColor(ink); header.addView(title);
        header.addView(label("A little closer. Share over Wi-Fi.", 14)); root.addView(header);
        LinearLayout tabs = new LinearLayout(this); tabs.setPadding(dp(18), dp(6), dp(18), dp(10));
        sendTab = button("Send"); receiveTab = button("Receive"); activityTab = button("Activity");
        for (Button tab : new Button[] { sendTab, receiveTab, activityTab }) { LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(0, -2, 1); lp.setMargins(dp(3), 0, dp(3), 0); tabs.addView(tab, lp); }
        root.addView(tabs);
        sendTab.setOnClickListener(v -> selectPage(0)); receiveTab.setOnClickListener(v -> selectPage(1)); activityTab.setOnClickListener(v -> selectPage(2));
        ScrollView scroll = new ScrollView(this); pageScroll = scroll; scroll.setFillViewport(true); root.addView(scroll, new LinearLayout.LayoutParams(-1, 0, 1));
        LinearLayout content = column(); content.setPadding(dp(18), dp(2), dp(18), dp(24)); scroll.addView(content);
        LinearLayout transfer = card(content);
        status = label("Starting NexDrop...", 14); transfer.addView(status);
        progressLabel = label("Ready for your next transfer", 14); progressLabel.setVisibility(View.GONE); transfer.addView(progressLabel);
        progress = new ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal); progress.setMax(100); progress.setProgressTintList(android.content.res.ColorStateList.valueOf(blue)); progress.setVisibility(View.GONE); transfer.addView(progress, new LinearLayout.LayoutParams(-1, dp(12)));
        cancel = button("Cancel transfer"); cancel.setVisibility(View.GONE); transfer.addView(cancel);
        cancel.setOnClickListener(v -> { cancelled = true; if (engine != null) engine.cancelSend(); status("Cancelling transfer..."); });
        sendPage = column(); content.addView(sendPage);
        LinearLayout nearby = card(sendPage);
        heading(nearby, "Who are you sending to?", "Select a device on the same Wi-Fi.");
        deviceList = column(); nearby.addView(deviceList); deviceList.addView(label("Looking for nearby devices...", 15));
        selectedLabel = label("Choose a device to get started.", 13); nearby.addView(selectedLabel);
        send = button("Choose files to send"); primary(send, true); nearby.addView(send); send.setEnabled(false);
        send.setOnClickListener(v -> { if (selected != null) pickFiles(selected); });
        manual = button("Connect by IP"); nearby.addView(manual); manual.setEnabled(false); manual.setOnClickListener(v -> promptIp());
        LinearLayout steps = card(sendPage); heading(steps, "Three steps. That's it.", "1   Choose a receiving device\n2   Pick one or more files\n3   Enter their 4-digit PIN");
        steps.addView(label("The receiver will be asked to accept each file. Keep both apps open until the transfer finishes.", 13));
        receivePage = column(); content.addView(receivePage);
        LinearLayout connection = card(receivePage); heading(connection, "Ready to receive", "Give the sender this 4-digit PIN.");
        identity = label("Starting...", 25); identity.setTypeface(android.graphics.Typeface.MONOSPACE, 1); identity.setTextColor(blue); identity.setTextIsSelectable(true); connection.addView(identity);
        Button copy = button("Copy PIN"); connection.addView(copy); copy.setOnClickListener(v -> { if (engine != null) { ((android.content.ClipboardManager)getSystemService(CLIPBOARD_SERVICE)).setPrimaryClip(ClipData.newPlainText("NexDrop PIN", engine.pairing.current())); status("PIN copied."); } });
        pinStatus = label("", 13); connection.addView(pinStatus);
        Button refreshPin = button("New PIN"); connection.addView(refreshPin); refreshPin.setOnClickListener(v -> { if (engine != null) try { engine.pairing.refresh(); updateIdentity(); status("A new pairing PIN is ready."); } catch (Exception e) { status(TransferEngine.message(e)); } });
        ipLabel = label("Connecting to your network...", 13); connection.addView(ipLabel);
        LinearLayout profile = card(receivePage); heading(profile, "Your device", "This is the name others will see.");
        deviceName = new EditText(this); deviceName.setSingleLine(true); deviceName.setTextSize(17); deviceName.setHint("Device name"); deviceName.setPadding(dp(12), dp(12), dp(12), dp(12)); deviceName.setBackground(surface(Color.rgb(244, 247, 252), Color.rgb(222, 229, 240))); deviceName.setFilters(new android.text.InputFilter[] { new android.text.InputFilter.LengthFilter(40) }); profile.addView(deviceName);
        Button rename = button("Save device name"); profile.addView(rename); rename.setOnClickListener(v -> { if (engine != null) try { engine.rename(deviceName.getText().toString()); status("Your device name has been updated."); } catch (Exception e) { status(TransferEngine.message(e)); } });
        LinearLayout savedFiles = card(receivePage); heading(savedFiles, "Received files", "Save a copy of your received files to Downloads or another folder.");
        Button received = button("Save received files..."); primary(received, true); savedFiles.addView(received); received.setOnClickListener(v -> chooseExport());
        savedFiles.addView(label("Export files you want to keep before uninstalling NexDrop.", 12));
        activityPage = column(); content.addView(activityPage);
        LinearLayout recent = card(activityPage); heading(recent, "Recent activity", "Your sent and received files."); history = label("No transfers yet. Your next transfer will appear here.", 14); recent.addView(history);
        String saved = getSharedPreferences("nexdrop", MODE_PRIVATE).getString("history", "");
        if (!saved.isEmpty()) { logs.addAll(Arrays.asList(saved.split("\n"))); history.setText(saved); }
        Button help = button("Need help connecting?"); content.addView(help); help.setOnClickListener(v -> showHelp());
        TextView note = label("Direct transfers. No cloud uploads.\nKeep NexDrop open on both devices.", 12); note.setGravity(Gravity.CENTER); content.addView(note);
        selectPage(0);
        worker.execute(() -> {
            try {
                TransferEngine created = new TransferEngine(this, this);
                if (destroyed) { created.close(); return; }
                engine = created; created.start();
                ui(() -> { deviceName.setText(engine.name); updateIdentity(); manual.setEnabled(true); updateSelection(); status.setText("Ready to send and receive"); handler.post(new Runnable() { public void run() { if (destroyed) return; updateIdentity(); handler.postDelayed(this, 1000); } }); });
            } catch (Exception e) { status("Could not start NexDrop: " + TransferEngine.message(e)); }
        });
    }
    private void selectPage(int page) {
        sendPage.setVisibility(page == 0 ? View.VISIBLE : View.GONE); receivePage.setVisibility(page == 1 ? View.VISIBLE : View.GONE); activityPage.setVisibility(page == 2 ? View.VISIBLE : View.GONE);
        primary(sendTab, page == 0); primary(receiveTab, page == 1); primary(activityTab, page == 2);
        sendTab.setSelected(page == 0); receiveTab.setSelected(page == 1); activityTab.setSelected(page == 2);
        pageScroll.post(() -> pageScroll.scrollTo(0, 0));
    }
    private void showHelp() {
        new AlertDialog.Builder(this).setTitle("Connect your devices").setMessage("1. Connect both devices to the same Wi-Fi and open NexDrop.\n\n2. On Send, select a device and choose your files.\n\n3. Enter the 4-digit PIN shown on the receiver's Receive screen. PINs change every 10 minutes; 3 incorrect attempts pause pairing for 30 seconds. The receiver then taps Accept file.\n\nNo devices appearing? Use Connect by IP. On Windows, allow NexDrop on Private networks in Windows Firewall. Guest Wi-Fi may block local connections.\n\nKeep Android open during transfers. Zip folders before sending. Interrupted transfers start again from the beginning.").setPositiveButton("Got it", null).show();
    }
    private void updateIdentity() {
        identity.setText(engine.pairing.current());
        int seconds = engine.pairing.secondsRemaining(), locked = engine.pairing.lockedSeconds();
        pinStatus.setText(locked > 0 ? "Pairing paused. Try again in " + locked + " seconds." : String.format(Locale.ROOT, "Changes in %d:%02d. Three incorrect attempts pause pairing.", seconds / 60, seconds % 60));
        ipLabel.setText("Your IP address: " + localAddresses());
    }
    private String localAddresses() {
        ArrayList<String> values = new ArrayList<>();
        try { for (NetworkInterface network : Collections.list(NetworkInterface.getNetworkInterfaces())) for (InetAddress a : Collections.list(network.getInetAddresses())) if (a instanceof Inet4Address && !a.isLoopbackAddress()) values.add(a.getHostAddress()); } catch (Exception ignored) { }
        return values.isEmpty() ? "Connect to Wi-Fi" : String.join(", ", values);
    }
    @Override public void peersChanged() { ui(() -> {
        if (engine == null) return;
        List<TransferEngine.Peer> peers = engine.peers();
        String oldSignature = "", newSignature = "";
        for (TransferEngine.Peer p : visiblePeers) oldSignature += p.id + p.name + p.host;
        for (TransferEngine.Peer p : peers) newSignature += p.id + p.name + p.host;
        if (oldSignature.equals(newSignature) && !visiblePeers.isEmpty()) return;
        visiblePeers = peers; deviceList.removeAllViews();
        if (peers.isEmpty()) { deviceList.addView(label("No devices nearby yet", 18)); deviceList.addView(label("Open NexDrop on the other device and connect both to the same Wi-Fi. You can also use Connect by IP below.", 14)); selected = null; updateSelection(); return; }
        String selectedId = selected == null ? "" : selected.id; selected = null;
        RadioGroup group = new RadioGroup(this);
        for (TransferEngine.Peer p : peers) {
            RadioButton row = new RadioButton(this); row.setId(View.generateViewId()); row.setText(p.toString()); row.setTextSize(16); row.setButtonTintList(android.content.res.ColorStateList.valueOf(blue)); row.setPadding(dp(10), dp(14), dp(10), dp(14)); row.setMinHeight(dp(76)); row.setBackground(surface(Color.rgb(244, 247, 252), Color.rgb(222, 229, 240))); LinearLayout.LayoutParams rowLayout = new LinearLayout.LayoutParams(-1, -2); rowLayout.bottomMargin = dp(8); group.addView(row, rowLayout);
            if (p.id.equals(selectedId)) { row.setChecked(true); selected = p; }
            row.setOnClickListener(v -> { selected = p; updateSelection(); });
        }
        deviceList.addView(group); updateSelection();
    }); }
    private void promptIp() {
        EditText input = new EditText(this); input.setHint("192.168.1.12"); input.setSingleLine(true); input.setInputType(android.text.InputType.TYPE_CLASS_PHONE);
        AlertDialog dialog = new AlertDialog.Builder(this).setTitle("Receiver IP address").setView(input).setNegativeButton("Cancel", null).setPositiveButton("Choose files", null).create();
        dialog.setOnShowListener(d -> dialog.getButton(-1).setOnClickListener(v -> {
            String host = input.getText().toString().trim();
            if (!host.matches("(?:[0-9]{1,3}\\.){3}[0-9]{1,3}")) { input.setError("Enter an IPv4 address."); return; }
            for (String part : host.split("\\.")) if (Integer.parseInt(part) > 255) { input.setError("Enter a valid IPv4 address."); return; }
            TransferEngine.Peer peer = new TransferEngine.Peer(); peer.name = host; peer.host = host; peer.port = TransferEngine.TRANSFER_PORT;
            dialog.dismiss(); pickFiles(peer);
        })); dialog.show();
    }
    private void pickFiles(TransferEngine.Peer peer) {
        if (busy || engine == null) return; sendTarget = peer;
        Intent picker = new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType("*/*").putExtra(Intent.EXTRA_ALLOW_MULTIPLE, true);
        startActivityForResult(picker, PICK_FILES);
    }
    @Override protected void onActivityResult(int request, int result, Intent data) {
        super.onActivityResult(request, result, data);
        if (result != RESULT_OK || data == null) return;
        if (request == EXPORT_FILE && exportFile != null && data.getData() != null) {
            final File file = exportFile; final Uri destination = data.getData(); exportFile = null;
            worker.execute(() -> { try (InputStream in = new FileInputStream(file); OutputStream out = getContentResolver().openOutputStream(destination, "w")) { if (out == null) throw new IOException("Cannot open destination."); copy(in, out, false); status("Saved " + file.getName()); } catch (Exception e) { status("Export failed: " + TransferEngine.message(e)); } }); return;
        }
        if (request != PICK_FILES || sendTarget == null) return;
        ArrayList<Uri> files = new ArrayList<>();
        if (data.getClipData() != null) for (int i = 0; i < data.getClipData().getItemCount(); i++) files.add(data.getClipData().getItemAt(i).getUri());
        else if (data.getData() != null) files.add(data.getData());
        if (files.isEmpty()) return;
        EditText input = new EditText(this); input.setSingleLine(true); input.setHint("1234"); input.setInputType(android.text.InputType.TYPE_CLASS_NUMBER); input.setKeyListener(android.text.method.DigitsKeyListener.getInstance("0123456789")); input.setFilters(new android.text.InputFilter[] { new android.text.InputFilter.LengthFilter(4) });
        TransferEngine.Peer target = sendTarget;
        AlertDialog dialog = new AlertDialog.Builder(this).setTitle("Verify " + target.name).setMessage("Enter the 4-digit PIN shown on the receiver.").setView(input).setNegativeButton("Cancel", null).setPositiveButton("Send", null).create();
        dialog.setOnShowListener(d -> dialog.getButton(-1).setOnClickListener(v -> {
            String code = input.getText().toString().trim();
            if (!code.matches("[0-9]{4}")) { input.setError("Enter the receiver's 4-digit PIN."); return; }
            dialog.dismiss(); sendFiles(target, files, code);
        })); dialog.show();
    }
    private void sendFiles(TransferEngine.Peer target, List<Uri> files, String code) {
        setBusy(true); cancelled = false; engine.beginSend();
        worker.execute(() -> {
            try {
                for (Uri uri : files) {
                    if (cancelled) throw new IOException("Transfer cancelled.");
                    String filename = "file";
                    try (Cursor cursor = getContentResolver().query(uri, new String[] { OpenableColumns.DISPLAY_NAME }, null, null, null)) { if (cursor != null && cursor.moveToFirst()) filename = cursor.getString(0); }
                    if (!TransferEngine.safeName(filename)) throw new IOException("Filename must be Windows-compatible, with at most 180 characters: " + filename);
                    File staged = File.createTempFile("send-", ".tmp", getCacheDir());
                    try {
                        status("Preparing " + filename + "…");
                        try (InputStream in = getContentResolver().openInputStream(uri); OutputStream out = new FileOutputStream(staged)) {
                            if (in == null) throw new IOException("Cannot read selected file."); copy(in, out, true);
                        }
                        engine.send(target, staged, filename, code);
                    } finally { staged.delete(); }
                }
            } catch (Exception e) { status("Send failed: " + TransferEngine.message(e)); }
            finally { ui(() -> setBusy(false)); }
        });
    }
    private void copy(InputStream in, OutputStream out, boolean cancellable) throws IOException {
        byte[] buffer = new byte[131072]; int count;
        while ((count = in.read(buffer)) >= 0) { if (cancellable && cancelled) throw new IOException("Transfer cancelled."); out.write(buffer, 0, count); }
    }
    private void setBusy(boolean value) { busy = value; updateSelection(); manual.setEnabled(!value); cancel.setVisibility(value ? View.VISIBLE : View.GONE); if (value) { progress.setVisibility(View.VISIBLE); progressLabel.setVisibility(View.VISIBLE); progress.setProgress(0); } }
    private void updateSelection() { send.setEnabled(engine != null && !busy && selected != null); selectedLabel.setText(selected == null ? "Choose a device to get started." : "Sending to " + selected.name); }
    @Override public boolean approve(String sender, String filename, long size) throws Exception {
        CountDownLatch answer = new CountDownLatch(1); boolean[] accepted = { false };
        ui(() -> {
            if (isFinishing()) { answer.countDown(); return; }
            ScrollView offerScroll = new ScrollView(this); LinearLayout offerDetails = column(); offerDetails.setPadding(dp(24), dp(8), dp(24), dp(12)); offerScroll.addView(offerDetails);
            offerDetails.addView(label(sender + " would like to send you a file.", 16));
            TextView offeredName = label(filename, 18); offeredName.setTypeface(null, 1); offeredName.setTextIsSelectable(true); offerDetails.addView(offeredName);
            offerDetails.addView(label(sizeText(size), 16)); offerDetails.addView(label("Only accept files you are expecting. This request expires after 70 seconds.", 13));
            AlertDialog dialog = new AlertDialog.Builder(this).setTitle("Incoming file").setView(offerScroll)
                .setPositiveButton("Accept file", (d, w) -> { accepted[0] = true; answer.countDown(); })
                .setNegativeButton("Decline", (d, w) -> answer.countDown()).setOnCancelListener(d -> answer.countDown()).create();
            dialog.show(); dialog.getButton(-1).setTextColor(blue); dialog.getButton(-2).setTextColor(muted); handler.postDelayed(() -> { if (dialog.isShowing()) dialog.dismiss(); answer.countDown(); }, 70000);
        });
        answer.await(75, TimeUnit.SECONDS); return accepted[0] && !destroyed;
    }
    @Override public void status(String text) { ui(() -> status.setText(text)); }
    @Override public void progress(String label, long done, long size) { ui(() -> { progress.setVisibility(View.VISIBLE); progressLabel.setVisibility(View.VISIBLE); progressLabel.setText(label + " · " + sizeText(done) + " / " + sizeText(size)); progress.setProgress(size == 0 ? 100 : (int)(done * 100.0 / size)); }); }
    @Override public void saved(File file) { ui(() -> addLog("Received: " + file.getName())); }
    @Override public void sent(String name, String peer) { ui(() -> addLog("Sent: " + name + " → " + peer)); }
    private void addLog(String text) {
        logs.add(0, android.text.format.DateFormat.format("MM-dd HH:mm", new Date()) + "  " + text);
        while (logs.size() > 40) logs.remove(logs.size() - 1);
        String value = String.join("\n", logs); history.setText(value); getSharedPreferences("nexdrop", MODE_PRIVATE).edit().putString("history", value).apply();
    }
    private void chooseExport() {
        if (engine == null) return;
        File[] files = engine.receiveDir.listFiles(file -> file.isFile() && !file.getName().startsWith("."));
        if (files == null || files.length == 0) { status("No received files yet."); return; }
        Arrays.sort(files, (a, b) -> Long.compare(b.lastModified(), a.lastModified()));
        String[] names = new String[files.length]; for (int i = 0; i < files.length; i++) names[i] = files[i].getName() + " · " + sizeText(files[i].length());
        new AlertDialog.Builder(this).setTitle("Save a received file").setItems(names, (d, which) -> {
            exportFile = files[which]; startActivityForResult(new Intent(Intent.ACTION_CREATE_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType("application/octet-stream").putExtra(Intent.EXTRA_TITLE, exportFile.getName()), EXPORT_FILE);
        }).setNegativeButton("Cancel", null).show();
    }
    private void ui(Runnable action) { if (!destroyed) runOnUiThread(() -> { if (!destroyed) action.run(); }); }
    private LinearLayout column() { LinearLayout view = new LinearLayout(this); view.setOrientation(LinearLayout.VERTICAL); return view; }
    private android.graphics.drawable.GradientDrawable surface(int fill, int border) { android.graphics.drawable.GradientDrawable d = new android.graphics.drawable.GradientDrawable(); d.setColor(fill); d.setCornerRadius(dp(16)); d.setStroke(dp(1), border); return d; }
    private LinearLayout card(LinearLayout parent) { LinearLayout view = column(); view.setPadding(dp(20), dp(18), dp(20), dp(18)); view.setBackground(surface(Color.WHITE, Color.rgb(225, 232, 242))); LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(-1, -2); lp.bottomMargin = dp(14); parent.addView(view, lp); return view; }
    private void heading(LinearLayout parent, String title, String subtitle) { TextView heading = label(title, 21); heading.setTypeface(null, 1); heading.setTextColor(ink); parent.addView(heading); parent.addView(label(subtitle, 14)); gap(parent, 10); }
    private TextView label(String text, int size) { TextView v = new TextView(this); v.setText(text); v.setTextSize(size); v.setTextColor(muted); v.setPadding(0, dp(5), 0, dp(5)); v.setLineSpacing(dp(3), 1); return v; }
    private Button button(String text) { Button b = new Button(this); b.setText(text); b.setTextSize(14); b.setTypeface(null, 1); b.setAllCaps(false); b.setMinHeight(dp(50)); b.setPadding(dp(12), dp(10), dp(12), dp(10)); b.setBackground(surface(Color.WHITE, Color.rgb(222, 229, 240))); b.setTextColor(ink); LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(-1, -2); lp.topMargin = dp(8); b.setLayoutParams(lp); return b; }
    private void primary(Button button, boolean selected) { button.setBackground(surface(selected ? blue : Color.WHITE, selected ? blue : Color.rgb(222, 229, 240))); int[][] states = { new int[] { -android.R.attr.state_enabled }, new int[] {} }; button.setTextColor(new android.content.res.ColorStateList(states, new int[] { selected ? Color.rgb(198, 211, 255) : muted, selected ? Color.WHITE : ink })); }
    private void gap(LinearLayout root, int height) { root.addView(new View(this), new LinearLayout.LayoutParams(1, dp(height))); }
    private int dp(int value) { return (int)(getResources().getDisplayMetrics().density * value); }
    public static String sizeText(long size) { return size >= 1073741824L ? String.format(Locale.ROOT, "%.1f GB", size / 1073741824.0) : size >= 1048576 ? String.format(Locale.ROOT, "%.1f MB", size / 1048576.0) : size >= 1024 ? String.format(Locale.ROOT, "%.1f KB", size / 1024.0) : size + " B"; }
    @Override protected void onDestroy() { destroyed = true; cancelled = true; if (engine != null) engine.close(); worker.shutdownNow(); handler.removeCallbacksAndMessages(null); super.onDestroy(); }
}
