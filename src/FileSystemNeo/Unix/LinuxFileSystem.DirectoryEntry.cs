using System.Runtime.InteropServices;

namespace FileSystemNeo;

public sealed unsafe partial class LinuxFileSystem
{
    /// <summary><c>struct dirent</c></summary>
    [StructLayout(LayoutKind.Explicit)]
    internal struct DirectoryEntry
    {
        [FieldOffset(18)] public byte Type;
        [FieldOffset(19)] public fixed byte Name[256];
    }
}
