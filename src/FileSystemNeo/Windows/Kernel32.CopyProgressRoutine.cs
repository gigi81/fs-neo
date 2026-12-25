using System.Runtime.InteropServices;

namespace FileSystemNeo.Windows;

internal static partial class Kernel32
{
    /// <summary><c>LPPROGRESS_ROUTINE</c>. No exception must leave it.</summary>
    /// <returns><see cref="PROGRESS_CONTINUE"/> or <see cref="PROGRESS_CANCEL"/>.</returns>
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    internal delegate uint CopyProgressRoutine(
        long totalSize,
        long totalTransferred,
        long streamSize,
        long streamTransferred,
        uint streamNumber,
        uint reason,
        nint source,
        nint destination,
        nint data);
}
