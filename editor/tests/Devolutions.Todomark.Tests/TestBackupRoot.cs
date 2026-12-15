namespace Devolutions.Todomark.Tests;

using System;
using System.IO;
using System.Runtime.CompilerServices;

// Every save a test makes keeps a backup: without this they would land in the user's own backup folder.
internal static class TestBackupRoot
{
    [ModuleInitializer]
    internal static void Redirect()
    {
        TodoBackups.Root = Path.Combine(Path.GetTempPath(), "todomark-test-backups-" + Guid.NewGuid().ToString("N")[..8]);
    }
}
