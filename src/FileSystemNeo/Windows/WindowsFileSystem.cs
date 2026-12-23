using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using FileSystemNeo.Abstractions;
using FileSystemNeo.Native;
using FileSystemNeo.Windows;

namespace FileSystemNeo;

/// <summary>The filesystem of Windows.</summary>
[SupportedOSPlatform("windows")]
public sealed unsafe class WindowsFileSystem : OsFileSystem
{
    /// <summary>Creates the filesystem.</summary>
    /// <exception cref="PlatformNotSupportedException">The process is not running on Windows.</exception>
    public WindowsFileSystem()
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException();
        }
    }

    // Paths

    internal override string RootPath
    {
        get
        {
            const int MaxPath = 260;
            var buffer = stackalloc char[MaxPath];
            var length = Kernel32.GetSystemWindowsDirectory(buffer, MaxPath);
            return length >= 3 ? new string(buffer, 0, 3) : throw LastError("Windows");
        }
    }

    internal override string ResolvePath(string path)
    {
        var buffer = new char[260];
        while (true)
        {
            fixed (char* pointer = buffer)
            {
                var length = Kernel32.GetFullPathName(path, (uint)buffer.Length, pointer, null);
                if (length == 0)
                {
                    throw LastError(path);
                }

                if (length < buffer.Length)
                {
                    return WindowsPath.Canonicalize(new string(pointer, 0, (int)length));
                }

                buffer = new char[length + 1];
            }
        }
    }

    internal override StringComparer NameComparer => StringComparer.OrdinalIgnoreCase;

    internal override (string? Root, string[] Names) Split(string path) => WindowsPath.Split(path);

    internal override string? GetParentPath(string path) => WindowsPath.GetParent(path);

    internal override string GetName(string path) => WindowsPath.GetName(path);

    internal override string Combine(string directory, string name) => WindowsPath.Combine(directory, name);

    internal override void ValidateName(string name) => WindowsPath.ValidateName(name);

    // Operations

    internal override IReadOnlyList<string> GetRootPaths()
    {
        var drives = Kernel32.GetLogicalDrives();
        if (drives == 0)
        {
            throw LastError("drives");
        }

        var paths = new List<string>();
        for (var i = 0; i < 26; i++)
        {
            if ((drives & (1u << i)) != 0)
            {
                paths.Add($@"{(char)('A' + i)}:\");
            }
        }

        return paths;
    }

    internal override EntryStat? Stat(string path, bool followLinks)
    {
        var flags = Kernel32.FILE_FLAG_BACKUP_SEMANTICS | (followLinks ? 0 : Kernel32.FILE_FLAG_OPEN_REPARSE_POINT);
        using var handle = new WindowsHandle(Kernel32.CreateFile(
            WindowsPath.ToNative(path),
            Kernel32.FILE_READ_ATTRIBUTES,
            Kernel32.SHARE_ALL,
            null,
            Kernel32.OPEN_EXISTING,
            flags,
            0));
        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastPInvokeError();
            return error is Win32Error.FileNotFound or Win32Error.PathNotFound or Win32Error.NotReady or Win32Error.InvalidName
                or Win32Error.BadPathName or Win32Error.BadNetworkPath or Win32Error.BadNetworkName or Win32Error.Directory
                or Win32Error.CannotResolveFileName
                ? null
                : throw NativeError(error, path);
        }

        Kernel32.ByHandleFileInformation info;
        if (Kernel32.GetFileInformation(handle, &info) == 0)
        {
            throw LastError(path);
        }

        uint tag = 0;
        if (!followLinks && (info.Attributes & Kernel32.FILE_ATTRIBUTE_REPARSE_POINT) != 0)
        {
            Kernel32.AttributeTagInfo tagInfo;
            if (Kernel32.GetFileInformationEx(
                handle, Kernel32.FileAttributeTagInfo, &tagInfo, (uint)sizeof(Kernel32.AttributeTagInfo)) == 0)
            {
                throw LastError(path);
            }

            tag = tagInfo.ReparseTag;
        }

        return new EntryStat(
            GetKind(info.Attributes, tag),
            (long)(((ulong)info.SizeHigh << 32) | info.SizeLow),
            info.Modified.ToTime(),
            info.Accessed.ToTime(),
            info.Created.ToTime());
    }

    /// <remarks>Returns the final path, after following any other link too.</remarks>
    internal override string? ReadLink(string path)
    {
        using var handle = new WindowsHandle(Kernel32.CreateFile(
            WindowsPath.ToNative(path),
            Kernel32.FILE_READ_ATTRIBUTES,
            Kernel32.SHARE_ALL,
            null,
            Kernel32.OPEN_EXISTING,
            Kernel32.FILE_FLAG_BACKUP_SEMANTICS,
            0));
        if (handle.IsInvalid)
        {
            return null;
        }

        var buffer = new char[260];
        while (true)
        {
            fixed (char* pointer = buffer)
            {
                var length = Kernel32.GetFinalPathName(handle, pointer, (uint)buffer.Length, 0);
                if (length == 0)
                {
                    return null;
                }

                if (length < buffer.Length)
                {
                    return WindowsPath.FromNative(new string(pointer, 0, (int)length));
                }

                buffer = new char[length + 1];
            }
        }
    }

    internal static EntryKind GetKind(uint attributes, uint reparseTag)
    {
        // Only the tags with this bit stand for something else, like symbolic links and junctions do. Other reparse
        // points, such as the files of OneDrive, are to be treated normally.
        const uint NameSurrogate = 0x20000000;
        return (attributes & Kernel32.FILE_ATTRIBUTE_REPARSE_POINT) != 0 && (reparseTag & NameSurrogate) != 0
            ? EntryKind.Link
            : (attributes & Kernel32.FILE_ATTRIBUTE_DIRECTORY) != 0 ? EntryKind.Directory : EntryKind.File;
    }

    internal override NativeFile OpenFile(string path, OpenMode mode)
    {
        var (access, disposition) = mode switch
        {
            OpenMode.Read => (Kernel32.GENERIC_READ, Kernel32.OPEN_EXISTING),
            OpenMode.Write => (Kernel32.GENERIC_WRITE, Kernel32.OPEN_ALWAYS),
            OpenMode.Truncate => (Kernel32.GENERIC_WRITE, Kernel32.CREATE_ALWAYS),
            OpenMode.CreateNew => (Kernel32.GENERIC_WRITE, Kernel32.CREATE_NEW),

            // Without the permission to write anywhere else, the OS makes every write atomically go to the end.
            OpenMode.Append => (
                Kernel32.FILE_APPEND_DATA | Kernel32.FILE_READ_ATTRIBUTES | Kernel32.SYNCHRONIZE, Kernel32.OPEN_ALWAYS),
            OpenMode.ReadWrite => (Kernel32.GENERIC_READ | Kernel32.GENERIC_WRITE, Kernel32.OPEN_ALWAYS),
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        };

        // The same sharing as .NET: anybody else can only read, or nothing at all.
        var share = mode is OpenMode.Read or OpenMode.Append ? Kernel32.FILE_SHARE_READ : 0;
        var handle = new WindowsHandle(Kernel32.CreateFile(
            WindowsPath.ToNative(path), access, share, null, disposition, Kernel32.FILE_FLAG_OVERLAPPED, 0));
        if (handle.IsInvalid)
        {
            throw FileError(Marshal.GetLastPInvokeError(), path);
        }

        try
        {
            return new WindowsFile(this, handle, path, mode == OpenMode.Append);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    internal override void DeleteFile(string path)
    {
        if (Kernel32.DeleteFile(WindowsPath.ToNative(path)) == 0)
        {
            var error = Marshal.GetLastPInvokeError();
            if (error != Win32Error.FileNotFound) // Not returned if it is the directory that is missing.
            {
                throw FileError(error, path);
            }
        }
    }

    internal override void CopyFile(string source, string destination, bool overwrite, CancellationToken cancellationToken)
    {
        // Pinned because the OS keeps reading it during the copy.
        var cancel = GC.AllocateArray<int>(1, pinned: true);
        using var registration = cancellationToken.UnsafeRegister(static state => Volatile.Write(ref ((int[])state!)[0], 1), cancel);
        var succeeded = Kernel32.CopyFile(
            WindowsPath.ToNative(source),
            WindowsPath.ToNative(destination),
            null,
            null,
            (int*)Marshal.UnsafeAddrOfPinnedArrayElement(cancel, 0),
            overwrite ? 0 : Kernel32.COPY_FILE_FAIL_IF_EXISTS);
        if (succeeded != 0)
        {
            return;
        }

        var error = Marshal.GetLastPInvokeError();
        if (error == Win32Error.RequestAborted)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        throw TwoPathsError(error, source, destination);
    }

    internal override void Move(
        string source, string destination, bool isDirectory, bool overwrite, CancellationToken cancellationToken)
    {
        // The OS is able to copy files, but not directories, to another volume.
        var flags = (isDirectory ? 0 : Kernel32.MOVEFILE_COPY_ALLOWED) | (overwrite ? Kernel32.MOVEFILE_REPLACE_EXISTING : 0);
        if (Kernel32.MoveFile(WindowsPath.ToNative(source), WindowsPath.ToNative(destination), flags) == 0)
        {
            var error = Marshal.GetLastPInvokeError();
            throw isDirectory
                ? NativeError(error, MapError(error) == FileSystemError.AlreadyExists ? destination : source)
                : TwoPathsError(error, source, destination);
        }
    }

    internal override DirectoryReader OpenDirectory(string path) => new WindowsDirectoryReader(this, path);

    internal override void DeleteDirectory(string path, bool recursive, CancellationToken cancellationToken)
    {
        if (recursive && Stat(path, followLinks: false)?.Kind == EntryKind.Directory)
        {
            DeleteContent(path, cancellationToken);
        }

        // For a link, this deletes the link itself.
        if (Kernel32.RemoveDirectory(WindowsPath.ToNative(path)) == 0)
        {
            throw LastError(path);
        }
    }

    private protected override int MakeDirectory(string path) =>
        Kernel32.CreateDirectory(WindowsPath.ToNative(path), null) != 0 ? 0 : Marshal.GetLastPInvokeError();

    private protected override FileSystemError MapError(int nativeError) => nativeError switch
    {
        Win32Error.FileNotFound or Win32Error.PathNotFound or Win32Error.BadNetworkPath or Win32Error.BadNetworkName
            or Win32Error.NotReady => FileSystemError.NotFound,
        Win32Error.FileExists or Win32Error.AlreadyExists => FileSystemError.AlreadyExists,
        Win32Error.AccessDenied => FileSystemError.AccessDenied,
        Win32Error.Directory => FileSystemError.NotADirectory,
        Win32Error.DirectoryNotEmpty => FileSystemError.DirectoryNotEmpty,
        Win32Error.SharingViolation or Win32Error.LockViolation => FileSystemError.InUse,
        Win32Error.DiskFull or Win32Error.HandleDiskFull or Win32Error.DiskQuotaExceeded => FileSystemError.NoSpace,
        Win32Error.WriteProtect => FileSystemError.ReadOnly,
        Win32Error.InvalidName or Win32Error.BadPathName or Win32Error.FileNameTooLong or Win32Error.CannotResolveFileName
            => FileSystemError.InvalidPath,
        Win32Error.NotSameDevice => FileSystemError.DifferentVolume,
        Win32Error.NotSupported => FileSystemError.NotSupported,
        _ => FileSystemError.Unknown,
    };

    private void DeleteContent(string path, CancellationToken cancellationToken)
    {
        var children = new List<ListedEntry>();
        using (var reader = OpenDirectory(path))
        {
            while (reader.TryRead(out var entry))
            {
                children.Add(entry);
            }
        }

        foreach (var child in children)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var childPath = WindowsPath.Combine(path, child.Name);
            var nativePath = WindowsPath.ToNative(childPath);
            if (child.Kind == EntryKind.Directory)
            {
                DeleteContent(childPath, cancellationToken);
            }

            if (child.Kind != EntryKind.Directory && Kernel32.DeleteFile(nativePath) != 0)
            {
                continue;
            }

            // Links to directories must be deleted like directories. This does not touch their target.
            var error = child.Kind == EntryKind.File ? Marshal.GetLastPInvokeError()
                : Kernel32.RemoveDirectory(nativePath) != 0 ? 0
                : Marshal.GetLastPInvokeError();
            if (error is not (0 or Win32Error.FileNotFound or Win32Error.PathNotFound))
            {
                throw NativeError(error, childPath);
            }
        }
    }

    /// <summary>Tells apart a genuine lack of permission from an attempt to use a directory as a file.</summary>
    private FileSystemException FileError(int error, string path) =>
        error == Win32Error.AccessDenied && IsDirectory(path) ? IsADirectory(path) : NativeError(error, path);

    private FileSystemException TwoPathsError(int error, string source, string destination)
    {
        if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase) && error == Win32Error.SharingViolation)
        {
            return SameFile(destination);
        }

        return MapError(error) switch
        {
            FileSystemError.NotFound or FileSystemError.DifferentVolume => NativeError(error, source),
            FileSystemError.AccessDenied when IsDirectory(source) => IsADirectory(source),
            _ => FileError(error, destination),
        };
    }

    private FileSystemException LastError(string path) => NativeError(Marshal.GetLastPInvokeError(), path);
}
