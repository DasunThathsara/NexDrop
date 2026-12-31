namespace NexDrop;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        try { Application.Run(new MainForm()); }
        catch (Exception e) { MessageBox.Show("NexDrop could not start: " + e.Message, "NexDrop", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
}
