namespace FileSystemNeo.Abstractions;

/// <summary>A reference to a file, which may or may not exist.</summary>
/// <remarks>
/// <para>The behavior follows the one of <c>System.IO.File</c>.</para>
/// <para>
/// Files are locked while they are open: they can be opened several times for reading and appending, but only once in any
/// other way. On Unix the locks are advisory: they are seen by .NET programs, but not by most others.
/// </para>
/// <para>Streams are unbuffered, so every read or write reaches the OS, and support one operation at a time.</para>
/// </remarks>
public interface IFile : IFileSystemEntry
{
    /// <summary>Opens an existing file for reading.</summary>
    Task<Stream> OpenRead(CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens the file for writing from its beginning, creating it if needed. Existing content is kept until it is written
    /// over: to discard it, call <see cref="Create"/> first or <see cref="Stream.SetLength"/> after.
    /// </summary>
    Task<Stream> OpenWrite(CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens the file for writing at its end, creating it if needed. Every write goes to the current end of the file,
    /// even if others are appending too. The stream is not seekable.
    /// </summary>
    Task<Stream> OpenAppend(CancellationToken cancellationToken = default);

    /// <summary>Opens the file for reading and writing, keeping its content and creating it if needed.</summary>
    Task<Stream> OpenReadWrite(CancellationToken cancellationToken = default);

    /// <summary>Creates an empty file.</summary>
    /// <param name="overwrite">Whether to discard the content of an existing file rather than fail.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    Task Create(bool overwrite = true, CancellationToken cancellationToken = default);

    /// <summary>Deletes the file. Does nothing if it does not exist, but fails if its directory does not. Deleting a symbolic link leaves its target alone.</summary>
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
    /// <remarks>Atomic within a volume. Otherwise the file is copied and then deleted. Moving a file to itself does nothing.</remarks>
    Task MoveTo(IFile destination, bool overwrite = false, CancellationToken cancellationToken = default);

    /// <summary>Gets the size in bytes.</summary>
    ValueTask<long> Size(CancellationToken cancellationToken = default);
}
