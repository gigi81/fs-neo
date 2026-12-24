using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Native;

internal readonly record struct EntryStat(
    EntryKind Kind, long Size, DateTimeOffset Modified, DateTimeOffset Accessed, DateTimeOffset? Created)
{
    /// <summary>Only the attributes that are stored as such: on Unix, most depend on the name and the permissions.</summary>
    public FileSystemAttributes Attributes { get; init; }

    public UnixPermissions? Permissions { get; init; }

    public uint? UserId { get; init; }

    public uint? GroupId { get; init; }

    public long? LinkCount { get; init; }

    public FileSystemEntryId? Id { get; init; }
}
