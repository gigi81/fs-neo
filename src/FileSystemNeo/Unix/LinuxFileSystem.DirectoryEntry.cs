using System.Runtime.InteropServices;

namespace FileSystemNeo;

public sealed partial class LinuxFileSystem
{
    /// <summary><c>struct dirent</c></summary>
    [StructLayout(LayoutKind.Explicit)]
    internal struct DirectoryEntry
    {
        [FieldOffset(18)] public byte Type;
        [FieldOffset(19)] public byte Name; // The first of many, up to a null.
    }
}
