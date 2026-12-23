namespace FilesystemNeo.Abstractions;

/// <summary>A reference to a file, which may or may not exist.</summary>
/// <remarks>
/// Streams are unbuffered: every read or write reaches the OS. They support one operation at a time, and never lock
/// the file against other users.
/// </remarks>
public interface IFile : IFileSystemEntry
{
    /// <summary>Opens an existing file for reading.</summary>
    Task<Stream> OpenRead(CancellationToken cancellationToken = default);

    /// <summary>Opens the file for writing from scratch, creating it if needed.</summary>
    /// <param name="overwrite">
    /// <see langword="true"/> to discard the content of an existing file, <see langword="false"/> to fail if the file exists.
    /// </param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    Task<Stream> OpenWrite(bool overwrite = true, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens the file for writing at its end, creating it if needed. Every write goes to the current end of the file,
    /// even if others are appending too. The stream is not seekable.
    /// </summary>
    Task<Stream> OpenAppend(CancellationToken cancellationToken = default);

    /// <summary>Opens the file for reading and writing, keeping its content and creating it if needed.</summary>
    Task<Stream> OpenReadWrite(CancellationToken cancellationToken = default);

    /// <summary>Creates an empty file. Fails if the file already exists.</summary>
    Task Create(CancellationToken cancellationToken = default);

    /// <summary>Deletes the file. Fails if it does not exist. Deleting a symbolic link leaves its target alone.</summary>
    Task Delete(CancellationToken cancellationToken = default);

    /// <summary>Copies the content of this file to <paramref name="destination"/>.</summary>
    /// <param name="destination">The file to create. It can belong to a different <see cref="IFileSystem"/>.</param>
    /// <param name="overwrite">Whether to replace an existing file rather than fail.</param>
    /// <param name="cancellationToken">
    /// Cancels the operation. A file created by an interrupted copy is removed when possible; one that was being
    /// overwritten is left incomplete.
    /// </param>
    Task CopyTo(IFile destination, bool overwrite = false, CancellationToken cancellationToken = default);

    /// <summary>Moves or renames this file to <paramref name="destination"/>.</summary>
    /// <param name="destination">The new location. This instance keeps referring to the old one.</param>
    /// <param name="overwrite">Whether to replace an existing file rather than fail.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <remarks>Atomic within a volume. Otherwise the file is copied and then deleted.</remarks>
    Task MoveTo(IFile destination, bool overwrite = false, CancellationToken cancellationToken = default);

    /// <summary>Gets the size in bytes.</summary>
    ValueTask<long> Size(CancellationToken cancellationToken = default);
}
