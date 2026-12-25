using FileSystemNeo.Abstractions;
using FileSystemNeo.Native;

namespace FileSystemNeo.Entries;

/// <summary>Copies a directory with everything it contains. To be used once.</summary>
/// <param name="source">What to copy.</param>
/// <param name="destination">What it becomes.</param>
/// <param name="options">The options, already validated.</param>
/// <param name="flush">Whether to wait until everything is on the disk.</param>
/// <param name="cancellationToken">Cancels the operation.</param>
internal sealed class TreeCopier(
    NeoDirectory source, IDirectory destination, DirectoryCopyOptions options, bool flush, CancellationToken cancellationToken)
{
    private const UnixPermissions OwnerAccess =
        UnixPermissions.UserRead | UnixPermissions.UserWrite | UnixPermissions.UserExecute;

    // As when copying a file, whoever makes the copy does not lend their rights to those who run it.
    private const UnixPermissions CopiedPermissions = (UnixPermissions)0x1FF;

    /// <summary>The filesystem of both directories, or <see langword="null"/> if it is not the same.</summary>
    private readonly BaseFileSystem? _shared =
        destination is NeoDirectory { FileSystem: var other } && source.FileSystem.HasSameFilesAs(other) ? source.FileSystem : null;

    /// <summary>The directories that contain the one being copied, up to the source. Only links can lead back to them.</summary>
    private readonly Stack<FileSystemEntryId> _path = new();

    private FileSystemEntryId? _destinationId;
    private TreeProgress? _progress;
    private FileCopyOptions _fileOptions = null!;
    private FileSystemException? _fatal;

    private bool ReplacesFiles => options.IfExists is ExistingFileAction.Overwrite or ExistingFileAction.OverwriteOlder;

    public async Task Copy()
    {
        var info = await source.GetInfo(cancellationToken).ConfigureAwait(false);
        if (_shared is not null)
        {
            await _shared.Run(ThrowIfInside, cancellationToken).ConfigureAwait(false);
        }

        if (options.IfExists == ExistingFileAction.Fail
            && await destination.Exists(cancellationToken).ConfigureAwait(false)
            && !await destination.IsEmpty(cancellationToken).ConfigureAwait(false))
        {
            throw BaseFileSystem.AlreadyExists(destination.Path);
        }

        if (options.Progress is not null)
        {
            var (bytes, files) = await Measure(source, info).ConfigureAwait(false);
            _progress = new TreeProgress(options.Progress, bytes, files);
        }

        _fileOptions = new FileCopyOptions { IfExists = options.IfExists, Progress = _progress };
        if (destination.Parent is { } parent)
        {
            await parent.Create(cancellationToken).ConfigureAwait(false);
        }

        await CopyDirectory(source, destination, info).ConfigureAwait(false);
    }

    private void ThrowIfInside()
    {
        if (_shared!.Contains(source.Path, destination.Path))
        {
            throw _shared.Stat(destination.Path, followLinks: true)?.Id is { } id
                && id == _shared.Stat(source.Path, followLinks: true)?.Id
                    ? BaseFileSystem.SameFile(destination.Path)
                    : BaseFileSystem.InsideItself(destination.Path);
        }
    }

    /// <summary>Lists what has to be copied from a directory. All at once, so that the copy itself does not end up in there.</summary>
    private async Task<List<FileSystemEntryWithInfo>> List(IDirectory directory)
    {
        var entries = new List<FileSystemEntryWithInfo>();
        await foreach (var entry in directory.GetEntriesWithInfo(cancellationToken: cancellationToken).ConfigureAwait(false))
        {
            if (!(entry.Info.IsSymbolicLink && options.Links == LinkCopyMode.Skip) && options.Filter?.Invoke(entry.Entry) != false)
            {
                entries.Add(entry);
            }
        }

        return entries;
    }

    private bool IsCopiedAsLink(FileSystemEntryInfo info) => info.IsSymbolicLink && options.Links == LinkCopyMode.Copy;

    /// <summary>Whether entering a directory would never end.</summary>
    private bool LeadsBack(FileSystemEntryInfo info) => info.Id is { } id && (id == _destinationId || _path.Contains(id));

    private async Task<(long Bytes, long Files)> Measure(IDirectory directory, FileSystemEntryInfo info)
    {
        long bytes = 0, files = 0;
        _path.Push(info.Id ?? default);
        try
        {
            foreach (var (entry, child) in await List(directory).ConfigureAwait(false))
            {
                if (IsCopiedAsLink(child) || entry is not IDirectory subdirectory)
                {
                    bytes += GetSize(child);
                    files++;
                }
                else if (!LeadsBack(child))
                {
                    var (moreBytes, moreFiles) = await Measure(subdirectory, child).ConfigureAwait(false);
                    bytes += moreBytes;
                    files += moreFiles;
                }
            }
        }
        catch (FileSystemException)
        {
            // It is going to happen again while copying, which knows what to do.
        }
        finally
        {
            _path.Pop();
        }

        return (bytes, files);
    }

    private long GetSize(FileSystemEntryInfo info) => info.Type == FileSystemEntryType.File && !IsCopiedAsLink(info) ? info.Size : 0;

    private async Task CopyDirectory(IDirectory from, IDirectory to, FileSystemEntryInfo info)
    {
        var children = await List(from).ConfigureAwait(false);
        var isNew = await CreateDirectory(to, info).ConfigureAwait(false);
        _destinationId ??= _shared is null ? null : (await to.GetInfo(cancellationToken).ConfigureAwait(false)).Id;
        _path.Push(info.Id ?? default);
        foreach (var (entry, childInfo) in children)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await CopyEntry(entry, to, childInfo).ConfigureAwait(false);
            }
            catch (FileSystemException e) when (CanGoOn(entry, e))
            {
            }

            if (entry is not IDirectory || IsCopiedAsLink(childInfo))
            {
                _progress?.Complete(entry, GetSize(childInfo));
            }
        }

        _path.Pop();
        if (isNew)
        {
            // At the end, because adding files changes the time, and the permissions may not allow it.
            await CopyMetadata(to, info).ConfigureAwait(false);
        }

        if (flush && to is NeoDirectory { FileSystem: var fileSystem })
        {
            await fileSystem.Run(() => fileSystem.FlushDirectory(to.Path), cancellationToken).ConfigureAwait(false);
        }
    }

    private bool CanGoOn(IFileSystemEntry entry, FileSystemException error)
    {
        // An error that stops the copy goes through all the directories above, which have nothing to do with it.
        if (ReferenceEquals(error, _fatal))
        {
            return false;
        }

        if (options.OnError?.Invoke(entry, error) == true)
        {
            return true;
        }

        _fatal = error;
        return false;
    }

    private Task CopyEntry(IFileSystemEntry entry, IDirectory to, FileSystemEntryInfo info)
    {
        if (IsCopiedAsLink(info))
        {
            return CopyLink(entry, to);
        }

        if (entry is IDirectory directory)
        {
            return LeadsBack(info)
                ? throw new FileSystemException(
                    FileSystemError.InsideItself, $"The link leads to a directory that contains it: '{entry.Path}'.", entry.Path)
                : CopyDirectory(directory, to.SubDirectory(entry.Name), info);
        }

        // Reading one could wait forever.
        return info.Type == FileSystemEntryType.File ? CopyFile((NeoFile)entry, to.File(entry.Name))
            : throw (info.IsSymbolicLink ? BaseFileSystem.NotFound(entry.Path)
                : BaseFileSystem.NotSupported(entry.Path, "copying special files"));
    }

    private async Task CopyFile(NeoFile from, IFile to)
    {
        if (ReplacesFiles && await to.GetLinkTarget(cancellationToken).ConfigureAwait(false) is not null)
        {
            // Writing through it would change something that is not at the destination.
            await DeleteLink(to.Parent!, to.Name).ConfigureAwait(false);
        }

        await from.Copy(to, _fileOptions, flush, cancellationToken).ConfigureAwait(false);
    }

    private async Task CopyLink(IFileSystemEntry entry, IDirectory to)
    {
        var target = await entry.GetLinkTarget(cancellationToken).ConfigureAwait(false) ?? throw BaseFileSystem.NotFound(entry.Path);
        IFileSystemEntry link = entry is IDirectory ? to.SubDirectory(entry.Name) : to.File(entry.Name);
        try
        {
            await link.CreateSymbolicLink(target, cancellationToken).ConfigureAwait(false);
        }
        catch (FileSystemException e) when (e.Error == FileSystemError.AlreadyExists && options.IfExists != ExistingFileAction.Fail)
        {
            var isLink = await link.GetLinkTarget(cancellationToken).ConfigureAwait(false) is not null;
            if (!isLink && await to.SubDirectory(entry.Name).Exists(cancellationToken).ConfigureAwait(false))
            {
                throw;
            }

            if (ReplacesFiles)
            {
                await (isLink ? DeleteLink(to, entry.Name) : to.File(entry.Name).Delete(cancellationToken)).ConfigureAwait(false);
                await link.CreateSymbolicLink(target, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Deletes a link, which on Windows is done in a different way if it leads to a directory.</summary>
    private async Task DeleteLink(IDirectory parent, string name)
    {
        var directory = parent.SubDirectory(name);
        await (await directory.Exists(cancellationToken).ConfigureAwait(false)
            ? directory.Delete(cancellationToken: cancellationToken)
            : parent.File(name).Delete(cancellationToken)).ConfigureAwait(false);
    }

    /// <returns>Whether it did not exist.</returns>
    private async Task<bool> CreateDirectory(IDirectory directory, FileSystemEntryInfo info)
    {
        if (_shared is { } fileSystem)
        {
            return await fileSystem.Run(
                () =>
                {
                    try
                    {
                        // The permissions are not loose for a while: only the owner may have more than in the end.
                        fileSystem.CreateNewDirectory(directory.Path, (info.Permissions & CopiedPermissions) | OwnerAccess);
                        return true;
                    }
                    catch (FileSystemException e) when (e.Error == FileSystemError.AlreadyExists && IsUsable(fileSystem, directory))
                    {
                        return false;
                    }
                },
                cancellationToken).ConfigureAwait(false);
        }

        var exists = await directory.Exists(cancellationToken).ConfigureAwait(false);
        if (exists && !ReferenceEquals(directory, destination)
            && await directory.GetLinkTarget(cancellationToken).ConfigureAwait(false) is not null)
        {
            throw BaseFileSystem.AlreadyExists(directory.Path);
        }

        await directory.Create(cancellationToken).ConfigureAwait(false);
        return !exists;
    }

    /// <summary>Whether what already exists is a directory. Links are only accepted as the destination itself.</summary>
    private bool IsUsable(BaseFileSystem fileSystem, IDirectory directory) =>
        fileSystem.Stat(directory.Path, followLinks: ReferenceEquals(directory, destination))?.Kind == EntryKind.Directory;

    private async Task CopyMetadata(IDirectory directory, FileSystemEntryInfo info)
    {
        try
        {
            if (_shared is { } fileSystem)
            {
                await fileSystem.Run(
                    () =>
                    {
                        if (info.Permissions is { } permissions)
                        {
                            fileSystem.SetPermissions(directory.Path, permissions & CopiedPermissions);
                        }

                        if ((info.Attributes & fileSystem.StoredAttributes) is var attributes and not 0)
                        {
                            fileSystem.SetAttributes(directory.Path, attributes);
                        }
                    },
                    cancellationToken).ConfigureAwait(false);
            }

            await directory.SetTimes(info.LastModified, info.LastAccessed, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
        catch (FileSystemException)
        {
            // Not all filesystems support these, and the copy is good anyway.
        }
    }
}
