namespace FileSystemNeo.Abstractions;

/// <summary>A snapshot of the metadata of a file or directory.</summary>
public readonly record struct FileSystemEntryInfo
{
    /// <summary>Whether it is a file, a directory or something else.</summary>
    public required FileSystemEntryType Type { get; init; }

    /// <summary>Whether the path itself is a symbolic link. All the other values describe its target.</summary>
    public required bool IsSymbolicLink { get; init; }

    /// <summary>Size in bytes. Only meaningful for files.</summary>
    public required long Size { get; init; }

    /// <summary>When the content was last changed.</summary>
    public required DateTimeOffset LastModified { get; init; }

    /// <summary>When the content was last read. Many systems update it rarely, or never.</summary>
    public required DateTimeOffset LastAccessed { get; init; }

    /// <summary>Creation time, or <see langword="null"/> when the filesystem does not record it.</summary>
    public required DateTimeOffset? Created { get; init; }

    /// <summary>The attributes.</summary>
    public FileSystemAttributes Attributes { get; init; }

    /// <summary>The permissions, or <see langword="null"/> on Windows.</summary>
    public UnixPermissions? Permissions { get; init; }

    /// <summary>The number of the user that owns the entry, or <see langword="null"/> when there is no such thing.</summary>
    public uint? UserId { get; init; }

    /// <summary>The number of the group that owns the entry, or <see langword="null"/> when there is no such thing.</summary>
    public uint? GroupId { get; init; }

    /// <summary>
    /// How many names the file has in the filesystem, or <see langword="null"/> when unknown. Not meaningful for directories.
    /// </summary>
    public long? LinkCount { get; init; }

    /// <summary>What tells whether two paths lead to the same entry, or <see langword="null"/> when unknown.</summary>
    public FileSystemEntryId? Id { get; init; }
}
