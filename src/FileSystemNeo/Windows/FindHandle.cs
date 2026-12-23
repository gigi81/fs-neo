using System.Runtime.InteropServices;

namespace FileSystemNeo.Windows;

/// <summary>Owns a handle returned by <c>FindFirstFile</c>.</summary>
internal sealed class FindHandle : SafeHandle
{
    public FindHandle(nint find)
        : base(-1, ownsHandle: true) => SetHandle(find);

    public override bool IsInvalid => handle is 0 or -1;

    protected override bool ReleaseHandle() => Kernel32.FindClose(handle) != 0;
}
