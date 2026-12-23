namespace FileSystemNeo.Abstractions;

/// <summary>A reference to a directory, which may or may not exist.</summary>
public interface IDirectory : IFileSystemEntry
{
    /// <summary>Gets a reference to a file directly inside this directory.</summary>
    /// <param name="name">A single name: separators, <c>.</c> and <c>..</c> are rejected.</param>
    /// <exception cref="ArgumentException">The name is not valid.</exception>
    IFile File(string name);

    /// <summary>Gets a reference to a directory directly inside this directory.</summary>
    /// <param name="name"><inheritdoc cref="File" path="/param[@name='name']/node()"/></param>
    /// <exception cref="ArgumentException">The name is not valid.</exception>
    IDirectory SubDirectory(string name);

    /// <summary>Creates the directory and any missing parent. Does nothing if it already exists.</summary>
    Task Create(CancellationToken cancellationToken = default);

    /// <summary>Deletes the directory. Fails if it does not exist.</summary>
    /// <param name="recursive">
    /// Whether to delete the content too. Otherwise the directory must be empty. Symbolic links are deleted, never followed.
    /// </param>
    /// <param name="cancellationToken">Cancels the operation. What was already deleted is not restored.</param>
    /// <exception cref="InvalidOperationException">The directory is a root.</exception>
    Task Delete(bool recursive = false, CancellationToken cancellationToken = default);

    /// <summary>Moves or renames this directory to <paramref name="destination"/>, which must not exist.</summary>
    /// <remarks>Only possible within a volume. This instance keeps referring to the old location.</remarks>
    Task MoveTo(IDirectory destination, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the total size in bytes of the files in this directory and all its descendants, without following symbolic links.
    /// </summary>
    ValueTask<long> Size(CancellationToken cancellationToken = default);

    /// <summary>Lists the files directly inside this directory, in no particular order.</summary>
    /// <remarks>
    /// Everything that is not a directory is considered a file, dangling symbolic links included.
    /// Changes made to the directory while it is being enumerated may or may not be seen.
    /// </remarks>
    IAsyncEnumerable<IFile> GetFiles(CancellationToken cancellationToken = default);

    /// <summary>Lists the directories, and symbolic links to directories, directly inside this directory.</summary>
    /// <remarks><inheritdoc cref="GetFiles" path="/remarks/node()"/></remarks>
    IAsyncEnumerable<IDirectory> GetDirectories(CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists everything directly inside this directory. Each item is either an <see cref="IFile"/> or an <see cref="IDirectory"/>.
    /// </summary>
    /// <remarks><inheritdoc cref="GetFiles" path="/remarks/node()"/></remarks>
    IAsyncEnumerable<IFileSystemEntry> GetEntries(CancellationToken cancellationToken = default);
}
