using System.Runtime.CompilerServices;

namespace FileSystemNeo.Windows;

internal static partial class Kernel32
{
    /// <summary>A null-terminated name of up to <c>MAX_PATH</c> UTF-16 characters, inside another structure.</summary>
    [InlineArray(260)]
    internal struct FileName
    {
        // Not a char, because those cannot be passed to native code without saying how to convert them.
        private ushort _first;
    }
}
