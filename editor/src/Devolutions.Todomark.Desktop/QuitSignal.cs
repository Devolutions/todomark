namespace Devolutions.Todomark.Desktop;

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;

// "Todomark --quit" asks the running copies of this same exe to exit the way their Exit command does: sheets are saved,
// sheets without a file are kept for the next start, and a file that would lose edits still asks. Used before replacing
// the exe. Windows only: named events are not supported elsewhere.
internal static class QuitSignal
{
    public const string Argument = "--quit";

    // One event per process: an auto-reset event shared by several copies would wake only one of them.
    private static string NameFor(int processId) => @"Local\Devolutions.Todomark.Quit." + processId;

    // Waits on this process's event in the background and runs onQuit each time it is set.
    public static void Listen(Action onQuit)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        EventWaitHandle signal = new(false, EventResetMode.AutoReset, NameFor(Environment.ProcessId));
        Thread thread = new(() =>
        {
            while (signal.WaitOne())
            {
                onQuit();
            }
        })
        {
            IsBackground = true,
            Name = "Todomark quit signal",
        };
        thread.Start();
    }

    // Exit codes: 0 no copy left running, 1 still running after the wait (most likely asking about unsaved edits),
    // 2 a running copy is a build without --quit.
    public static int Send(TimeSpan wait)
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine("--quit is only supported on Windows.");
            return 2;
        }

        List<Process> signalled = [];
        bool tooOld = false;
        foreach (Process process in SameExeCopies())
        {
            if (EventWaitHandle.TryOpenExisting(NameFor(process.Id), out EventWaitHandle? signal))
            {
                signal.Set();
                signal.Dispose();
                signalled.Add(process);
            }
            else
            {
                tooOld = true;
                process.Dispose();
            }
        }

        if (signalled.Count == 0 && !tooOld)
        {
            Console.Out.WriteLine("Todomark is not running.");
            return 0;
        }

        bool closed = true;
        DateTime until = DateTime.UtcNow + wait;
        foreach (Process process in signalled)
        {
            int left = (int)Math.Max(0, (until - DateTime.UtcNow).TotalMilliseconds);
            closed &= process.WaitForExit(left);
            process.Dispose();
        }

        if (tooOld)
        {
            Console.Error.WriteLine("A running Todomark is too old for --quit: close it from its menu (Todomark > Exit).");
            return 2;
        }

        if (!closed)
        {
            Console.Error.WriteLine("Todomark is still running: it may be asking about unsaved changes.");
            return 1;
        }

        Console.Out.WriteLine("Todomark closed.");
        return 0;
    }

    // The other processes started from this exe: a copy run from another folder (a build output) is left alone.
    private static IEnumerable<Process> SameExeCopies()
    {
        string? self = Environment.ProcessPath;
        foreach (Process process in Process.GetProcessesByName(System.IO.Path.GetFileNameWithoutExtension(self ?? "Todomark")))
        {
            string? path = null;
            try
            {
                path = process.Id == Environment.ProcessId ? null : process.MainModule?.FileName;
            }
            catch (Win32Exception)
            {
                // Another user's process: not ours to close.
            }

            if (path != null && string.Equals(path, self, StringComparison.OrdinalIgnoreCase))
            {
                yield return process;
            }
            else
            {
                process.Dispose();
            }
        }
    }
}
