using System.Runtime.InteropServices;

namespace FilesystemNeo.Windows;

internal static unsafe partial class Kernel32
{
    /// <summary><c>BY_HANDLE_FILE_INFORMATION</c></summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct ByHandleFileInformation
    {
        public uint Attributes;
        public FileTime Created;
        public FileTime Accessed;
        public FileTime Modified;
        public uint VolumeSerialNumber;
        public uint SizeHigh;
        public uint SizeLow;
        public uint LinkCount;
        public uint IndexHigh;
        public uint IndexLow;
    }
}
