using System.Drawing;

namespace MaruMover;

internal sealed class UpdateProgressForm : Form
{
    private readonly Label message = new() { Dock = DockStyle.Top, Height = 48, TextAlign = ContentAlignment.MiddleLeft, Text = "アップデートを確認しています..." };
    private readonly ProgressBar progress = new() { Dock = DockStyle.Top, Height = 22, Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 25 };
    private readonly Button cancel = new() { Text = "キャンセル", AutoSize = true };
    private readonly CancellationTokenSource cancellation = new();
    public CancellationToken Token => cancellation.Token;

    public UpdateProgressForm()
    {
        Text = "アップデート";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(440, 132);
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(18) };
        panel.Controls.Add(cancel);
        cancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        cancel.Location = new Point(Width - 150, 72);
        Controls.Add(panel);
        Controls.Add(progress);
        Controls.Add(message);
        cancel.Click += (_, _) => { cancellation.Cancel(); cancel.Enabled = false; message.Text = "キャンセルしています..."; };
        FormClosing += (_, e) =>
        {
            if (!cancellation.IsCancellationRequested && cancel.Enabled && e.CloseReason == CloseReason.UserClosing)
            { cancellation.Cancel(); cancel.Enabled = false; message.Text = "キャンセルしています..."; e.Cancel = true; }
        };
    }

    public void SetStatus(string value)
    {
        if (IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(new Action<string>(SetStatus), value); return; }
        message.Text = value;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) cancellation.Dispose();
        base.Dispose(disposing);
    }
}
