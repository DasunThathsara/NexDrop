using NexDrop;
string root = Path.GetFullPath(Path.Combine("build", "interop"));
Directory.CreateDirectory(root);
if (args[0] == "receive")
{
    using var engine = new TransferEngine(45874, Path.Combine(root, "identity"));
    engine.ReceiveDirectory = Path.Combine(root, "received");
    engine.Approve = _ => Task.FromResult(true);
    var done = new TaskCompletionSource<string>();
    engine.Saved += p => done.TrySetResult(p);
    engine.Status += Console.WriteLine;
    engine.Start(false);
    File.WriteAllText(Path.Combine(root, "windows-code.txt"), engine.Code);
    Console.WriteLine("WINDOWS READY " + engine.Code);
    string path = await done.Task.WaitAsync(TimeSpan.FromMinutes(5));
    var bytes = File.ReadAllBytes(path);
    if (bytes.Length != 2097159 || bytes.Where((b, i) => b != (byte)(i % 251)).Any()) throw new Exception("Android to Windows bytes mismatch.");
    Console.WriteLine("PASS Android → Windows TLS and exact binary integrity");
    await Task.Delay(500);
}
else
{
    using var engine = new TransferEngine(45876, Path.Combine(root, "sender"));
    string path = Path.Combine(root, "windows-payload.bin");
    File.WriteAllBytes(path, Enumerable.Range(0, 2097159).Select(i => (byte)(i % 251)).ToArray());
    await engine.Send(new Peer("android", "Android", "127.0.0.1", 45875, "Android", DateTime.UtcNow), path, args[1], CancellationToken.None);
    Console.WriteLine("PASS Windows → Android TLS upload acknowledged");
}
