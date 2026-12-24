using System.Runtime.InteropServices;

namespace FileSystemNeo;

public sealed unsafe partial class MacFileSystem
{
    /// <summary><c>struct stat</c> with 64-bit inode numbers.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 144)]
    internal struct StatBuffer
    {
        [FieldOffset(0)] public int Device;
        [FieldOffset(4)] public ushort Mode;
        [FieldOffset(6)] public ushort LinkCount;
        [FieldOffset(8)] public ulong Inode;
        [FieldOffset(16)] public uint UserId;
        [FieldOffset(20)] public uint GroupId;
        [FieldOffset(32)] public long AccessedSeconds;
        [FieldOffset(40)] public long AccessedNanoseconds;
        [FieldOffset(48)] public long ModifiedSeconds;
        [FieldOffset(56)] public long ModifiedNanoseconds;
        [FieldOffset(80)] public long CreatedSeconds;
        [FieldOffset(88)] public long CreatedNanoseconds;
        [FieldOffset(96)] public long Size;
        [FieldOffset(116)] public uint Flags;
    }
}
