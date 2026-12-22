namespace Devolutions.Todomark.Cli;

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;

public static class Program
{
    public static int Main(string[] args)
    {
        TodoLineEndings.Default = Environment.NewLine;
        return TodoCli.Run(args, Console.Out, Console.Error, DateTime.Now, Open);
    }

    // Todomark.com ships beside Todomark.exe: open hands the sheet and line to the app rather than drawing a window here.
    private static void Open(string file, int line)
    {
        string app = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "Todomark.exe" : "Todomark");
        // On Windows a lone todomark.exe would find itself under the app's name, since file names ignore case.
        if (!File.Exists(app) || string.Equals(Path.GetFullPath(app), Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new FileNotFoundException("the Todomark app was not found next to the command line: " + app);
        }

        Process.Start(new ProcessStartInfo(app) { ArgumentList = { file, "--line", (line + 1).ToString(CultureInfo.InvariantCulture) }, UseShellExecute = false });
    }
}
