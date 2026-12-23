using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using FilesystemNeo.Unix;

namespace FilesystemNeo;

/// <summary>The filesystem of Linux.</summary>
/// <remarks>Requires a 64-bit process and a C library with <c>statx</c>: glibc 2.28 or a recent musl.</remarks>
[SupportedOSPlatform("linux")]
public sealed unsafe partial class LinuxFilesystem : UnixFilesystem
{
    private const int CurrentDirectory = -100; // AT_FDCWD
    private const int ENOSYS = 38;

    /// <summary>Creates the filesystem.</summary>
    /// <exception cref="PlatformNotSupportedException">The process is not running on Linux.</exception>
    public LinuxFilesystem()
        : base(GetConstants())
    {
        // On 32-bit platforms file offsets and other types have a different size.
        if (!OperatingSystem.IsLinux() || !Environment.Is64BitProcess)
        {
            throw new PlatformNotSupportedException();
        }
    }

    private static UnixConstants GetConstants()
    {
        // Most values are universal, but these two are not.
        var isArmLike = RuntimeInformation.ProcessArchitecture is Architecture.Arm64 or Architecture.Ppc64le;
        return new UnixConstants
        {
            Append = 0x400,
            Create = 0x40,
            Exclusive = 0x80,
            CloseOnExec = 0x80000,
            Directory = isArmLike ? 0x4000 : 0x10000,
            NoFollow = isArmLike ? 0x8000 : 0x20000,
            RemoveDirectory = 0x200,
            ENAMETOOLONG = 36,
            ENOTEMPTY = 39,
            ELOOP = 40,
            ENOTSUP = 95,
            ENOSYS = ENOSYS,
            EDQUOT = 122,
            EWOULDBLOCK = 11,
        };
    }

    private protected override int Open(string path, int flags, uint mode) => Native.Open(path, flags, mode);

    private protected override int OpenAt(int directory, byte* name, int flags) => Native.OpenAt(directory, name, flags, 0);

    private protected override bool TryStat(out UnixStat stat, string? path, DescriptorHandle? handle, bool followLinks)
    {
        // statx, unlike stat, has the same layout on all architectures and can return the creation time.
        const int AT_SYMLINK_NOFOLLOW = 0x100;
        const int AT_EMPTY_PATH = 0x1000;
        const uint STATX_BASIC_STATS = 0x7FF;
        const uint STATX_BTIME = 0x800;

        StatBuffer buffer;
        var result = path is null
            ? Native.StatHandle(handle!, "", AT_EMPTY_PATH, STATX_BASIC_STATS | STATX_BTIME, &buffer)
            : Native.StatPath(
                CurrentDirectory, path, followLinks ? 0 : AT_SYMLINK_NOFOLLOW, STATX_BASIC_STATS | STATX_BTIME, &buffer);
        stat = result != 0
            ? default
            : new UnixStat(
                buffer.Mode,
                (long)buffer.Size,
                ((ulong)buffer.DeviceMajor << 32) | buffer.DeviceMinor,
                buffer.Inode,
                UnixStat.ToTime(buffer.ModifiedSeconds, buffer.ModifiedNanoseconds),
                UnixStat.ToTime(buffer.AccessedSeconds, buffer.AccessedNanoseconds),
                (buffer.Mask & STATX_BTIME) != 0 ? UnixStat.ToTime(buffer.CreatedSeconds, buffer.CreatedNanoseconds) : null);
        return result == 0;
    }

    private protected override bool CanLockShared(DescriptorHandle handle, bool canRead)
    {
        // Linux emulates flock on network filesystems with locks that need read access, or that then block the writes.
        const uint NFS = 0x6969;
        const uint SMB = 0x517B;
        const uint SMB2 = 0xFE534D42;
        const uint CIFS = 0xFF534D42;

        var buffer = stackalloc long[32]; // More than enough for a struct statfs, which starts with the type.
        return canRead || Native.StatFilesystem(handle, buffer) != 0 || (uint)buffer[0] is not (NFS or SMB or SMB2 or CIFS);
    }

    private protected override nint OpenDirectoryStream(int fd) => Native.OpenDirectoryStream(fd);

    private protected override bool TryReadDirectory(DirectoryHandle directory, out RawDirectoryEntry entry)
    {
        var raw = Native.ReadDirectory(directory);
        entry = raw == null ? default : new RawDirectoryEntry(raw->Name, raw->Type);
        return raw != null;
    }

    private protected override int RenameNoReplace(string source, string destination)
    {
        const uint RENAME_NOREPLACE = 1;
        try
        {
            return Check(Native.RenameAt2(CurrentDirectory, source, CurrentDirectory, destination, RENAME_NOREPLACE));
        }
        catch (EntryPointNotFoundException)
        {
            return ENOSYS; // Older versions of musl lack this function.
        }
    }

    /// <summary><c>struct statx</c></summary>
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    internal struct StatBuffer
    {
        [FieldOffset(0)] public uint Mask;
        [FieldOffset(28)] public ushort Mode;
        [FieldOffset(32)] public ulong Inode;
        [FieldOffset(40)] public ulong Size;
        [FieldOffset(64)] public long AccessedSeconds;
        [FieldOffset(72)] public uint AccessedNanoseconds;
        [FieldOffset(80)] public long CreatedSeconds;
        [FieldOffset(88)] public uint CreatedNanoseconds;
        [FieldOffset(112)] public long ModifiedSeconds;
        [FieldOffset(120)] public uint ModifiedNanoseconds;
        [FieldOffset(136)] public uint DeviceMajor;
        [FieldOffset(140)] public uint DeviceMinor;
    }

    /// <summary><c>struct dirent</c></summary>
    [StructLayout(LayoutKind.Explicit)]
    internal struct DirectoryEntry
    {
        [FieldOffset(18)] public byte Type;
        [FieldOffset(19)] public fixed byte Name[256];
    }

    private static partial class Native
    {
        // Variadic, but on Linux that makes no difference for integer arguments.
        [LibraryImport(Libc.Library, EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int Open(string path, int flags, uint mode);

        [LibraryImport(Libc.Library, EntryPoint = "openat", SetLastError = true)]
        public static partial int OpenAt(int directory, byte* name, int flags, uint mode);

        [LibraryImport(Libc.Library, EntryPoint = "statx", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int StatPath(int directory, string path, int flags, uint mask, StatBuffer* buffer);

        [LibraryImport(Libc.Library, EntryPoint = "statx", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int StatHandle(SafeHandle fd, string path, int flags, uint mask, StatBuffer* buffer);

        [LibraryImport(Libc.Library, EntryPoint = "fstatfs", SetLastError = true)]
        public static partial int StatFilesystem(SafeHandle fd, long* buffer);

        [LibraryImport(Libc.Library, EntryPoint = "fdopendir", SetLastError = true)]
        public static partial nint OpenDirectoryStream(int fd);

        [LibraryImport(Libc.Library, EntryPoint = "readdir", SetLastError = true)]
        public static partial DirectoryEntry* ReadDirectory(SafeHandle directory);

        [LibraryImport(Libc.Library, EntryPoint = "renameat2", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int RenameAt2(
            int sourceDirectory, string source, int destinationDirectory, string destination, uint flags);
    }
}
