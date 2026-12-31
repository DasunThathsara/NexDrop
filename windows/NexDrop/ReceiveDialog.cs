namespace NexDrop;

// Keep decisions outside the scrollable details, including at high DPI and with long filenames.
public sealed class ReceiveDialog : Form
{
    public ReceiveDialog(Offer offer, string receiveDirectory)
    {
        Text = "Receive file · NexDrop";
        Font = new Font("Segoe UI", 10);
        AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Ui.Background; ClientSize = new Size(540, 540); MinimumSize = new Size(400, 340);
        StartPosition = FormStartPosition.CenterParent; MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(20) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); Controls.Add(root);
        var viewport = new Panel { Name = "OfferDetails", Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
        var details = Ui.Stack(4); viewport.Controls.Add(details); root.Controls.Add(viewport, 0, 0);
        Ui.Add(details, Ui.Label("Incoming file", 23, true));
        Ui.Add(details, Ui.Label(offer.Sender + " would like to send you a file.", 11));
        var file = Ui.Card(); Ui.Add(file, Ui.Label("FILE", 9, true, Ui.Muted));
        Ui.Add(file, new TextBox { Name = "OfferedFileName", Text = offer.Name, ReadOnly = true, Multiline = true,
            WordWrap = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Top, Height = 88,
            BorderStyle = BorderStyle.None, BackColor = Color.White, Font = new Font("Segoe UI", 12, FontStyle.Bold), TabStop = true, AccessibleName = "File name" });
        Ui.Add(file, Ui.Label(MainForm.SizeText(offer.Size), 11, true, Ui.Blue)); Ui.Add(details, file);
        Ui.Add(details, Ui.Label("SAVE TO", 9, true, Ui.Muted));
        Ui.Add(details, new TextBox { Text = receiveDirectory, ReadOnly = true, Multiline = true, Height = 48, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Top, BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle, AccessibleName = "Receive folder" });
        Ui.Add(details, Ui.Label("Only accept files you are expecting. Device names are chosen by their owners.", 9, false, Ui.Muted));
        var footer = Ui.Stack(); footer.Name = "DecisionFooter"; footer.Padding = new Padding(0, 14, 0, 0);
        Ui.Add(footer, Ui.Label("This request expires after 70 seconds.", 9, false, Ui.Muted));
        var buttons = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, RowCount = 1, Height = 44, Margin = Padding.Empty };
        buttons.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var decline = Ui.Button("Decline"); decline.Name = "DeclineFile"; decline.DialogResult = DialogResult.Cancel; decline.Margin = new Padding(0, 0, 6, 0); decline.Dock = DockStyle.Fill;
        var accept = Ui.Button("Accept file", true); accept.Name = "AcceptFile"; accept.DialogResult = DialogResult.OK; accept.Margin = new Padding(6, 0, 0, 0); accept.Dock = DockStyle.Fill;
        buttons.Controls.Add(decline, 0, 0); buttons.Controls.Add(accept, 1, 0); Ui.Add(footer, buttons); root.Controls.Add(footer, 0, 1);
        AcceptButton = accept; CancelButton = decline;
        Shown += (_, _) => { ActiveControl = decline; };
    }
}
