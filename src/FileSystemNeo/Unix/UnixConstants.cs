namespace FileSystemNeo.Unix;

/// <summary>Constants whose value depends on the platform.</summary>
internal sealed record UnixConstants
{
    public const int ReadOnly = 0; // O_RDONLY
    public const int WriteOnly = 1; // O_WRONLY
    public const int ReadWrite = 2; // O_RDWR

    public required int Append { get; init; } // O_APPEND
    public required int Create { get; init; } // O_CREAT
    public required int Exclusive { get; init; } // O_EXCL
    public required int CloseOnExec { get; init; } // O_CLOEXEC
    public required int Directory { get; init; } // O_DIRECTORY
    public required int NoFollow { get; init; } // O_NOFOLLOW
    public required int RemoveDirectory { get; init; } // AT_REMOVEDIR

    public required int CurrentDirectory { get; init; } // AT_FDCWD
    public required long KeepTime { get; init; } // UTIME_OMIT

    public required int ENAMETOOLONG { get; init; }
    public required int ENOTEMPTY { get; init; }
    public required int ELOOP { get; init; }
    public required int ENOTSUP { get; init; }
    public required int ENOSYS { get; init; }
    public required int EDQUOT { get; init; }
    public required int EWOULDBLOCK { get; init; }
}
