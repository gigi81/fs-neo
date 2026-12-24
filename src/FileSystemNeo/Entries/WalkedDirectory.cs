using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Entries;

/// <summary>A directory reached by a <see cref="DirectoryWalker"/>.</summary>
internal sealed class WalkedDirectory(BaseFileSystem fileSystem, string path, WalkedDirectory? parent)
{
    private FileSystemEntryId? _id;

    public string Path => path;

    /// <summary>How many levels there are above this one.</summary>
    public int Depth { get; } = parent is null ? 0 : parent.Depth + 1;

    /// <summary>Only read when needed, as links to directories are rare.</summary>
    private FileSystemEntryId? Id => _id ??= fileSystem.Stat(path, followLinks: true)?.Id;

    /// <summary>Whether a directory is this one, or one that contains it.</summary>
    public bool IsInside(FileSystemEntryId id)
    {
        var top = this;
        for (var directory = this; directory is not null; directory = directory.Parent)
        {
            if (directory.Id == id)
            {
                return true;
            }

            top = directory;
        }

        for (var above = fileSystem.GetParentPath(top.Path); above is not null; above = fileSystem.GetParentPath(above))
        {
            if (fileSystem.Stat(above, followLinks: true)?.Id == id)
            {
                return true;
            }
        }

        return false;
    }

    private WalkedDirectory? Parent => parent;
}
