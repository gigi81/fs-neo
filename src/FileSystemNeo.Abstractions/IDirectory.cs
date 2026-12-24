namespace FileSystemNeo.Abstractions;

/// <summary>A reference to a directory, which may or may not exist.</summary>
public interface IDirectory : IFileSystemEntry
{
    /// <summary>Gets a reference to a file inside this directory.</summary>
    /// <param name="path">
    /// A name, or several separated by <c>/</c> (or <c>\</c> on Windows). It cannot lead outside of this directory: absolute
    /// paths, <c>.</c> and <c>..</c> are rejected.
    /// </param>
    /// <exception cref="ArgumentException">The path is not valid.</exception>
    IFile File(string path);

    /// <summary>Gets a reference to a directory inside this directory.</summary>
    /// <param name="path"><inheritdoc cref="File" path="/param[@name='path']/node()"/></param>
    /// <exception cref="ArgumentException">The path is not valid.</exception>
    IDirectory SubDirectory(string path);

    /// <summary>Gets the path that leads from this directory to an entry of the same filesystem.</summary>
    /// <returns>
    /// A path that can start with <c>..</c>, or <c>.</c> for this directory itself. If the entry is on another root, its
    /// absolute path.
    /// </returns>
    /// <remarks>Only looks at the paths, not at the filesystem.</remarks>
    string GetRelativePath(IFileSystemEntry entry);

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
    /// <remarks><inheritdoc cref="GetFiles(CancellationToken)" path="/remarks/node()"/></remarks>
    IAsyncEnumerable<IDirectory> GetDirectories(CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists everything directly inside this directory. Each item is either an <see cref="IFile"/> or an <see cref="IDirectory"/>.
    /// </summary>
    /// <remarks><inheritdoc cref="GetFiles(CancellationToken)" path="/remarks/node()"/></remarks>
    IAsyncEnumerable<IFileSystemEntry> GetEntries(CancellationToken cancellationToken = default);

    /// <summary>Lists some of the files in this directory and, if asked, in its subdirectories.</summary>
    /// <remarks><inheritdoc cref="GetFiles(CancellationToken)" path="/remarks/node()"/></remarks>
    IAsyncEnumerable<IFile> GetFiles(ListOptions options, CancellationToken cancellationToken = default);

    /// <summary>Lists some of the directories, and symbolic links to directories, in this directory and, if asked, in its subdirectories.</summary>
    /// <remarks><inheritdoc cref="GetFiles(CancellationToken)" path="/remarks/node()"/></remarks>
    IAsyncEnumerable<IDirectory> GetDirectories(ListOptions options, CancellationToken cancellationToken = default);

    /// <summary>Lists some of the entries in this directory and, if asked, in its subdirectories.</summary>
    /// <remarks><inheritdoc cref="GetFiles(CancellationToken)" path="/remarks/node()"/></remarks>
    IAsyncEnumerable<IFileSystemEntry> GetEntries(ListOptions options, CancellationToken cancellationToken = default);

    /// <summary>Lists entries along with their metadata. Faster than getting it for each of them later.</summary>
    /// <param name="options">What to list, or <see langword="null"/> for everything directly inside this directory.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <remarks><inheritdoc cref="GetFiles(CancellationToken)" path="/remarks/node()"/></remarks>
    IAsyncEnumerable<FileSystemEntryWithInfo> GetEntriesWithInfo(
        ListOptions? options = null, CancellationToken cancellationToken = default);
}
