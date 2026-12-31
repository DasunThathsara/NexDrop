using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NexDrop;

public sealed record Peer(string Id, string Name, string Host, int Port, string Platform, DateTime Seen);
public sealed record Offer(string Name, long Size, string Sender);
public sealed class TransferEngine : IDisposable
{
    public const int DiscoveryPort = 45872, TransferPort = 45873;
    public static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NexDrop");
    readonly CancellationTokenSource life = new();
    readonly ConcurrentDictionary<string, Peer> peers = new();
    readonly SemaphoreSlim incoming = new(1, 1);
    readonly X509Certificate2 certificate;
    readonly TcpListener listener;
    UdpClient? udp;
    public string Id { get; }
    public string Name { get; private set; }
    public string ReceiveDirectory { get; set; }
    public PairingPin Pairing { get; } = new();
    public string Code => Pairing.Current;
    public event Action? PeersChanged;
    public event Action<string>? Status;
    public event Action<string, long, long>? Progress;
    public event Action<string>? Saved;
    public Func<Offer, Task<bool>> Approve { get; set; } = _ => Task.FromResult(false);
    public IEnumerable<Peer> Peers => peers.Values.Where(p => DateTime.UtcNow - p.Seen < TimeSpan.FromSeconds(14)).OrderBy(p => p.Name);

    public TransferEngine(int port = TransferPort, string? dataDirectory = null)
    {
        string dir = dataDirectory ?? DataDir;
        Directory.CreateDirectory(dir);
        var settingsPath = Path.Combine(dir, "settings.json");
        JsonObject? settings = null;
        try { settings = JsonNode.Parse(File.ReadAllText(settingsPath))?.AsObject(); } catch { }
        Id = settings?["id"]?.GetValue<string>() ?? Guid.NewGuid().ToString();
        Name = settings?["name"]?.GetValue<string>() ?? Environment.MachineName;
        ReceiveDirectory = settings?["folder"]?.GetValue<string>() ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "NexDrop");
        SettingsPath = settingsPath;
        var certPath = Path.Combine(dir, "identity.pfx");
        if (File.Exists(certPath)) certificate = X509CertificateLoader.LoadPkcs12FromFile(certPath, "");
        else
        {
            using var key = RSA.Create(2048);
            var req = new CertificateRequest("CN=NexDrop", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
            using var generated = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
            File.WriteAllBytes(certPath, generated.Export(X509ContentType.Pfx, ""));
            certificate = X509CertificateLoader.LoadPkcs12FromFile(certPath, "");
        }
        listener = new TcpListener(IPAddress.Any, port);
        SaveSettings();
    }
    string SettingsPath { get; }
    public void Rename(string name)
    {
        name = name.Trim();
        if (name.Length is < 1 or > 40) throw new ArgumentException("Use a device name of 1–40 characters.");
        Name = name;
        SaveSettings();
        _ = Announce();
    }
    public void SaveSettings() => File.WriteAllText(SettingsPath, JsonSerializer.Serialize(new { id = Id, name = Name, folder = ReceiveDirectory }));
    public void Start(bool discovery = true)
    {
        listener.Start();
        _ = AcceptLoop();
        if (!discovery) return;
        try
        {
            udp = new UdpClient(AddressFamily.InterNetwork);
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, DiscoveryPort));
            udp.EnableBroadcast = true;
            udp.JoinMulticastGroup(IPAddress.Parse("239.255.77.77"));
            _ = DiscoveryLoop();
            _ = Task.Run(async () =>
            {
                try { while (!life.IsCancellationRequested) { await Announce(); PeersChanged?.Invoke(); await Task.Delay(3000, life.Token); } }
                catch (OperationCanceledException) { }
            });
        }
        catch (Exception e) { Status?.Invoke("Discovery unavailable: " + e.Message + ". Use Connect by IP."); }
    }
    async Task Announce()
    {
        if (udp == null) return;
        byte[] packet = JsonSerializer.SerializeToUtf8Bytes(new { app = "nexdrop", version = 2, id = Id, name = Name, port = ((IPEndPoint)listener.LocalEndpoint).Port, platform = "Windows" });
        foreach (var host in new[] { IPAddress.Broadcast, IPAddress.Parse("239.255.77.77") })
            try { await udp.SendAsync(packet, new IPEndPoint(host, DiscoveryPort), life.Token); } catch { }
    }
    async Task DiscoveryLoop()
    {
        while (!life.IsCancellationRequested)
        {
            try
            {
                var packet = await udp!.ReceiveAsync(life.Token);
                if (packet.Buffer.Length > 2048) continue;
                var p = JsonNode.Parse(packet.Buffer)!;
                if ((string?)p["app"] != "nexdrop" || (int?)p["version"] != 2) continue;
                var id = (string?)p["id"];
                var name = (string?)p["name"];
                int port = (int?)p["port"] ?? 0;
                if (id == null || id == Id || id.Length > 100 || string.IsNullOrWhiteSpace(name) || name.Length > 40 || port is < 1 or > 65535) continue;
                if (peers.Count > 256) foreach (var old in peers.Where(x => DateTime.UtcNow - x.Value.Seen > TimeSpan.FromSeconds(14))) peers.TryRemove(old.Key, out _);
                if (peers.Count > 256 && !peers.ContainsKey(id)) continue;
                peers[id] = new Peer(id, name, packet.RemoteEndPoint.Address.ToString(), port, ((string?)p["platform"] ?? "Device")[..Math.Min(((string?)p["platform"] ?? "Device").Length, 20)], DateTime.UtcNow);
                PeersChanged?.Invoke();
            }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch { }
        }
    }
    async Task AcceptLoop()
    {
        while (!life.IsCancellationRequested)
        {
            try
            {
                var client = await listener.AcceptTcpClientAsync(life.Token);
                if (!await incoming.WaitAsync(0)) { client.Dispose(); continue; }
                _ = Task.Run(async () => { try { await Receive(client); } finally { incoming.Release(); } });
            }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (Exception e) { if (!life.IsCancellationRequested) Status?.Invoke(e.Message); }
        }
    }
    async Task Receive(TcpClient client)
    {
        string? partial = null;
        bool pairingStarted = false, paired = false;
        using (client)
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(life.Token))
        {
            timeout.CancelAfter(TimeSpan.FromMinutes(2));
            var ct = timeout.Token;
            try
            {
                using var tls = new SslStream(client.GetStream());
                await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate, EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13 }, ct);
                var hello = await ReadJson(tls, ct);
                if ((int?)hello["protocol"] != 2) { await WriteJson(tls, new { error = "Update NexDrop on both devices to use 4-digit PIN pairing." }, ct); return; }
                string pin;
                try { pin = Pairing.Begin(); }
                catch (IOException e) { await WriteJson(tls, new { error = e.Message }, ct); return; }
                pairingStarted = true;
                await PinPairing.Server(tls, pin, Convert.ToHexString(SHA256.HashData(certificate.RawData)), ct);
                Pairing.Confirm(pin); paired = true;
                await WriteJson(tls, new { status = "paired" }, ct);
                var offer = await ReadJson(tls, ct);
                string name = (string?)offer["name"] ?? "";
                long size = (long?)offer["size"] ?? -1;
                string sender = (string?)offer["sender"] ?? "Unknown device";
                if ((int?)offer["version"] != 2 || !SafeName(name) || size < 0 || sender.Length > 40) throw new IOException("Invalid file offer.");
                var approval = Approve(new Offer(name, size, sender));
                bool accepted = await approval.WaitAsync(TimeSpan.FromSeconds(75), ct);
                if (!accepted) { await WriteJson(tls, new { status = "rejected" }, ct); return; }
                Directory.CreateDirectory(ReceiveDirectory);
                if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(ReceiveDirectory))!).AvailableFreeSpace - 10485760 < size) throw new IOException("Not enough free disk space.");
                partial = Path.Combine(ReceiveDirectory, "." + Guid.NewGuid() + ".part");
                await using (var file = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true))
                {
                    await WriteJson(tls, new { status = "accepted" }, ct);
                    long done = 0;
                    byte[] buffer = new byte[131072];
                    DateTime tick = DateTime.MinValue;
                    while (done < size)
                    {
                        timeout.CancelAfter(TimeSpan.FromMinutes(2));
                        int count = await tls.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, size - done)), ct);
                        if (count == 0) throw new IOException("Sender disconnected before the file was complete.");
                        await file.WriteAsync(buffer.AsMemory(0, count), ct);
                        done += count;
                        if ((DateTime.UtcNow - tick).TotalMilliseconds > 150) { Progress?.Invoke("Receiving " + name, done, size); tick = DateTime.UtcNow; }
                    }
                    await file.FlushAsync(ct);
                }
                string dest = UniqueDestination(ReceiveDirectory, name);
                File.Move(partial, dest);
                partial = null;
                await WriteJson(tls, new { status = "complete" }, ct);
                Progress?.Invoke("Received " + name, size, size);
                Saved?.Invoke(dest);
                Status?.Invoke("Received " + name);
            }
            catch (Exception e) { if (!life.IsCancellationRequested) Status?.Invoke("Receive failed: " + e.Message); }
            finally { if (pairingStarted && !paired) Pairing.Failed(); if (partial != null) try { File.Delete(partial); } catch { } }
        }
    }
    public async Task Send(Peer peer, string path, string expectedCode, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation, life.Token);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));
        var ct = timeout.Token;
        using var client = new TcpClient();
        await client.ConnectAsync(peer.Host, peer.Port, ct);
        string code = expectedCode.Trim();
        if (code.Length != 4 || !code.All(c => c is >= '0' and <= '9')) throw new IOException("Enter the receiver's 4-digit PIN.");
        string certificateHash = "";
        // Authentication is completed by certificate-bound J-PAKE before any file metadata is sent.
        using var tls = new SslStream(client.GetStream(), false, (_, cert, _, _) => { if (cert == null) return false; certificateHash = Convert.ToHexString(SHA256.HashData(cert.GetRawCertData())); return true; });
        await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = "NexDrop", EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13 }, ct);
        await WriteJson(tls, new { protocol = 2 }, ct);
        try { await PinPairing.Client(tls, code, certificateHash, ct); }
        catch (Org.BouncyCastle.Crypto.CryptoException e) { throw new IOException("The PIN is incorrect or expired. Check the receiver's current PIN.", e); }
        if ((string?)(await ReadJson(tls, ct))["status"] != "paired") throw new IOException("PIN pairing was not confirmed.");
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 131072, true);
        await WriteJson(tls, new { version = 2, name = Path.GetFileName(path), size = file.Length, sender = Name }, ct);
        Status?.Invoke("Waiting for " + peer.Name + " to accept…");
        if ((string?) (await ReadJson(tls, ct))["status"] != "accepted") throw new IOException("The receiver declined the file.");
        long done = 0;
        byte[] buffer = new byte[131072];
        DateTime tick = DateTime.MinValue;
        int count;
        while ((count = await file.ReadAsync(buffer, ct)) != 0)
        {
            timeout.CancelAfter(TimeSpan.FromMinutes(2));
            await tls.WriteAsync(buffer.AsMemory(0, count), ct);
            done += count;
            if ((DateTime.UtcNow - tick).TotalMilliseconds > 150) { Progress?.Invoke("Sending " + Path.GetFileName(path), done, file.Length); tick = DateTime.UtcNow; }
        }
        await tls.FlushAsync(ct);
        if ((string?)(await ReadJson(tls, ct))["status"] != "complete") throw new IOException("Receiver did not confirm saving the file.");
        Progress?.Invoke("Sent " + Path.GetFileName(path), done, file.Length);
        Status?.Invoke("Sent " + Path.GetFileName(path));
    }
    public static bool SafeName(string name) => name.Length is > 0 and <= 180 && name != "." && name != ".." && !name.Any(c => c < 32 || "<>:\"/\\|?*".Contains(c)) && !name.EndsWith('.') && !name.EndsWith(' ') && !new[] { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" }.Contains(name.Split('.')[0].ToUpperInvariant());
    static string UniqueDestination(string dir, string name)
    {
        string dest = Path.Combine(dir, name);
        for (int i = 1; File.Exists(dest) || Directory.Exists(dest); i++) dest = Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}");
        return dest;
    }
    public static async Task<JsonObject> ReadJson(Stream stream, CancellationToken ct)
    {
        using var bytes = new MemoryStream();
        byte[] b = new byte[1];
        while (bytes.Length < 65536)
        {
            if (await stream.ReadAsync(b, ct) == 0) throw new IOException("Connection closed.");
            if (b[0] == 10) return JsonNode.Parse(bytes.ToArray())?.AsObject() ?? throw new IOException("Invalid message.");
            bytes.WriteByte(b[0]);
        }
        throw new IOException("Message too large.");
    }
    public static async Task WriteJson(Stream stream, object value, CancellationToken ct)
    {
        await stream.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value) + "\n"), ct);
        await stream.FlushAsync(ct);
    }
    public void Dispose() { life.Cancel(); listener.Stop(); udp?.Dispose(); }
}
