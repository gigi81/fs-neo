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

    private static readonly DirectoryCopyOptions DefaultCopy = new();
    private static readonly MoveOptions DefaultMove = new();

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
        return FileSystem.Run(
            () =>
            {
                try
                {
                    FileSystem.DeleteDirectory(Path, recursive, cancellationToken);
                }
                catch (FileSystemException e) when (e.Error == FileSystemError.NotFound && IsMissingFromParent())
                {
                    // Nothing to do, as for files.
                }
            },
            cancellationToken);
    }

    public Task CopyTo(
        IDirectory destination, DirectoryCopyOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        options ??= DefaultCopy;
        options.Validate();
        return new TreeCopier(this, destination, options, flush: false, cancellationToken).Copy();
    }

    public Task MoveTo(IDirectory destination, CancellationToken cancellationToken = default) =>
        MoveTo(destination, DefaultMove, cancellationToken);

    public Task MoveTo(IDirectory destination, MoveOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(options);
        if (options.Overwrite)
        {
            throw new ArgumentException("A directory is never replaced.", nameof(options));
        }

        ThrowIfRoot();
        return Move(destination, options, cancellationToken);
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

    /// <summary>Whether the parent exists without anything called like this, not even a link that leads nowhere.</summary>
    private bool IsMissingFromParent() =>
        FileSystem.Stat(Path, followLinks: false) is null
        && FileSystem.Stat(FileSystem.GetParentPath(Path)!, followLinks: true)?.Kind == EntryKind.Directory;

    private void ThrowIfRoot()
    {
        if (FileSystem.GetParentPath(Path) is null)
        {
            throw new InvalidOperationException($"The directory is a root: '{Path}'.");
        }
    }

    private async Task Move(IDirectory destination, MoveOptions options, CancellationToken cancellationToken)
    {
        if (destination is NeoDirectory native && FileSystem.HasSameFilesAs(native.FileSystem))
        {
            if (await FileSystem.Run(() => TryRename(destination.Path, options.AllowCopy), cancellationToken).ConfigureAwait(false))
            {
                return;
            }
        }
        else if (!options.AllowCopy)
        {
            throw BaseFileSystem.DifferentVolume(destination.Path);
        }

        // These errors would come anyway, but only after copying everything.
        if (destination.Parent is not { } parent
            || await destination.Exists(cancellationToken).ConfigureAwait(false)
            || await parent.File(destination.Name).Exists(cancellationToken).ConfigureAwait(false))
        {
            throw BaseFileSystem.AlreadyExists(destination.Path);
        }

        if (!await parent.Exists(cancellationToken).ConfigureAwait(false))
        {
            throw BaseFileSystem.NotFound(destination.Path);
        }

        if (await GetLinkTarget(cancellationToken).ConfigureAwait(false) is { } target)
        {
            await destination.CreateSymbolicLink(target, cancellationToken).ConfigureAwait(false);
            await Delete(cancellationToken: CancellationToken.None).ConfigureAwait(false);
            return;
        }

        var temporary = parent.SubDirectory(BaseFileSystem.CreateTemporaryName());
        try
        {
            var copy = new DirectoryCopyOptions { Progress = options.Progress, MeasureFirst = options.MeasureFirst };
            await new TreeCopier(this, temporary, copy, flush: true, cancellationToken).Copy().ConfigureAwait(false);
            await temporary.MoveTo(destination, new MoveOptions { AllowCopy = false }, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            try
            {
                await temporary.Delete(recursive: true, CancellationToken.None).ConfigureAwait(false);
            }
            catch (FileSystemException)
            {
                // What matters is the first error.
            }

            throw;
        }

        if (parent is NeoDirectory { FileSystem: var other })
        {
            await other.Run(() => other.FlushDirectory(parent.Path), CancellationToken.None).ConfigureAwait(false);
        }

        // Too late to cancel: it would only leave a part of the directory in both places.
        await Delete(recursive: true, CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Renames the directory.</summary>
    /// <returns>Whether that was possible. If not, copying is.</returns>
    private bool TryRename(string destination, bool allowCopy)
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
            return true;
        }

        try
        {
            FileSystem.Move(Path, destination, isDirectory: true, overwrite: false);
            return true;
        }
        catch (FileSystemException e) when (e.Error == FileSystemError.DifferentVolume && allowCopy)
        {
            return false;
        }
        catch (FileSystemException e) when (
            e.Error is not (FileSystemError.AlreadyExists or FileSystemError.NotFound or FileSystemError.DifferentVolume)
            && FileSystem.Contains(Path, destination))
        {
            // Each OS describes this in its own way, none of them clear.
            throw BaseFileSystem.InsideItself(destination);
        }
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
