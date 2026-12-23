using FilesystemNeo.Abstractions;
using FilesystemNeo.Native;

namespace FilesystemNeo.Entries;

internal abstract class NeoEntry(BaseFilesystem fileSystem, string path) : IFileSystemEntry
{
    protected BaseFilesystem FileSystem { get; } = fileSystem;

    public string Path { get; } = path;

    public string Name => FileSystem.GetName(Path);

    public IDirectory? Parent => FileSystem.GetParentPath(Path) is { } parent ? new NeoDirectory(FileSystem, parent) : null;

    public ValueTask<bool> Exists(CancellationToken cancellationToken = default) =>
        FileSystem.Run(CheckExists, cancellationToken);

    public ValueTask<FileSystemEntryInfo> GetInfo(CancellationToken cancellationToken = default) =>
        FileSystem.Run(ReadInfo, cancellationToken);

    public override string ToString() => Path;

    protected abstract bool IsExpected(EntryKind kind);

    protected abstract FileSystemException Unexpected();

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

    protected FileSystemEntryInfo ReadInfo()
    {
        var stat = FileSystem.Stat(Path, followLinks: false);
        var isLink = stat?.Kind == EntryKind.Link;
        if (isLink)
        {
            stat = FileSystem.Stat(Path, followLinks: true);
        }

        if (stat is not { } found)
        {
            throw BaseFilesystem.NotFound(Path);
        }

        if (!IsExpected(found.Kind))
        {
            throw Unexpected();
        }

        return new FileSystemEntryInfo
        {
            Type = found.Kind switch
            {
                EntryKind.File => FileSystemEntryType.File,
                EntryKind.Directory => FileSystemEntryType.Directory,
                _ => FileSystemEntryType.Other,
            },
            IsSymbolicLink = isLink,
            Size = found.Size,
            LastModified = found.Modified,
            LastAccessed = found.Accessed,
            Created = found.Created,
        };
    }
}
