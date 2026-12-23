using System.Runtime.InteropServices;

namespace FilesystemNeo;

public sealed unsafe partial class MacFilesystem
{
    /// <summary><c>struct stat</c> with 64-bit inode numbers.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 144)]
    internal struct StatBuffer
    {
        [FieldOffset(0)] public int Device;
        [FieldOffset(4)] public ushort Mode;
        [FieldOffset(8)] public ulong Inode;
        [FieldOffset(32)] public long AccessedSeconds;
        [FieldOffset(40)] public long AccessedNanoseconds;
        [FieldOffset(48)] public long ModifiedSeconds;
        [FieldOffset(56)] public long ModifiedNanoseconds;
        [FieldOffset(80)] public long CreatedSeconds;
        [FieldOffset(88)] public long CreatedNanoseconds;
        [FieldOffset(96)] public long Size;
    }
}
