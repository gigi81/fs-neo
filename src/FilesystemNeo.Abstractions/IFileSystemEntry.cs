namespace FilesystemNeo.Abstractions;

/// <summary>What files and directories have in common.</summary>
public interface IFileSystemEntry
{
    /// <summary>The last component of the path. For a root, the whole path.</summary>
    string Name { get; }

    /// <summary>The absolute path.</summary>
    string Path { get; }

    /// <summary>The containing directory, or <see langword="null"/> for a root.</summary>
    IDirectory? Parent { get; }

    /// <summary>Checks that the entry exists and is of the expected type (file or directory).</summary>
    /// <remarks>
    /// Returns <see langword="false"/> also when existence cannot be determined, for example because access to a parent
    /// directory is denied. Symbolic links are followed, and those that lead nowhere are considered files.
    /// </remarks>
    ValueTask<bool> Exists(CancellationToken cancellationToken = default);

    /// <summary>Gets the metadata of the entry, following symbolic links.</summary>
    /// <exception cref="FileSystemException">The entry does not exist or is not of the expected type.</exception>
    ValueTask<FileSystemEntryInfo> GetInfo(CancellationToken cancellationToken = default);
}
