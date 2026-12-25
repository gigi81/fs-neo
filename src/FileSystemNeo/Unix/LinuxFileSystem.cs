using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using FileSystemNeo.Abstractions;
using FileSystemNeo.Unix;

namespace FileSystemNeo;

/// <summary>The filesystem of Linux.</summary>
/// <remarks>Requires a 64-bit process and a C library with <c>statx</c>: glibc 2.28 or a recent musl.</remarks>
[SupportedOSPlatform("linux")]
public sealed partial class LinuxFileSystem : UnixFileSystem
{
    private const int CurrentDirectory = -100; // AT_FDCWD
    private const int ENOSYS = 38;

    /// <summary>Creates the filesystem.</summary>
    /// <exception cref="PlatformNotSupportedException">The process is not running on Linux.</exception>
    public LinuxFileSystem()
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
            CurrentDirectory = CurrentDirectory,
            KeepTime = 0x3FFFFFFE,
            ENAMETOOLONG = 36,
            ENOTEMPTY = 39,
            ELOOP = 40,
            ENOTSUP = 95,
            ENOSYS = ENOSYS,
            EDQUOT = 122,
            EWOULDBLOCK = 11,
        };
    }

    internal override StringComparer NameComparer => StringComparer.Ordinal;

    private protected override int Open(string path, int flags, uint mode) => Native.Open(path, flags, mode);

    private protected override int OpenAt(int directory, ReadOnlySpan<byte> name, int flags) => Native.OpenAt(directory, name, flags, 0);

    private protected override bool TryStat(out UnixStat stat, string? path, DescriptorHandle? handle, bool followLinks)
    {
        // statx, unlike stat, has the same layout on all architectures and can return the creation time.
        const int AT_SYMLINK_NOFOLLOW = 0x100;
        const int AT_EMPTY_PATH = 0x1000;
        const uint STATX_BASIC_STATS = 0x7FF;
        const uint STATX_BTIME = 0x800;

        StatBuffer buffer;
        var result = path is null
            ? Native.StatHandle(handle!, "", AT_EMPTY_PATH, STATX_BASIC_STATS | STATX_BTIME, out buffer)
            : Native.StatPath(
                CurrentDirectory, path, followLinks ? 0 : AT_SYMLINK_NOFOLLOW, STATX_BASIC_STATS | STATX_BTIME, out buffer);
        stat = result != 0
            ? default
            : new UnixStat(
                buffer.Mode,
                (long)buffer.Size,
                ((ulong)buffer.DeviceMajor << 32) | buffer.DeviceMinor,
                buffer.Inode,
                UnixStat.ToTime(buffer.ModifiedSeconds, buffer.ModifiedNanoseconds),
                UnixStat.ToTime(buffer.AccessedSeconds, buffer.AccessedNanoseconds),
                (buffer.Mask & STATX_BTIME) != 0 ? UnixStat.ToTime(buffer.CreatedSeconds, buffer.CreatedNanoseconds) : null)
            {
                UserId = buffer.UserId,
                GroupId = buffer.GroupId,
                LinkCount = buffer.LinkCount,
            };
        return result == 0;
    }

    private protected override bool CanLockShared(DescriptorHandle handle, bool canRead)
    {
        // Linux emulates flock on network filesystems with locks that need read access, or that then block the writes.
        const uint NFS = 0x6969;
        const uint SMB = 0x517B;
        const uint SMB2 = 0xFE534D42;
        const uint CIFS = 0xFF534D42;

        Span<long> buffer = stackalloc long[32]; // More than enough for a struct statfs, which starts with the type.
        return canRead || Native.StatFileSystem(handle, buffer) != 0 || (uint)buffer[0] is not (NFS or SMB or SMB2 or CIFS);
    }

    internal override FileSystemAttributes StoredAttributes => FileSystemAttributes.None;

    internal override void SetAttributes(string path, FileSystemAttributes attributes) =>
        throw NotSupported(path, "attributes");

    private protected override int Preallocate(DescriptorHandle handle, long size)
    {
        const int FALLOC_FL_KEEP_SIZE = 1;
        return Check(Native.Allocate(handle, FALLOC_FL_KEEP_SIZE, 0, size));
    }

    private protected override long CopyInsideOS(
        DescriptorHandle source, DescriptorHandle destination, Action<long>? progress, CancellationToken cancellationToken)
    {
        // Nothing can interrupt a call, so this is how much is copied before noticing a cancellation.
        const int ChunkSize = 16 * 1024 * 1024;

        // Some filesystems share the content between the files, and some network ones copy it on the server.
        long offset = 0;
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                long sourceOffset = offset, destinationOffset = offset;
                var count = Native.CopyRange(source, ref sourceOffset, destination, ref destinationOffset, ChunkSize, 0);
                if (count > 0)
                {
                    offset += count;
                    progress?.Invoke(offset);
                }
                else if (count == 0 || Marshal.GetLastPInvokeError() != Errno.EINTR)
                {
                    // The end, a special file that claims to be empty, or something that is not possible here.
                    return offset;
                }
            }
        }
        catch (EntryPointNotFoundException)
        {
            return offset; // Older versions of musl lack this function.
        }
    }

    private protected override nint OpenDirectoryStream(int fd) => Native.OpenDirectoryStream(fd);

    private protected override unsafe bool TryReadDirectory(DirectoryHandle directory, out RawDirectoryEntry entry)
    {
        var raw = Native.ReadDirectory(directory);
        entry = raw == null ? default : new RawDirectoryEntry(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(&raw->Name), raw->Type);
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
}
