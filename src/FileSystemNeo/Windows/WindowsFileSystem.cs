using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using FileSystemNeo.Abstractions;
using FileSystemNeo.Native;
using FileSystemNeo.Windows;

namespace FileSystemNeo;

/// <summary>The filesystem of Windows.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsFileSystem : OsFileSystem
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
            Span<char> buffer = stackalloc char[MaxPath];
            var length = Kernel32.GetSystemWindowsDirectory(buffer, MaxPath);
            return length >= 3 ? new string(buffer[..3]) : throw LastError("Windows");
        }
    }

    internal override string TempPath
    {
        get
        {
            const int MaxLength = 261; // Documented as the maximum, for this function only.
            Span<char> buffer = stackalloc char[MaxLength + 1];
            var length = Kernel32.GetTempPath(MaxLength + 1, buffer);
            return length > 0 ? ResolvePath(new string(buffer[..(int)length])) : throw LastError("TEMP");
        }
    }

    internal override string Separators => WindowsPath.Separators;

    internal override string ResolvePath(string path)
    {
        var buffer = new char[260];
        while (true)
        {
            var length = Kernel32.GetFullPathName(path, (uint)buffer.Length, buffer, 0);
            if (length == 0)
            {
                throw LastError(path);
            }

            if (length < buffer.Length)
            {
                return WindowsPath.Canonicalize(new string(buffer, 0, (int)length));
            }

            buffer = new char[length + 1];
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
            0,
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

        if (Kernel32.GetFileInformation(handle, out var info) == 0)
        {
            throw LastError(path);
        }

        uint tag = 0;
        if (!followLinks && (info.Attributes & Kernel32.FILE_ATTRIBUTE_REPARSE_POINT) != 0)
        {
            if (Kernel32.GetFileInformationEx(
                handle, Kernel32.FileAttributeTagInfo, out Kernel32.AttributeTagInfo tagInfo, (uint)Unsafe.SizeOf<Kernel32.AttributeTagInfo>()) == 0)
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
            info.Created.ToTime())
        {
            Attributes = (FileSystemAttributes)info.Attributes & StoredAttributes,
            LinkCount = info.LinkCount,
            Id = GetId(handle, info),
        };
    }

    private static FileSystemEntryId GetId(WindowsHandle handle, in Kernel32.ByHandleFileInformation info)
    {
        // The older function only has 64 bits, which are not enough for ReFS. But not all filesystems support the newer.
        return Kernel32.GetFileInformationEx(
            handle, Kernel32.FileIdInfoClass, out Kernel32.FileIdInfo id, (uint)Unsafe.SizeOf<Kernel32.FileIdInfo>()) != 0
            ? new FileSystemEntryId(id.VolumeSerialNumber, new UInt128(id.High, id.Low))
            : new FileSystemEntryId(info.VolumeSerialNumber, ((ulong)info.IndexHigh << 32) | info.IndexLow);
    }

    internal override bool HasPermissions => false;

    internal override FileSystemAttributes StoredAttributes =>
        FileSystemAttributes.ReadOnly | FileSystemAttributes.Hidden | FileSystemAttributes.System | FileSystemAttributes.Archive;

    internal override void SetPermissions(string path, UnixPermissions permissions) => throw NotSupported(path, "permissions");

    internal override void SetTimes(string path, DateTimeOffset? modified, DateTimeOffset? accessed, DateTimeOffset? created)
    {
        var info = new Kernel32.FileBasicInfo
        {
            Modified = modified?.ToFileTime() ?? 0,
            Accessed = accessed?.ToFileTime() ?? 0,
            Created = created?.ToFileTime() ?? 0,
        };
        using var handle = OpenToChangeMetadata(path);
        SetBasicInfo(handle, info, path);
    }

    internal override void SetAttributes(string path, FileSystemAttributes attributes)
    {
        using var handle = OpenToChangeMetadata(path);
        if (Kernel32.GetFileInformation(handle, out var current) == 0)
        {
            throw LastError(path);
        }

        // There are more attributes than those that can be changed here, and they must stay as they are.
        var all = (current.Attributes & ~((uint)StoredAttributes | Kernel32.FILE_ATTRIBUTE_NORMAL)) | (uint)attributes;
        var info = new Kernel32.FileBasicInfo { Attributes = all == 0 ? Kernel32.FILE_ATTRIBUTE_NORMAL : all };
        SetBasicInfo(handle, info, path);
    }

    private WindowsHandle OpenToChangeMetadata(string path)
    {
        var handle = new WindowsHandle(Kernel32.CreateFile(
            WindowsPath.ToNative(path),
            Kernel32.FILE_READ_ATTRIBUTES | Kernel32.FILE_WRITE_ATTRIBUTES,
            Kernel32.SHARE_ALL,
            0,
            Kernel32.OPEN_EXISTING,
            Kernel32.FILE_FLAG_BACKUP_SEMANTICS,
            0));
        return handle.IsInvalid ? throw LastError(path) : handle;
    }

    private void SetBasicInfo(WindowsHandle handle, in Kernel32.FileBasicInfo info, string path)
    {
        if (Kernel32.SetFileInformation(handle, Kernel32.FileBasicInfoClass, in info, (uint)Unsafe.SizeOf<Kernel32.FileBasicInfo>()) == 0)
        {
            throw LastError(path);
        }
    }

    internal override void CreateSymbolicLink(string path, string target, bool isDirectory)
    {
        // The other separator would be stored as it is, and the link would not work.
        target = target.Replace('/', '\\');
        var flags = isDirectory ? Kernel32.SYMBOLIC_LINK_FLAG_DIRECTORY : 0;
        var nativePath = WindowsPath.ToNative(path);
        if (Kernel32.CreateSymbolicLink(nativePath, target, flags | Kernel32.SYMBOLIC_LINK_FLAG_ALLOW_UNPRIVILEGED_CREATE) != 0)
        {
            return;
        }

        // Old versions do not know about the developer mode.
        var error = Marshal.GetLastPInvokeError();
        if (error != Win32Error.InvalidParameter)
        {
            throw NativeError(error, path);
        }

        if (Kernel32.CreateSymbolicLink(nativePath, target, flags) == 0)
        {
            throw LastError(path);
        }
    }

    internal override string? ReadLink(string path)
    {
        using var link = new WindowsHandle(Kernel32.CreateFile(
            WindowsPath.ToNative(path),
            Kernel32.FILE_READ_ATTRIBUTES,
            Kernel32.SHARE_ALL,
            0,
            Kernel32.OPEN_EXISTING,
            Kernel32.FILE_FLAG_BACKUP_SEMANTICS | Kernel32.FILE_FLAG_OPEN_REPARSE_POINT,
            0));
        if (link.IsInvalid)
        {
            return null;
        }

        if (Kernel32.GetFileInformationEx(
                link, Kernel32.FileAttributeTagInfo, out Kernel32.AttributeTagInfo tag, (uint)Unsafe.SizeOf<Kernel32.AttributeTagInfo>()) == 0
            || GetKind(tag.Attributes, tag.ReparseTag) != EntryKind.Link)
        {
            return null;
        }

        var data = new byte[ReparsePoint.MaxSize];
        if (Kernel32.DeviceControl(link, Kernel32.FSCTL_GET_REPARSE_POINT, 0, 0, data, (uint)data.Length, out _, 0) == 0)
        {
            return null;
        }

        // There are other kinds of links. The OS can at least tell where they end up.
        return ReparsePoint.GetTarget(data) ?? GetFinalPath(path);
    }

    private static string? GetFinalPath(string path)
    {
        using var handle = new WindowsHandle(Kernel32.CreateFile(
            WindowsPath.ToNative(path),
            Kernel32.FILE_READ_ATTRIBUTES,
            Kernel32.SHARE_ALL,
            0,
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
            var length = Kernel32.GetFinalPathName(handle, buffer, (uint)buffer.Length, 0);
            if (length == 0)
            {
                return null;
            }

            if (length < buffer.Length)
            {
                return WindowsPath.FromNative(new string(buffer, 0, (int)length));
            }

            buffer = new char[length + 1];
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

    internal override NativeFile OpenFile(string path, FileOpenOptions options)
    {
        var isAppending = options.Mode == FileOpenMode.Append;
        var access = options.Access switch
        {
            // Without the permission to write anywhere else, the OS makes every write atomically go to the end.
            _ when isAppending => Kernel32.FILE_APPEND_DATA | Kernel32.FILE_READ_ATTRIBUTES | Kernel32.SYNCHRONIZE,
            FileOpenAccess.Read => Kernel32.GENERIC_READ,
            FileOpenAccess.Write => Kernel32.GENERIC_WRITE,
            _ => Kernel32.GENERIC_READ | Kernel32.GENERIC_WRITE,
        };
        var disposition = options.Mode switch
        {
            FileOpenMode.Open => Kernel32.OPEN_EXISTING,
            FileOpenMode.CreateNew => Kernel32.CREATE_NEW,
            FileOpenMode.Create => Kernel32.CREATE_ALWAYS,
            FileOpenMode.Truncate => Kernel32.TRUNCATE_EXISTING,
            _ => Kernel32.OPEN_ALWAYS,
        };

        // The values of FileSharing are the ones of the OS.
        var share = (uint)options.Sharing;
        var handle = new WindowsHandle(Kernel32.CreateFile(
            WindowsPath.ToNative(path), access, share, 0, disposition, Kernel32.FILE_FLAG_OVERLAPPED, 0));
        if (handle.IsInvalid)
        {
            throw FileError(Marshal.GetLastPInvokeError(), path);
        }

        try
        {
            if (options.PreallocationSize > 0)
            {
                Preallocate(handle, path, options);
            }

            return new WindowsFile(this, handle, path, isAppending);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    private void Preallocate(WindowsHandle handle, string path, FileOpenOptions options)
    {
        var size = options.PreallocationSize;
        if (Kernel32.SetFileInformation(handle, Kernel32.FileAllocationInfo, in size, sizeof(long)) != 0)
        {
            return;
        }

        // This is only an optimization, so the only errors that matter are those that announce a lack of space.
        var error = Marshal.GetLastPInvokeError();
        if (error == Win32Error.InvalidParameter || MapError(error) == FileSystemError.NoSpace)
        {
            handle.Dispose();
            if (options.Mode == FileOpenMode.CreateNew)
            {
                _ = Kernel32.DeleteFile(WindowsPath.ToNative(path));
            }

            throw new FileSystemException(
                FileSystemError.NoSpace, $"There is no space for {size} bytes: '{path}'.", path, error);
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

    internal override void CopyFile(
        string source, string destination, bool overwrite, bool flush, Action<long>? progress, CancellationToken cancellationToken)
    {
        ExceptionDispatchInfo? failure = null;
        Kernel32.CopyProgressRoutine? routine = progress is null ? null : (_, transferred, _, _, _, _, _, _, _) =>
        {
            try
            {
                progress(transferred);
                return Kernel32.PROGRESS_CONTINUE;
            }
            catch (Exception e)
            {
                // It must not go through the code of the OS.
                failure = ExceptionDispatchInfo.Capture(e);
                return Kernel32.PROGRESS_CANCEL;
            }
        };

        // Pinned because the OS keeps reading it during the copy.
        var cancel = GC.AllocateArray<int>(1, pinned: true);
        using var registration = cancellationToken.UnsafeRegister(static state => Volatile.Write(ref ((int[])state!)[0], 1), cancel);
        var succeeded = Kernel32.CopyFile(
            WindowsPath.ToNative(source),
            WindowsPath.ToNative(destination),
            routine is null ? 0 : Marshal.GetFunctionPointerForDelegate(routine),
            0,
            Marshal.UnsafeAddrOfPinnedArrayElement(cancel, 0),
            overwrite ? 0 : Kernel32.COPY_FILE_FAIL_IF_EXISTS);
        var error = Marshal.GetLastPInvokeError();
        GC.KeepAlive(routine);
        failure?.Throw();
        if (succeeded != 0)
        {
            if (flush)
            {
                FlushFile(destination);
            }

            return;
        }

        if (error == Win32Error.RequestAborted)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        throw TwoPathsError(error, source, destination);
    }

    /// <summary>Waits until a file that was just copied is on the disk.</summary>
    private void FlushFile(string path)
    {
        // Flushing takes the permission to write.
        var readOnly = Stat(path, followLinks: true)?.Attributes is { } attributes
            && attributes.HasFlag(FileSystemAttributes.ReadOnly) ? attributes : (FileSystemAttributes?)null;
        if (readOnly is not null)
        {
            SetAttributes(path, readOnly.Value & ~FileSystemAttributes.ReadOnly);
        }

        using (var handle = new WindowsHandle(Kernel32.CreateFile(
            WindowsPath.ToNative(path), Kernel32.GENERIC_WRITE, Kernel32.SHARE_ALL, 0, Kernel32.OPEN_EXISTING, 0, 0)))
        {
            if (handle.IsInvalid || Kernel32.FlushFileBuffers(handle) == 0)
            {
                throw LastError(path);
            }
        }

        if (readOnly is not null)
        {
            SetAttributes(path, readOnly.Value);
        }
    }

    internal override void Move(string source, string destination, bool isDirectory, bool overwrite)
    {
        // The OS could copy files to another volume, but not without showing incomplete ones.
        var flags = overwrite ? Kernel32.MOVEFILE_REPLACE_EXISTING : 0;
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

    private protected override int MakeDirectory(string path, UnixPermissions? permissions) =>
        Kernel32.CreateDirectory(WindowsPath.ToNative(path), 0) != 0 ? 0 : Marshal.GetLastPInvokeError();

    private protected override FileSystemError MapError(int nativeError) => nativeError switch
    {
        Win32Error.FileNotFound or Win32Error.PathNotFound or Win32Error.BadNetworkPath or Win32Error.BadNetworkName
            or Win32Error.NotReady => FileSystemError.NotFound,
        Win32Error.FileExists or Win32Error.AlreadyExists => FileSystemError.AlreadyExists,
        Win32Error.AccessDenied or Win32Error.PrivilegeNotHeld => FileSystemError.AccessDenied,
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
