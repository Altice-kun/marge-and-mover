namespace MaruMover;

internal static class CrashLogger
{
    private static readonly object Sync = new();
    private static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MaruMover", "Logs");

    public static void Initialize()
    {
        Directory.CreateDirectory(DirectoryPath);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Write("UI THREAD EXCEPTION", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Write("UNHANDLED EXCEPTION (terminating=" + e.IsTerminating + ")", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Write("UNOBSERVED TASK EXCEPTION", e.Exception);
            e.SetObserved();
        };
    }

    public static void Write(string source, Exception? exception)
    {
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(DirectoryPath);
                string path = Path.Combine(DirectoryPath, "crash-" + DateTime.Now.ToString("yyyyMMdd") + ".log");
                RotateIfNeeded(path);
                File.AppendAllText(path,
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {source}{Environment.NewLine}" +
                    (exception?.ToString() ?? "(no exception details)") + Environment.NewLine +
                    new string('-', 72) + Environment.NewLine,
                    new System.Text.UTF8Encoding(false));
            }
        }
        catch { /* Logging must never crash the application. */ }
    }

    private static void RotateIfNeeded(string path)
    {
        const long maxBytes = 5 * 1024 * 1024;
        if (!File.Exists(path) || new FileInfo(path).Length < maxBytes) return;
        string archive = path + ".1";
        try { if (File.Exists(archive)) File.Delete(archive); } catch { }
        try { File.Move(path, archive); } catch { }
    }
}
