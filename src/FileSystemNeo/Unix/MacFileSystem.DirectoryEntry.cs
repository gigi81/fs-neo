using System.Runtime.InteropServices;

namespace FileSystemNeo;

public sealed unsafe partial class MacFileSystem
{
    /// <summary><c>struct dirent</c> with 64-bit inode numbers.</summary>
    [StructLayout(LayoutKind.Explicit)]
    internal struct DirectoryEntry
    {
        [FieldOffset(20)] public byte Type;
        [FieldOffset(21)] public fixed byte Name[1024];
    }
}
