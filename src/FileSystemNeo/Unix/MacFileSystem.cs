using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using FileSystemNeo.Unix;

namespace FileSystemNeo;

/// <summary>The filesystem of macOS.</summary>
[SupportedOSPlatform("macos")]
public sealed unsafe partial class MacFileSystem : UnixFileSystem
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
}
