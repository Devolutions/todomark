namespace Devolutions.Todomark.Sync;

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

public sealed record LocalEntry(string Path, long Size, DateTime LastWriteUtc);

// The device's side of the library. The desktop uses a folder on disk; Android can hand its app storage the same way,
// or its own implementation over a content provider.
public interface ILibraryFolder
{
    IReadOnlyList<LocalEntry> List();

    Task<byte[]> ReadAsync(string path, CancellationToken cancellationToken);

    Task WriteAsync(string path, byte[] content, CancellationToken cancellationToken);

    // A file removed on another device: put aside, never destroyed, so the user can get it back.
    Task RemoveAsync(string path, CancellationToken cancellationToken);

    // The file as it is now, null when it's missing or the folder can't tell: checked again right before a write.
    LocalEntry? Stat(string path) => null;
}

public sealed class LocalLibraryFolder : ILibraryFolder
{
    private readonly string root;
    private readonly string recycle;

    public LocalLibraryFolder(string root, string recycleFolder)
    {
        this.root = Path.GetFullPath(root);
        recycle = recycleFolder;
    }

    public string Root => root;

    public IReadOnlyList<LocalEntry> List()
    {
        var entries = new List<LocalEntry>();
        if (!Directory.Exists(root))
        {
            // Moved, renamed or on a drive not plugged in: never "empty", which would read as every file deleted here.
            throw new SyncException($"The library folder {root} isn't there. Nothing was synced.");
        }

        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (!SyncPaths.IsVisible(relative))
            {
                continue;
            }

            var info = new FileInfo(file);
            entries.Add(new LocalEntry(relative, info.Length, info.LastWriteTimeUtc));
        }

        return entries;
    }

    public Task<byte[]> ReadAsync(string path, CancellationToken cancellationToken) => File.ReadAllBytesAsync(Full(path), cancellationToken);

    public LocalEntry? Stat(string path)
    {
        var info = new FileInfo(Full(path));
        return info.Exists ? new LocalEntry(path, info.Length, info.LastWriteTimeUtc) : null;
    }

    public async Task WriteAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        var full = Full(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        // Written beside, then moved over: an editor watching the file never reads half of it.
        var temp = full + ".sync-tmp";
        await File.WriteAllBytesAsync(temp, content, cancellationToken).ConfigureAwait(false);
        File.Move(temp, full, overwrite: true);
    }

    public Task RemoveAsync(string path, CancellationToken cancellationToken)
    {
        var full = Full(path);
        if (File.Exists(full))
        {
            var target = Path.Combine(recycle, DateTime.Now.ToString("yyyyMMdd-HHmmss"), path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Move(full, target, overwrite: true);
        }

        return Task.CompletedTask;
    }

    private string Full(string path)
    {
        var full = Path.GetFullPath(Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar)));
        // A path from the provider must never leave the library ("../").
        // A drive root (D:\) already ends with the separator.
        var prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, StringComparison.Ordinal))
        {
            throw new SyncException($"The path {path} is outside the library.");
        }

        return full;
    }
}
