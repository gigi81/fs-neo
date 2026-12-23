using System.Runtime.InteropServices;

namespace FilesystemNeo.Unix;

/// <summary>Owns a <c>DIR*</c>.</summary>
internal sealed class DirectoryHandle : SafeHandle
{
    public DirectoryHandle(nint directory)
        : base(0, ownsHandle: true) => SetHandle(directory);

    public override bool IsInvalid => handle == 0;

    protected override bool ReleaseHandle() => Libc.CloseDirectory(handle) == 0;
}
