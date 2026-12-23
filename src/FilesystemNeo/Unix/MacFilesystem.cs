using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using FilesystemNeo.Unix;

namespace FilesystemNeo;

/// <summary>The filesystem of macOS.</summary>
[SupportedOSPlatform("macos")]
public sealed unsafe partial class MacFilesystem : UnixFilesystem
{
    private static readonly UnixConstants Constants = new()
    {
        Append = 0x8,
        Create = 0x200,
        Exclusive = 0x800,
        NoFollow = 0x100,
        Directory = 0x100000,
        CloseOnExec = 0x1000000,
        RemoveDirectory = 0x80,
        ENAMETOOLONG = 63,
        ENOTEMPTY = 66,
        ELOOP = 62,
        ENOTSUP = 45,
        ENOSYS = 78,
        EDQUOT = 69,
        EWOULDBLOCK = 35,
    };

    /// <summary>
    /// On Intel the plain names are the obsolete versions with 32-bit inode numbers. On ARM64 there is only one version.
    /// </summary>
    private static readonly bool IsArm64 = RuntimeInformation.ProcessArchitecture == Architecture.Arm64;

    /// <summary>Creates the filesystem.</summary>
    /// <exception cref="PlatformNotSupportedException">The process is not running on macOS.</exception>
    public MacFilesystem()
        : base(Constants)
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw new PlatformNotSupportedException();
        }
    }

    private protected override int Open(string path, int flags, uint mode) =>
        IsArm64 ? Native.OpenArm64(path, flags, 0, 0, 0, 0, 0, 0, mode) : Native.OpenX64(path, flags, mode);

    private protected override int OpenAt(int directory, byte* name, int flags) => Native.OpenAt(directory, name, flags);

    private protected override bool TryStat(out UnixStat stat, string? path, DescriptorHandle? handle, bool followLinks)
    {
        StatBuffer buffer;
        var result = (path, followLinks, IsArm64) switch
        {
            (null, _, true) => Native.FStat(handle!, &buffer),
            (null, _, false) => Native.FStatX64(handle!, &buffer),
            (_, true, true) => Native.Stat(path, &buffer),
            (_, true, false) => Native.StatX64(path, &buffer),
            (_, false, true) => Native.LStat(path, &buffer),
            (_, false, false) => Native.LStatX64(path, &buffer),
        };
        stat = result != 0
            ? default
            : new UnixStat(
                buffer.Mode,
                buffer.Size,
                (uint)buffer.Device,
                buffer.Inode,
                UnixStat.ToTime(buffer.ModifiedSeconds, buffer.ModifiedNanoseconds),
                UnixStat.ToTime(buffer.AccessedSeconds, buffer.AccessedNanoseconds),
                UnixStat.ToTime(buffer.CreatedSeconds, buffer.CreatedNanoseconds));
        return result == 0;
    }

    private protected override nint OpenDirectoryStream(int fd) =>
        IsArm64 ? Native.OpenDirectoryStream(fd) : Native.OpenDirectoryStreamX64(fd);

    private protected override bool TryReadDirectory(DirectoryHandle directory, out RawDirectoryEntry entry)
    {
        var raw = IsArm64 ? Native.ReadDirectory(directory) : Native.ReadDirectoryX64(directory);
        entry = raw == null ? default : new RawDirectoryEntry(raw->Name, raw->Type);
        return raw != null;
    }

    private protected override int RenameNoReplace(string source, string destination)
    {
        const uint RENAME_EXCL = 4;
        return Check(Native.RenameExtended(source, destination, RENAME_EXCL));
    }

    /// <summary><c>struct stat</c> with 64-bit inode numbers.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 144)]
    internal struct StatBuffer
    {
        [FieldOffset(0)] public int Device;
        [FieldOffset(4)] public ushort Mode;
        [FieldOffset(8)] public ulong Inode;
        [FieldOffset(32)] public long AccessedSeconds;
        [FieldOffset(40)] public long AccessedNanoseconds;
        [FieldOffset(48)] public long ModifiedSeconds;
        [FieldOffset(56)] public long ModifiedNanoseconds;
        [FieldOffset(80)] public long CreatedSeconds;
        [FieldOffset(88)] public long CreatedNanoseconds;
        [FieldOffset(96)] public long Size;
    }

    /// <summary><c>struct dirent</c> with 64-bit inode numbers.</summary>
    [StructLayout(LayoutKind.Explicit)]
    internal struct DirectoryEntry
    {
        [FieldOffset(20)] public byte Type;
        [FieldOffset(21)] public fixed byte Name[1024];
    }

    private static partial class Native
    {
        // The mode is a variadic argument. On Apple's ARM64 those always go on the stack, unlike normal arguments that
        // only end up there when the eight registers are taken: hence the padding.
        [LibraryImport(Libc.Library, EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int OpenArm64(
            string path, int flags, nint pad2, nint pad3, nint pad4, nint pad5, nint pad6, nint pad7, nuint mode);

        [LibraryImport(Libc.Library, EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int OpenX64(string path, int flags, uint mode);

        // Never used to create files, so there is no variadic argument to pass.
        [LibraryImport(Libc.Library, EntryPoint = "openat", SetLastError = true)]
        public static partial int OpenAt(int directory, byte* name, int flags);

        [LibraryImport(Libc.Library, EntryPoint = "stat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int Stat(string path, StatBuffer* buffer);

        [LibraryImport(Libc.Library, EntryPoint = "stat$INODE64", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int StatX64(string path, StatBuffer* buffer);

        [LibraryImport(Libc.Library, EntryPoint = "lstat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int LStat(string path, StatBuffer* buffer);

        [LibraryImport(Libc.Library, EntryPoint = "lstat$INODE64", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int LStatX64(string path, StatBuffer* buffer);

        [LibraryImport(Libc.Library, EntryPoint = "fstat", SetLastError = true)]
        public static partial int FStat(SafeHandle fd, StatBuffer* buffer);

        [LibraryImport(Libc.Library, EntryPoint = "fstat$INODE64", SetLastError = true)]
        public static partial int FStatX64(SafeHandle fd, StatBuffer* buffer);

        [LibraryImport(Libc.Library, EntryPoint = "fdopendir", SetLastError = true)]
        public static partial nint OpenDirectoryStream(int fd);

        [LibraryImport(Libc.Library, EntryPoint = "fdopendir$INODE64", SetLastError = true)]
        public static partial nint OpenDirectoryStreamX64(int fd);

        [LibraryImport(Libc.Library, EntryPoint = "readdir", SetLastError = true)]
        public static partial DirectoryEntry* ReadDirectory(SafeHandle directory);

        [LibraryImport(Libc.Library, EntryPoint = "readdir$INODE64", SetLastError = true)]
        public static partial DirectoryEntry* ReadDirectoryX64(SafeHandle directory);

        [LibraryImport(Libc.Library, EntryPoint = "renamex_np", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int RenameExtended(string source, string destination, uint flags);
    }
}
