namespace FileSystemNeo.Abstractions;

/// <summary>Entry point to a filesystem.</summary>
/// <remarks>
/// <para>
/// <see cref="IFile"/> and <see cref="IDirectory"/> are lightweight references to a path: obtaining one does not
/// touch the filesystem and does not imply that the entry exists.
/// </para>
/// <para>
/// Conventions used by every member of this API:
/// </para>
/// <list type="bullet">
/// <item>Queries that an implementation may be able to answer synchronously (from memory or a cache) return
/// <see cref="ValueTask{TResult}"/>. As always, such a value must be awaited once and only once.</item>
/// <item>Operations that inherently perform I/O return <see cref="Task"/>.</item>
/// <item>Sequences return <see cref="IAsyncEnumerable{T}"/> directly; no work is done until they are enumerated.</item>
/// <item>Failures reported by the filesystem are thrown as <see cref="FileSystemException"/>.</item>
/// <item>Methods check their arguments at once, and throw <see cref="ArgumentException"/> without touching the filesystem.</item>
/// <item>Cancellation is cooperative. An operation the OS has already completed is not undone, and one that is a single call of the
/// OS can only be cancelled before it starts.</item>
/// <item>Everything can be called from many threads at the same time, except for streams.</item>
/// <item>Checking and then acting is never safe, as others can change things in between: rather than calling
/// <see cref="IFileSystemEntry.Exists"/> first, do it and handle the failure.</item>
/// </list>
/// </remarks>
public interface IFileSystem
{
    /// <summary>The main root: <c>/</c> on Unix, the root of the system drive on Windows.</summary>
    IDirectory Root { get; }

    /// <summary>All the roots: just <c>/</c> on Unix, one for each drive on Windows.</summary>
    IAsyncEnumerable<IDirectory> GetRoots(CancellationToken cancellationToken = default);

    /// <summary>Gets a reference to the directory at <paramref name="path"/>.</summary>
    /// <param name="path">
    /// An absolute path, or one relative to the current directory of the process. It is made absolute immediately, and
    /// <c>.</c> and <c>..</c> are resolved textually, without looking at symbolic links.
    /// </param>
    /// <exception cref="ArgumentException">The path is not valid.</exception>
    IDirectory DirectoryFromPath(string path);

    /// <summary>Gets a reference to the file at <paramref name="path"/>.</summary>
    /// <param name="path"><inheritdoc cref="DirectoryFromPath" path="/param[@name='path']/node()"/></param>
    /// <exception cref="ArgumentException">The path is not valid, or is a root.</exception>
    IFile FileFromPath(string path);

    /// <summary>The directory for temporary files, as configured in the OS.</summary>
    IDirectory TempDirectory { get; }

    /// <summary>Creates an empty file in <see cref="TempDirectory"/>, with a name that is not in use.</summary>
    /// <param name="prefix">What the name starts with, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The file. Dispose it to delete it.</returns>
    /// <remarks>On Unix, only the current user can access it.</remarks>
    /// <exception cref="ArgumentException">The prefix cannot be part of a name.</exception>
    Task<ITempFile> CreateTempFile(string? prefix = null, CancellationToken cancellationToken = default);

    /// <summary>Creates an empty directory in <see cref="TempDirectory"/>, with a name that is not in use.</summary>
    /// <param name="prefix">What the name starts with, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The directory. Dispose it to delete it with all its content.</returns>
    /// <remarks>On Unix, only the current user can access it.</remarks>
    /// <exception cref="ArgumentException">The prefix cannot be part of a name.</exception>
    Task<ITempDirectory> CreateTempDirectory(string? prefix = null, CancellationToken cancellationToken = default);
}
