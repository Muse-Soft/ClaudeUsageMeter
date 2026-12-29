using System;
using System.IO;
using System.Threading;

namespace ClaudeUsageMeter;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        EnvFile.Load();
        if (args.Length >= 2 && args[0] == "--snapshot")
        {   // --snapshot out.png [lang] [accounts] [bgOpacity] [errorKey]
            MainWindow.SaveDemoSnapshot(args[1], args.Length > 2 ? args[2] : "en",
                args.Length > 3 ? int.Parse(args[3]) : 2,
                args.Length > 4 ? double.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : 0.9,
                args.Length > 5 ? args[5] : null);
            return 0;
        }
        if (args.Length >= 2 && args[0] == "--selftest")
            return SelfTest.Run(args[1]);

        using var mutex = new Mutex(true, @"Local\ClaudeUsageMeter.SingleInstance", out var created);
        if (!created) return 0;

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            try { Directory.CreateDirectory(Settings.Dir); File.AppendAllText(Path.Combine(Settings.Dir, "error.log"), DateTime.Now + " " + e.ExceptionObject + "\n"); } catch { }
        };

        var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
        app.Run(new MainWindow());
        return 0;
    }
}
