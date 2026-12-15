namespace Devolutions.Todomark.Desktop;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

// Starting Todomark while it is already running (the shortcut, a file opened with it, "Todomark open") hands the files to
// the running copy and exits, instead of leaving a second copy that stays up in the tray after every window is closed.
internal static class SingleInstance
{
    // One copy per user and per Windows session: the same user on a second remote session runs a copy of their own.
    private static readonly string Suffix = Environment.UserName + (OperatingSystem.IsWindows() ? "." + Process.GetCurrentProcess().SessionId : string.Empty);

    private static readonly string MutexName = @"Local\Devolutions.Todomark.SingleInstance." + Suffix;

    private static readonly string PipeName = "Devolutions.Todomark.Open." + Suffix;

    private static readonly TimeSpan HandOverWait = TimeSpan.FromSeconds(5);

    // The copy started after a drawing error comes up while the one that started it is still closing.
    private static readonly TimeSpan PreviousCopyWait = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan PipeRetryDelay = TimeSpan.FromSeconds(1);

    // Held until the process ends: the system releases it then.
    private static Mutex? owned;

    // True when this copy should open its window: it is the only one, or no running copy took the arguments. A running
    // copy that never answers does not block this one: two windows are better than none.
    public static bool TryStart(string[] args, bool waitForPreviousCopy)
    {
        Mutex mutex;
        try
        {
            mutex = new Mutex(false, MutexName);
        }
        catch (UnauthorizedAccessException)
        {
            // Held by a copy running with other rights (as administrator): there is no telling, so this one starts.
            return true;
        }

        if (Acquire(mutex, waitForPreviousCopy ? PreviousCopyWait : TimeSpan.Zero))
        {
            owned = mutex;
            return true;
        }

        mutex.Dispose();

        // A restarted copy that waited the previous one out starts anyway: that copy is closing and would take the files with it.
        return waitForPreviousCopy || !HandOver(args);
    }

    // This copy is closing: a later start becomes the new copy instead of handing its files to one that is going away.
    // Called on the thread that took the mutex (the UI thread is the main thread), the only one allowed to release it.
    public static void Release()
    {
        if (owned is not { } mutex)
        {
            return;
        }

        owned = null;
        try
        {
            mutex.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // Not held by this thread: the system releases it when the process ends.
        }

        mutex.Dispose();
    }

    // Runs onOpen on a background thread with the arguments of each later start.
    public static void Listen(Action<string[]> onOpen)
    {
        Thread thread = new(() =>
        {
            while (true)
            {
                try
                {
                    using NamedPipeServerStream server = new(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly);
                    server.WaitForConnection();
                    using StreamReader reader = new(server);
                    onOpen(reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // The pipe is taken by another copy or another user: try again later rather than spin on it.
                    Thread.Sleep(PipeRetryDelay);
                }
            }
        })
        {
            IsBackground = true,
            Name = "Todomark single instance",
        };
        thread.Start();
    }

    private static bool Acquire(Mutex mutex, TimeSpan wait)
    {
        try
        {
            return mutex.WaitOne(wait);
        }
        catch (AbandonedMutexException)
        {
            // The copy that held it ended without releasing: this one owns it now.
            return true;
        }
    }

    private static bool HandOver(string[] args)
    {
        string message = string.Join('\n', WithFullPaths(args));
        DateTime until = DateTime.UtcNow + HandOverWait;
        while (DateTime.UtcNow < until)
        {
            try
            {
                using NamedPipeClientStream client = new(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
                client.Connect((int)Math.Max(1, (until - DateTime.UtcNow).TotalMilliseconds));
                AllowToTakeForeground(client);
                using StreamWriter writer = new(client);
                writer.Write(message);
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                // The pipe belongs to a copy of another user or with other rights: it will not answer.
                return false;
            }
            catch (Exception ex) when (ex is IOException or TimeoutException)
            {
                // The running copy is still starting and has not opened its pipe yet, or is busy with the last start.
                Thread.Sleep(100);
            }
        }

        return false;
    }

    // Relative paths mean nothing to the running copy, whose folder is another one. The number after "--line" is not a path.
    private static IEnumerable<string> WithFullPaths(string[] args) =>
        args.Select((arg, i) => arg.StartsWith('-') || (i > 0 && args[i - 1] == "--line") ? arg : Path.GetFullPath(arg));

    // Windows only lets the app the user just used bring a window to the front: this one lets the running copy do it.
    private static void AllowToTakeForeground(NamedPipeClientStream client)
    {
        if (OperatingSystem.IsWindows() && GetNamedPipeServerProcessId(client.SafePipeHandle, out uint runningCopyId))
        {
            AllowSetForegroundWindow((int)runningCopyId);
        }
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    [DllImport("kernel32.dll")]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint serverProcessId);
}
