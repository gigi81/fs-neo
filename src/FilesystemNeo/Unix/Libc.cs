using System.Runtime.InteropServices;

namespace FilesystemNeo.Unix;

/// <summary>The functions whose signature is the same on every supported (64-bit) Unix.</summary>
/// <remarks>
/// <c>open</c> is not here because it is variadic, and Apple's ARM64 calling convention passes variadic arguments
/// differently from the others.
/// </remarks>
internal static unsafe partial class Libc
{
    public const string Library = "libc";

    [LibraryImport(Library, EntryPoint = "close")]
    public static partial int Close(int fd);

    [LibraryImport(Library, EntryPoint = "read", SetLastError = true)]
    public static partial nint Read(SafeHandle fd, byte* buffer, nuint count);

    [LibraryImport(Library, EntryPoint = "write", SetLastError = true)]
    public static partial nint Write(SafeHandle fd, byte* buffer, nuint count);

    [LibraryImport(Library, EntryPoint = "pread", SetLastError = true)]
    public static partial nint PositionedRead(SafeHandle fd, byte* buffer, nuint count, long offset);

    [LibraryImport(Library, EntryPoint = "pwrite", SetLastError = true)]
    public static partial nint PositionedWrite(SafeHandle fd, byte* buffer, nuint count, long offset);

    [LibraryImport(Library, EntryPoint = "ftruncate", SetLastError = true)]
    public static partial int Truncate(SafeHandle fd, long length);

    [LibraryImport(Library, EntryPoint = "unlink", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Unlink(string path);

    [LibraryImport(Library, EntryPoint = "unlinkat", SetLastError = true)]
    public static partial int UnlinkAt(int directory, byte* name, int flags);

    [LibraryImport(Library, EntryPoint = "rmdir", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int RemoveDirectory(string path);

    [LibraryImport(Library, EntryPoint = "mkdir", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int MakeDirectory(string path, uint mode);

    [LibraryImport(Library, EntryPoint = "rename", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Rename(string source, string destination);

    [LibraryImport(Library, EntryPoint = "getcwd", SetLastError = true)]
    public static partial byte* GetCurrentDirectory(byte* buffer, nuint size);

    [LibraryImport(Library, EntryPoint = "flock", SetLastError = true)]
    public static partial int Lock(int fd, int operation);

    [LibraryImport(Library, EntryPoint = "closedir")]
    public static partial int CloseDirectory(nint directory);
}

/// <summary>Owns a file descriptor.</summary>
internal sealed class DescriptorHandle : SafeHandle
{
    private bool _isLocked;

    public DescriptorHandle(int fd)
        : base(-1, ownsHandle: true) => SetHandle(fd);

    public override bool IsInvalid => handle == -1;

    /// <summary>Locks the file until the handle is closed, without waiting. Sets the last P/Invoke error.</summary>
    public bool TryLock(bool exclusive)
    {
        const int LOCK_SH = 1;
        const int LOCK_EX = 2;
        const int LOCK_NB = 4;
        return _isLocked = Libc.Lock((int)handle, (exclusive ? LOCK_EX : LOCK_SH) | LOCK_NB) == 0;
    }

    protected override bool ReleaseHandle()
    {
        const int LOCK_UN = 8;
        if (_isLocked)
        {
            // Closing is not enough if a process being started right now has inherited a copy of the descriptor.
            _ = Libc.Lock((int)handle, LOCK_UN);
        }

        // There is nothing useful to do about an error, and retrying could close a descriptor that was reused already.
        return Libc.Close((int)handle) == 0;
    }
}

/// <summary>Owns a <c>DIR*</c>.</summary>
internal sealed class DirectoryHandle : SafeHandle
{
    public DirectoryHandle(nint directory)
        : base(0, ownsHandle: true) => SetHandle(directory);

    public override bool IsInvalid => handle == 0;

    protected override bool ReleaseHandle() => Libc.CloseDirectory(handle) == 0;
}
