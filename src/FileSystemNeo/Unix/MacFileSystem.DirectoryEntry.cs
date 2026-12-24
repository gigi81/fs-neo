using System.Runtime.InteropServices;

namespace FileSystemNeo;

public sealed partial class MacFileSystem
{
    /// <summary><c>struct dirent</c> with 64-bit inode numbers.</summary>
    [StructLayout(LayoutKind.Explicit)]
    internal struct DirectoryEntry
    {
        [FieldOffset(20)] public byte Type;
        [FieldOffset(21)] public byte Name; // The first of many, up to a null.
    }
}
