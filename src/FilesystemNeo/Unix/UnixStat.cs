using FilesystemNeo.Native;

namespace FilesystemNeo.Unix;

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
