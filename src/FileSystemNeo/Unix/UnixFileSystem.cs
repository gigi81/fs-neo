using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;
using FileSystemNeo.Abstractions;
using FileSystemNeo.Native;
using FileSystemNeo.Unix;

namespace FileSystemNeo;

/// <summary>What Linux and macOS have in common, which is almost everything except the ABI.</summary>
public abstract class UnixFileSystem : OsFileSystem
{
    // Restricted further by the umask of the process.
    private const uint DefaultFileMode = 0x1B6; // 0666
    private const uint DefaultDirectoryMode = 0x1FF; // 0777

    private const int CopyBufferSize = 256 * 1024;

    private readonly UnixConstants _constants;

    private protected UnixFileSystem(UnixConstants constants) => _constants = constants;

    // Platform-specific calls. They set the last P/Invoke error, unless stated otherwise.

    private protected abstract int Open(string path, int flags, uint mode);

    /// <summary>Opens a subdirectory relative to an open directory.</summary>
    /// <param name="directory">The open directory.</param>
    /// <param name="name">The name, null-terminated.</param>
    /// <param name="flags">The flags for <c>openat</c>.</param>
    private protected abstract int OpenAt(int directory, ReadOnlySpan<byte> name, int flags);

    /// <param name="stat">The result.</param>
    /// <param name="path">The path, or <see langword="null"/> to use <paramref name="handle"/>.</param>
    /// <param name="handle">An open file.</param>
    /// <param name="followLinks">Whether to follow a link at the end of the path.</param>
    private protected abstract bool TryStat(out UnixStat stat, string? path, DescriptorHandle? handle, bool followLinks);

    /// <summary>Takes ownership of the descriptor, if successful.</summary>
    private protected abstract nint OpenDirectoryStream(int fd);

    /// <summary>Reads the next entry. At the end, returns <see langword="false"/> with a last error of zero.</summary>
    private protected abstract bool TryReadDirectory(DirectoryHandle directory, out RawDirectoryEntry entry);

    /// <summary>Renames atomically without ever replacing the destination.</summary>
    /// <returns>Zero or the error code.</returns>
    private protected abstract int RenameNoReplace(string source, string destination);

    /// <summary>Reserves space for an open file without changing its length.</summary>
    /// <returns>Zero or the error code.</returns>
    private protected abstract int Preallocate(DescriptorHandle handle, long size);

    /// <summary>Has the OS copy as much as it can of the content of a file, from the beginning, to an empty one.</summary>
    /// <returns>How many bytes were copied. Can be less than there are, even zero, for any reason.</returns>
    private protected virtual long CopyInsideOS(
        DescriptorHandle source, DescriptorHandle destination, Action<long>? progress, CancellationToken cancellationToken) => 0;

    /// <summary>Waits until a file is on the disk.</summary>
    internal virtual int Synchronize(DescriptorHandle handle) => Libc.Synchronize(handle);

    internal bool IsNotSupported(int error) => error == _constants.ENOTSUP || error == _constants.ENOSYS;

    /// <summary>Whether a shared lock is harmless on the filesystem of an open file.</summary>
    private protected virtual bool CanLockShared(DescriptorHandle handle, bool canRead) => true;

    // Paths

    internal override string RootPath => UnixPath.Root;

    internal override string TempPath =>
        ResolvePath(Environment.GetEnvironmentVariable("TMPDIR") is { Length: > 0 } configured ? configured : "/tmp");

    internal override string Separators => UnixPath.Separators;

    internal override string ResolvePath(string path) => UnixPath.Resolve(path, GetCurrentDirectory);

    internal override (string? Root, string[] Names) Split(string path) => UnixPath.Split(path);

    internal override string? GetParentPath(string path) => UnixPath.GetParent(path);

    internal override string GetName(string path) => UnixPath.GetName(path);

    internal override string Combine(string directory, string name) => UnixPath.Combine(directory, name);

    internal override void ValidateName(string name) => UnixPath.ValidateName(name);

    private string GetCurrentDirectory()
    {
        const int ERANGE = 34;
        for (var size = 1024; ; size *= 2)
        {
            var buffer = new byte[size];
            if (Libc.GetCurrentDirectory(buffer, (nuint)size) != 0)
            {
                return Encoding.UTF8.GetString(buffer, 0, Array.IndexOf(buffer, (byte)0));
            }

            var error = Marshal.GetLastPInvokeError();
            if (error != ERANGE)
            {
                throw NativeError(error, ".");
            }
        }
    }

    // Operations

    internal override IReadOnlyList<string> GetRootPaths() => [UnixPath.Root];

    internal override EntryStat? Stat(string path, bool followLinks) => StatPath(path, followLinks)?.ToEntryStat();

    internal override string? ReadLink(string path)
    {
        for (var size = 1024; ; size *= 2)
        {
            var buffer = new byte[size];
            var length = Libc.ReadLink(path, buffer, (nuint)size);
            if (length < 0)
            {
                return null;
            }

            // Nothing tells whether it was truncated.
            if (length < size)
            {
                return Encoding.UTF8.GetString(buffer, 0, (int)length);
            }
        }
    }

    internal UnixStat StatOpenFile(DescriptorHandle handle, string path) =>
        TryStat(out var stat, null, handle, followLinks: true) ? stat : throw LastError(path);

    internal override bool HasPermissions => true;

    internal override void SetTimes(string path, DateTimeOffset? modified, DateTimeOffset? accessed, DateTimeOffset? created)
    {
        if (created is not null)
        {
            throw NotSupported(path, "changing the creation time");
        }

        Span<long> times = stackalloc long[4];
        (times[0], times[1]) = accessed is { } a ? UnixStat.FromTime(a) : (0, _constants.KeepTime);
        (times[2], times[3]) = modified is { } m ? UnixStat.FromTime(m) : (0, _constants.KeepTime);
        if (Libc.SetTimes(_constants.CurrentDirectory, path, times, 0) != 0)
        {
            throw LastError(path);
        }
    }

    internal override void SetPermissions(string path, UnixPermissions permissions)
    {
        if (Libc.SetMode(path, (uint)permissions) != 0)
        {
            throw LastError(path);
        }
    }

    internal override void CreateSymbolicLink(string path, string target, bool isDirectory)
    {
        if (Libc.CreateSymbolicLink(target, path) != 0)
        {
            throw LastError(path);
        }
    }

    internal override NativeFile OpenFile(string path, FileOpenOptions options)
    {
        var flags = options.Access switch
        {
            FileOpenAccess.Read => UnixConstants.ReadOnly,
            FileOpenAccess.Write => UnixConstants.WriteOnly,
            _ => UnixConstants.ReadWrite,
        };
        flags |= options.Mode switch
        {
            FileOpenMode.OpenOrCreate or FileOpenMode.Create => _constants.Create,
            FileOpenMode.CreateNew => _constants.Create | _constants.Exclusive,
            FileOpenMode.Append => _constants.Create | _constants.Append,
            _ => 0,
        };
        var file = OpenFile(
            path, flags, (uint?)options.CreatePermissions ?? DefaultFileMode, exclusive: options.Sharing == FileSharing.None, out _);
        try
        {
            // Not done while opening, because at that point somebody else may have the file locked.
            if (options.Mode is FileOpenMode.Create or FileOpenMode.Truncate && file.CanSeek)
            {
                file.SetLength(0);
            }

            // This is only an optimization, so the only errors that matter are those that announce a lack of space.
            if (options.PreallocationSize > 0 && file.CanSeek
                && Preallocate(file.Handle, options.PreallocationSize) is var error
                && (error is Errno.ENOSPC or Errno.EFBIG || error == _constants.EDQUOT))
            {
                if (options.Mode == FileOpenMode.CreateNew)
                {
                    Libc.Unlink(path);
                }

                throw NativeError(error, path);
            }

            return file;
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    internal override void DeleteFile(string path)
    {
        if (Libc.Unlink(path) != 0)
        {
            var error = Marshal.GetLastPInvokeError();
            if (error == Errno.ENOENT && (GetParentPath(path) is not { } parent || IsDirectory(parent)))
            {
                return;
            }

            // POSIX, and macOS with it, reports an attempt to unlink a directory as a lack of permission.
            throw error == Errno.EPERM && StatPath(path, followLinks: false)?.Kind == EntryKind.Directory
                ? IsADirectory(path)
                : NativeError(error, path);
        }
    }

    internal override void CopyFile(
        string source, string destination, bool overwrite, bool flush, Action<long>? progress, CancellationToken cancellationToken)
    {
        using var input = OpenFile(source, UnixConstants.ReadOnly, 0, exclusive: false, out var sourceStat);

        // Always try to create the file first, in order to know whether it is ours to delete if something goes wrong.
        UnixFile output;
        var created = true;
        try
        {
            output = OpenFile(
                destination,
                UnixConstants.WriteOnly | _constants.Create | _constants.Exclusive,
                sourceStat.Permissions,
                exclusive: true,
                out _);
        }
        catch (FileSystemException e) when (overwrite && e.Error == FileSystemError.AlreadyExists)
        {
            created = false;

            // What exists may be a link to a file that does not.
            output = OpenFile(
                destination,
                UnixConstants.WriteOnly | _constants.Create,
                sourceStat.Permissions,
                exclusive: true,
                out var destinationStat);
            if (destinationStat.Device == sourceStat.Device && destinationStat.Inode == sourceStat.Inode)
            {
                output.Dispose();
                throw SameFile(destination);
            }
        }

        try
        {
            using (output)
            {
                if (!created && output.CanSeek)
                {
                    output.SetLength(0);
                }

                CopyContent(input, output, progress, cancellationToken);
                if (output.CanSeek)
                {
                    CopyMetadata(sourceStat, output);
                }

                if (flush)
                {
                    output.FlushToDisk();
                }
            }
        }
        catch when (created)
        {
            Libc.Unlink(destination);
            throw;
        }
    }

    internal override void Move(string source, string destination, bool isDirectory, bool overwrite)
    {
        var error = overwrite
            ? Check(Libc.Rename(source, destination))
            : RenameNoReplace(source, destination);

        if (!overwrite && (error == Errno.EINVAL || error == _constants.ENOTSUP || error == _constants.ENOSYS))
        {
            // Not supported by this filesystem, or a genuinely invalid request that is going to fail again.
            error = isDirectory ? RenameDirectoryNoReplace(source, destination) : RenameFileNoReplace(source, destination);
        }

        if (error == 0)
        {
            return;
        }

        if (error == _constants.ENOTEMPTY && !isDirectory)
        {
            // What Linux returns if the destination is a directory that contains the source.
            throw IsADirectory(destination);
        }

        throw NativeError(error, MapError(error) is FileSystemError.NotFound or FileSystemError.DifferentVolume ? source : destination);
    }

    internal override void FlushDirectory(string path)
    {
        var fd = Open(path, UnixConstants.ReadOnly | _constants.Directory | _constants.CloseOnExec, 0);
        if (fd != -1)
        {
            // Not every filesystem allows it, and those that do not have no need for it or nothing better to offer.
            using var handle = new DescriptorHandle(fd);
            _ = Synchronize(handle);
        }
    }

    internal override DirectoryReader OpenDirectory(string path)
    {
        var fd = Open(path, UnixConstants.ReadOnly | _constants.Directory | _constants.CloseOnExec, 0);
        return new UnixDirectoryReader(this, ToDirectoryHandle(fd, path), path);
    }

    internal override void DeleteDirectory(string path, bool recursive, CancellationToken cancellationToken)
    {
        if (StatPath(path, followLinks: false)?.Kind == EntryKind.Link)
        {
            // Delete the link, but only if it is a link to a directory.
            if (StatPath(path, followLinks: true) is not { } target)
            {
                throw NotFound(path);
            }

            if (target.Kind != EntryKind.Directory)
            {
                throw NotADirectory(path);
            }

            DeleteFile(path);
            return;
        }

        if (recursive)
        {
            var fd = Open(
                path, UnixConstants.ReadOnly | _constants.Directory | _constants.NoFollow | _constants.CloseOnExec, 0);
            DeleteContent(fd, path, cancellationToken);
        }

        if (Libc.RemoveDirectory(path) != 0)
        {
            throw LastError(path);
        }
    }

    private protected override int MakeDirectory(string path, UnixPermissions? permissions) =>
        Check(Libc.MakeDirectory(path, (uint?)permissions ?? DefaultDirectoryMode));

    private protected override FileSystemError MapError(int nativeError) => nativeError switch
    {
        Errno.ENOENT => FileSystemError.NotFound,
        Errno.EEXIST => FileSystemError.AlreadyExists,
        Errno.EACCES or Errno.EPERM => FileSystemError.AccessDenied,
        Errno.ENOTDIR => FileSystemError.NotADirectory,
        Errno.EISDIR => FileSystemError.IsADirectory,
        Errno.ETXTBSY => FileSystemError.InUse,
        _ when nativeError == _constants.EWOULDBLOCK => FileSystemError.InUse,
        Errno.ENOSPC or Errno.EFBIG => FileSystemError.NoSpace,
        Errno.EROFS => FileSystemError.ReadOnly,
        Errno.EXDEV => FileSystemError.DifferentVolume,
        _ when nativeError == _constants.ENOTEMPTY => FileSystemError.DirectoryNotEmpty,
        _ when nativeError == _constants.EDQUOT => FileSystemError.NoSpace,
        _ when nativeError == _constants.ENAMETOOLONG || nativeError == _constants.ELOOP => FileSystemError.InvalidPath,
        _ when nativeError == _constants.ENOTSUP || nativeError == _constants.ENOSYS => FileSystemError.NotSupported,
        _ => FileSystemError.Unknown,
    };

    internal bool ReadNextEntry(DirectoryHandle directory, string path, out RawDirectoryEntry entry)
    {
        if (TryReadDirectory(directory, out entry))
        {
            return true;
        }

        return Marshal.GetLastPInvokeError() is var error and not 0 ? throw NativeError(error, path) : false;
    }

    private UnixStat? StatPath(string path, bool followLinks)
    {
        if (TryStat(out var stat, path, null, followLinks))
        {
            return stat;
        }

        var error = Marshal.GetLastPInvokeError();

        // EBADF is for the entries of /dev/fd, which disappear when the descriptor is closed.
        return error is Errno.ENOENT or Errno.ENOTDIR or Errno.EBADF || error == _constants.ELOOP ? null : throw NativeError(error, path);
    }

    /// <param name="path">The path.</param>
    /// <param name="flags">The flags for <c>open</c>.</param>
    /// <param name="mode">The permissions, if the file gets created.</param>
    /// <param name="exclusive">Whether to prevent everybody else from opening the file, or just those who ask for this.</param>
    /// <param name="stat">The metadata of the file.</param>
    private UnixFile OpenFile(string path, int flags, uint mode, bool exclusive, out UnixStat stat)
    {
        int fd;
        while ((fd = Open(path, flags | _constants.CloseOnExec, mode)) == -1)
        {
            var error = Marshal.GetLastPInvokeError();
            if (error != Errno.EINTR)
            {
                throw NativeError(error, path);
            }
        }

        var handle = new DescriptorHandle(fd);
        try
        {
            stat = StatOpenFile(handle, path);

            // Directories can be opened for reading, but then reading them fails.
            if (stat.Kind == EntryKind.Directory)
            {
                throw IsADirectory(path);
            }

            if (stat.Kind == EntryKind.File && (exclusive || CanLockShared(handle, canRead: (flags & UnixConstants.WriteOnly) == 0)))
            {
                // Some filesystems do not support locks: like .NET does, only care about conflicts.
                if (!handle.TryLock(exclusive) && Marshal.GetLastPInvokeError() == _constants.EWOULDBLOCK)
                {
                    throw NativeError(_constants.EWOULDBLOCK, path);
                }
            }

            return new UnixFile(this, handle, path, stat.Kind == EntryKind.File, (flags & _constants.Append) != 0);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    private static void CopyMetadata(UnixStat source, UnixFile destination)
    {
        Span<long> times = stackalloc long[4];
        (times[0], times[1]) = UnixStat.FromTime(source.Accessed);
        (times[2], times[3]) = UnixStat.FromTime(source.Modified);

        // Not all filesystems support these, and the copy is good anyway.
        _ = Libc.SetMode(destination.Handle, source.Permissions);
        _ = Libc.SetTimes(destination.Handle, times);
    }

    private void CopyContent(UnixFile input, UnixFile output, Action<long>? progress, CancellationToken cancellationToken)
    {
        // Whatever the reason why the OS stops, what is left (usually nothing) is copied here, or fails with the right error.
        var offset = input.CanSeek && output.CanSeek ? CopyInsideOS(input.Handle, output.Handle, progress, cancellationToken) : 0;
        var buffer = ArrayPool<byte>.Shared.Rent(CopyBufferSize);
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var count = input.Read(buffer, offset);
                if (count == 0)
                {
                    return;
                }

                output.Write(buffer.AsSpan(0, count), offset);
                offset += count;
                progress?.Invoke(offset);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// Reserves the destination with an empty file, which fails if there is one already, and then replaces that.
    /// Unlike creating a hard link, this works on any filesystem.
    /// </summary>
    private int RenameFileNoReplace(string source, string destination)
    {
        var fd = Open(
            destination,
            UnixConstants.WriteOnly | _constants.Create | _constants.Exclusive | _constants.CloseOnExec,
            DefaultFileMode);
        if (fd == -1)
        {
            return Marshal.GetLastPInvokeError();
        }

        _ = Libc.Close(fd);
        var error = Check(Libc.Rename(source, destination));
        if (error != 0)
        {
            _ = Libc.Unlink(destination);
        }

        return error;
    }

    private int RenameDirectoryNoReplace(string source, string destination) =>

        // If something appears between the two calls, only an empty directory can be replaced: no data can be lost.
        StatPath(destination, followLinks: false) is null ? Check(Libc.Rename(source, destination)) : Errno.EEXIST;

    /// <summary>
    /// Deletes everything inside an open directory, which gets closed. It only works with names relative to open
    /// directories so that nobody can make it leave the tree by replacing a directory with a link while it runs.
    /// </summary>
    private void DeleteContent(int fd, string path, CancellationToken cancellationToken)
    {
        using var directory = ToDirectoryHandle(fd, path);

        // Deleting while enumerating can make some filesystems skip entries.
        var children = new List<(byte[] Name, bool MayBeDirectory)>();
        while (ReadNextEntry(directory, path, out var entry))
        {
            if (!entry.IsDotOrDotDot)
            {
                var terminated = new byte[entry.Name.Length + 1];
                entry.Name.CopyTo(terminated);
                children.Add((terminated, entry.Type is RawDirectoryEntry.Directory or RawDirectoryEntry.Unknown));
            }
        }

        foreach (var (name, mayBeDirectory) in children)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var childPath = UnixPath.Combine(path, Encoding.UTF8.GetString(name.AsSpan(..^1)));
            var removeFlags = 0;
            if (mayBeDirectory)
            {
                var child = OpenAt(
                    fd,
                    name,
                    UnixConstants.ReadOnly | _constants.Directory | _constants.NoFollow | _constants.CloseOnExec);
                if (child != -1)
                {
                    DeleteContent(child, childPath, cancellationToken);
                    removeFlags = _constants.RemoveDirectory;
                }
                else if (Marshal.GetLastPInvokeError() is var error
                    && error != Errno.ENOTDIR && error != Errno.ENOENT && error != _constants.ELOOP)
                {
                    throw NativeError(error, childPath);
                }
            }

            if (Libc.UnlinkAt(fd, name, removeFlags) != 0 && Marshal.GetLastPInvokeError() != Errno.ENOENT)
            {
                throw LastError(childPath);
            }
        }
    }

    private DirectoryHandle ToDirectoryHandle(int fd, string path)
    {
        if (fd == -1)
        {
            throw LastError(path);
        }

        var stream = OpenDirectoryStream(fd);
        if (stream == 0)
        {
            var error = LastError(path);
            Libc.Close(fd);
            throw error;
        }

        return new DirectoryHandle(stream);
    }

    private FileSystemException LastError(string path) => NativeError(Marshal.GetLastPInvokeError(), path);

    private protected static int Check(int result) => result == 0 ? 0 : Marshal.GetLastPInvokeError();
}
