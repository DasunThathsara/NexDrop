using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using NexDrop;

string temp = Path.Combine(Path.GetTempPath(), "NexDrop-tests-" + Guid.NewGuid());
Directory.CreateDirectory(temp);
int FreePort() { var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); int p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p; }
void Check(bool ok, string label) { if (!ok) throw new Exception("FAILED: " + label); Console.WriteLine("PASS " + label); }
int receiverPort = FreePort();
using var receiver = new TransferEngine(receiverPort, Path.Combine(temp, "receiver"));
using var sender = new TransferEngine(FreePort(), Path.Combine(temp, "sender"));
receiver.ReceiveDirectory = Path.Combine(temp, "received");
receiver.Approve = _ => Task.FromResult(true);
receiver.Start(false);
var peer = new Peer("test", "Receiver", "127.0.0.1", receiverPort, "Test", DateTime.UtcNow);
string path = Path.Combine(temp, "sample.bin");
File.WriteAllBytes(path, RandomNumberGenerator.GetBytes(4 * 1024 * 1024 + 7));
await sender.Send(peer, path, receiver.Code, CancellationToken.None);
Check(File.ReadAllBytes(path).SequenceEqual(File.ReadAllBytes(Path.Combine(receiver.ReceiveDirectory, "sample.bin"))), "large binary transfer preserves exact bytes");
await sender.Send(peer, path, receiver.Code, CancellationToken.None);
Check(File.Exists(Path.Combine(receiver.ReceiveDirectory, "sample (1).bin")), "duplicate filenames do not overwrite");
string empty = Path.Combine(temp, "empty.txt"); File.WriteAllText(empty, "");
await sender.Send(peer, empty, receiver.Code, CancellationToken.None);
Check(new FileInfo(Path.Combine(receiver.ReceiveDirectory, "empty.txt")).Length == 0, "zero-byte transfer");
string unicode = Path.Combine(temp, "hello-සිංහල-世界.txt"); File.WriteAllText(unicode, "NexDrop 🌍");
await sender.Send(peer, unicode, receiver.Code, CancellationToken.None);
Check(File.ReadAllText(Path.Combine(receiver.ReceiveDirectory, Path.GetFileName(unicode))) == "NexDrop 🌍", "Unicode filenames and contents");
receiver.Approve = _ => Task.FromResult(false);
bool rejected = false; try { await sender.Send(peer, path, receiver.Code, CancellationToken.None); } catch (IOException) { rejected = true; }
Check(rejected, "receiver can reject files");
bool wrongCode = false; try { await sender.Send(peer, path, receiver.Code == "0000" ? "0001" : "0000", CancellationToken.None); } catch { wrongCode = true; }
Check(wrongCode, "incorrect PIN blocks file transfer");
Check(!TransferEngine.SafeName("../escape") && !TransferEngine.SafeName("CON.txt") && !TransferEngine.SafeName("C:\\bad") && !TransferEngine.SafeName("NUL") && TransferEngine.SafeName("photo.jpg"), "unsafe and reserved filenames rejected");
sender.Rename("My laptop");
using var reloaded = new TransferEngine(FreePort(), Path.Combine(temp, "sender"));
Check(reloaded.Name == "My laptop" && reloaded.Id == sender.Id, "name and device ID persist independently of temporary PIN");
using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
bool cancelled = false; try { await sender.Send(peer, path, receiver.Code, cancellation.Token); } catch (OperationCanceledException) { cancelled = true; }
Check(cancelled, "outgoing cancellation");
receiver.Approve = _ => Task.FromResult(true);
// A partial upload must never become a completed file.
using (var client = new TcpClient()) {
    await client.ConnectAsync("127.0.0.1", receiverPort);
    using var tls = new System.Net.Security.SslStream(client.GetStream(), false, (_, _, _, _) => true);
    await tls.AuthenticateAsClientAsync("NexDrop");
    await TransferEngine.WriteJson(tls, new { protocol = 2 }, CancellationToken.None);
    await PinPairing.Client(tls, receiver.Code, Convert.ToHexString(SHA256.HashData(tls.RemoteCertificate!.GetRawCertData())), CancellationToken.None);
    await TransferEngine.ReadJson(tls, CancellationToken.None);
    await TransferEngine.WriteJson(tls, new { version = 2, sender = "Test", name = "interrupted.bin", size = 1024 }, CancellationToken.None);
    await TransferEngine.ReadJson(tls, CancellationToken.None);
    await tls.WriteAsync(new byte[7]);
}
await Task.Delay(300);
Check(!File.Exists(Path.Combine(receiver.ReceiveDirectory, "interrupted.bin")) && Directory.GetFiles(receiver.ReceiveDirectory, "*.part").Length == 0, "interrupted uploads are removed");
for (int i = 0; i < 3; i++)
{
    bool refused = false;
    try { await sender.Send(peer, path, receiver.Code == "0000" ? "0001" : "0000", CancellationToken.None); } catch { refused = true; }
    Check(refused, "incorrect PIN refused over network, attempt " + (i + 1));
    await Task.Delay(100);
}
Check(receiver.Pairing.LockedSeconds > 0, "network pairing failures activate lockout");
bool networkLocked = false;
try { await sender.Send(peer, path, receiver.Code, CancellationToken.None); } catch (IOException e) { networkLocked = e.Message.Contains("attempts"); }
Check(networkLocked, "lockout is enforced on new network connections");
long clock = 0;
var pins = new PairingPin(() => clock, 1000);
string oldPin = pins.Current;
Check(oldPin.Length == 4 && oldPin.All(c => c >= '0' && c <= '9'), "PIN contains exactly four ASCII digits");
clock = 1001;
Check(pins.Current != oldPin, "expired PIN is replaced");
bool expired = false; try { pins.Confirm(oldPin); } catch (IOException) { expired = true; }
Check(expired, "expired PIN cannot complete pairing");
pins.Failed(); pins.Failed(); pins.Failed();
bool locked = false; try { pins.Begin(); } catch (IOException) { locked = true; }
Check(locked && pins.LockedSeconds == 30, "three failed attempts pause pairing for 30 seconds");
bool refreshBlocked = false; try { pins.Refresh(); } catch (IOException) { refreshBlocked = true; }
Check(refreshBlocked, "refresh does not bypass attempt limits");
clock += 30001; pins.Confirm(pins.Begin());
pins.Failed(); pins.Confirm(pins.Begin()); pins.Failed(); pins.Failed();
Check(pins.LockedSeconds == 0, "correct pairing clears previous failed attempts");
Console.WriteLine("All engine tests passed.");
