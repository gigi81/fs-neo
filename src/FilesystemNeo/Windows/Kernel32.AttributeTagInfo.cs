using System.Runtime.InteropServices;

namespace FilesystemNeo.Windows;

internal static unsafe partial class Kernel32
{
    /// <summary><c>FILE_ATTRIBUTE_TAG_INFO</c></summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct AttributeTagInfo
    {
        public uint Attributes;
        public uint ReparseTag;
    }
}
