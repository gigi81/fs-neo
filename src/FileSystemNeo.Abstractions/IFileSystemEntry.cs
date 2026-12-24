namespace FileSystemNeo.Abstractions;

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

    /// <summary>Changes the times of the entry, following symbolic links.</summary>
    /// <param name="lastModified">When the content was last changed, or <see langword="null"/> to leave it as it is.</param>
    /// <param name="lastAccessed">When the content was last read, or <see langword="null"/> to leave it as it is.</param>
    /// <param name="created">
    /// When the entry was created, or <see langword="null"/> to leave it as it is. Not supported on Linux.
    /// </param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <remarks>The filesystem may round the times to what it is able to store.</remarks>
    Task SetTimes(
        DateTimeOffset? lastModified = null,
        DateTimeOffset? lastAccessed = null,
        DateTimeOffset? created = null,
        CancellationToken cancellationToken = default);

    /// <summary>Changes the permissions of the entry, following symbolic links. Not supported on Windows.</summary>
    Task SetPermissions(UnixPermissions permissions, CancellationToken cancellationToken = default);

    /// <summary>Replaces the attributes of the entry, following symbolic links.</summary>
    /// <param name="attributes">
    /// All the attributes to have. Those that the filesystem does not support make the operation fail.
    /// </param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <remarks>
    /// On Unix, <see cref="FileSystemAttributes.ReadOnly"/> takes the permission to write away from everybody, and its
    /// absence gives it back to the owner. What is hidden because of its name stays so.
    /// </remarks>
    Task SetAttributes(FileSystemAttributes attributes, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a symbolic link here, of the same type (file or directory) as this reference. Fails if there is already something.
    /// </summary>
    /// <param name="target">
    /// Where the link leads to: an absolute path, or one relative to the directory that contains the link. It does not
    /// have to exist.
    /// </param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <remarks>Windows only allows this to administrators, unless the developer mode is enabled.</remarks>
    Task CreateSymbolicLink(string target, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the target of a symbolic link as it is stored in it, or <see langword="null"/> if this is not a link or does not exist.
    /// </summary>
    ValueTask<string?> GetLinkTarget(CancellationToken cancellationToken = default);
}
