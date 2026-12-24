using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace MaruMover;

internal sealed class ResourceMonitorForm : IDisposable
{
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 2000 };
    private readonly ResourceSampler sampler = new();
    private Icon? currentMetricsIcon;
    private int[] lastLevels = new int[5];
    private bool hasLastLevels;
    private bool enabled;

    public event Action<Icon, string>? TrayMetricsUpdated;

    public void Start()
    {
        if (enabled) return;
        enabled = true;
        timer.Tick += OnTick;
        timer.Start();
        RefreshMetrics();
    }

    public void Stop()
    {
        if (!enabled) return;
        enabled = false;
        timer.Stop();
        timer.Tick -= OnTick;
        hasLastLevels = false;
    }

    private void OnTick(object? sender, EventArgs e) => RefreshMetrics();

    private void RefreshMetrics()
    {
        if (!enabled) return;
        try
        {
            double[] values = sampler.Sample();
            int[] levels = values.Select(v => (int)Math.Clamp(Math.Round(v), 0, 100)).ToArray();
            string tooltip = $"CPU {levels[0]}% | MEM {levels[1]}% | GPU {levels[2]}% | DISK {levels[3]}% | NET {levels[4]}%";

            if (hasLastLevels && levels.SequenceEqual(lastLevels))
            {
                TrayMetricsUpdated?.Invoke((Icon)currentMetricsIcon!.Clone(), tooltip);
                return;
            }

            using var bitmap = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.None;
                g.Clear(Color.FromArgb(27, 30, 38));
                Color[] colors =
                {
                    Color.FromArgb(55, 145, 255),  // CPU
                    Color.FromArgb(174, 105, 255), // Memory
                    Color.FromArgb(65, 200, 125),  // GPU
                    Color.FromArgb(255, 155, 65),  // Disk
                    Color.FromArgb(45, 205, 210)   // Network
                };

                const int left = 3, width = 26, top = 4, barHeight = 4, gap = 2;
                for (int i = 0; i < 5; i++)
                {
                    int y = top + i * (barHeight + gap);
                    using var track = new SolidBrush(Color.FromArgb(58, 64, 76));
                    g.FillRectangle(track, left, y, width, barHeight);
                    int fillWidth = (int)Math.Round(width * levels[i] / 100d);
                    if (fillWidth > 0)
                    {
                        using var fill = new SolidBrush(colors[i]);
                        g.FillRectangle(fill, left, y, fillWidth, barHeight);
                    }
                }
            }

            IntPtr hIcon = bitmap.GetHicon();
            try
            {
                using Icon nativeIcon = Icon.FromHandle(hIcon);
                var replacement = (Icon)nativeIcon.Clone();
                currentMetricsIcon?.Dispose();
                currentMetricsIcon = replacement;
                lastLevels = levels;
                hasLastLevels = true;
                TrayMetricsUpdated?.Invoke((Icon)replacement.Clone(), tooltip);
            }
            finally { DestroyIcon(hIcon); }
        }
        catch (Exception ex) { CrashLogger.Write("Resource tray metrics", ex); }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public void Dispose()
    {
        Stop();
        timer.Dispose();
        sampler.Dispose();
        currentMetricsIcon?.Dispose();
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
