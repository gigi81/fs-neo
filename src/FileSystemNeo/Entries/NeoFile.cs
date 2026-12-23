using FileSystemNeo.Abstractions;
using FileSystemNeo.Native;

namespace FileSystemNeo.Entries;

internal sealed class NeoFile(BaseFileSystem fileSystem, string path) : NeoEntry(fileSystem, path), IFile
{
    public Task<Stream> OpenRead(CancellationToken cancellationToken = default) => Open(OpenMode.Read, cancellationToken);

    public Task<Stream> OpenWrite(CancellationToken cancellationToken = default) => Open(OpenMode.Write, cancellationToken);

    public Task<Stream> OpenAppend(CancellationToken cancellationToken = default) => Open(OpenMode.Append, cancellationToken);

    public Task<Stream> OpenReadWrite(CancellationToken cancellationToken = default) => Open(OpenMode.ReadWrite, cancellationToken);

    public Task Create(bool overwrite = true, CancellationToken cancellationToken = default) =>
        FileSystem.Run(() => FileSystem.OpenFile(Path, overwrite ? OpenMode.Truncate : OpenMode.CreateNew).Dispose(), cancellationToken);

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
        FileSystem.Run(() => ReadInfo().Size, cancellationToken);

    protected override bool IsExpected(EntryKind kind) => kind != EntryKind.Directory;

    protected override FileSystemException Unexpected() => BaseFileSystem.IsADirectory(Path);

    private bool IsNative(IFile destination) => destination is NeoFile file && FileSystem.HasSameFilesAs(file.FileSystem);

    private Task<Stream> Open(OpenMode mode, CancellationToken cancellationToken) =>
        FileSystem.Run<Stream>(() => new NeoFileStream(FileSystem.OpenFile(Path, mode), mode), cancellationToken).AsTask();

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
            await destination.Create(overwrite, cancellationToken).ConfigureAwait(false);
            var target = await destination.OpenWrite(cancellationToken).ConfigureAwait(false);
            await using (target.ConfigureAwait(false))
            {
                await source.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task MoveToForeign(IFile destination, bool overwrite, CancellationToken cancellationToken)
    {
        await CopyToForeign(destination, overwrite, cancellationToken).ConfigureAwait(false);
        await Delete(cancellationToken).ConfigureAwait(false);
    }
}
