using System.Runtime.CompilerServices;
using FileSystemNeo.Abstractions;
using FileSystemNeo.Native;

namespace FileSystemNeo.Entries;

internal class NeoDirectory(BaseFileSystem fileSystem, string path) : NeoEntry(fileSystem, path), IDirectory
{
    /// <summary>How many entries to read for each trip to the thread pool.</summary>
    private const int BatchSize = 128;

    /// <summary>
    /// How many milliseconds to look for more entries when there are some already. Without a limit, those of a search that
    /// finds little would only be seen at its end.
    /// </summary>
    private const int BatchDuration = 50;

    private static readonly ListOptions Everything = new();

    protected override bool IsDirectory => true;

    public IFile File(string path) => new NeoFile(FileSystem, GetPathInside(path));

    public IDirectory SubDirectory(string path) => new NeoDirectory(FileSystem, GetPathInside(path));

    public string GetRelativePath(IFileSystemEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var (root, names) = FileSystem.Split(Path);
        var (otherRoot, otherNames) = FileSystem.Split(entry.Path);
        if (!string.Equals(root, otherRoot, StringComparison.OrdinalIgnoreCase))
        {
            return entry.Path;
        }

        var common = names.Zip(otherNames).TakeWhile(pair => FileSystem.NameComparer.Equals(pair.First, pair.Second)).Count();
        var steps = Enumerable.Repeat("..", names.Length - common).Concat(otherNames.Skip(common)).ToList();
        return steps.Count == 0 ? "." : string.Join(FileSystem.Separators[0], steps);
    }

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

    public IAsyncEnumerable<IFile> GetFiles(CancellationToken cancellationToken = default) =>
        GetFiles(Everything, cancellationToken);

    public IAsyncEnumerable<IDirectory> GetDirectories(CancellationToken cancellationToken = default) =>
        GetDirectories(Everything, cancellationToken);

    public IAsyncEnumerable<IFileSystemEntry> GetEntries(CancellationToken cancellationToken = default) =>
        GetEntries(Everything, cancellationToken);

    public IAsyncEnumerable<IFile> GetFiles(ListOptions options, CancellationToken cancellationToken = default) =>
        List<IFile>(
            options,
            (entry, batch) =>
            {
                if (!entry.IsDirectory)
                {
                    batch.Add(new NeoFile(FileSystem, entry.Path));
                }
            },
            cancellationToken);

    public IAsyncEnumerable<IDirectory> GetDirectories(ListOptions options, CancellationToken cancellationToken = default) =>
        List<IDirectory>(
            options,
            (entry, batch) =>
            {
                if (entry.IsDirectory)
                {
                    batch.Add(new NeoDirectory(FileSystem, entry.Path));
                }
            },
            cancellationToken);

    public IAsyncEnumerable<IFileSystemEntry> GetEntries(ListOptions options, CancellationToken cancellationToken = default) =>
        List<IFileSystemEntry>(options, (entry, batch) => batch.Add(ToReference(entry)), cancellationToken);

    public IAsyncEnumerable<FileSystemEntryWithInfo> GetEntriesWithInfo(
        ListOptions? options = null, CancellationToken cancellationToken = default)
    {
        options ??= Everything;
        return List<FileSystemEntryWithInfo>(
            options,
            (entry, batch) =>
            {
                try
                {
                    if (FileSystem.GetInfo(entry.Path, orLink: true) is { } info)
                    {
                        batch.Add(new FileSystemEntryWithInfo(ToReference(entry), info));
                    }
                }
                catch (FileSystemException e) when (options.IgnoreInaccessible && e.Error == FileSystemError.AccessDenied)
                {
                }
            },
            cancellationToken);
    }

    private IFileSystemEntry ToReference(WalkedEntry entry) =>
        entry.IsDirectory ? new NeoDirectory(FileSystem, entry.Path) : new NeoFile(FileSystem, entry.Path);

    private IAsyncEnumerable<T> List<T>(
        ListOptions options, Action<WalkedEntry, List<T>> add, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.Pattern);
        ArgumentOutOfRangeException.ThrowIfNegative(options.MaxDepth);
        return ListCore(options, add, cancellationToken);
    }

    private async IAsyncEnumerable<T> ListCore<T>(
        ListOptions options, Action<WalkedEntry, List<T>> add, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var walker = new DirectoryWalker(FileSystem, Path, options);
        while (!walker.IsFinished)
        {
            var batch = await FileSystem.Run(ReadBatch, cancellationToken).ConfigureAwait(false);
            foreach (var entry in batch)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return entry;
            }
        }

        List<T> ReadBatch()
        {
            var entries = new List<T>();
            var deadline = Environment.TickCount64 + BatchDuration;
            while (entries.Count < BatchSize
                && walker.TryRead(out var entry, cancellationToken, entries.Count > 0 ? deadline : long.MaxValue))
            {
                add(entry, entries);
            }

            return entries;
        }
    }

    private string GetPathInside(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (FileSystem.Separators.Contains(path[0]))
        {
            throw new ArgumentException($"The path is absolute: '{path}'.", nameof(path));
        }

        return path.Split(FileSystem.Separators.ToCharArray(), StringSplitOptions.RemoveEmptyEntries).Aggregate(
            Path,
            (parent, name) =>
            {
                FileSystem.ValidateName(name);
                return FileSystem.Combine(parent, name);
            });
    }

    private void ThrowIfRoot()
    {
        if (FileSystem.GetParentPath(Path) is null)
        {
            throw new InvalidOperationException($"The directory is a root: '{Path}'.");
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
        using var walker = new DirectoryWalker(FileSystem, Path, Everything with { Recursive = true, FollowLinks = false });
        while (walker.TryRead(out var entry, cancellationToken))
        {
            if (entry.Kind == EntryKind.File)
            {
                total += entry.Size ?? FileSystem.Stat(entry.Path, followLinks: false)?.Size ?? 0;
            }
        }

        return total;
    }
}
