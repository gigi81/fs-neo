using System.Runtime.InteropServices;

namespace FileSystemNeo.Windows;

internal static unsafe partial class Kernel32
{
    /// <summary><c>WIN32_FIND_DATAW</c></summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct FindData
    {
        public uint Attributes;
        public FileTime Created;
        public FileTime Accessed;
        public FileTime Modified;
        public uint SizeHigh;
        public uint SizeLow;
        public uint ReparseTag;
        public uint Reserved;
        public fixed ushort Name[260];
        public fixed ushort AlternateName[14];
    }
}
