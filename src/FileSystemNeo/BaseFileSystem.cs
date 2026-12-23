using System.Runtime.CompilerServices;
using FileSystemNeo.Abstractions;
using FileSystemNeo.Entries;
using FileSystemNeo.Native;

namespace FileSystemNeo;

/// <summary>What all the implementations have in common.</summary>
/// <remarks>
/// The internal operations are synchronous, because no OS offers asynchronous versions of most of them. The entries use
/// <see cref="Run{T}"/> to call them.
/// </remarks>
public abstract class BaseFileSystem : IFileSystem
{
    private protected BaseFileSystem()
    {
    }

    /// <inheritdoc/>
    public IDirectory Root => new NeoDirectory(this, RootPath);

    /// <inheritdoc/>
    public async IAsyncEnumerable<IDirectory> GetRoots([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (var path in await Run(GetRootPaths, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return new NeoDirectory(this, path);
        }
    }

    /// <inheritdoc/>
    public IDirectory DirectoryFromPath(string path) => new NeoDirectory(this, CheckAndResolve(path));

    /// <inheritdoc/>
    public IFile FileFromPath(string path)
    {
        var resolved = CheckAndResolve(path);
        if (GetParentPath(resolved) is null)
        {
            throw new ArgumentException($"The path is a root, not a file: '{path}'.", nameof(path));
        }

        return new NeoFile(this, resolved);
    }

    /// <summary>Runs a blocking operation on the thread pool, unless the implementation knows better.</summary>
    internal virtual ValueTask<T> Run<T>(Func<T> operation, CancellationToken cancellationToken) =>
        new(Task.Run(operation, cancellationToken));

    /// <inheritdoc cref="Run{T}"/>
    internal Task Run(Action operation, CancellationToken cancellationToken) =>
        Run(
            () =>
            {
                operation();
                return true;
            },
            cancellationToken).AsTask();

    /// <summary>Whether a path means the same file in both filesystems, so that they can move and copy between each other.</summary>
    internal virtual bool HasSameFilesAs(BaseFileSystem other) => ReferenceEquals(this, other);

    private string CheckAndResolve(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (path.Contains('\0'))
        {
            throw new ArgumentException("The path contains a null character.", nameof(path));
        }

        return ResolvePath(path);
    }

    // Paths. Except for ResolvePath, these work on the text only and expect paths that are already resolved.

    internal abstract string RootPath { get; }

    /// <summary>How to tell whether two names in the same directory are the same.</summary>
    internal abstract StringComparer NameComparer { get; }

    /// <summary>Separates the root, if there is one, from the names that follow it. These may include <c>..</c>.</summary>
    internal abstract (string? Root, string[] Names) Split(string path);

    /// <summary>Makes a path absolute and removes everything redundant from it.</summary>
    internal abstract string ResolvePath(string path);

    internal abstract string? GetParentPath(string path);

    internal abstract string GetName(string path);

    internal abstract string Combine(string directory, string name);

    /// <exception cref="ArgumentException">The name cannot be used for a file or directory.</exception>
    internal abstract void ValidateName(string name);

    // Operations

    internal abstract IReadOnlyList<string> GetRootPaths();

    /// <summary>Gets the metadata of an entry, or <see langword="null"/> if it does not exist.</summary>
    internal abstract EntryStat? Stat(string path, bool followLinks);

    internal abstract NativeFile OpenFile(string path, OpenMode mode);

    internal abstract void DeleteFile(string path);

    internal abstract void CopyFile(string source, string destination, bool overwrite, CancellationToken cancellationToken);

    /// <summary>Renames anything, or copies and deletes a file when the destination is on another volume.</summary>
    internal abstract void Move(
        string source, string destination, bool isDirectory, bool overwrite, CancellationToken cancellationToken);

    internal abstract DirectoryReader OpenDirectory(string path);

    internal abstract void DeleteDirectory(string path, bool recursive, CancellationToken cancellationToken);

    /// <summary>Creates a directory and its missing parents. Does nothing if it already exists.</summary>
    internal abstract void CreateDirectory(string path);

    /// <summary>Gets the target of a symbolic link, or <see langword="null"/> if it cannot be determined.</summary>
    /// <returns>A path that is either absolute or relative to the directory of the link, and not necessarily resolved.</returns>
    internal abstract string? ReadLink(string path);

    internal bool IsDirectory(string path) => Stat(path, followLinks: true)?.Kind == EntryKind.Directory;

    internal static FileSystemException NotFound(string path) =>
        new(FileSystemError.NotFound, $"The file or directory does not exist: '{path}'.", path);

    internal static FileSystemException IsADirectory(string path) =>
        new(FileSystemError.IsADirectory, $"Expected a file but found a directory: '{path}'.", path);

    internal static FileSystemException NotADirectory(string path) =>
        new(FileSystemError.NotADirectory, $"Not a directory: '{path}'.", path);

    internal static FileSystemException SameFile(string path) =>
        new(FileSystemError.InUse, $"The source and destination are the same file: '{path}'.", path);

    internal static FileSystemException AlreadyExists(string path) =>
        new(FileSystemError.AlreadyExists, $"There is already something at the destination: '{path}'.", path);

    internal static FileSystemException InUse(string path) =>
        new(FileSystemError.InUse, $"The file is in use: '{path}'.", path);
}
