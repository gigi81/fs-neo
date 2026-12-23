namespace FileSystemNeo.Native;

internal readonly record struct EntryStat(
    EntryKind Kind, long Size, DateTimeOffset Modified, DateTimeOffset Accessed, DateTimeOffset? Created);
