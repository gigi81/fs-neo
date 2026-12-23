using System.Runtime.InteropServices;

namespace FilesystemNeo.Windows;

/// <summary>Owns a handle returned by <c>CreateFile</c>.</summary>
internal sealed class WindowsHandle : SafeHandle
{
    public WindowsHandle(nint file)
        : base(-1, ownsHandle: true) => SetHandle(file);

    public override bool IsInvalid => handle is 0 or -1;

    protected override bool ReleaseHandle() => Kernel32.CloseHandle(handle) != 0;
}
