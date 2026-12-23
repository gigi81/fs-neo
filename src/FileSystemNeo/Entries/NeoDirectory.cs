using System.Runtime.CompilerServices;
using FileSystemNeo.Abstractions;
using FileSystemNeo.Native;

namespace FileSystemNeo.Entries;

internal sealed class NeoDirectory(BaseFileSystem fileSystem, string path) : NeoEntry(fileSystem, path), IDirectory
{
    /// <summary>How many entries to read for each trip to the thread pool.</summary>
    private const int BatchSize = 128;

    public IFile File(string name) => new NeoFile(FileSystem, GetChildPath(name));

    public IDirectory SubDirectory(string name) => new NeoDirectory(FileSystem, GetChildPath(name));

    public Task Create(CancellationToken cancellationToken = default) =>
        FileSystem.Run(() => FileSystem.CreateDirectory(Path), cancellationToken);

    public Task Delete(bool recursive = false, CancellationToken cancellationToken = default)
    {
        ThrowIfRoot();
        return FileSystem.Run(() => FileSystem.DeleteDirectory(Path, recursive, cancellationToken), cancellationToken);
    }

    public Task MoveTo(IDirectory destination, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ThrowIfRoot();
        if (destination is not NeoDirectory directory || !FileSystem.HasSameFilesAs(directory.FileSystem))
        {
            throw new NotSupportedException("A directory cannot be moved to a different filesystem.");
        }

        return FileSystem.Run(() => Move(destination.Path, cancellationToken), cancellationToken);
    }

    public ValueTask<long> Size(CancellationToken cancellationToken = default) =>
        FileSystem.Run(() => MeasureSize(cancellationToken), cancellationToken);

    public async IAsyncEnumerable<IFile> GetFiles([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var entry in GetEntries(cancellationToken).ConfigureAwait(false))
        {
            if (entry is IFile file)
            {
                yield return file;
            }
        }
    }

    public async IAsyncEnumerable<IDirectory> GetDirectories([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var entry in GetEntries(cancellationToken).ConfigureAwait(false))
        {
            if (entry is IDirectory directory)
            {
                yield return directory;
            }
        }
    }

    public async IAsyncEnumerable<IFileSystemEntry> GetEntries([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var reader = await FileSystem.Run(() => FileSystem.OpenDirectory(Path), cancellationToken).ConfigureAwait(false);
        List<IFileSystemEntry> batch;
        do
        {
            batch = await FileSystem.Run(() => ReadBatch(reader), cancellationToken).ConfigureAwait(false);
            foreach (var entry in batch)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return entry;
            }
        }
        while (batch.Count == BatchSize);
    }

    protected override bool IsExpected(EntryKind kind) => kind == EntryKind.Directory;

    protected override FileSystemException Unexpected() => BaseFileSystem.NotADirectory(Path);

    private string GetChildPath(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        FileSystem.ValidateName(name);
        return FileSystem.Combine(Path, name);
    }

    private void ThrowIfRoot()
    {
        if (FileSystem.GetParentPath(Path) is null)
        {
            throw new InvalidOperationException($"The directory is a root: '{Path}'.");
        }
    }

    private List<IFileSystemEntry> ReadBatch(DirectoryReader reader)
    {
        var batch = new List<IFileSystemEntry>();
        while (batch.Count < BatchSize && reader.TryRead(out var entry))
        {
            // Names coming from the OS are not validated: they may be unusual, but they are what is there.
            var path = FileSystem.Combine(Path, entry.Name);
            var isDirectory = entry.Kind == EntryKind.Directory || (entry.Kind == EntryKind.Link && IsLinkToDirectory(path));
            batch.Add(isDirectory ? new NeoDirectory(FileSystem, path) : new NeoFile(FileSystem, path));
        }

        return batch;
    }

    private bool IsLinkToDirectory(string path)
    {
        try
        {
            return FileSystem.IsDirectory(path);
        }
        catch (FileSystemException)
        {
            // An inaccessible target must not prevent the other entries from being listed.
            return false;
        }
    }

    private void Move(string destination, CancellationToken cancellationToken)
    {
        if (FileSystem.Stat(Path, followLinks: true) is not { } stat)
        {
            throw BaseFileSystem.NotFound(Path);
        }

        if (!IsExpected(stat.Kind))
        {
            throw Unexpected();
        }

        if (destination == Path)
        {
            throw BaseFileSystem.AlreadyExists(destination);
        }

        FileSystem.Move(Path, destination, isDirectory: true, overwrite: false, cancellationToken);
    }

    private long MeasureSize(CancellationToken cancellationToken)
    {
        long total = 0;
        var pending = new Stack<string>([Path]);
        while (pending.TryPop(out var directory))
        {
            DirectoryReader reader;
            try
            {
                reader = FileSystem.OpenDirectory(directory);
            }
            catch (FileSystemException e) when (e.Error == FileSystemError.NotFound && directory != Path)
            {
                continue; // Deleted in the meantime.
            }

            using (reader)
            {
                while (reader.TryRead(out var entry))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var path = FileSystem.Combine(directory, entry.Name);
                    if (entry.Kind == EntryKind.Directory)
                    {
                        pending.Push(path);
                    }
                    else if (entry.Kind == EntryKind.File)
                    {
                        total += entry.Size ?? FileSystem.Stat(path, followLinks: false)?.Size ?? 0;
                    }
                }
            }
        }

        return total;
    }
}
