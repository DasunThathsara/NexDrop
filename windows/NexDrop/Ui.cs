namespace NexDrop;

public static class Ui
{
    public static readonly Color Background = Color.FromArgb(244, 247, 252);
    public static readonly Color Ink = Color.FromArgb(24, 39, 62);
    public static readonly Color Muted = Color.FromArgb(92, 108, 130);
    public static readonly Color Blue = Color.FromArgb(49, 94, 235);
    public static readonly Color Line = Color.FromArgb(222, 229, 240);
    public static TableLayoutPanel Stack(int padding = 0) => new()
    {
        AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
        ColumnCount = 1, Padding = new Padding(padding), Margin = Padding.Empty,
        ColumnStyles = { new ColumnStyle(SizeType.Percent, 100) }
    };
    public static TableLayoutPanel Card()
    {
        var card = Stack(22); card.BackColor = Color.White; card.Margin = new Padding(0, 0, 0, 16);
        card.Paint += (_, e) => { using var pen = new Pen(Line); e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1); };
        return card;
    }
    public static Label Label(string text, float size = 10, bool bold = false, Color? color = null) => new()
    {
        Text = text, AutoSize = true, Dock = DockStyle.Top, UseMnemonic = false,
        Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
        ForeColor = color ?? Ink, Margin = new Padding(0, 0, 0, 10)
    };
    public static void Add(TableLayoutPanel stack, Control child)
    {
        stack.Controls.Add(child, 0, stack.RowCount++);
        stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        if (child is Label label)
        {
            void Wrap() { int width = Math.Max(80, stack.ClientSize.Width - stack.Padding.Horizontal - label.Margin.Horizontal); if (label.MaximumSize.Width != width) label.MaximumSize = new Size(width, 0); }
            stack.SizeChanged += (_, _) => Wrap(); Wrap();
        }
    }
    public static Button Button(string text, bool primary = false)
    {
        var b = new Button { Text = text, UseMnemonic = false, AutoSize = true, MinimumSize = new Size(0, 44),
            Dock = DockStyle.Top, Padding = new Padding(14, 7, 14, 7), Margin = new Padding(0, 4, 0, 4),
            FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Font = new Font("Segoe UI", 10, FontStyle.Bold),
            BackColor = primary ? Blue : Color.White, ForeColor = primary ? Color.White : Ink };
        b.FlatAppearance.BorderColor = primary ? Blue : Line;
        b.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(38, 77, 205) : Background;
        b.EnabledChanged += (_, _) => { b.BackColor = !b.Enabled ? Color.FromArgb(231, 236, 245) : primary ? Blue : Color.White; b.ForeColor = !b.Enabled ? Muted : primary ? Color.White : Ink; };
        return b;
    }
    public static FlowLayoutPanel Actions(params Control[] controls)
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty };
        foreach (var control in controls) { control.Dock = DockStyle.None; control.Margin = new Padding(0, 4, 10, 4); row.Controls.Add(control); }
        return row;
    }
}
