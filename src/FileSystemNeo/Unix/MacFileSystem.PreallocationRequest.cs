using System.Runtime.InteropServices;

namespace FileSystemNeo;

public sealed unsafe partial class MacFileSystem
{
    /// <summary><c>fstore_t</c></summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct PreallocationRequest
    {
        public uint Flags;
        public int PositionMode;
        public long Offset;
        public long Length;
        public long Allocated;
    }
}
