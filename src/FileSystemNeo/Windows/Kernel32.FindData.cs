using System.Runtime.InteropServices;

namespace FileSystemNeo.Windows;

internal static partial class Kernel32
{
    /// <summary><c>WIN32_FIND_DATAW</c></summary>
    [StructLayout(LayoutKind.Sequential, Size = 592)] // Ends with a short name of 14 characters, which is never asked for.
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
        public FileName Name;
    }
}
