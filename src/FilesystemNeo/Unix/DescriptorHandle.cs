using System.Runtime.InteropServices;

namespace FilesystemNeo.Unix;

/// <summary>Owns a file descriptor.</summary>
internal sealed class DescriptorHandle : SafeHandle
{
    private bool _isLocked;

    public DescriptorHandle(int fd)
        : base(-1, ownsHandle: true) => SetHandle(fd);

    public override bool IsInvalid => handle == -1;

    /// <summary>Locks the file until the handle is closed, without waiting. Sets the last P/Invoke error.</summary>
    public bool TryLock(bool exclusive)
    {
        const int LOCK_SH = 1;
        const int LOCK_EX = 2;
        const int LOCK_NB = 4;
        return _isLocked = Libc.Lock((int)handle, (exclusive ? LOCK_EX : LOCK_SH) | LOCK_NB) == 0;
    }

    protected override bool ReleaseHandle()
    {
        const int LOCK_UN = 8;
        if (_isLocked)
        {
            // Closing is not enough if a process being started right now has inherited a copy of the descriptor.
            _ = Libc.Lock((int)handle, LOCK_UN);
        }

        // There is nothing useful to do about an error, and retrying could close a descriptor that was reused already.
        return Libc.Close((int)handle) == 0;
    }
}
