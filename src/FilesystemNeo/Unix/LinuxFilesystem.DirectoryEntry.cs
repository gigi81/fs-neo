using System.Runtime.InteropServices;

namespace FilesystemNeo;

public sealed unsafe partial class LinuxFilesystem
{
    /// <summary><c>struct dirent</c></summary>
    [StructLayout(LayoutKind.Explicit)]
    internal struct DirectoryEntry
    {
        [FieldOffset(18)] public byte Type;
        [FieldOffset(19)] public fixed byte Name[256];
    }
}
