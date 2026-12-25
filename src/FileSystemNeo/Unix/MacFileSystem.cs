using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using FileSystemNeo.Abstractions;
using FileSystemNeo.Unix;

namespace FileSystemNeo;

/// <summary>The filesystem of macOS.</summary>
[SupportedOSPlatform("macos")]
public sealed partial class MacFileSystem : UnixFileSystem
{
    private const uint HiddenFlag = 0x8000; // UF_HIDDEN

    private static readonly UnixConstants Constants = new()
    {
        Append = 0x8,
        Create = 0x200,
        Exclusive = 0x800,
        NoFollow = 0x100,
        Directory = 0x100000,
        CloseOnExec = 0x1000000,
        RemoveDirectory = 0x80,
        CurrentDirectory = -2,
        KeepTime = -2,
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
    public MacFileSystem()
        : base(Constants)
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw new PlatformNotSupportedException();
        }
    }

    // Volumes can be configured to be case-sensitive, but almost none is.
    internal override StringComparer NameComparer => StringComparer.OrdinalIgnoreCase;

    private protected override int Open(string path, int flags, uint mode) =>
        IsArm64 ? Native.OpenArm64(path, flags, 0, 0, 0, 0, 0, 0, mode) : Native.OpenX64(path, flags, mode);

    private protected override int OpenAt(int directory, ReadOnlySpan<byte> name, int flags) => Native.OpenAt(directory, name, flags);

    private protected override bool TryStat(out UnixStat stat, string? path, DescriptorHandle? handle, bool followLinks)
    {
        StatBuffer buffer;
        var result = (path, followLinks, IsArm64) switch
        {
            (null, _, true) => Native.FStat(handle!, out buffer),
            (null, _, false) => Native.FStatX64(handle!, out buffer),
            (_, true, true) => Native.Stat(path, out buffer),
            (_, true, false) => Native.StatX64(path, out buffer),
            (_, false, true) => Native.LStat(path, out buffer),
            (_, false, false) => Native.LStatX64(path, out buffer),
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
                UnixStat.ToTime(buffer.CreatedSeconds, buffer.CreatedNanoseconds))
            {
                UserId = buffer.UserId,
                GroupId = buffer.GroupId,
                LinkCount = buffer.LinkCount,
                IsHidden = (buffer.Flags & HiddenFlag) != 0,
            };
        return result == 0;
    }

    internal override FileSystemAttributes StoredAttributes => FileSystemAttributes.Hidden;

    internal override void SetAttributes(string path, FileSystemAttributes attributes)
    {
        StatBuffer buffer;
        if ((IsArm64 ? Native.Stat(path, out buffer) : Native.StatX64(path, out buffer)) != 0)
        {
            throw NativeError(Marshal.GetLastPInvokeError(), path);
        }

        var flags = attributes.HasFlag(FileSystemAttributes.Hidden) ? buffer.Flags | HiddenFlag : buffer.Flags & ~HiddenFlag;
        if (flags != buffer.Flags && Native.SetFlags(path, flags) != 0)
        {
            throw NativeError(Marshal.GetLastPInvokeError(), path);
        }
    }

    internal override void SetTimes(string path, DateTimeOffset? modified, DateTimeOffset? accessed, DateTimeOffset? created)
    {
        if (created is null && modified is not null && Stat(path, followLinks: true)?.Created is { } current && modified < current)
        {
            // The OS makes sure that nothing is modified before it is created, by changing the creation time.
            created = current;
        }

        base.SetTimes(path, modified, accessed, null);
        if (created is { } time)
        {
            const ushort ATTR_BIT_MAP_COUNT = 5;
            const uint ATTR_CMN_CRTIME = 0x200;

            var list = new AttributeList { Count = ATTR_BIT_MAP_COUNT, Common = ATTR_CMN_CRTIME };
            Span<long> value = stackalloc long[2];
            (value[0], value[1]) = UnixStat.FromTime(time);
            if (Native.SetAttributeList(path, in list, value, 2 * sizeof(long), 0) != 0)
            {
                throw NativeError(Marshal.GetLastPInvokeError(), path);
            }
        }
    }

    private protected override int Preallocate(DescriptorHandle handle, long size)
    {
        const int F_PREALLOCATE = 42;
        const uint F_ALLOCATECONTIG = 2;
        const uint F_ALLOCATEALL = 4;
        const int F_PEOFPOSMODE = 3;

        var request = new PreallocationRequest
        {
            Flags = F_ALLOCATECONTIG | F_ALLOCATEALL,
            PositionMode = F_PEOFPOSMODE,
            Length = size,
        };
        if (Control(ref request) == 0)
        {
            return 0;
        }

        // There may be enough space, just not in one piece.
        request.Flags = F_ALLOCATEALL;
        return Check(Control(ref request));

        int Control(ref PreallocationRequest argument) => IsArm64
            ? Native.ControlArm64(handle, F_PREALLOCATE, 0, 0, 0, 0, 0, 0, ref argument)
            : Native.ControlX64(handle, F_PREALLOCATE, ref argument);
    }

    internal override int Synchronize(DescriptorHandle handle)
    {
        // Here fsync only reaches the memory of the disk. Not all filesystems support the other way.
        const int F_FULLFSYNC = 51;
        return Native.Control(handle, F_FULLFSYNC) == 0 ? 0 : base.Synchronize(handle);
    }

    private protected override nint OpenDirectoryStream(int fd) =>
        IsArm64 ? Native.OpenDirectoryStream(fd) : Native.OpenDirectoryStreamX64(fd);

    private protected override unsafe bool TryReadDirectory(DirectoryHandle directory, out RawDirectoryEntry entry)
    {
        var raw = IsArm64 ? Native.ReadDirectory(directory) : Native.ReadDirectoryX64(directory);
        entry = raw == null ? default : new RawDirectoryEntry(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(&raw->Name), raw->Type);
        return raw != null;
    }

    private protected override int RenameNoReplace(string source, string destination)
    {
        const uint RENAME_EXCL = 4;
        return Check(Native.RenameExtended(source, destination, RENAME_EXCL));
    }
}
