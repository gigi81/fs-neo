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

    public Task CopyTo(IFile destination, bool overwrite = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        return IsNative(destination)
            ? FileSystem.Run(() => FileSystem.CopyFile(Path, destination.Path, overwrite, cancellationToken), cancellationToken)
            : CopyToForeign(destination, overwrite, cancellationToken);
    }

    public Task MoveTo(IFile destination, bool overwrite = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        return IsNative(destination)
            ? FileSystem.Run(() => Move(destination.Path, overwrite, cancellationToken), cancellationToken)
            : MoveToForeign(destination, overwrite, cancellationToken);
    }

    public ValueTask<long> Size(CancellationToken cancellationToken = default) =>
        FileSystem.Run(this, static file => file.ReadInfo().Size, cancellationToken);

    private bool IsNative(IFile destination) => destination is NeoFile file && FileSystem.HasSameFilesAs(file.FileSystem);

    private static FileOpenOptions ForCreating(bool overwrite) =>
        ForWriting with { Mode = overwrite ? FileOpenMode.Create : FileOpenMode.CreateNew };

    private void Move(string destination, bool overwrite, CancellationToken cancellationToken)
    {
        // The OS would happily rename a directory.
        switch (FileSystem.Stat(Path, followLinks: false)?.Kind)
        {
            case null:
                throw BaseFileSystem.NotFound(Path);
            case EntryKind.Directory:
                throw Unexpected();
        }

        // Each OS has its own opinion about this. Here files and directories do the same as in .NET.
        if (destination == Path)
        {
            return;
        }

        FileSystem.Move(Path, destination, isDirectory: false, overwrite, cancellationToken);
    }

    private async Task CopyToForeign(IFile destination, bool overwrite, CancellationToken cancellationToken)
    {
        var source = await OpenRead(cancellationToken).ConfigureAwait(false);
        await using (source.ConfigureAwait(false))
        {
            var target = await destination.Open(ForCreating(overwrite), cancellationToken).ConfigureAwait(false);
            await using (target.ConfigureAwait(false))
            {
                await source.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
            }
        }

        // The same as when copying inside a filesystem.
        var info = await GetInfo(cancellationToken).ConfigureAwait(false);
        try
        {
            await destination.SetTimes(info.LastModified, info.LastAccessed, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
        catch (FileSystemException)
        {
            // Not all filesystems support it, and the copy is good anyway.
        }
    }

    private async Task MoveToForeign(IFile destination, bool overwrite, CancellationToken cancellationToken)
    {
        await CopyToForeign(destination, overwrite, cancellationToken).ConfigureAwait(false);
        await Delete(cancellationToken).ConfigureAwait(false);
    }
}
