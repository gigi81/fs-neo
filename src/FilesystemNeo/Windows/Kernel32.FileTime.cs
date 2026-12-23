using System.Runtime.InteropServices;

namespace FilesystemNeo.Windows;

internal static unsafe partial class Kernel32
{
    /// <summary><c>FILETIME</c>, which is only aligned to 4 bytes.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct FileTime
    {
        public uint Low;
        public uint High;

        public readonly DateTimeOffset ToTime()
        {
            // Clamped to what .NET can represent.
            var ticks = Math.Clamp((long)(((ulong)High << 32) | Low), 0, DateTime.MaxValue.ToFileTimeUtc());
            return new DateTimeOffset(DateTime.FromFileTimeUtc(ticks));
        }
    }
}
