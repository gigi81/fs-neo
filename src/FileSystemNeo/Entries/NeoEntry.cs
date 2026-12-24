using FileSystemNeo.Abstractions;
using FileSystemNeo.Native;

namespace FileSystemNeo.Entries;

internal abstract class NeoEntry(BaseFileSystem fileSystem, string path) : IFileSystemEntry
{
    protected BaseFileSystem FileSystem { get; } = fileSystem;

    public string Path { get; } = path;

    public string Name => FileSystem.GetName(Path);

    public IDirectory? Parent => FileSystem.GetParentPath(Path) is { } parent ? new NeoDirectory(FileSystem, parent) : null;

    public ValueTask<bool> Exists(CancellationToken cancellationToken = default) =>
        FileSystem.Run(this, static entry => entry.CheckExists(), cancellationToken);

    public ValueTask<FileSystemEntryInfo> GetInfo(CancellationToken cancellationToken = default) =>
        FileSystem.Run(this, static entry => entry.ReadInfo(), cancellationToken);

    public Task SetTimes(
        DateTimeOffset? lastModified = null,
        DateTimeOffset? lastAccessed = null,
        DateTimeOffset? created = null,
        CancellationToken cancellationToken = default) =>
        Change(() => FileSystem.SetTimes(Path, lastModified, lastAccessed, created), cancellationToken);

    public Task SetPermissions(UnixPermissions permissions, CancellationToken cancellationToken = default)
    {
        const UnixPermissions All = (UnixPermissions)0xFFF;
        return (permissions & ~All) == 0
            ? Change(() => FileSystem.SetPermissions(Path, permissions), cancellationToken)
            : throw new ArgumentOutOfRangeException(nameof(permissions), permissions, null);
    }

    public Task SetAttributes(FileSystemAttributes attributes, CancellationToken cancellationToken = default) =>
        Change(() => FileSystem.ChangeAttributes(Path, attributes), cancellationToken);

    public Task CreateSymbolicLink(string target, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(target);
        if (target.Contains('\0'))
        {
            throw new ArgumentException("The target contains a null character.", nameof(target));
        }

        return FileSystem.Run(() => FileSystem.CreateSymbolicLink(Path, target, IsDirectory), cancellationToken);
    }

    public ValueTask<string?> GetLinkTarget(CancellationToken cancellationToken = default) =>
        FileSystem.Run(this, static entry => entry.FileSystem.ReadLink(entry.Path), cancellationToken);

    public override string ToString() => Path;

    protected abstract bool IsDirectory { get; }

    protected FileSystemException Unexpected() =>
        IsDirectory ? BaseFileSystem.NotADirectory(Path) : BaseFileSystem.IsADirectory(Path);

    protected bool IsExpected(EntryKind kind) => IsDirectory == (kind == EntryKind.Directory);

    protected FileSystemEntryInfo ReadInfo()
    {
        var info = FileSystem.GetInfo(Path) ?? throw BaseFileSystem.NotFound(Path);
        return IsDirectory == (info.Type == FileSystemEntryType.Directory) ? info : throw Unexpected();
    }

    private Task Change(Action change, CancellationToken cancellationToken) => FileSystem.Run(
        () =>
        {
            // Everything would work on the other type too, but that would be a surprise.
            if (!IsExpected((FileSystem.Stat(Path, followLinks: true) ?? throw BaseFileSystem.NotFound(Path)).Kind))
            {
                throw Unexpected();
            }

            change();
        },
        cancellationToken);

    private bool CheckExists()
    {
        try
        {
            return (FileSystem.Stat(Path, followLinks: true) ?? FileSystem.Stat(Path, followLinks: false)) is { } stat
                && IsExpected(stat.Kind);
        }
        catch (FileSystemException)
        {
            return false;
        }
    }
}
