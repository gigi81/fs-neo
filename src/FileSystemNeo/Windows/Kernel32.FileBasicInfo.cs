using System.Runtime.InteropServices;

namespace FileSystemNeo.Windows;

internal static unsafe partial class Kernel32
{
    /// <summary><c>FILE_BASIC_INFO</c>. When changing it, zero leaves a value as it is.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct FileBasicInfo
    {
        public long Created;
        public long Accessed;
        public long Modified;
        public long Changed;
        public uint Attributes;
    }
}
