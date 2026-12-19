using System.Runtime.InteropServices;
namespace MaruMover;
internal static class Program
{
    [DllImport("shell32.dll", PreserveSig = false, CharSet = CharSet.Unicode)]
    private static extern void SetCurrentProcessExplicitAppUserModelID(string appID);

    [STAThread]
    private static void Main()
    {
        CrashLogger.Initialize();
        SetCurrentProcessExplicitAppUserModelID("Altice.MaruMover");
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
