using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace AutopilotEmulator;

public partial class App : Application
{
    private static readonly string LogPath =
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log");

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try { File.Delete(LogPath); } catch { }

        DispatcherUnhandledException += (_, ex) =>
        {
            WriteLog("UI-thread exception", ex.Exception.ToString());
            ex.Handled = true;
            Shutdown(1);
        };

        AppDomain.CurrentDomain.UnhandledException += (_, ex) =>
        {
            WriteLog("Unhandled exception", ex.ExceptionObject?.ToString() ?? "(null)");
            Environment.Exit(1);
        };

        TaskScheduler.UnobservedTaskException += (_, ex) =>
        {
            WriteLog("Unobserved task exception", ex.Exception.ToString());
            ex.SetObserved();
        };
    }

    private static void WriteLog(string kind, string detail)
    {
        try
        {
            File.AppendAllText(LogPath,
                $"\n=== {kind} @ {DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} ===\n{detail}\n");
        }
        catch { }
    }
}
