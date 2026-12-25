using System.Runtime.InteropServices;
using FileSystemNeo.Abstractions;
using FileSystemNeo.Native;

namespace FileSystemNeo.Unix;

/// <remarks>
/// Unix has no portable asynchronous I/O for regular files, so the asynchronous methods make blocking calls from the
/// thread pool. This means that cancellation is only observed before a call starts.
/// </remarks>
internal sealed partial class UnixFile(
    UnixFileSystem fileSystem, DescriptorHandle handle, string path, bool isRegular, bool append) : NativeFile
{
    /// <summary>The one to use next, unless it is being used: most files are read or written by one operation at a time.</summary>
    private Operation? _idleOperation;

    public override bool CanSeek => isRegular;

    public DescriptorHandle Handle => handle;

    public override long GetLength() => fileSystem.StatOpenFile(handle, path).Size;

    public override void SetLength(long length)
    {
        while (Libc.Truncate(handle, length) != 0)
        {
            ThrowUnlessInterrupted();
        }
    }

    public override void FlushToDisk()
    {
        while (fileSystem.Synchronize(handle) != 0)
        {
            var error = Marshal.GetLastPInvokeError();
            if (error == Errno.EINVAL || fileSystem.IsNotSupported(error))
            {
                return; // There is no disk behind this file.
            }

            ThrowUnlessInterrupted();
        }
    }

    public override int Read(Span<byte> buffer, long offset)
    {
        while (true)
        {
            var count = isRegular
                ? Libc.PositionedRead(handle, buffer, (nuint)buffer.Length, offset)
                : Libc.Read(handle, buffer, (nuint)buffer.Length);
            if (count >= 0)
            {
                return (int)count;
            }

            ThrowUnlessInterrupted();
        }
    }

    public override void Write(ReadOnlySpan<byte> buffer, long offset)
    {
        while (!buffer.IsEmpty)
        {
            var count = isRegular && !append
                ? Libc.PositionedWrite(handle, buffer, (nuint)buffer.Length, offset)
                : Libc.Write(handle, buffer, (nuint)buffer.Length);
            if (count < 0)
            {
                ThrowUnlessInterrupted();
                continue;
            }

            if (count == 0)
            {
                throw new FileSystemException(FileSystemError.Unknown, $"Nothing could be written: '{path}'.", path);
            }

            buffer = buffer[(int)count..];
            offset += count;
        }
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, long offset, CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested
            ? ValueTask.FromCanceled<int>(cancellationToken)
            : TakeOperation().Read(buffer, offset, cancellationToken);

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, long offset, CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested
            ? ValueTask.FromCanceled(cancellationToken)
            : TakeOperation().Write(buffer, offset, cancellationToken);

    public override void Dispose() => handle.Dispose();

    private Operation TakeOperation() => Interlocked.Exchange(ref _idleOperation, null) ?? new Operation(this);

    private void ThrowUnlessInterrupted()
    {
        var error = Marshal.GetLastPInvokeError();
        if (error != Errno.EINTR)
        {
            throw fileSystem.NativeError(error, path);
        }
    }
}
