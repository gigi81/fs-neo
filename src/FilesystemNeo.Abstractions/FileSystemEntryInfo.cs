namespace FilesystemNeo.Abstractions;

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
}

/// <summary>The types of entries.</summary>
public enum FileSystemEntryType
{
    /// <summary>A regular file.</summary>
    File,

    /// <summary>A directory.</summary>
    Directory,

    /// <summary>A device, pipe, socket or other special file.</summary>
    Other,
}
