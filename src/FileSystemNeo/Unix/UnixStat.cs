using FileSystemNeo.Abstractions;
using FileSystemNeo.Native;

namespace FileSystemNeo.Unix;

internal readonly record struct UnixStat(
    uint Mode, long Size, ulong Device, ulong Inode, DateTimeOffset Modified, DateTimeOffset Accessed, DateTimeOffset? Created)
{
    public uint UserId { get; init; }

    public uint GroupId { get; init; }

    public long LinkCount { get; init; }

    public bool IsHidden { get; init; }

    public EntryKind Kind => (Mode & 0xF000) switch
    {
        0x4000 => EntryKind.Directory,
        0x8000 => EntryKind.File,
        0xA000 => EntryKind.Link,
        _ => EntryKind.Other,
    };

    public uint Permissions => Mode & 0x1FF;

    public EntryStat ToEntryStat() => new(Kind, Size, Modified, Accessed, Created)
    {
        Attributes = IsHidden ? FileSystemAttributes.Hidden : 0,
        Permissions = (UnixPermissions)(Mode & 0xFFF),
        UserId = UserId,
        GroupId = GroupId,
        LinkCount = LinkCount,
        Id = new FileSystemEntryId(Device, Inode),
    };

    /// <summary>Converts a <c>timespec</c>, clamping what .NET cannot represent.</summary>
    public static DateTimeOffset ToTime(long seconds, long nanoseconds) =>
        DateTimeOffset
            .FromUnixTimeSeconds(Math.Clamp(
                seconds, DateTimeOffset.MinValue.ToUnixTimeSeconds(), DateTimeOffset.MaxValue.ToUnixTimeSeconds()))
            .AddTicks(nanoseconds / 100);

    /// <summary>Converts to the parts of a <c>timespec</c>.</summary>
    public static (long Seconds, long Nanoseconds) FromTime(DateTimeOffset time)
    {
        var (seconds, ticks) = Math.DivRem((time - DateTimeOffset.UnixEpoch).Ticks, TimeSpan.TicksPerSecond);
        return ticks < 0 ? (seconds - 1, (ticks + TimeSpan.TicksPerSecond) * 100) : (seconds, ticks * 100);
    }
}
