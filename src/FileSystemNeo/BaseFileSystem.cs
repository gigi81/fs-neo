using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using FileSystemNeo.Abstractions;
using FileSystemNeo.Entries;
using FileSystemNeo.Native;

namespace FileSystemNeo;

/// <summary>What all the implementations have in common.</summary>
/// <remarks>
/// The internal operations are synchronous, because no OS offers asynchronous versions of most of them. The entries use
/// <see cref="Run{TState, TResult}"/> to call them.
/// </remarks>
public abstract class BaseFileSystem : IFileSystem
{
    private const UnixPermissions AllWrite =
        UnixPermissions.UserWrite | UnixPermissions.GroupWrite | UnixPermissions.OtherWrite;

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

    /// <inheritdoc/>
    public IDirectory TempDirectory => new NeoDirectory(this, TempPath);

    /// <inheritdoc/>
    public Task<ITempFile> CreateTempFile(string? prefix = null, CancellationToken cancellationToken = default)
    {
        var options = new FileOpenOptions
        {
            Mode = FileOpenMode.CreateNew,
            Access = FileOpenAccess.Write,
            CreatePermissions = UnixPermissions.UserRead | UnixPermissions.UserWrite,
        };
        return CreateTemp<ITempFile>(
            prefix,
            path =>
            {
                OpenFile(path, options).Dispose();
                return new NeoTempFile(this, path);
            },
            cancellationToken);
    }

    /// <inheritdoc/>
    public Task<ITempDirectory> CreateTempDirectory(string? prefix = null, CancellationToken cancellationToken = default) =>
        CreateTemp<ITempDirectory>(
            prefix,
            path =>
            {
                CreateNewDirectory(
                    path, UnixPermissions.UserRead | UnixPermissions.UserWrite | UnixPermissions.UserExecute);
                return new NeoTempDirectory(this, path);
            },
            cancellationToken);

    private Task<T> CreateTemp<T>(string? prefix, Func<string, T> create, CancellationToken cancellationToken)
    {
        ValidateName(prefix + "x");
        return Run(
            () =>
            {
                var directory = TempPath;
                PrepareTempDirectory();
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var name = prefix + RandomNumberGenerator.GetString("abcdefghijklmnopqrstuvwxyz0123456789", 12);
                    try
                    {
                        return create(Combine(directory, name));
                    }
                    catch (FileSystemException e) when (e.Error == FileSystemError.AlreadyExists)
                    {
                        // Somebody else is already using this name.
                    }
                }
            },
            cancellationToken).AsTask();
    }

    /// <summary>Runs a blocking operation on the thread pool, unless the implementation knows better.</summary>
    /// <remarks>Pass a static function, and what it needs as the state, to allocate nothing.</remarks>
    internal virtual ValueTask<TResult> Run<TState, TResult>(
        TState state, Func<TState, TResult> operation, CancellationToken cancellationToken) =>
        ReusableCall<TState, TResult>.Start(state, operation, cancellationToken);

    /// <inheritdoc cref="Run{TState, TResult}"/>
    internal ValueTask<T> Run<T>(Func<T> operation, CancellationToken cancellationToken) =>
        Run(operation, static operation => operation(), cancellationToken);

    /// <inheritdoc cref="Run{TState, TResult}"/>
    internal Task Run(Action operation, CancellationToken cancellationToken) =>
        Run(
            operation,
            static operation =>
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

    internal abstract string TempPath { get; }

    /// <summary>The characters that separate the names in a path. The first is the preferred one.</summary>
    internal abstract string Separators { get; }

    /// <summary>How to tell whether two names in the same directory are the same.</summary>
    internal abstract StringComparer NameComparer { get; }

    /// <summary>
    /// Separates the root, if there is one, from the names that follow it. These may include <c>..</c>. An empty root
    /// stands for the one of whatever the path is relative to: Windows has such paths.
    /// </summary>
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

    /// <param name="path">The path.</param>
    /// <param name="options">The options, already validated. The buffer is not a concern of this method.</param>
    internal abstract NativeFile OpenFile(string path, FileOpenOptions options);

    internal abstract void DeleteFile(string path);

    /// <param name="source">The path of the source, which can be a link to it.</param>
    /// <param name="destination">The path of the destination.</param>
    /// <param name="overwrite">Whether to write over an existing file.</param>
    /// <param name="flush">Whether to wait until the content is on the disk.</param>
    /// <param name="progress">Called now and then, if at all, with the number of bytes copied so far.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    internal abstract void CopyFile(
        string source, string destination, bool overwrite, bool flush, Action<long>? progress, CancellationToken cancellationToken);

    /// <summary>Renames anything, or fails with <see cref="FileSystemError.DifferentVolume"/>.</summary>
    internal abstract void Move(string source, string destination, bool isDirectory, bool overwrite);

    /// <summary>Tries to wait until the names in a directory are on the disk.</summary>
    internal virtual void FlushDirectory(string path)
    {
    }

    internal abstract DirectoryReader OpenDirectory(string path);

    internal abstract void DeleteDirectory(string path, bool recursive, CancellationToken cancellationToken);

    /// <summary>Creates a directory and its missing parents. Does nothing if it already exists.</summary>
    internal abstract void CreateDirectory(string path);

    /// <summary>Creates a directory, or fails if there is already something.</summary>
    /// <param name="path">The path.</param>
    /// <param name="permissions">The permissions, if the filesystem has them, or <see langword="null"/> for the usual ones.</param>
    internal abstract void CreateNewDirectory(string path, UnixPermissions? permissions);

    /// <summary>Makes sure that the directory for temporary files exists, where nobody else is supposed to do it.</summary>
    internal virtual void PrepareTempDirectory()
    {
    }

    // The next three follow links. A time that is null does not change.

    internal abstract void SetTimes(string path, DateTimeOffset? modified, DateTimeOffset? accessed, DateTimeOffset? created);

    internal abstract void SetPermissions(string path, UnixPermissions permissions);

    /// <summary>Changes those of the <see cref="StoredAttributes"/>. The others are never passed.</summary>
    internal abstract void SetAttributes(string path, FileSystemAttributes attributes);

    /// <summary>The attributes that the filesystem is able to store as such.</summary>
    internal abstract FileSystemAttributes StoredAttributes { get; }

    internal abstract bool HasPermissions { get; }

    /// <summary>Creates a symbolic link, or fails if there is already something.</summary>
    internal abstract void CreateSymbolicLink(string path, string target, bool isDirectory);

    /// <summary>Gets the target of a symbolic link, or <see langword="null"/> if it cannot be determined.</summary>
    /// <returns>A path that is either absolute or relative to the directory of the link, and not necessarily resolved.</returns>
    internal abstract string? ReadLink(string path);

    /// <summary>Gets the metadata of an entry, following links, or <see langword="null"/> if it does not exist.</summary>
    /// <param name="path">The path.</param>
    /// <param name="orLink">Whether to describe the link itself when its target cannot be reached.</param>
    internal FileSystemEntryInfo? GetInfo(string path, bool orLink = false)
    {
        var stat = Stat(path, followLinks: false);
        var isLink = stat?.Kind == EntryKind.Link;
        if (isLink)
        {
            try
            {
                stat = Stat(path, followLinks: true) ?? (orLink ? stat : null);
            }
            catch (FileSystemException) when (orLink)
            {
            }
        }

        if (stat is not { } found)
        {
            return null;
        }

        var attributes = found.Attributes;
        if (HasPermissions)
        {
            attributes |= HasHiddenName(path) ? FileSystemAttributes.Hidden : 0;
            attributes |= (found.Permissions & AllWrite) == 0 ? FileSystemAttributes.ReadOnly : 0;
        }

        return new FileSystemEntryInfo
        {
            Type = found.Kind switch
            {
                EntryKind.File => FileSystemEntryType.File,
                EntryKind.Directory => FileSystemEntryType.Directory,
                _ => FileSystemEntryType.Other,
            },
            IsSymbolicLink = isLink,
            Size = found.Size,
            LastModified = found.Modified,
            LastAccessed = found.Accessed,
            Created = found.Created,
            Attributes = attributes,
            Permissions = found.Permissions,
            UserId = found.UserId,
            GroupId = found.GroupId,
            LinkCount = found.LinkCount,
            Id = found.Id,
        };
    }

    /// <summary>Changes the attributes, translating them to whatever the filesystem has.</summary>
    internal void ChangeAttributes(string path, FileSystemAttributes attributes)
    {
        var supported = StoredAttributes;
        if (HasPermissions)
        {
            supported |= FileSystemAttributes.ReadOnly | (HasHiddenName(path) ? FileSystemAttributes.Hidden : 0);
        }

        if ((attributes & ~supported) is var unsupported and not 0)
        {
            throw NotSupported(path, $"the attributes {unsupported}");
        }

        if (HasPermissions)
        {
            var current = (Stat(path, followLinks: true) ?? throw NotFound(path)).Permissions ?? 0;
            var permissions = attributes.HasFlag(FileSystemAttributes.ReadOnly) ? current & ~AllWrite
                : (current & AllWrite) == 0 ? current | UnixPermissions.UserWrite
                : current;
            if (permissions != current)
            {
                SetPermissions(path, permissions);
            }

            if (HasHiddenName(path))
            {
                attributes &= ~FileSystemAttributes.Hidden;
            }
        }

        if (StoredAttributes != 0)
        {
            SetAttributes(path, attributes & StoredAttributes);
        }
    }

    private bool HasHiddenName(string path) => GetName(path).StartsWith('.');

    internal bool IsDirectory(string path) => Stat(path, followLinks: true)?.Kind == EntryKind.Directory;

    /// <summary>Whether a path, that may not exist, is a directory or is inside it. Sees through links.</summary>
    internal bool Contains(string directory, string path)
    {
        var id = Stat(directory, followLinks: true)?.Id;
        for (string? current = path; current is not null; current = GetParentPath(current))
        {
            if (current == directory || (id is not null && Stat(current, followLinks: true)?.Id == id))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Deletes a file that was copied elsewhere, even if the OS protects it from changes.</summary>
    internal void DeleteMovedFile(string path)
    {
        try
        {
            DeleteFile(path);
        }
        catch (FileSystemException e) when (e.Error == FileSystemError.AccessDenied
            && Stat(path, followLinks: false) is { Kind: EntryKind.File } stat
            && stat.Attributes.HasFlag(FileSystemAttributes.ReadOnly))
        {
            // Only on Windows, which is happy to rename it.
            SetAttributes(path, stat.Attributes & ~FileSystemAttributes.ReadOnly);
            DeleteFile(path);
        }
    }

    /// <summary>The name of something that is not finished yet, short enough for any filesystem.</summary>
    internal static string CreateTemporaryName() => $".{Guid.NewGuid():N}.tmp";

    internal static FileSystemException InsideItself(string path) =>
        new(FileSystemError.InsideItself, $"The destination is inside the directory itself: '{path}'.", path);

    internal static FileSystemException DifferentVolume(string path) =>
        new(FileSystemError.DifferentVolume, $"The destination is on a different volume or filesystem: '{path}'.", path);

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

    internal static FileSystemException NotSupported(string path, string what) =>
        new(FileSystemError.NotSupported, $"The filesystem does not support {what}: '{path}'.", path);

    internal static FileSystemException InUse(string path) =>
        new(FileSystemError.InUse, $"The file is in use: '{path}'.", path);
}
