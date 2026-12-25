using System.Buffers;
using FileSystemNeo.Abstractions;
using FileSystemNeo.Native;

// Only works on the stream it is given.
using BufferedStream = System.IO.BufferedStream;

namespace FileSystemNeo.Entries;

internal class NeoFile(BaseFileSystem fileSystem, string path) : NeoEntry(fileSystem, path), IFile
{
    // These use the same sharing as the methods of .NET with the same names.
    private static readonly FileOpenOptions ForReading = new();
    private static readonly FileOpenOptions ForWriting =
        new() { Mode = FileOpenMode.OpenOrCreate, Access = FileOpenAccess.Write, Sharing = FileSharing.None };
    private static readonly FileOpenOptions ForReadingAndWriting = ForWriting with { Access = FileOpenAccess.ReadWrite };
    private static readonly FileOpenOptions ForAppending =
        new() { Mode = FileOpenMode.Append, Access = FileOpenAccess.Write };

    private static readonly FileOpenOptions ForFlushing = ForWriting with { Mode = FileOpenMode.Open };

    private static readonly FileCopyOptions NotOverwriting = new();
    private static readonly FileCopyOptions Overwriting = new() { IfExists = ExistingFileAction.Overwrite };

    public string Extension => Name.LastIndexOf('.') is var dot && dot >= 0 && dot < Name.Length - 1 ? Name[dot..] : "";

    public string NameWithoutExtension => Name.LastIndexOf('.') is var dot and >= 0 ? Name[..dot] : Name;

    protected override bool IsDirectory => false;

    public Task<Stream> OpenRead(CancellationToken cancellationToken = default) => Open(ForReading, cancellationToken);

    public Task<Stream> OpenWrite(CancellationToken cancellationToken = default) => Open(ForWriting, cancellationToken);

    public Task<Stream> OpenAppend(CancellationToken cancellationToken = default) => Open(ForAppending, cancellationToken);

    public Task<Stream> OpenReadWrite(CancellationToken cancellationToken = default) =>
        Open(ForReadingAndWriting, cancellationToken);

    public Task<Stream> Open(FileOpenOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        return FileSystem.Run<Stream>(
            () =>
            {
                var stream = new NeoFileStream(FileSystem.OpenFile(Path, options), options);
                return options.BufferSize > 1 ? new BufferedStream(stream, options.BufferSize) : stream;
            },
            cancellationToken).AsTask();
    }

    public Task<IRandomAccessFile> OpenRandomAccess(FileOpenOptions? options = null, CancellationToken cancellationToken = default)
    {
        options ??= ForReading;
        options.Validate();
        if (options.Mode == FileOpenMode.Append)
        {
            throw new ArgumentException("A file opened for appending can only be written at its end.", nameof(options));
        }

        return FileSystem.Run<IRandomAccessFile>(
            () =>
            {
                var file = FileSystem.OpenFile(Path, options);
                if (!file.CanSeek)
                {
                    file.Dispose();
                    throw new FileSystemException(FileSystemError.NotSupported, $"The file has no offsets: '{Path}'.", Path);
                }

                return new NeoRandomAccessFile(FileSystem, file, options.Access);
            },
            cancellationToken).AsTask();
    }

    public Task Create(bool overwrite = true, CancellationToken cancellationToken = default) =>
        FileSystem.Run(() => FileSystem.OpenFile(Path, ForCreating(overwrite)).Dispose(), cancellationToken);

    public Task Delete(CancellationToken cancellationToken = default) =>
        FileSystem.Run(() => FileSystem.DeleteFile(Path), cancellationToken);

    public Task CopyTo(IFile destination, bool overwrite = false, CancellationToken cancellationToken = default) =>
        CopyTo(destination, overwrite ? Overwriting : NotOverwriting, cancellationToken);

    public Task CopyTo(IFile destination, FileCopyOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        return CopyAndReport(destination, options, cancellationToken);
    }

    public Task MoveTo(IFile destination, bool overwrite = false, CancellationToken cancellationToken = default) =>
        MoveTo(destination, new MoveOptions { Overwrite = overwrite }, cancellationToken);

    public Task MoveTo(IFile destination, MoveOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(options);
        return Move(destination, options, cancellationToken);
    }

    public ValueTask<long> Size(CancellationToken cancellationToken = default) =>
        FileSystem.Run(this, static file => file.ReadInfo().Size, cancellationToken);

    private bool IsNative(IFile destination) => destination is NeoFile file && FileSystem.HasSameFilesAs(file.FileSystem);

    private static FileOpenOptions ForCreating(bool overwrite) =>
        ForWriting with { Mode = overwrite ? FileOpenMode.Create : FileOpenMode.CreateNew };

    /// <param name="destination">The destination.</param>
    /// <param name="options">The options, already validated.</param>
    /// <param name="flush">Whether to wait until the content is on the disk.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>What to report at the end, which is left to the caller, or <see langword="null"/> if there was nothing to do.</returns>
    internal async Task<CopyProgress?> Copy(IFile destination, FileCopyOptions options, bool flush, CancellationToken cancellationToken)
    {
        var overwrite = options.IfExists == ExistingFileAction.Overwrite;
        if (options.IfExists == ExistingFileAction.OverwriteOlder)
        {
            if (await FindInfo(destination, cancellationToken).ConfigureAwait(false) is { } existing)
            {
                if (existing.LastModified >= (await GetInfo(cancellationToken).ConfigureAwait(false)).LastModified)
                {
                    return null;
                }

                overwrite = true;
            }
        }

        long size = 0;
        Action<long>? report = null;
        if (options.Progress is { } progress)
        {
            size = await Size(cancellationToken).ConfigureAwait(false);
            report = copied => progress.Report(new CopyProgress(this, copied, size = Math.Max(size, copied), 0, 1));
        }

        try
        {
            if (options.Atomic)
            {
                await CopyAtomically(destination, overwrite, report, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await CopyDirectly(destination, overwrite, flush, report, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (FileSystemException e) when (e.Error == FileSystemError.AlreadyExists && options.IfExists == ExistingFileAction.Skip)
        {
            // A directory in the way is not an existing file.
            if (!await destination.Exists(cancellationToken).ConfigureAwait(false))
            {
                throw;
            }

            return null;
        }

        return new CopyProgress(this, size, size, 1, 1);
    }

    private async Task CopyAndReport(IFile destination, FileCopyOptions options, CancellationToken cancellationToken)
    {
        if (await Copy(destination, options, flush: false, cancellationToken).ConfigureAwait(false) is { } done)
        {
            options.Progress?.Report(done);
        }
    }

    private static async Task<FileSystemEntryInfo?> FindInfo(IFile file, CancellationToken cancellationToken)
    {
        try
        {
            return await file.GetInfo(cancellationToken).ConfigureAwait(false);
        }
        catch (FileSystemException e) when (e.Error == FileSystemError.NotFound)
        {
            return null;
        }
    }

    private Task CopyDirectly(
        IFile destination, bool overwrite, bool flush, Action<long>? report, CancellationToken cancellationToken) =>
        IsNative(destination)
            ? FileSystem.Run(
                () => FileSystem.CopyFile(Path, destination.Path, overwrite, flush, report, cancellationToken), cancellationToken)
            : CopyToForeign(destination, overwrite, flush, report, cancellationToken);

    /// <summary>Copies to a temporary file, on the disk, and then gives it the right name.</summary>
    private async Task CopyAtomically(
        IFile destination, bool overwrite, Action<long>? report, CancellationToken cancellationToken)
    {
        // These errors would come anyway, but late, or about the temporary file.
        var parent = destination.Parent!;
        if (await FindInfo(destination, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            if (!overwrite)
            {
                throw BaseFileSystem.AlreadyExists(destination.Path);
            }

            if (IsNative(destination) && existing.Id is { } id && !existing.IsSymbolicLink
                && (await GetInfo(cancellationToken).ConfigureAwait(false)).Id == id)
            {
                throw BaseFileSystem.SameFile(destination.Path);
            }
        }
        else if (!await parent.Exists(cancellationToken).ConfigureAwait(false))
        {
            throw BaseFileSystem.NotFound(destination.Path);
        }

        await ThroughTemporary(
            parent.File(BaseFileSystem.CreateTemporaryName()),
            destination,
            overwrite,
            temporary => CopyDirectly(temporary, overwrite: false, flush: true, report, cancellationToken),
            cancellationToken).ConfigureAwait(false);
        await FlushParent(destination).ConfigureAwait(false);
    }

    private static async Task ThroughTemporary(
        IFile temporary, IFile destination, bool overwrite, Func<IFile, Task> create, CancellationToken cancellationToken)
    {
        try
        {
            await create(temporary).ConfigureAwait(false);
            await temporary.MoveTo(destination, new MoveOptions { Overwrite = overwrite, AllowCopy = false }, cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            await TryDelete(temporary).ConfigureAwait(false);
            throw;
        }
    }

    private static async Task TryDelete(IFile file)
    {
        try
        {
            await file.Delete(CancellationToken.None).ConfigureAwait(false);
        }
        catch (FileSystemException)
        {
            // This only happens after another error, which is the one that matters.
        }
    }

    private static async Task FlushParent(IFile file)
    {
        if (file.Parent is NeoDirectory parent)
        {
            await parent.FileSystem.Run(() => parent.FileSystem.FlushDirectory(parent.Path), CancellationToken.None)
                .ConfigureAwait(false);
        }
    }

    private async Task Move(IFile destination, MoveOptions options, CancellationToken cancellationToken)
    {
        if (IsNative(destination))
        {
            var renamed = await FileSystem.Run(() => TryRename(destination.Path, options.Overwrite, options.AllowCopy), cancellationToken)
                .ConfigureAwait(false);
            if (renamed)
            {
                return;
            }
        }
        else if (!options.AllowCopy)
        {
            throw BaseFileSystem.DifferentVolume(destination.Path);
        }

        CopyProgress? done = null;
        if (await GetLinkTarget(cancellationToken).ConfigureAwait(false) is { } target)
        {
            await ThroughTemporary(
                destination.Parent!.File(BaseFileSystem.CreateTemporaryName()),
                destination,
                options.Overwrite,
                temporary => temporary.CreateSymbolicLink(target, cancellationToken),
                cancellationToken).ConfigureAwait(false);
        }
        else
        {
            var copy = new FileCopyOptions
            {
                IfExists = options.Overwrite ? ExistingFileAction.Overwrite : ExistingFileAction.Fail,
                Atomic = true,
                Progress = options.Progress,
            };
            done = await Copy(destination, copy, flush: true, cancellationToken).ConfigureAwait(false);
        }

        // Too late to cancel: it would only leave the file in both places.
        await FileSystem.Run(() => FileSystem.DeleteMovedFile(Path), CancellationToken.None).ConfigureAwait(false);
        if (done is { } final)
        {
            options.Progress?.Report(final);
        }
    }

    /// <summary>Renames the file.</summary>
    /// <returns>Whether that was possible. If not, copying is.</returns>
    private bool TryRename(string destination, bool overwrite, bool allowCopy)
    {
        // The OS would happily rename a directory.
        var stat = FileSystem.Stat(Path, followLinks: false) ?? throw BaseFileSystem.NotFound(Path);
        if (stat.Kind == EntryKind.Directory)
        {
            throw Unexpected();
        }

        if (destination == Path)
        {
            return true;
        }

        if (overwrite && stat.LinkCount > 1 && IsOtherNameOfThis(destination, stat))
        {
            // Renaming one over the other does nothing on Unix, not even making this one disappear.
            FileSystem.DeleteFile(Path);
            return true;
        }

        try
        {
            FileSystem.Move(Path, destination, isDirectory: false, overwrite);
            return true;
        }
        catch (FileSystemException e) when (
            e.Error == FileSystemError.DifferentVolume && allowCopy && stat.Kind is EntryKind.File or EntryKind.Link)
        {
            return false;
        }
    }

    /// <summary>Whether a path is another hard link to this file, and not just another way to reach this one.</summary>
    private bool IsOtherNameOfThis(string destination, EntryStat stat) =>
        stat.Id is not null
        && FileSystem.Stat(destination, followLinks: false)?.Id == stat.Id
        && !(string.Equals(Name, FileSystem.GetName(destination), StringComparison.OrdinalIgnoreCase)
            && FileSystem.Stat(FileSystem.GetParentPath(Path)!, followLinks: true)?.Id
                == FileSystem.Stat(FileSystem.GetParentPath(destination)!, followLinks: true)?.Id);

    private async Task CopyToForeign(
        IFile destination, bool overwrite, bool flush, Action<long>? report, CancellationToken cancellationToken)
    {
        // Before the content: if that changes in the meantime, the copy must not look newer than it is.
        var info = await GetInfo(cancellationToken).ConfigureAwait(false);
        var source = await OpenRead(cancellationToken).ConfigureAwait(false);
        await using (source.ConfigureAwait(false))
        {
            // Always try to create the file first, in order to know whether it is ours to delete if something goes wrong.
            Stream target;
            var created = true;
            try
            {
                target = await destination.Open(ForCreating(overwrite: false), cancellationToken).ConfigureAwait(false);
            }
            catch (FileSystemException e) when (overwrite && e.Error == FileSystemError.AlreadyExists)
            {
                created = false;
                target = await destination.Open(ForCreating(overwrite: true), cancellationToken).ConfigureAwait(false);
            }

            try
            {
                await using (target.ConfigureAwait(false))
                {
                    await CopyContent(source, target, report, cancellationToken).ConfigureAwait(false);
                }

                if (flush)
                {
                    var file = await destination.OpenRandomAccess(ForFlushing, cancellationToken).ConfigureAwait(false);
                    await using (file.ConfigureAwait(false))
                    {
                        await file.Flush(cancellationToken).ConfigureAwait(false);
                    }
                }
            }
            catch when (created)
            {
                await TryDelete(destination).ConfigureAwait(false);
                throw;
            }
        }

        // The same as when copying inside a filesystem.
        try
        {
            await destination.SetTimes(info.LastModified, info.LastAccessed, cancellationToken: CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (FileSystemException)
        {
            // Not all filesystems support it, and the copy is good anyway.
        }
    }

    private static async Task CopyContent(
        Stream source, Stream target, Action<long>? report, CancellationToken cancellationToken)
    {
        const int BufferSize = 128 * 1024;
        var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            long copied = 0;
            int count;
            while ((count = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
                copied += count;
                report?.Invoke(copied);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
