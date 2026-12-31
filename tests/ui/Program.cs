using NexDrop;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        string output = Path.GetFullPath("build/ui-checks"); Directory.CreateDirectory(output);
        foreach (float scale in new[] { 1f, 1.5f, 2f })
        {
            foreach (bool small in new[] { false, true })
            {
                using var dialog = new ReceiveDialog(new Offer(new string('W', 176) + ".zip", 1234567890, new string('S', 40)), @"C:\Users\Someone\Downloads\NexDrop\" + new string('F', 90));
                dialog.Show(); Application.DoEvents();
                dialog.AutoScaleMode = AutoScaleMode.None;
                dialog.Scale(new SizeF(scale, scale));
                dialog.ClientSize = new Size((int)((small ? 400 : 540) * scale), (int)((small ? 340 : 540) * scale));
                dialog.PerformLayout(); Application.DoEvents();
                foreach (string name in new[] { "AcceptFile", "DeclineFile" })
                {
                    var button = (Button)dialog.Controls.Find(name, true).Single();
                    Rectangle bounds = dialog.RectangleToClient(button.RectangleToScreen(button.ClientRectangle));
                    if (!button.Visible || bounds.Width < 90 * scale || bounds.Height < 35 * scale || !dialog.ClientRectangle.Contains(bounds)) throw new Exception($"{name} clipped at {scale:P0}, small={small}: {bounds}");
                    if (bounds.Height > 80 * scale) throw new Exception($"{name} consumes too much of the dialog: {bounds}");
                    // Every ancestor must expose the entire action button, not just the form itself.
                    for (Control? parent = button.Parent; parent != null; parent = parent.Parent)
                        if (!parent.ClientRectangle.Contains(parent.RectangleToClient(button.RectangleToScreen(button.ClientRectangle)))) throw new Exception($"{name} clipped by {parent.GetType().Name}");
                }
                var filename = (TextBox)dialog.Controls.Find("OfferedFileName", true).Single();
                if (filename.Text.Length != 180 || filename.ScrollBars != ScrollBars.Vertical) throw new Exception("File details are not fully accessible.");
                using var image = new Bitmap(dialog.Width, dialog.Height); dialog.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size)); image.Save(Path.Combine(output, $"receive-{scale}-{small}.png"));
                var decline = (Button)dialog.Controls.Find("DeclineFile", true).Single(); decline.PerformClick();
                if (dialog.DialogResult != DialogResult.Cancel) throw new Exception("Decline action failed.");
                Console.WriteLine($"PASS receive dialog at {scale:P0}, compact={small}: actions visible, details scrollable, decline works");
            }
        }
        using (var dialog = new ReceiveDialog(new Offer("photo.jpg", 2048, "My phone"), @"C:\Downloads\NexDrop"))
        {
            dialog.Show(); Application.DoEvents(); ((Button)dialog.Controls.Find("AcceptFile", true).Single()).PerformClick();
            if (dialog.DialogResult != DialogResult.OK) throw new Exception("Accept action failed."); Console.WriteLine("PASS Accept file action");
        }
        var port = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0); port.Start(); int testPort = ((System.Net.IPEndPoint)port.LocalEndpoint).Port; port.Stop();
        using var receiver = new TransferEngine(testPort, Path.Combine(output, "test-device")); receiver.ReceiveDirectory = Path.Combine(output, "received-" + Guid.NewGuid().ToString("N"));
        using var main = new MainForm(receiver); main.Show(); Application.DoEvents(); Application.DoEvents();
        using (var image = new Bitmap(main.Width, main.Height)) { main.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size)); image.Save(Path.Combine(output, "windows-main.png")); }
        using var sender = new TransferEngine(0, Path.Combine(output, "test-sender"));
        string file = Path.Combine(output, "Incoming holiday photos " + new string('x', 150) + ".zip"); byte[] content = System.Security.Cryptography.RandomNumberGenerator.GetBytes(65537); File.WriteAllBytes(file, content);
        foreach (bool accept in new[] { true, false })
        {
            using var click = new System.Windows.Forms.Timer { Interval = 100 };
            bool clicked = false;
            click.Tick += (_, _) =>
            {
                var dialog = Application.OpenForms.OfType<ReceiveDialog>().FirstOrDefault(); if (dialog == null) return;
                using var image = new Bitmap(dialog.Width, dialog.Height); dialog.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size)); image.Save(Path.Combine(output, "actual-incoming-file.png"));
                clicked = true; click.Stop(); ((Button)dialog.Controls.Find(accept ? "AcceptFile" : "DeclineFile", true).Single()).PerformClick();
            };
            click.Start(); main.WindowState = FormWindowState.Minimized;
            var transfer = sender.Send(new Peer("ui-test", "Receiver", "127.0.0.1", testPort, "Windows", DateTime.UtcNow), file, receiver.Code, CancellationToken.None);
            DateTime deadline = DateTime.UtcNow.AddSeconds(30);
            while (!transfer.IsCompleted && DateTime.UtcNow < deadline) { Application.DoEvents(); Thread.Sleep(10); }
            if (!clicked || !transfer.IsCompleted || main.WindowState == FormWindowState.Minimized) throw new Exception("Incoming popup did not restore the window and offer a decision.");
            if (accept) { transfer.GetAwaiter().GetResult(); if (!File.ReadAllBytes(Path.Combine(receiver.ReceiveDirectory, Path.GetFileName(file))).SequenceEqual(content)) throw new Exception("Accepted file contents differ."); }
            else { try { transfer.GetAwaiter().GetResult(); throw new Exception("Declined upload succeeded."); } catch (IOException) { } }
            Console.WriteLine($"PASS actual incoming transfer: {(accept ? "accept saves exact bytes" : "decline refuses upload")}, minimized window restored");
        }
        main.Close(); Console.WriteLine("PASS main window opens");
    }
}
