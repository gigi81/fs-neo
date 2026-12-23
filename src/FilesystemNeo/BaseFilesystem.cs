using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using FilesystemNeo.Abstractions;
using FilesystemNeo.Entries;
using FilesystemNeo.Native;

namespace FilesystemNeo;

/// <summary>What the implementations for the different platforms have in common.</summary>
/// <remarks>
/// The internal members are blocking calls into the OS. The entries take care of running them on the thread pool, since
/// no OS offers asynchronous versions of them.
/// </remarks>
public abstract class BaseFilesystem : IFileSystem
{
    private protected BaseFilesystem()
    {
    }

    /// <inheritdoc/>
    public IDirectory Root => new NeoDirectory(this, RootPath);

    /// <inheritdoc/>
    public async IAsyncEnumerable<IDirectory> GetRoots([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (var path in await Task.Run(GetRootPaths, cancellationToken).ConfigureAwait(false))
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

    /// <summary>Creates a single directory.</summary>
    /// <returns>Zero or the native error code.</returns>
    private protected abstract int MakeDirectory(string path);

    private protected abstract FileSystemError MapError(int nativeError);

    internal bool IsDirectory(string path) => Stat(path, followLinks: true)?.Kind == EntryKind.Directory;

    internal void CreateDirectory(string path)
    {
        var error = MakeDirectory(path);
        if (error == 0)
        {
            return;
        }

        if (MapError(error) == FileSystemError.NotFound && GetParentPath(path) is { } parent)
        {
            CreateDirectory(parent);
            error = MakeDirectory(path);
            if (error == 0)
            {
                return;
            }
        }

        // Rather than relying on the error code: an existing directory can also be reported as read-only, for example.
        if (!IsDirectory(path))
        {
            throw NativeError(error, path);
        }
    }

    internal FileSystemException NativeError(int nativeError, string path) =>
        new(MapError(nativeError), $"{Marshal.GetPInvokeErrorMessage(nativeError)}: '{path}'.", path, nativeError);

    internal static FileSystemException NotFound(string path) =>
        new(FileSystemError.NotFound, $"The file or directory does not exist: '{path}'.", path);

    internal static FileSystemException IsADirectory(string path) =>
        new(FileSystemError.IsADirectory, $"Expected a file but found a directory: '{path}'.", path);

    internal static FileSystemException NotADirectory(string path) =>
        new(FileSystemError.NotADirectory, $"Not a directory: '{path}'.", path);

    internal static FileSystemException SameFile(string path) =>
        new(FileSystemError.InUse, $"The source and destination are the same file: '{path}'.", path);
}
