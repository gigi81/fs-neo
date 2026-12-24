using System.Runtime.InteropServices;

namespace FileSystemNeo.Windows;

internal static unsafe partial class Kernel32
{
    /// <summary><c>FILE_ID_INFO</c></summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct FileIdInfo
    {
        public ulong VolumeSerialNumber;
        public ulong Low;
        public ulong High;
    }
}
