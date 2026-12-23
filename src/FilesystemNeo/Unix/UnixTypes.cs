using FilesystemNeo.Native;

namespace FilesystemNeo.Unix;

/// <summary>The <c>errno</c> values that are the same everywhere.</summary>
internal static class Errno
{
    public const int EPERM = 1;
    public const int ENOENT = 2;
    public const int EINTR = 4;
    public const int EACCES = 13;
    public const int EEXIST = 17;
    public const int EXDEV = 18;
    public const int ENOTDIR = 20;
    public const int EISDIR = 21;
    public const int EINVAL = 22;
    public const int ETXTBSY = 26;
    public const int ENOSPC = 28;
    public const int EROFS = 30;
}

/// <summary>Constants whose value depends on the platform.</summary>
internal sealed record UnixConstants
{
    public const int ReadOnly = 0; // O_RDONLY
    public const int WriteOnly = 1; // O_WRONLY
    public const int ReadWrite = 2; // O_RDWR

    public required int Append { get; init; } // O_APPEND
    public required int Create { get; init; } // O_CREAT
    public required int Exclusive { get; init; } // O_EXCL
    public required int Truncate { get; init; } // O_TRUNC
    public required int CloseOnExec { get; init; } // O_CLOEXEC
    public required int Directory { get; init; } // O_DIRECTORY
    public required int NoFollow { get; init; } // O_NOFOLLOW
    public required int RemoveDirectory { get; init; } // AT_REMOVEDIR

    public required int ENAMETOOLONG { get; init; }
    public required int ENOTEMPTY { get; init; }
    public required int ELOOP { get; init; }
    public required int ENOTSUP { get; init; }
    public required int ENOSYS { get; init; }
    public required int EDQUOT { get; init; }
}

internal readonly record struct UnixStat(
    uint Mode, long Size, ulong Device, ulong Inode, DateTimeOffset Modified, DateTimeOffset Accessed, DateTimeOffset? Created)
{
    public EntryKind Kind => (Mode & 0xF000) switch
    {
        0x4000 => EntryKind.Directory,
        0x8000 => EntryKind.File,
        0xA000 => EntryKind.Link,
        _ => EntryKind.Other,
    };

    public uint Permissions => Mode & 0x1FF;

    public EntryStat ToEntryStat() => new(Kind, Size, Modified, Accessed, Created);

    /// <summary>Converts a <c>timespec</c>, clamping what .NET cannot represent.</summary>
    public static DateTimeOffset ToTime(long seconds, long nanoseconds) =>
        DateTimeOffset
            .FromUnixTimeSeconds(Math.Clamp(
                seconds, DateTimeOffset.MinValue.ToUnixTimeSeconds(), DateTimeOffset.MaxValue.ToUnixTimeSeconds()))
            .AddTicks(nanoseconds / 100);
}

/// <summary>What is needed of a <c>dirent</c>.</summary>
/// <param name="Name">Points to the null-terminated name. Valid until the next read.</param>
/// <param name="Type">One of the <c>DT_</c> constants, which are the same everywhere.</param>
internal readonly unsafe struct RawDirectoryEntry(byte* name, byte type)
{
    public const byte Unknown = 0;
    public const byte Directory = 4;
    public const byte RegularFile = 8;
    public const byte SymbolicLink = 10;

    public byte* Name { get; } = name;

    public byte Type { get; } = type;

    public bool IsDotOrDotDot => Name[0] == '.' && (Name[1] == 0 || (Name[1] == '.' && Name[2] == 0));
}
