namespace MaruMover;
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        CrashLogger.Initialize();
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
