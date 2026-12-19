using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MaruMover;

internal sealed class ResourceMonitorForm : Form
{
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 1000 };
    private readonly ResourceGauge gauge = new();
    private readonly ResourceSampler sampler = new();
    private readonly NotifyIcon tray = new();
    private readonly ContextMenuStrip trayMenu = new();
    private bool suppressing;
    private bool monitorEnabled;

    public ResourceMonitorForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(178, 178);
        BackColor = Color.FromArgb(24, 25, 30);
        Opacity = 0.94;
        Controls.Add(gauge);
        trayMenu.Items.Add("リソースモニターを開く", null, (_, _) => ShowGauge());
        trayMenu.Items.Add("リソースモニターを隠す", null, (_, _) => Hide());
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("終了", null, (_, _) => { monitorEnabled = false; timer.Stop(); tray.Visible = false; Hide(); });
        tray.ContextMenuStrip = trayMenu;
        tray.Text = "MaruMover リソースモニター";
        tray.Icon = SystemIcons.Application;
        tray.DoubleClick += (_, _) => { if (Visible) Hide(); else ShowGauge(); };
        gauge.Dock = DockStyle.Fill;
        gauge.DoubleClick += (_, _) => Hide();
        timer.Tick += (_, _) => RefreshMetrics();
        Shown += (_, _) => { PositionAtCorner(); timer.Start(); };
        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } };
    }

    public void SetMonitorVisible(bool visible)
    {
        monitorEnabled = visible;
        if (!visible) { suppressing = false; timer.Stop(); tray.Visible = false; }
        if (visible)
        {
            tray.Visible = true;
            timer.Start();
            if (!Visible) ShowGauge();
            PositionAtCorner();
            RefreshMetrics();
        }
        else Hide();
    }

    private void ShowGauge() { if (!monitorEnabled) SetMonitorVisible(true); Show(); WindowState = FormWindowState.Normal; PositionAtCorner(); Activate(); }

    private void PositionAtCorner()
    {
        var area = Screen.PrimaryScreen?.WorkingArea ?? Screen.GetWorkingArea(this);
        Location = new Point(area.Right - Width - 18, area.Bottom - Height - 18);
    }

    private void RefreshMetrics()
    {
        if (!monitorEnabled) return;
        try
        {
            bool fullScreen = IsAnotherAppFullscreen();
            if (fullScreen)
            {
                suppressing = true;
                Hide();
                return;
            }
            if (suppressing)
            {
                suppressing = false;
                Show();
                PositionAtCorner();
            }
            gauge.Values = sampler.Sample();
            gauge.Invalidate();
            UpdateTrayIcon(gauge.Values);
        }
        catch (Exception ex) { CrashLogger.Write("Resource monitor sampling", ex); }
    }

    private void UpdateTrayIcon(double[] values)
    {
        try
        {
            string tip = $"CPU {values[0]:0}% | MEM {values[1]:0}% | GPU {values[2]:0}% | DISK {values[3]:0}%";
            tray.Text = tip.Length > 63 ? tip[..63] : tip;
            using var bitmap = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.FromArgb(28, 30, 36));
                using var font = new Font("Segoe UI", 7, FontStyle.Bold);
                using var brush = new SolidBrush(Color.White);
                g.DrawString("CPU", font, brush, 1, 1);
                using var bar = new SolidBrush(Color.DodgerBlue);
                g.FillRectangle(bar, 2, 13, (int)(28 * Math.Clamp(values[0], 0, 100) / 100), 5);
                using var mem = new SolidBrush(Color.MediumPurple);
                g.FillRectangle(mem, 2, 21, (int)(28 * Math.Clamp(values[1], 0, 100) / 100), 5);
            }
            IntPtr hIcon = bitmap.GetHicon();
            using var icon = Icon.FromHandle(hIcon);
            var replacement = (Icon)icon.Clone();
            var old = tray.Icon;
            tray.Icon = replacement;
            old?.Dispose();
            DestroyIcon(hIcon);
        }
        catch (Exception ex) { CrashLogger.Write("Resource tray icon", ex); }
    }

    private static bool IsAnotherAppFullscreen()
    {
        IntPtr hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return false;
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == (uint)Environment.ProcessId) return false;
        if (!GetWindowRect(hwnd, out RECT rect)) return false;
        var window = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        foreach (var screen in Screen.AllScreens)
        {
            var bounds = screen.Bounds;
            if (window.Width >= bounds.Width - 2 && window.Height >= bounds.Height - 2 &&
                Math.Abs(window.Left - bounds.Left) <= 2 && Math.Abs(window.Top - bounds.Top) <= 2)
                return true;
        }
        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr hIcon);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    protected override void Dispose(bool disposing)
    {
        if (disposing) { timer.Stop(); timer.Dispose(); sampler.Dispose(); tray.Visible = false; tray.Dispose(); trayMenu.Dispose(); }
        base.Dispose(disposing);
    }
}

internal sealed class ResourceGauge : Control
{
    public double[] Values { get; set; } = new double[5];
    private static readonly string[] Names = { "CPU", "MEM", "GPU", "DISK", "NET" };
    private static readonly Color[] Colors =
    {
        Color.DodgerBlue, Color.MediumPurple, Color.LimeGreen, Color.OrangeRed,
        SystemInformation.HighContrast ? Color.Black : Color.White
    };

    public ResourceGauge()
    {
        DoubleBuffered = true;
        BackColor = Color.FromArgb(24, 25, 30);
        ForeColor = Color.White;
        SetStyle(ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.Clear(BackColor);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int pad = 9, gap = 5;
        int rowHeight = Math.Max(18, (Height - pad * 2 - gap * 4) / 5);
        for (int i = 0; i < 5; i++)
        {
            int y = pad + i * (rowHeight + gap);
            var rect = new Rectangle(pad, y, Width - pad * 2, rowHeight);
            using var bg = new SolidBrush(Color.FromArgb(48, 52, 62));
            e.Graphics.FillRectangle(bg, rect);
            double value = Math.Clamp(Values.Length > i ? Values[i] : 0, 0, 100);
            int fillWidth = (int)Math.Round(rect.Width * value / 100.0);
            if (fillWidth > 0)
            {
                using var fill = new SolidBrush(Colors[i]);
                e.Graphics.FillRectangle(fill, new Rectangle(rect.X, rect.Y, fillWidth, rect.Height));
            }
            string label = $"{Names[i]}  {value,3:0}%";
            using var font = new Font("Segoe UI", 8.2f, FontStyle.Bold);
            using var brush = new SolidBrush(i == 4 && Colors[i] == Color.White ? Color.Black : Color.White);
            e.Graphics.DrawString(label, font, brush, rect.X + 5, rect.Y + Math.Max(0, (rect.Height - font.Height) / 2));
        }
    }
}

internal sealed class ResourceSampler : IDisposable
{
    private readonly PerformanceCounter? cpu;
    private readonly PerformanceCounter? memory;
    private readonly PerformanceCounter? disk;
    private readonly List<PerformanceCounter> network = new();
    private readonly List<PerformanceCounter> gpu = new();

    public ResourceSampler()
    {
        cpu = TryCounter("Processor", "% Processor Time", "_Total");
        memory = TryCounter("Memory", "% Committed Bytes In Use");
        disk = TryCounter("PhysicalDisk", "% Disk Time", "_Total");
        try
        {
            if (PerformanceCounterCategory.Exists("Network Interface"))
                foreach (string instance in new PerformanceCounterCategory("Network Interface").GetInstanceNames())
                {
                    var counter = TryCounter("Network Interface", "Bytes Total/sec", instance);
                    if (counter is not null) network.Add(counter);
                }
        }
        catch { }
        try
        {
            if (PerformanceCounterCategory.Exists("GPU Engine"))
                foreach (string instance in new PerformanceCounterCategory("GPU Engine").GetInstanceNames())
                {
                    var counter = TryCounter("GPU Engine", "Utilization Percentage", instance);
                    if (counter is not null) gpu.Add(counter);
                }
        }
        catch { }
        // Prime counters; the first sample is commonly zero.
        _ = SafeNext(cpu); _ = SafeNext(memory); _ = SafeNext(disk);
        foreach (var c in network) _ = SafeNext(c);
        foreach (var c in gpu) _ = SafeNext(c);
    }

    public double[] Sample()
    {
        double cpuValue = SafeNext(cpu);
        double memValue = SafeNext(memory);
        double diskValue = SafeNext(disk);
        double gpuValue = gpu.Count == 0 ? 0 : Math.Clamp(gpu.Sum(SafeNext), 0, 100);
        double networkBytes = network.Sum(SafeNext);
        // Network gauge uses 100 MiB/s as a full-scale reference.
        double netValue = Math.Clamp(networkBytes / (100d * 1024d * 1024d) * 100d, 0, 100);
        return new[] { cpuValue, memValue, gpuValue, diskValue, netValue };
    }

    private static PerformanceCounter? TryCounter(string category, string counter, string? instance = null)
    {
        try
        {
            if (!PerformanceCounterCategory.Exists(category)) return null;
            return instance is null
                ? new PerformanceCounter(category, counter, true)
                : new PerformanceCounter(category, counter, instance, true);
        }
        catch { return null; }
    }

    private static double SafeNext(PerformanceCounter? counter)
    {
        try { return counter is null ? 0 : Math.Clamp(counter.NextValue(), 0, 100000000); }
        catch { return 0; }
    }

    public void Dispose()
    {
        cpu?.Dispose(); memory?.Dispose(); disk?.Dispose();
        foreach (var c in network) c.Dispose();
        foreach (var c in gpu) c.Dispose();
    }
}
