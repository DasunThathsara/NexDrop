using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;

namespace NexDrop;

public sealed class MainForm : Form
{
    readonly TransferEngine engine;
    readonly ListBox devices = new() { Name = "NearbyDevices", Dock = DockStyle.Top, Height = 228, BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed, IntegralHeight = false, BackColor = Color.White, AccessibleName = "Nearby devices" };
    readonly Label empty = Ui.Label("No devices nearby yet\n\nOpen NexDrop on the other device and connect both to the same Wi-Fi. You can also connect using its IP address.", 11, false, Ui.Muted);
    readonly Label selection = Ui.Label("Select a device above to get started.", 10, false, Ui.Muted);
    readonly Label status = Ui.Label("Starting NexDrop…", 10, false, Ui.Muted);
    readonly Label progressText = Ui.Label("Ready for your next transfer", 12, true);
    readonly ProgressBar progress = new() { Dock = DockStyle.Top, Height = 10, Margin = new Padding(0, 6, 0, 14) };
    readonly ListBox history = new() { Dock = DockStyle.Top, Height = 110, BorderStyle = BorderStyle.None, HorizontalScrollbar = true, BackColor = Color.White, Font = new Font("Segoe UI", 10), IntegralHeight = false };
    readonly Label historyEmpty = Ui.Label("Your sent and received files will appear here.", 10, false, Ui.Muted);
    readonly Button send = Ui.Button("Choose files to send", true);
    readonly Button manual = Ui.Button("Connect by IP");
    readonly Button cancel = Ui.Button("Cancel transfer");
    readonly TextBox name = new() { Dock = DockStyle.Top, MaxLength = 40, Margin = new Padding(0, 0, 0, 6), AccessibleName = "Your device name" };
    CancellationTokenSource? outgoing;
    readonly List<string> log = new();
    bool started;

    public MainForm(TransferEngine? transferEngine = null)
    {
        engine = transferEngine ?? new TransferEngine();
        Text = "NexDrop"; Font = new Font("Segoe UI", 10); AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1080, 850); MinimumSize = new Size(820, 620); BackColor = Ui.Background;
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        var root = Ui.Stack(28); scroll.Controls.Add(root); Controls.Add(scroll);
        var header = Ui.Stack(); header.Padding = new Padding(0, 0, 0, 12);
        Ui.Add(header, Ui.Label("NexDrop", 30, true));
        Ui.Add(header, Ui.Label("A little closer. Share files across your Wi-Fi.", 11, false, Ui.Muted)); Ui.Add(root, header);
        var columns = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34)); columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 66));
        var identity = Ui.Card(); identity.Margin = new Padding(0, 0, 16, 16);
        Ui.Add(identity, Ui.Label("This device", 17, true));
        Ui.Add(identity, Ui.Label("Choose the name others will see.", 9, false, Ui.Muted));
        name.Text = engine.Name; Ui.Add(identity, name);
        var rename = Ui.Button("Save name"); Ui.Add(identity, rename);
        rename.Click += (_, _) => { try { engine.Rename(name.Text); Notify("Your device name has been updated."); } catch (Exception e) { Notify(e.Message); } };
        Ui.Add(identity, Ui.Label("YOUR PAIRING PIN", 9, true, Ui.Muted));
        var code = Ui.Label(engine.Code, 28, true, Ui.Blue); code.Font = new Font("Consolas", 28, FontStyle.Bold); Ui.Add(identity, code);
        Ui.Add(identity, Ui.Label("Give this PIN to someone sending you a file.", 9, false, Ui.Muted));
        var copy = Ui.Button("Copy PIN"); Ui.Add(identity, copy); copy.Click += (_, _) => { try { Clipboard.SetText(engine.Code); Notify("PIN copied."); } catch (Exception e) { Notify(e.Message); } };
        var pinStatus = Ui.Label("", 9, false, Ui.Muted); Ui.Add(identity, pinStatus);
        var refreshPin = Ui.Button("New PIN"); Ui.Add(identity, refreshPin);
        void UpdatePin() { code.Text = engine.Code; int locked = engine.Pairing.LockedSeconds; int seconds = engine.Pairing.SecondsRemaining; pinStatus.Text = locked > 0 ? $"Pairing paused. Try again in {locked}s." : $"Changes in {seconds / 60}:{seconds % 60:D2} ? 3 incorrect attempts pause pairing"; refreshPin.Enabled = locked == 0; }
        refreshPin.Click += (_, _) => { try { engine.Pairing.Refresh(); UpdatePin(); Notify("A new pairing PIN is ready."); } catch (Exception e) { Notify(e.Message); } };
        var pinTimer = new System.Windows.Forms.Timer { Interval = 1000 }; pinTimer.Tick += (_, _) => UpdatePin(); pinTimer.Start(); UpdatePin();
        FormClosed += (_, _) => { pinTimer.Stop(); pinTimer.Dispose(); };
        string addresses = string.Join("\n", NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up).SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address).Where(x => x.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(x)).Distinct());
        Ui.Add(identity, Ui.Label("IP ADDRESS", 9, true, Ui.Muted));
        Ui.Add(identity, Ui.Label(string.IsNullOrEmpty(addresses) ? "Connect to Wi-Fi to get started" : addresses, 10));
        columns.Controls.Add(identity, 0, 0);
        var nearby = Ui.Card();
        Ui.Add(nearby, Ui.Label("Who are you sending to?", 19, true));
        Ui.Add(nearby, Ui.Label("1  Select a device     2  Choose files     3  Enter their PIN", 10, false, Ui.Muted));
        Ui.Add(nearby, empty); Ui.Add(nearby, devices); Ui.Add(nearby, selection);
        Ui.Add(nearby, send); Ui.Add(nearby, manual);
        Ui.Add(nearby, Ui.Label("You can also drop files here after selecting a device.", 9, false, Ui.Muted));
        columns.Controls.Add(nearby, 1, 0); Ui.Add(root, columns);
        devices.ItemHeight = 70; devices.DrawItem += DrawDevice;
        devices.SelectedIndexChanged += (_, _) => UpdateSelection();
        devices.Visible = false; send.Enabled = false; manual.Enabled = false;
        var transfer = Ui.Card();
        Ui.Add(transfer, Ui.Label("Transfer", 16, true)); Ui.Add(transfer, progressText); Ui.Add(transfer, progress);
        cancel.Visible = false; Ui.Add(transfer, cancel); Ui.Add(transfer, status); Ui.Add(root, transfer);
        var recent = Ui.Card();
        Ui.Add(recent, Ui.Label("Recent activity", 16, true)); Ui.Add(recent, historyEmpty); Ui.Add(recent, history);
        var open = Ui.Button("Open received files"); open.Click += (_, _) => OpenFolder();
        var folder = Ui.Button("Change save folder"); folder.Click += (_, _) => ChooseFolder();
        var help = Ui.Button("Connection help"); help.Click += (_, _) => ShowHelp();
        Ui.Add(recent, Ui.Actions(open, folder, help)); Ui.Add(root, recent);
        Ui.Add(root, Ui.Label("Direct transfers over your local network · Keep NexDrop open on both devices", 9, false, Ui.Muted));
        history.Visible = false;
        engine.Status += Notify;
        engine.PeersChanged += () => UI(UpdatePeers);
        engine.Progress += (label, done, total) => UI(() => { progressText.Text = $"{label}\n{SizeText(done)} of {SizeText(total)}"; progress.Value = total == 0 ? 100 : (int)Math.Clamp(done * 100.0 / total, 0, 100); });
        engine.Saved += path => UI(() => AddHistory("Received: " + path));
        engine.Approve = offer =>
        {
            var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            UI(() =>
            {
                if (IsDisposed) { answer.TrySetResult(false); return; }
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                Activate();
                using var dialog = new ReceiveDialog(offer, engine.ReceiveDirectory);
                using var timer = new System.Windows.Forms.Timer { Interval = 70000 };
                timer.Tick += (_, _) => { dialog.DialogResult = DialogResult.Cancel; dialog.Close(); }; timer.Start();
                answer.TrySetResult(dialog.ShowDialog(this) == DialogResult.OK);
            });
            return answer.Task;
        };
        send.Click += async (_, _) => { if (devices.SelectedItem is Peer p) await SendFiles(p); };
        manual.Click += async (_, _) =>
        {
            var host = Prompt("Connect by IP", "Enter the IP address shown on the receiving device.", "192.168.1.12");
            if (host == null) return;
            if (!IPAddress.TryParse(host.Trim(), out var ip) || ip.AddressFamily != AddressFamily.InterNetwork) { Notify("That IP address is not valid. Try an address such as 192.168.1.12."); return; }
            await SendFiles(new Peer("manual", host, host.Trim(), TransferEngine.TransferPort, "Device", DateTime.UtcNow));
        };
        cancel.Click += (_, _) => outgoing?.Cancel();
        AllowDrop = true;
        DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += async (_, e) => { if (outgoing == null && devices.SelectedItem is Peer p && e.Data?.GetData(DataFormats.FileDrop) is string[] paths) await SendFiles(p, paths); else Notify("Select a device before dropping files."); };
        Shown += (_, _) => { try { engine.Start(); started = true; manual.Enabled = true; UpdateSelection(); Notify("Ready to send and receive. Looking for nearby devices…"); } catch (Exception e) { Notify("Could not start NexDrop: " + e.Message); } };
        FormClosing += (_, _) => { outgoing?.Cancel(); engine.Dispose(); };
        try { log.AddRange(System.Text.Json.JsonSerializer.Deserialize<List<string>>(File.ReadAllText(Path.Combine(TransferEngine.DataDir, "history.json"))) ?? []); RefreshHistory(); } catch { }
    }
    void DrawDevice(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || devices.Items[e.Index] is not Peer peer) return;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        using var background = new SolidBrush(selected ? Color.FromArgb(234, 240, 255) : Color.White); e.Graphics.FillRectangle(background, e.Bounds);
        float scale = devices.DeviceDpi / 96f; int pad = (int)(12 * scale);
        var icon = new Rectangle(e.Bounds.X + pad, e.Bounds.Y + pad, (int)(40 * scale), e.Bounds.Height - pad * 2);
        using var iconBrush = new SolidBrush(Color.FromArgb(231, 237, 254)); e.Graphics.FillRectangle(iconBrush, icon);
        using var iconFont = new Font("Segoe UI", 10, FontStyle.Bold); using var titleFont = new Font("Segoe UI", 12, FontStyle.Bold);
        TextRenderer.DrawText(e.Graphics, peer.Platform == "Android" ? "M" : "PC", iconFont, icon, Ui.Blue, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        var title = new Rectangle(icon.Right + pad, e.Bounds.Y + (int)(8 * scale), Math.Max(20, e.Bounds.Right - icon.Right - pad * 2), (int)(27 * scale));
        TextRenderer.DrawText(e.Graphics, peer.Name, titleFont, title, Ui.Ink, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(e.Graphics, peer.Platform + " · " + peer.Host, Font, new Rectangle(title.X, title.Bottom, title.Width, (int)(25 * scale)), Ui.Muted, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if ((e.State & DrawItemState.Focus) != 0) e.DrawFocusRectangle();
    }
    async Task SendFiles(Peer peer, string[]? paths = null)
    {
        if (!started || outgoing != null) return;
        if (paths == null) { using var picker = new OpenFileDialog { Multiselect = true, Title = "Choose files to send to " + peer.Name }; if (picker.ShowDialog(this) != DialogResult.OK) return; paths = picker.FileNames; }
        if (paths.Any(p => !File.Exists(p) || !TransferEngine.SafeName(Path.GetFileName(p)))) { Notify("Choose files with Windows-compatible filenames (up to 180 characters). Zip folders before sending."); return; }
        var code = Prompt("Verify the receiving device", "Enter the 4-digit PIN shown on " + peer.Name + ".", "1234", true);
        if (code == null) return;
        outgoing = new CancellationTokenSource(); send.Enabled = manual.Enabled = false; cancel.Visible = true; progress.Value = 0;
        try { foreach (var path in paths) { await engine.Send(peer, path, code, outgoing.Token); AddHistory("Sent: " + Path.GetFileName(path) + " → " + peer.Name); } }
        catch (OperationCanceledException) { Notify("Transfer cancelled or timed out. You can try again."); }
        catch (Exception e) { Notify("Couldn't send the file: " + e.Message); }
        finally { outgoing.Dispose(); outgoing = null; manual.Enabled = true; cancel.Visible = false; UpdateSelection(); }
    }
    void UpdatePeers()
    {
        string? selected = (devices.SelectedItem as Peer)?.Id;
        var peers = engine.Peers.ToArray();
        if (devices.Items.Cast<Peer>().Select(p => (p.Id, p.Name, p.Host)).SequenceEqual(peers.Select(p => (p.Id, p.Name, p.Host)))) return;
        devices.BeginUpdate(); devices.Items.Clear();
        foreach (var peer in peers) { int i = devices.Items.Add(peer); if (peer.Id == selected) devices.SelectedIndex = i; }
        devices.EndUpdate(); devices.Visible = peers.Length > 0; empty.Visible = peers.Length == 0; UpdateSelection();
    }
    void UpdateSelection()
    {
        send.Enabled = started && outgoing == null && devices.SelectedItem is Peer;
        selection.Text = devices.SelectedItem is Peer p ? "Sending to " + p.Name : "Select a device above to get started.";
    }
    void AddHistory(string text)
    {
        log.Insert(0, DateTime.Now.ToString("g") + "  " + text); if (log.Count > 100) log.RemoveAt(log.Count - 1); RefreshHistory();
        try { File.WriteAllText(Path.Combine(TransferEngine.DataDir, "history.json"), System.Text.Json.JsonSerializer.Serialize(log)); } catch { }
    }
    void RefreshHistory() { history.Items.Clear(); history.Items.AddRange(log.Cast<object>().ToArray()); history.Visible = log.Count > 0; historyEmpty.Visible = log.Count == 0; }
    void UI(Action action) { if (!IsDisposed && IsHandleCreated) try { BeginInvoke(action); } catch (InvalidOperationException) { } }
    void Notify(string text) => UI(() => status.Text = text);
    void OpenFolder() { try { Directory.CreateDirectory(engine.ReceiveDirectory); Process.Start(new ProcessStartInfo(engine.ReceiveDirectory) { UseShellExecute = true }); } catch (Exception e) { Notify(e.Message); } }
    void ChooseFolder() { using var picker = new FolderBrowserDialog { InitialDirectory = engine.ReceiveDirectory }; if (picker.ShowDialog(this) == DialogResult.OK) { engine.ReceiveDirectory = picker.SelectedPath; engine.SaveSettings(); Notify("Files will be saved to " + picker.SelectedPath); } }
    void ShowHelp() => MessageBox.Show(this, "1. Connect both devices to the same Wi-Fi and open NexDrop.\n\n2. Select a device, choose files, and enter the 4-digit PIN displayed on the receiver. PINs change every 10 minutes; 3 incorrect attempts pause pairing for 30 seconds.\n\n3. The receiver clicks Accept file.\n\nNo devices appearing? Try Connect by IP. Allow NexDrop on Private networks in Windows Firewall. Guest networks may block local connections.\n\nKeep Android open during transfers. Zip folders before sending.", "Connect your devices");
    public static string SizeText(long bytes) => bytes >= 1073741824 ? $"{bytes / 1073741824.0:F1} GB" : bytes >= 1048576 ? $"{bytes / 1048576.0:F1} MB" : bytes >= 1024 ? $"{bytes / 1024.0:F1} KB" : $"{bytes} B";
    string? Prompt(string title, string label, string placeholder, bool isCode = false)
    {
        using var dialog = new Form { Text = title, ClientSize = new Size(460, 270), MinimumSize = new Size(400, 270), StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false, BackColor = Ui.Background, Font = Font, AutoScaleMode = AutoScaleMode.Dpi };
        var stack = Ui.Stack(24); dialog.Controls.Add(stack);
        Ui.Add(stack, Ui.Label(title, 17, true)); Ui.Add(stack, Ui.Label(label, 10, false, Ui.Muted));
        var input = new TextBox { Dock = DockStyle.Top, PlaceholderText = placeholder, Font = new Font("Segoe UI", 14), Margin = new Padding(0, 8, 0, 14), AccessibleName = title }; Ui.Add(stack, input);
        if (isCode) { input.MaxLength = 4; input.TextAlign = HorizontalAlignment.Center; input.KeyPress += (_, e) => { if (!char.IsControl(e.KeyChar) && (e.KeyChar < '0' || e.KeyChar > '9')) e.Handled = true; }; }
        var error = Ui.Label("", 9, false, Color.Firebrick); error.Visible = false; Ui.Add(stack, error);
        var ok = Ui.Button("Continue", true); var back = Ui.Button("Cancel"); back.DialogResult = DialogResult.Cancel; Ui.Add(stack, Ui.Actions(ok, back));
        ok.Click += (_, _) => { if (isCode && !System.Text.RegularExpressions.Regex.IsMatch(input.Text.Trim(), "^[0-9]{4}$")) { error.Text = "Enter the receiver's 4-digit PIN."; error.Visible = true; dialog.ClientSize = new Size(dialog.ClientSize.Width, Math.Max(dialog.ClientSize.Height, stack.PreferredSize.Height)); return; } dialog.DialogResult = DialogResult.OK; };
        dialog.AcceptButton = ok; dialog.CancelButton = back; dialog.Shown += (_, _) => { dialog.ClientSize = new Size(dialog.ClientSize.Width, Math.Max(dialog.ClientSize.Height, stack.PreferredSize.Height)); input.Focus(); };
        return dialog.ShowDialog(this) == DialogResult.OK ? input.Text : null;
    }
}
