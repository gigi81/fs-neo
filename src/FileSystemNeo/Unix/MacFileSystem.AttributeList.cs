using System.Runtime.InteropServices;

namespace FileSystemNeo;

public sealed unsafe partial class MacFileSystem
{
    /// <summary><c>struct attrlist</c></summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct AttributeList
    {
        public ushort Count;
        public ushort Reserved;
        public uint Common;
        public uint Volume;
        public uint Directory;
        public uint File;
        public uint Fork;
    }
}
