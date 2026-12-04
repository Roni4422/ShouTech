// Entry point: with arguments the tool runs its commands; with no
// arguments (a double-click) it opens the license-creator window.
using System.Runtime.InteropServices;
using System.Windows;

namespace LicenseCreator;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0)
        {
            AllocConsole();
            return Cli.Run(args);
        }

        var app = new Application();
        return app.Run(new MainWindow());
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AllocConsole();
}
