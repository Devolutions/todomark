namespace Devolutions.Todomark.Desktop;

using System;
using System.IO;
using System.Runtime.InteropServices;
using Devolutions.Todomark.Cli;
using Avalonia;
using Avalonia.Threading;

internal static class Program
{
    public static string LogPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Devolutions", "Todomark", "errors.log");

    [STAThread]
    public static int Main(string[] args)
    {
        TodoLineEndings.Default = Environment.NewLine;

        // Only as the first argument: further on it can be a command's data ("add -- --multi-instance") or an option's value.
        MultiInstance = args.Length > 0 && args[0] == MultiInstanceArgument;
        if (MultiInstance)
        {
            args = args[1..];
        }



        if (args.Length == 1 && args[0] == StartWithWindows.RemoveArgument)
        {
            StartWithWindows.RemoveOwn();
            return 0;
        }

        if (args.Length == 1 && args[0] == QuitSignal.Argument)
        {
            if (OperatingSystem.IsWindows())
            {
                AttachConsole(-1);
            }

            return QuitSignal.Send(TimeSpan.FromSeconds(15));
        }

        // "Todomark list --file x" runs the command line instead of opening a window; a real file named like a command still opens.
        if (args.Length > 0 && TodoCli.IsCommand(args[0]) && !File.Exists(args[0]))
        {
            // A window app has no console of its own on Windows: write to the terminal it was started from, if any.
            // Todomark.com is the console twin that also makes the terminal wait and pipes work.
            if (OperatingSystem.IsWindows())
            {
                AttachConsole(-1);
            }

            string[]? openArgs = null;
            int code = TodoCli.Run(args, Console.Out, Console.Error, DateTime.Now, (file, line) => openArgs = [file, "--line", (line + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)]);
            if (openArgs == null)
            {
                return code;
            }

            args = openArgs;
        }

        // "--software-render" anywhere on a window start: a way in when the window is black and Settings cannot be reached.
        // Only here, after the command line has run, so a command's own text or option values keep it.
        SoftwareRendering = Array.IndexOf(args, SoftwareRenderArgument) >= 0;
        args = Array.FindAll(args, a => a != SoftwareRenderArgument);

        args = ApplyLanguage(args);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log(e.ExceptionObject as Exception);
        if (!MultiInstance && !SingleInstance.TryStart(args, waitForPreviousCopy: StartedAfterRenderError))
        {
            return 0;
        }

        BuildAvaloniaApp().AfterSetup(_ => Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            // The sheets are saved files: a UI error is logged and the window stays up, rather than losing the session.
            Log(e.Exception);
            e.Handled = true;

            // Except an error while drawing: Avalonia never draws again after one, and a window that keeps its last picture
            // looks hung. The app saves everything and starts again instead.
            if (IsRenderError(e.Exception))
            {
                Dispatcher.UIThread.Post(() => (Application.Current as App)?.RestartAfterRenderError());
            }
        }).StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown);
        return 0;
    }

    // A copy started with it first ("Todomark.exe --multi-instance [files]") runs on its own beside any other: it hands
    // nothing to a running copy and later starts never come to it. Tests use it to run a build next to the installed app.
    public const string MultiInstanceArgument = "--multi-instance";

    public static bool MultiInstance { get; private set; }

    // Set on the copy started after a drawing error: it says so once, and does not restart again if it fails right away.
    public const string RestartedVariable = "TODOMARK_RESTARTED_AFTER_RENDER_ERROR";

    public const string LanguageArgument = "--lang";

    // The language setting, or "--lang fr" for this start only (to try a translation). The argument is taken out, so
    // a running copy that receives these arguments never sees it.
    private static string[] ApplyLanguage(string[] args)
    {
        // Null when settings.json says "Language": null; this runs before errors are logged, so it must not throw.
        string? language = DesktopSettings.Load().Language;
        int at = Array.IndexOf(args, LanguageArgument);
        if (at >= 0 && at + 1 < args.Length)
        {
            language = args[at + 1];
            args = [.. args[..at], .. args[(at + 2)..]];
        }

        if (!string.IsNullOrEmpty(language))
        {
            try
            {
                System.Globalization.CultureInfo culture = System.Globalization.CultureInfo.GetCultureInfo(language);
                System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = culture;
                System.Globalization.CultureInfo.CurrentUICulture = culture;
            }
            catch (System.Globalization.CultureNotFoundException)
            {
                // An unknown name keeps the system's language.
            }
        }

        return args;
    }

    public static bool StartedAfterRenderError => Environment.GetEnvironmentVariable(RestartedVariable) == "1";

    internal static bool IsRenderError(Exception ex) => ex.StackTrace is { } trace && trace.Contains("MediaContext.Render", StringComparison.Ordinal);

    public static AppBuilder BuildAvaloniaApp()
    {
        AppBuilder builder = AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
        if (SoftwareRendering || ReadSoftwareSetting())
        {
            builder = builder
                .With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] })
                .With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Software] })
                .With(new AvaloniaNativePlatformOptions { RenderingMode = [AvaloniaNativeRenderingMode.Software] });
        }

        return builder;
    }

    public const string SoftwareRenderArgument = "--software-render";

    private static bool SoftwareRendering { get; set; }

    private static bool ReadSoftwareSetting()
    {
        try
        {
            return DesktopSettings.Load().SoftwareRendering;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return false;
        }
    }

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    public static void Log(Exception? ex)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath, DateTime.Now.ToString("u") + " " + ex + Environment.NewLine + Environment.NewLine);
        }
        catch (IOException)
        {
        }
    }
}
